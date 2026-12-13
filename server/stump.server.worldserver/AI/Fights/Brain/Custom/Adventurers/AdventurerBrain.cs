using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class AdventurerBrain : Brain
    {
        private static readonly Logger AdventurerLogger = LogManager.GetCurrentClassLogger();

        public AdventurerBrain(CompanionActor fighter)
            : base(fighter, fighter?.Spells)
        {
            Adventurer = fighter;
        }

        public CompanionActor Adventurer { get; }

        public AdventurerDecisionTrace LastTrace { get; private set; }

        private readonly HashSet<string> m_memory = new HashSet<string>();
        private readonly Dictionary<string, object> m_fightState = new Dictionary<string, object>();
        private readonly List<long> m_turnDurationsMs = new List<long>();
        private readonly Queue<AdventurerDecisionTrace> m_completedTurnTraces = new Queue<AdventurerDecisionTrace>();
        private bool m_previousTurnSpentAp;

        public IReadOnlyList<long> TurnDurationsMs => m_turnDurationsMs;

        public void BeginTurn()
        {
            LastTrace = null;
        }

        public AdventurerDecisionTrace ConsumeCompletedTurnTrace()
        {
            return m_completedTurnTraces.Count > 0
                ? m_completedTurnTraces.Dequeue()
                : null;
        }

        public bool HasMemory(string key)
        {
            return !string.IsNullOrWhiteSpace(key) && m_memory.Contains(key);
        }

        public void Remember(string key)
        {
            if (!string.IsNullOrWhiteSpace(key))
                m_memory.Add(key);
        }

        public T GetOrCreateFightState<T>(string key, Func<T> factory) where T : class
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("A fight-state key is required.", nameof(key));

            object value;
            if (m_fightState.TryGetValue(key, out value))
                return value as T;

            var created = factory != null ? factory() : null;
            if (created != null)
                m_fightState[key] = created;
            return created;
        }

        public override void Play()
        {
            if (Adventurer == null)
                return;

            var sw = Stopwatch.StartNew();
            var ctx = AdventurerContext.FromFighter(Adventurer, this);
            var contextMs = sw.ElapsedMilliseconds;
            var book = AdventurerScriptRegistry.Instance.Resolve(ctx.Breed);
            var actions = new AdventurerActions(ctx);
            var movementHistory = GetOrCreateFightState(
                AdventurerMovementHistory.FightStateKey,
                () => new AdventurerMovementHistory());
            var tacticalTarget = actions.SelectBestEnemy();
            movementHistory.BeginTurn(
                m_previousTurnSpentAp,
                tacticalTarget?.Id ?? 0d,
                tacticalTarget?.Cell?.Id ?? (short)-1);
            var routeState = GetOrCreateFightState(
                AdventurerRouteState.FightStateKey,
                () => new AdventurerRouteState());
            routeState.BeginTurn(
                tacticalTarget?.Id ?? 0d,
                tacticalTarget?.Cell?.Id ?? (short)-1);
            var turnMemory = GetOrCreateFightState(
                AdventurerTurnMemory.FightStateKey,
                () => new AdventurerTurnMemory());
            turnMemory.RefreshZonesFromBoard(ctx);
            turnMemory.BeginTurn(tacticalTarget?.Id);
            var startAp = Adventurer.AP;
            var startMp = Adventurer.MP;
            var startCellId = Adventurer.Cell?.Id ?? (short)-1;
            ctx.TurnCoordinator.BeginTurn(startCellId, startAp, startMp);

            ctx.Trace.Info("Setup", $"using {book.Name} rotation book");
            book.PlayTurn(ctx, actions);
            var rotationMs = sw.ElapsedMilliseconds - contextMs;
            ctx.TurnCoordinator.CloseRotationPhase();
            ctx.Trace.Info("Turn", "whole-turn plan execution closed");

            movementHistory.RecordTurnOutcome(
                ctx.TurnCoordinator.HasMovement,
                ctx.TurnCoordinator.HasAction,
                ctx.TurnCoordinator.MovementRequiresAction);

            m_previousTurnSpentAp = ctx.Breed == PlayableBreedEnum.Sram
                ? ctx.TurnCoordinator.HasImmediateProgress
                : Adventurer.AP < startAp;
            movementHistory.RecordIdleTurn(
                Adventurer.AP == startAp,
                Adventurer.MP == startMp,
                (Adventurer.Cell?.Id ?? (short)-1) == startCellId);
            sw.Stop();
            m_turnDurationsMs.Add(sw.ElapsedMilliseconds);

            var decisionCount = ctx.Trace.Entries.Count;
            ctx.Trace.Info("Runtime", $"completed_ms={sw.ElapsedMilliseconds} context_ms={contextMs} rotation_ms={rotationMs} decisions={decisionCount}");
            LastTrace = ctx.Trace;
            m_completedTurnTraces.Enqueue(ctx.Trace);
            // Live fights never consume this queue (only CombatRuntime does, per
            // turn). Bound it so long prod sessions do not accumulate traces.
            while (m_completedTurnTraces.Count > 4)
                m_completedTurnTraces.Dequeue();

            if (Settings.EnableAdventurerDecisionWorldLog)
            {
                foreach (var entry in ctx.Trace.Entries)
                    AdventurerLogger.Info(entry);
            }

            Log("AdventurerAI {0}/{1} completed in {2}ms with {3} decisions",
                ctx.Breed, ctx.DominantElement, sw.ElapsedMilliseconds, decisionCount);
        }

        private void TryUseWeaponFallback(AdventurerContext ctx)
        {
            if (ctx?.TurnCoordinator == null
                || ctx.TurnCoordinator.HasAction
                || Adventurer == null
                || Adventurer.AP <= 0
                || Adventurer.Fight == null)
            {
                return;
            }

            var enemies = AdventurerActions.GetPreferredEnemyTargets(ctx)
                .Where(entry => entry.Cell != null)
                .OrderBy(entry => Adventurer.Position.Point.ManhattanDistanceTo(entry.Position.Point));

            foreach (var enemy in enemies)
            {
                var beforeAp = Adventurer.AP;
                if (!Adventurer.TryUseEquippedWeapon(enemy.Cell))
                    continue;

                ctx.Trace.CastSucceeded(0, "arme équipée", "enemy#" + enemy.Id, "stuck melee fallback");
                ctx.TurnCoordinator.RecordAction(true);
                if (Adventurer.AP < beforeAp)
                    GetOrCreateFightState(
                        AdventurerMovementHistory.FightStateKey,
                        () => new AdventurerMovementHistory()).MarkProgress();
                return;
            }
        }

        private static void TryUseResidualDamageFallback(
            AdventurerContext ctx,
            AdventurerActions actions)
        {
            if (ctx?.Fighter == null
                || actions == null
                || ctx.Fighter.AP <= 0)
            {
                return;
            }

            // Specialized rotations may spend the turn on a summon, mask,
            // portal or placement action and leave PA behind. Give the same
            // live dominant-element fallback one last chance for every breed.
            // The action helper still applies state, target, history and class
            // rules, so this does not reintroduce off-element rotations.
            if (actions.TrySpendRemainingLegalDamage(
                    "post-rotation direct fallback",
                    allowOffDominantFallback: false,
                    allowUnsafeActionMove: false))
            {
                ctx.Refresh();
                ctx.Trace.Info("TurnPlan", "post-rotation direct fallback used remaining action points");
            }
        }

    }
}
