using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Cells.Shapes;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public enum XelorSymmetricTeleportMode
    {
        MoveTargetAroundCaster,
        MoveCasterAroundTarget
    }

    public enum XelorAttackChoice
    {
        DirectDamage,
        TelefragSequence
    }

    public enum XelorTelefragSequenceStep
    {
        None,
        Complice,
        Teleportation,
        Consumer
    }

    public enum XelorTelefragGeneratorGeometry
    {
        TargetAroundCaster,
        CasterAroundAnchor,
        RollbackLastPos,
        PointSymmetric
    }

    public sealed class XelorTemporalInstabilityEvaluation
    {
        private XelorTemporalInstabilityEvaluation(
            bool accepted,
            double score,
            string reason,
            int threatResetCount,
            int telefragCount,
            int unsafeAllyCount)
        {
            Accepted = accepted;
            Score = score;
            Reason = reason;
            ThreatResetCount = threatResetCount;
            TelefragCount = telefragCount;
            UnsafeAllyCount = unsafeAllyCount;
        }

        public bool Accepted { get; }
        public double Score { get; }
        public string Reason { get; }
        public int ThreatResetCount { get; }
        public int TelefragCount { get; }
        public int UnsafeAllyCount { get; }

        public static XelorTemporalInstabilityEvaluation Accept(
            double score,
            string reason,
            int threatResetCount,
            int telefragCount)
        {
            return new XelorTemporalInstabilityEvaluation(
                true,
                score,
                reason,
                threatResetCount,
                telefragCount,
                0);
        }

        public static XelorTemporalInstabilityEvaluation Reject(
            string reason,
            int unsafeAllyCount = 0)
        {
            return new XelorTemporalInstabilityEvaluation(
                false,
                0d,
                reason,
                0,
                0,
                unsafeAllyCount);
        }
    }

    public sealed class XelorTelefragGeneratorDefinition
    {
        public XelorTelefragGeneratorDefinition(int spellId, XelorTelefragGeneratorGeometry geometry)
        {
            SpellId = spellId;
            Geometry = geometry;
        }

        public int SpellId { get; }
        public XelorTelefragGeneratorGeometry Geometry { get; }
    }

    public sealed class XelorActorPosition
    {
        public XelorActorPosition(int actorId, int x, int y)
        {
            ActorId = actorId;
            X = x;
            Y = y;
        }

        public int ActorId { get; }
        public int X { get; }
        public int Y { get; }
    }

    public sealed class XelorSymmetricMoveResolution
    {
        public XelorSymmetricMoveResolution(
            int movedActorId,
            int destinationX,
            int destinationY,
            int? collidedActorId,
            int? rewardActorId)
        {
            MovedActorId = movedActorId;
            DestinationX = destinationX;
            DestinationY = destinationY;
            CollidedActorId = collidedActorId;
            RewardActorId = rewardActorId;
        }

        public int MovedActorId { get; }
        public int DestinationX { get; }
        public int DestinationY { get; }
        public int? CollidedActorId { get; }
        public int? RewardActorId { get; }
        public bool CreatesTelefrag => CollidedActorId.HasValue;
    }

    public sealed class XelorTelefragSequenceSnapshot
    {
        public XelorTelefragSequenceSnapshot(
            int availableAp,
            int compliceApCost,
            int teleportationApCost,
            int telefragRewardAp,
            int consumerSpellId,
            int consumerApCost,
            double sequenceValue,
            double bestSimpleTurnValue,
            bool bestSimpleTurnIsLethal,
            bool exactGeometry,
            bool consumerIsLearned,
            bool consumerIsLegal,
            bool setupIsLegal = true)
        {
            AvailableAp = availableAp;
            CompliceApCost = compliceApCost;
            TeleportationApCost = teleportationApCost;
            TelefragRewardAp = telefragRewardAp;
            ConsumerSpellId = consumerSpellId;
            ConsumerApCost = consumerApCost;
            SequenceValue = sequenceValue;
            BestSimpleTurnValue = bestSimpleTurnValue;
            BestSimpleTurnIsLethal = bestSimpleTurnIsLethal;
            ExactGeometry = exactGeometry;
            ConsumerIsLearned = consumerIsLearned;
            ConsumerIsLegal = consumerIsLegal;
            SetupIsLegal = setupIsLegal;
        }

        public int AvailableAp { get; }
        public int CompliceApCost { get; }
        public int TeleportationApCost { get; }
        public int TelefragRewardAp { get; }
        public int ConsumerSpellId { get; }
        public int ConsumerApCost { get; }
        public double SequenceValue { get; }
        public double BestSimpleTurnValue { get; }
        public bool BestSimpleTurnIsLethal { get; }
        public bool ExactGeometry { get; }
        public bool ConsumerIsLearned { get; }
        public bool ConsumerIsLegal { get; }
        public bool SetupIsLegal { get; }
    }

    public sealed class XelorTelefragSequenceDecision
    {
        public XelorTelefragSequenceDecision(bool useSequence, string reason)
        {
            UseSequence = useSequence;
            Reason = reason;
        }

        public bool UseSequence { get; }
        public string Reason { get; }
    }

    public sealed class XelorTelefragConsumerOption
    {
        public XelorTelefragConsumerOption(
            int spellId,
            int apCost,
            double value,
            bool consumesTelefrag,
            bool isLearned,
            bool isLegal)
        {
            SpellId = spellId;
            ApCost = apCost;
            Value = value;
            ConsumesTelefrag = consumesTelefrag;
            IsLearned = isLearned;
            IsLegal = isLegal;
        }

        public int SpellId { get; }
        public int ApCost { get; }
        public double Value { get; }
        public bool ConsumesTelefrag { get; }
        public bool IsLearned { get; }
        public bool IsLegal { get; }
    }

    public sealed class XelorResidualActionValue
    {
        public XelorResidualActionValue(
            int spellId,
            int apCost,
            double tacticalValue,
            int remainingCasts)
        {
            SpellId = spellId;
            ApCost = apCost;
            TacticalValue = tacticalValue;
            RemainingCasts = remainingCasts;
        }

        public int SpellId { get; }
        public int ApCost { get; }
        public double TacticalValue { get; }
        public int RemainingCasts { get; }
    }

    public static class XelorTelefragTacticalRules
    {
        public const int CompliceSpellId = 13287;
        public const int FletrissementSpellId = 13254;
        public const int TeleportationSpellId = 13249;
        public const int TelefragRewardAp = 2;
        public const int TelefragStateId = 244;
        public const int TelefragAlternateStateId = 251;

        private static readonly HashSet<int> RootTelefragConsumers = new HashSet<int>
        {
            13248, // Demotivation
            13259, // Vol du Temps
            13261  // Sablier de Xelor
        };

        private static readonly XelorTelefragGeneratorDefinition[] GeneratorCatalog =
        {
            new XelorTelefragGeneratorDefinition(13252, XelorTelefragGeneratorGeometry.TargetAroundCaster),
            new XelorTelefragGeneratorDefinition(13288, XelorTelefragGeneratorGeometry.TargetAroundCaster),
            new XelorTelefragGeneratorDefinition(13249, XelorTelefragGeneratorGeometry.CasterAroundAnchor),
            new XelorTelefragGeneratorDefinition(13294, XelorTelefragGeneratorGeometry.CasterAroundAnchor),
            new XelorTelefragGeneratorDefinition(13245, XelorTelefragGeneratorGeometry.RollbackLastPos),
            new XelorTelefragGeneratorDefinition(13281, XelorTelefragGeneratorGeometry.RollbackLastPos),
            new XelorTelefragGeneratorDefinition(13299, XelorTelefragGeneratorGeometry.PointSymmetric),
        };

        public static IReadOnlyList<XelorTelefragGeneratorDefinition> GetGeneratorCatalog()
        {
            return GeneratorCatalog;
        }

        public static int GetPreferredSetupSpell(AdventurerElement element)
        {
            return GetSetupSpellOrder(element).FirstOrDefault();
        }

        public static IEnumerable<int> GetSetupSpellOrder(AdventurerElement element)
        {
            return GeneratorCatalog
                .Select(entry => entry.SpellId)
                .Distinct();
        }

        public static bool TryGetGeneratorDefinition(
            int spellId,
            out XelorTelefragGeneratorDefinition definition)
        {
            definition = GeneratorCatalog.FirstOrDefault(entry => entry.SpellId == spellId);
            return definition != null;
        }

        public static XelorSymmetricTeleportMode GetSymmetricMode(int setupSpell)
        {
            if (!TryGetGeneratorDefinition(setupSpell, out var definition))
                return XelorSymmetricTeleportMode.MoveTargetAroundCaster;

            switch (definition.Geometry)
            {
                case XelorTelefragGeneratorGeometry.CasterAroundAnchor:
                    return XelorSymmetricTeleportMode.MoveCasterAroundTarget;
                case XelorTelefragGeneratorGeometry.TargetAroundCaster:
                case XelorTelefragGeneratorGeometry.PointSymmetric:
                    return XelorSymmetricTeleportMode.MoveTargetAroundCaster;
                default:
                    return XelorSymmetricTeleportMode.MoveTargetAroundCaster;
            }
        }

        public static bool UsesAnchorPivot(int setupSpell)
        {
            return TryGetGeneratorDefinition(setupSpell, out var definition)
                && (definition.Geometry == XelorTelefragGeneratorGeometry.CasterAroundAnchor
                    || definition.Geometry == XelorTelefragGeneratorGeometry.TargetAroundCaster
                    || definition.Geometry == XelorTelefragGeneratorGeometry.PointSymmetric);
        }

        public static bool IsRollbackGenerator(int setupSpell)
        {
            return TryGetGeneratorDefinition(setupSpell, out var definition)
                && definition.Geometry == XelorTelefragGeneratorGeometry.RollbackLastPos;
        }

        public static bool HasExactProjectedGeometry(int setupSpell)
        {
            if (!TryGetGeneratorDefinition(setupSpell, out var definition))
                return false;

            return definition.Geometry != XelorTelefragGeneratorGeometry.PointSymmetric;
        }

        public static bool ConsumesTelefrag(SpellSemantic semantic)
        {
            return ConsumesTelefrag(semantic, 0);
        }

        public static bool IsRootTelefragConsumer(int spellId)
        {
            return RootTelefragConsumers.Contains(spellId);
        }

        public static bool IsKnownTelefragPayoff(int spellId)
        {
            return IsRootTelefragConsumer(spellId)
                || spellId == FletrissementSpellId;
        }

        public static bool IsRecordedTelefragPayoff(int spellId, bool consumesTelefrag)
        {
            return consumesTelefrag || spellId == FletrissementSpellId;
        }

        public static bool HasLiveRootConsumerOutcome(int spellId, FightActor target)
        {
            return IsRootTelefragConsumer(spellId)
                && target != null
                && (target.NeedTelefragState
                    || target.HasState(TelefragStateId)
                    || target.HasState(TelefragAlternateStateId));
        }

        private static bool ConsumesTelefrag(SpellSemantic semantic, int depth)
        {
            if (semantic == null || depth > 8)
                return false;
            if (semantic.HasCapability(SpellCapability.ConsumesTelefrag))
                return true;

            return semantic.SubSpells.Any(subSpell =>
                ConsumesTelefrag(subSpell?.Spell, depth + 1));
        }

        public static XelorTelefragSequenceStep GetNextSequenceStep(
            bool hasComplice,
            bool targetIsTelefragged,
            bool hasConsumer)
        {
            if (targetIsTelefragged)
                return hasConsumer
                    ? XelorTelefragSequenceStep.Consumer
                    : XelorTelefragSequenceStep.None;

            return hasComplice
                ? XelorTelefragSequenceStep.Teleportation
                : XelorTelefragSequenceStep.Complice;
        }

        public static XelorTelefragConsumerOption SelectConsumer(
            IEnumerable<XelorTelefragConsumerOption> options,
            int availableAp,
            ISet<int> dominantSpellIds = null)
        {
            return (options ?? Enumerable.Empty<XelorTelefragConsumerOption>())
                .Where(option => option != null
                    && option.SpellId > 0
                    && option.ConsumesTelefrag
                    && option.IsLearned
                    && option.IsLegal
                    && option.ApCost > 0
                    && option.ApCost <= availableAp
                    && (dominantSpellIds == null
                        || dominantSpellIds.Contains(option.SpellId)))
                .OrderByDescending(option => option.Value)
                .ThenBy(option => option.ApCost)
                .ThenBy(option => option.SpellId)
                .FirstOrDefault();
        }

        public static XelorTelefragConsumerOption SelectPayoffBooster(
            IEnumerable<XelorTelefragConsumerOption> options,
            int availableAp,
            ISet<int> dominantSpellIds = null)
        {
            return (options ?? Enumerable.Empty<XelorTelefragConsumerOption>())
                .Where(option => option != null
                    && option.SpellId > 0
                    && !option.ConsumesTelefrag
                    && option.IsLearned
                    && option.IsLegal
                    && option.ApCost > 0
                    && option.ApCost <= availableAp
                    && (dominantSpellIds == null
                        || dominantSpellIds.Contains(option.SpellId)))
                .OrderByDescending(option => option.Value)
                .ThenBy(option => option.ApCost)
                .ThenBy(option => option.SpellId)
                .FirstOrDefault();
        }

        public static XelorTelefragConsumerOption SelectPayoff(
            IEnumerable<XelorTelefragConsumerOption> options,
            int availableAp,
            ISet<int> dominantSpellIds = null)
        {
            return SelectConsumer(options, availableAp, dominantSpellIds)
                ?? SelectPayoffBooster(options, availableAp, dominantSpellIds);
        }

        public static bool IsFollowUpLegal(XelorTelefragConsumerOption payoff)
        {
            return payoff != null
                && payoff.SpellId > 0
                && payoff.IsLearned
                && payoff.IsLegal
                && payoff.ApCost > 0;
        }

        public static int EstimateAffordableTelefragCycles(
            int availableAp,
            int compliceApCost,
            int setupApCost,
            int payoffApCost)
        {
            if (availableAp <= 0
                || setupApCost <= 0
                || payoffApCost <= 0)
            {
                return 0;
            }

            var firstCycleCost = Math.Max(0, compliceApCost)
                + setupApCost
                + payoffApCost
                - TelefragRewardAp;
            if (availableAp < firstCycleCost)
                return 0;

            var repeatCycleCost = setupApCost + payoffApCost - TelefragRewardAp;
            if (repeatCycleCost <= 0)
                return int.MaxValue;

            var remainingAp = availableAp - firstCycleCost;
            return 1 + Math.Max(0, remainingAp / repeatCycleCost);
        }

        public static double EstimateChainedTurnValue(
            int availableAp,
            int compliceApCost,
            int setupApCost,
            int payoffApCost,
            double cycleValue)
        {
            if (cycleValue <= 0d)
                return 0d;

            var cycles = EstimateAffordableTelefragCycles(
                availableAp,
                compliceApCost,
                setupApCost,
                payoffApCost);
            if (cycles <= 0)
                return 0d;

            return cycleValue * cycles;
        }

        public static FightActor FindPivotOnCell(
            AdventurerContext context,
            Cell pivotCell,
            FightActor movedTarget,
            FightActor excludedActor = null)
        {
            if (context?.Fighter?.Fight == null || pivotCell == null)
                return null;

            return context.Fighter.Fight.GetAllFighters()
                .FirstOrDefault(actor => actor != null
                    && actor.IsAlive()
                    && actor.Cell != null
                    && actor.Cell.Id == pivotCell.Id
                    && actor.Id != context.Fighter.Id
                    && (excludedActor == null || actor.Id != excludedActor.Id)
                    && (movedTarget == null || actor.Id != movedTarget.Id));
        }

        public static bool TryGetRollbackDestinationCell(
            FightActor actor,
            out Cell destinationCell)
        {
            destinationCell = null;
            if (actor?.MovementHistory == null || actor.Cell == null)
                return false;

            foreach (var entry in actor.MovementHistory.GetEntries(2))
            {
                if (entry?.Cell == null || entry.Cell.Id == actor.Cell.Id)
                    continue;

                destinationCell = entry.Cell;
                return true;
            }

            return false;
        }

        public static bool CreatesEnemyTelefrag(
            AdventurerContext context,
            FightActor movedActor,
            Cell destinationCell,
            FightActor excludedActor = null)
        {
            if (context?.Fighter?.Fight == null
                || movedActor == null
                || destinationCell == null)
            {
                return false;
            }

            var blocker = context.Fighter.Fight.GetOneFighter(destinationCell);
            if (blocker == null || blocker == movedActor)
                return false;

            if (excludedActor != null && blocker.Id == excludedActor.Id)
                return false;

            return context.Enemies != null
                && context.Enemies.Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && (enemy.Id == movedActor.Id || enemy.Id == blocker.Id));
        }

        public static XelorTemporalInstabilityEvaluation EvaluateTemporalInstability(
            AdventurerContext context,
            Cell castCell,
            Spell spell = null)
        {
            if (context?.Fighter?.Fight?.Map == null || castCell == null)
                return XelorTemporalInstabilityEvaluation.Reject("temporal instability geometry unavailable");

            var zoneCells = GetTemporalInstabilityCells(context, castCell, spell);
            if (zoneCells.Count == 0)
                return XelorTemporalInstabilityEvaluation.Reject("temporal instability C3 geometry unavailable");

            var unsafeAllies = 0;
            foreach (var ally in context.Allies ?? Enumerable.Empty<FightActor>())
            {
                if (ally?.Cell == null
                    || !ally.IsAlive()
                    || ally.Id == context.Fighter.Id
                    || !zoneCells.Contains(ally.Cell.Id)
                    || !TryGetRollbackDestinationCell(ally, out var rollbackCell))
                {
                    continue;
                }

                unsafeAllies++;
            }

            if (unsafeAllies > 0)
            {
                return XelorTemporalInstabilityEvaluation.Reject(
                    "temporal instability would expose an allied rollback",
                    unsafeAllies);
            }

            var threatResets = 0;
            var telefrags = 0;
            foreach (var enemy in context.Enemies ?? Enumerable.Empty<FightActor>())
            {
                if (enemy?.Cell == null
                    || !enemy.IsAlive()
                    || !zoneCells.Contains(enemy.Cell.Id)
                    || !TryGetRollbackDestinationCell(enemy, out var rollbackCell))
                {
                    continue;
                }

                if (CreatesEnemyTelefrag(context, enemy, rollbackCell))
                    telefrags++;

                var currentFriendlyDistance = DistanceToNearestActor(enemy.Cell, EnumerateFriendlies(context));
                var rollbackFriendlyDistance = DistanceToNearestActor(rollbackCell, EnumerateFriendlies(context));
                if (rollbackFriendlyDistance > currentFriendlyDistance)
                    threatResets++;
            }

            return EvaluateTemporalInstabilityEvidence(threatResets, telefrags, unsafeAllies);
        }

        internal static XelorTemporalInstabilityEvaluation EvaluateTemporalInstabilityEvidence(
            int threatResetCount,
            int telefragCount,
            int unsafeAllyCount)
        {
            if (unsafeAllyCount > 0)
            {
                return XelorTemporalInstabilityEvaluation.Reject(
                    "temporal instability would expose an allied rollback",
                    unsafeAllyCount);
            }

            if (threatResetCount <= 0 && telefragCount <= 0)
            {
                return XelorTemporalInstabilityEvaluation.Reject(
                    "temporal instability has no measured rollback or Telefrag payoff");
            }

            // The 2.73 tactical contract documents Tempo >= 25 or Chain >= 20.
            // Scale those measured payoffs by the actors actually affected by
            // this C3 footprint instead of granting the spell a flat allow bonus.
            var score = System.Math.Max(0, threatResetCount) * 25d
                + System.Math.Max(0, telefragCount) * 20d;
            return XelorTemporalInstabilityEvaluation.Accept(
                score,
                $"temporal instability measured C3 payoff: rollback={threatResetCount}, telefrag={telefragCount}",
                threatResetCount,
                telefragCount);
        }

        private static HashSet<short> GetTemporalInstabilityCells(
            AdventurerContext context,
            Cell castCell,
            Spell spell)
        {
            var cells = new HashSet<short>();
            var fighter = context?.Fighter;
            var map = fighter?.Fight?.Map;
            var effects = (spell ?? fighter?.GetSpell(13301))?.CurrentSpellLevel?.Effects;
            if (map == null || castCell == null || effects == null)
                return cells;

            var orientation = fighter.Position.Point.OrientationTo(new MapPoint(castCell));
            foreach (var effect in effects.Where(effect => effect != null
                && (effect.EffectId == EffectsEnum.Effect_Glyph
                    || effect.EffectId == EffectsEnum.Effect_GlyphAura)
                && effect.ZoneSize > 0))
            {
                var zone = new Zone(
                    effect.ZoneShape,
                    (byte)effect.ZoneSize,
                    (byte)effect.ZoneMinSize,
                    orientation,
                    effect.ZoneEfficiencyPercent,
                    effect.ZoneMaxEfficiency);
                foreach (var cell in zone.GetCells(castCell, map))
                {
                    if (cell != null)
                        cells.Add(cell.Id);
                }
            }

            return cells;
        }

        private static IEnumerable<FightActor> EnumerateFriendlies(AdventurerContext context)
        {
            var seen = new HashSet<double>();
            if (context?.Fighter != null && seen.Add(context.Fighter.Id))
                yield return context.Fighter;

            foreach (var ally in context?.Allies ?? Enumerable.Empty<FightActor>())
            {
                if (ally != null && seen.Add(ally.Id))
                    yield return ally;
            }
        }

        private static int DistanceToNearestActor(Cell fromCell, IEnumerable<FightActor> actors)
        {
            if (fromCell == null)
                return int.MaxValue;

            var from = new MapPoint(fromCell);
            var best = int.MaxValue;
            foreach (var actor in actors ?? Enumerable.Empty<FightActor>())
            {
                if (actor?.Cell == null || !actor.IsAlive())
                    continue;

                best = System.Math.Min(best, (int)from.ManhattanDistanceTo(new MapPoint(actor.Cell)));
            }

            return best;
        }

        public static bool IsAutomaticSpellForbidden(int spellId)
        {
            return spellId == 13247;
        }

        public static double CalculateSequenceValue(double setupValue, double consumerValue)
        {
            return setupValue + consumerValue;
        }

        public static double CalculateCompleteTurnValue(
            double plannedValue,
            int remainingAp,
            IEnumerable<XelorResidualActionValue> residualActions)
        {
            if (remainingAp <= 0)
                return Math.Max(0d, plannedValue);

            var bestByAp = new double[remainingAp + 1];
            foreach (var option in residualActions ?? Enumerable.Empty<XelorResidualActionValue>())
            {
                if (option == null
                    || option.ApCost <= 0
                    || option.ApCost > remainingAp
                    || option.TacticalValue <= 0d
                    || option.RemainingCasts <= 0)
                {
                    continue;
                }

                for (var cast = 0; cast < option.RemainingCasts; cast++)
                {
                    for (var ap = remainingAp; ap >= option.ApCost; ap--)
                    {
                        bestByAp[ap] = Math.Max(
                            bestByAp[ap],
                            bestByAp[ap - option.ApCost] + option.TacticalValue);
                    }
                }
            }

            return Math.Max(0d, plannedValue) + bestByAp.Max();
        }

        public static XelorTelefragSequenceDecision EvaluateSequence(
            XelorTelefragSequenceSnapshot snapshot)
        {
            if (snapshot == null)
                return new XelorTelefragSequenceDecision(false, "missing sequence snapshot");
            if (!snapshot.SetupIsLegal)
                return new XelorTelefragSequenceDecision(false, "telefrag displacement is not legal");
            if (!snapshot.ExactGeometry
                || !snapshot.ConsumerIsLearned
                || !snapshot.ConsumerIsLegal
                || snapshot.ConsumerSpellId <= 0)
            {
                return new XelorTelefragSequenceDecision(false, "telefrag chain is incomplete");
            }

            var requiredAp = snapshot.CompliceApCost
                + snapshot.TeleportationApCost
                + snapshot.ConsumerApCost
                - snapshot.TelefragRewardAp;
            if (snapshot.AvailableAp < requiredAp)
                return new XelorTelefragSequenceDecision(false, "not enough AP for the complete chain");

            return new XelorTelefragSequenceDecision(
                true,
                "complete telefrag chain has priority over direct damage");
        }

        public static XelorAttackChoice ChooseAttack(
            int targetLife,
            double directDamageValue,
            double telefragSequenceValue,
            bool createsTelefrag)
        {
            return createsTelefrag
                ? XelorAttackChoice.TelefragSequence
                : XelorAttackChoice.DirectDamage;
        }

        public static bool TryGetRequiredAnchor(
            XelorSymmetricTeleportMode mode,
            int sourceX,
            int sourceY,
            int collisionX,
            int collisionY,
            out int anchorX,
            out int anchorY)
        {
            if (mode == XelorSymmetricTeleportMode.MoveCasterAroundTarget)
            {
                if ((sourceX + collisionX) % 2 != 0
                    || (sourceY + collisionY) % 2 != 0)
                {
                    anchorX = 0;
                    anchorY = 0;
                    return false;
                }

                anchorX = (sourceX + collisionX) / 2;
                anchorY = (sourceY + collisionY) / 2;
                return true;
            }

            anchorX = 2 * sourceX - collisionX;
            anchorY = 2 * sourceY - collisionY;
            return true;
        }

        public static int GetRewardActorId(
            int spellCasterId,
            int movedActorId,
            int collidedActorId)
        {
            return spellCasterId;
        }

        public static Cell NormalizeMoveCell(Cell currentCell, Cell requiredSourceCell)
        {
            if (requiredSourceCell == null)
                return null;

            return currentCell != null && currentCell.Id == requiredSourceCell.Id
                ? null
                : requiredSourceCell;
        }

        public static bool CanUseProjectedSource(
            Cell currentCell,
            Cell requiredSourceCell,
            bool canPlanMovement)
        {
            return currentCell != null
                && requiredSourceCell != null
                && (currentCell.Id == requiredSourceCell.Id || canPlanMovement);
        }

        public static void ConfigureProjectedSequenceCandidate(
            AdventurerCandidate candidate,
            Cell currentCell,
            Cell requiredSourceCell,
            FightActor collisionTarget,
            double sequenceValue,
            int setupSpellId,
            int setupApCost,
            XelorTelefragConsumerOption consumer,
            bool includesComplice)
        {
            if (candidate == null || consumer == null)
                return;

            candidate.MoveCell = NormalizeMoveCell(currentCell, requiredSourceCell);
            candidate.ExpectedTargetCellId = collisionTarget?.Cell?.Id;
            candidate.IsSetup = true;
            candidate.AllowOffDominantElement = true;
            candidate.AllowLowPayoffMove = true;
            candidate.MechanicPayoffEvaluated = true;
            candidate.MechanicPayoffScore = sequenceValue;
            candidate.MechanicPayoffReason = "verified symmetric Telefrag sequence";
            candidate.FollowUpScore = Math.Max(candidate.FollowUpScore, sequenceValue);
            candidate.ExpectedPayoff = Math.Max(candidate.ExpectedPayoff, sequenceValue);
            candidate.MechanicPriority = AdventurerCandidatePriority.StrategicSetup;
            candidate.PlannedSetupSpellId = setupSpellId;
            candidate.PlannedSetupApCost = setupApCost;
            candidate.PlannedFollowUpSpellId = consumer.SpellId;
            candidate.PlannedFollowUpApCost = consumer.ApCost;
            candidate.PlannedFollowUpConsumesTelefrag = consumer.ConsumesTelefrag;
            candidate.PlannedApReward = TelefragRewardAp;
            candidate.RequiresImmediateReplan = true;
            candidate.ReservedAp = Math.Max(
                0,
                (includesComplice ? setupApCost + consumer.ApCost : consumer.ApCost)
                    - candidate.PlannedApReward);
        }

        public static XelorSymmetricMoveResolution ResolveSymmetricMove(
            XelorSymmetricTeleportMode mode,
            XelorActorPosition spellCaster,
            XelorActorPosition spellTarget,
            IEnumerable<XelorActorPosition> actorPositions)
        {
            var movedActor = mode == XelorSymmetricTeleportMode.MoveCasterAroundTarget
                ? spellCaster
                : spellTarget;
            var center = mode == XelorSymmetricTeleportMode.MoveCasterAroundTarget
                ? spellTarget
                : spellCaster;
            var destinationX = 2 * center.X - movedActor.X;
            var destinationY = 2 * center.Y - movedActor.Y;
            var collidedActor = actorPositions?
                .FirstOrDefault(actor => actor != null
                    && actor.ActorId != movedActor.ActorId
                    && actor.X == destinationX
                    && actor.Y == destinationY);

            return new XelorSymmetricMoveResolution(
                movedActor.ActorId,
                destinationX,
                destinationY,
                collidedActor?.ActorId,
                collidedActor != null ? (int?)spellCaster.ActorId : null);
        }

        private static IFight GetContextFight(AdventurerContext context)
        {
            return context?.Fighter?.Team?.Fight;
        }

        private static IEnumerable<XelorActorPosition> GetVerificationActorPositions(
            AdventurerContext context)
        {
            var actors = new List<FightActor>();
            if (context?.Fighter != null)
                actors.Add(context.Fighter);
            if (context?.Allies != null)
                actors.AddRange(context.Allies.Where(ally => ally != null));
            if (context?.Enemies != null)
                actors.AddRange(context.Enemies.Where(enemy => enemy != null));

            return actors
                .Where(actor => actor?.Cell != null && actor.Position != null)
                .Select(actor => new XelorActorPosition(
                    actor.Id,
                    actor.Position.Point.X,
                    actor.Position.Point.Y));
        }

        public static bool IsVerifiedAnchorTeleport(
            AdventurerContext context,
            AdventurerCandidate candidate)
        {
            if (context == null
                || context.Breed != PlayableBreedEnum.Xelor
                || context.Fighter == null
                || candidate == null
                || !TryGetGeneratorDefinition(candidate.SpellId, out var definition)
                || definition.Geometry != XelorTelefragGeneratorGeometry.CasterAroundAnchor
                || !candidate.MechanicPayoffEvaluated
                || candidate.CastCell == null
                || candidate.Target?.Cell == null
                || candidate.Target.Cell.Id != candidate.CastCell.Id
                || !candidate.ExpectedTargetCellId.HasValue
                || candidate.ApCost <= 0
                || candidate.PlannedSetupSpellId != candidate.SpellId
                || candidate.PlannedSetupApCost != candidate.ApCost
                || candidate.PlannedFollowUpSpellId <= 0
                || candidate.PlannedFollowUpApCost <= 0
                || !IsFollowUpLegal(new XelorTelefragConsumerOption(
                    candidate.PlannedFollowUpSpellId,
                    candidate.PlannedFollowUpApCost,
                    candidate.ExpectedPayoff,
                    candidate.PlannedFollowUpConsumesTelefrag,
                    true,
                    true))
                || candidate.PlannedApReward < 0)
            {
                return false;
            }

            if (candidate.Target.Id == context.Fighter.Id)
                return false;

            var requiredReserve = Math.Max(
                0,
                candidate.PlannedFollowUpApCost - candidate.PlannedApReward);
            if (candidate.ReservedAp < requiredReserve
                || context.Fighter.AP < candidate.ApCost + requiredReserve)
            {
                return false;
            }

            var sourceCell = candidate.MoveCell ?? context.Fighter.Cell;
            if (sourceCell == null)
                return false;

            var source = new MapPoint(sourceCell);
            var anchor = new MapPoint(candidate.CastCell);
            var actorPositions = GetVerificationActorPositions(context).ToArray();
            var resolution = ResolveSymmetricMove(
                XelorSymmetricTeleportMode.MoveCasterAroundTarget,
                new XelorActorPosition(context.Fighter.Id, source.X, source.Y),
                new XelorActorPosition(candidate.Target.Id, anchor.X, anchor.Y),
                actorPositions);

            return resolution.CreatesTelefrag
                && new MapPoint(resolution.DestinationX, resolution.DestinationY).CellId
                    == candidate.ExpectedTargetCellId.Value
                && resolution.CollidedActorId.HasValue
                && context.Enemies.Any(enemy => enemy != null
                    && enemy.Id == resolution.CollidedActorId.Value
                    && enemy.Cell?.Id == candidate.ExpectedTargetCellId.Value);
        }

        public static bool IsVerifiedTeleportation88(
            AdventurerContext context,
            AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.SpellId == TeleportationSpellId
                && IsVerifiedAnchorTeleport(context, candidate);
        }

        public static bool IsVerifiedRollbackSetup(
            AdventurerContext context,
            AdventurerCandidate candidate)
        {
            if (context == null
                || context.Breed != PlayableBreedEnum.Xelor
                || context.Fighter == null
                || candidate == null
                || !TryGetGeneratorDefinition(candidate.SpellId, out var definition)
                || definition.Geometry != XelorTelefragGeneratorGeometry.RollbackLastPos
                || candidate.Target == null
                || !candidate.MechanicPayoffEvaluated
                || candidate.PlannedSetupSpellId != candidate.SpellId
                || candidate.PlannedFollowUpSpellId <= 0
                || candidate.PlannedFollowUpApCost <= 0
                || !IsFollowUpLegal(new XelorTelefragConsumerOption(
                    candidate.PlannedFollowUpSpellId,
                    candidate.PlannedFollowUpApCost,
                    candidate.ExpectedPayoff,
                    candidate.PlannedFollowUpConsumesTelefrag,
                    true,
                    true)))
            {
                return false;
            }

            if (!TryGetRollbackDestinationCell(candidate.Target, out var rollbackCell))
                return false;

            var pivot = FindPivotOnCell(context, rollbackCell, candidate.Target);
            return CreatesEnemyTelefrag(context, candidate.Target, rollbackCell, pivot);
        }

        public static bool IsVerifiedCompliceSequence(
            AdventurerContext context,
            AdventurerCandidate candidate)
        {
            if (context == null
                || context.Breed != PlayableBreedEnum.Xelor
                || context.Fighter?.Cell == null
                || candidate == null
                || candidate.SpellId != CompliceSpellId
                || candidate.CastCell == null
                || !candidate.ExpectedTargetCellId.HasValue
                || !candidate.MechanicPayoffEvaluated
                || candidate.PlannedSetupSpellId <= 0
                || candidate.PlannedSetupApCost <= 0
                || candidate.PlannedFollowUpSpellId <= 0
                || candidate.PlannedFollowUpApCost <= 0
                || !IsFollowUpLegal(new XelorTelefragConsumerOption(
                    candidate.PlannedFollowUpSpellId,
                    candidate.PlannedFollowUpApCost,
                    candidate.ExpectedPayoff,
                    candidate.PlannedFollowUpConsumesTelefrag,
                    true,
                    true))
                || candidate.PlannedApReward < 0)
            {
                return false;
            }

            var fight = GetContextFight(context);
            if (fight != null && !fight.IsCellFree(candidate.CastCell))
                return false;

            var requiredReserve = candidate.PlannedSetupApCost
                + candidate.PlannedFollowUpApCost
                - candidate.PlannedApReward;
            if (requiredReserve < 0)
                requiredReserve = 0;
            if (candidate.ReservedAp < requiredReserve
                || context.Fighter.AP < candidate.ApCost + requiredReserve)
            {
                return false;
            }

            var sourceCell = candidate.MoveCell ?? context.Fighter.Cell;
            var collisionTarget = (context.Enemies ?? Enumerable.Empty<FightActor>())
                .FirstOrDefault(enemy => enemy?.Cell != null
                    && enemy.Cell.Id == candidate.ExpectedTargetCellId.Value);
            if (sourceCell == null || collisionTarget == null)
                return false;

            XelorSymmetricTeleportMode setupMode;
            switch (candidate.PlannedSetupSpellId)
            {
                case 13249:
                case 13294:
                    setupMode = XelorSymmetricTeleportMode.MoveCasterAroundTarget;
                    break;
                case 13252:
                case 13288:
                case 13299:
                    setupMode = XelorSymmetricTeleportMode.MoveTargetAroundCaster;
                    break;
                default:
                    return false;
            }

            int anchorX;
            int anchorY;
            if (!TryGetRequiredAnchor(
                    setupMode,
                    new MapPoint(sourceCell).X,
                    new MapPoint(sourceCell).Y,
                    collisionTarget.Position.Point.X,
                    collisionTarget.Position.Point.Y,
                    out anchorX,
                    out anchorY))
            {
                return false;
            }

            return new MapPoint(anchorX, anchorY).CellId == candidate.CastCell.Id;
        }
    }
}
