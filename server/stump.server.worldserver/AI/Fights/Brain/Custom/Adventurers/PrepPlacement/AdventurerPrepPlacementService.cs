using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.Core.Timers;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Handlers.Chat;
using Stump.Server.WorldServer.Handlers.Context;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.PrepPlacement
{
    public sealed class AdventurerPrepPlacementService
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        public static readonly AdventurerPrepPlacementService Instance = new AdventurerPrepPlacementService();

        private readonly ConcurrentDictionary<int, FightSession> m_sessions =
            new ConcurrentDictionary<int, FightSession>();

        private readonly AdventurerPrepPlacementPlanner m_planner = new AdventurerPrepPlacementPlanner();

        private AdventurerPrepPlacementService()
        {
        }

        public void OnPlacementStarted(IFight fight)
        {
            if (!IsFeatureActive(fight))
                return;
            if (fight.State != FightState.Placement)
                return;
            if (!fight.GetAllFighters<CompanionActor>().Any(AdventurerPrepPlacementSnapshotBuilder.IsOwnedAdventurerCompanion))
                return;

            EnsureSessionHooks(fight);
            PlanAndApply(fight, emitSuggestion: true);
        }

        public void OnCompanionAdded(CompanionActor companion)
        {
            if (!IsFeatureActive(companion?.Fight))
                return;
            if (!AdventurerPrepPlacementSnapshotBuilder.IsOwnedAdventurerCompanion(companion))
                return;
            if (companion.Fight.State != FightState.Placement)
                return;

            EnsureSessionHooks(companion.Fight);
            PlanAndApply(companion.Fight, emitSuggestion: true);
        }

        public void OnPlayerPrePlacementChanged(CharacterFighter player)
        {
            if (!IsFeatureActive(player?.Fight))
                return;
            if (player.Fight.State != FightState.Placement)
                return;
            if (player.Character is BotCharacter)
                return;

            var session = GetOrCreateSession(player.Fight);
            if (session.Applying)
                return;

            EnsureSessionHooks(player.Fight);
            ScheduleReplan(player.Fight, session);
        }

        public void OnPrePlacementSwapped(FightActor source, FightActor target)
        {
            var fight = source?.Fight ?? target?.Fight;
            if (!IsFeatureActive(fight) || fight.State != FightState.Placement)
                return;

            var player = source as CharacterFighter ?? target as CharacterFighter;
            var companion = source as CompanionActor ?? target as CompanionActor;
            if (player == null || companion == null)
                return;
            if (player.Character is BotCharacter)
                return;
            if (!AdventurerPrepPlacementSnapshotBuilder.IsOwnedAdventurerCompanion(companion))
                return;
            if (!IsOwnerOfCompanion(player, companion))
                return;

            GetOrCreateSession(fight).LockedCompanionIds.Add(companion.Id);
        }

        public void OnFightEnded(IFight fight)
        {
            if (fight == null)
                return;
            if (!m_sessions.TryRemove(fight.Id, out var session))
                return;

            session.DisposeTimer();
            Unhook(fight, session);
        }

        private void ScheduleReplan(IFight fight, FightSession session)
        {
            session.DisposeTimer();
            try
            {
                session.DebounceTimer = fight.Map.Area.CallDelayed(200, () =>
                {
                    if (fight.State != FightState.Placement)
                        return;
                    PlanAndApply(fight, emitSuggestion: false);
                });
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[PrepPlacement] Failed to schedule replan for fight {0}", fight.Id);
                PlanAndApply(fight, emitSuggestion: false);
            }
        }

        private void PlanAndApply(IFight fight, bool emitSuggestion)
        {
            var player = ResolveOwnerPlayer(fight);
            if (player == null)
                return;

            var session = GetOrCreateSession(fight);
            if (session.Applying)
                return;

            session.Applying = true;
            try
            {
                var snapshot = AdventurerPrepPlacementSnapshotBuilder.Build(
                    fight,
                    player,
                    session.LockedCompanionIds,
                    suggestionAlreadySent: !emitSuggestion || session.SuggestionSent);
                var plan = m_planner.Plan(snapshot);
                ApplyCompanionAssignments(fight, plan);
                Logger.Info(
                    "[PrepPlacement] Applied fight={0} companions={1} cells=[{2}] suggestionCell={3} speaker={4}",
                    fight.Id,
                    plan.CompanionAssignments.Count,
                    string.Join(",", plan.CompanionAssignments.Select(a =>
                    {
                        var c = fight.GetOneFighter(a.FighterId) as CompanionActor;
                        if (c == null)
                            return a.FighterId + "->?" + a.CellId;
                        var profile = AdventurerPrepRoleResolver.ForCompanion(c);
                        return a.FighterId + ":" + c.Breed + "/" + profile.Role +
                               "[" + profile.PreferredMinRange + "-" + profile.PreferredMaxRange + "]->" + a.CellId;
                    })),
                    plan.PlayerSuggestionCellId,
                    plan.SpeakerId);

                if (emitSuggestion && !session.SuggestionSent &&
                    plan.PlayerSuggestionCellId.HasValue && plan.SpeakerId.HasValue)
                {
                    EmitSuggestion(fight, plan.SpeakerId.Value, plan.PlayerSuggestionCellId.Value);
                    session.SuggestionSent = true;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[PrepPlacement] Plan/apply failed for fight {0}", fight.Id);
            }
            finally
            {
                session.Applying = false;
            }
        }

        private static void ApplyCompanionAssignments(IFight fight, PrepPlacementPlan plan)
        {
            var companions = fight.GetAllFighters<CompanionActor>()
                .Where(AdventurerPrepPlacementSnapshotBuilder.IsOwnedAdventurerCompanion)
                .ToDictionary(c => c.Id);

            var pending = plan.CompanionAssignments
                .Where(a => !a.UsedFallback)
                .Where(a => companions.ContainsKey(a.FighterId))
                .Where(a => companions[a.FighterId].Cell.Id != a.CellId)
                .ToDictionary(a => a.FighterId, a => a.CellId);

            var guard = 0;
            while (pending.Count > 0 && guard++ < 64)
            {
                var progressed = false;
                foreach (var pair in pending.ToList())
                {
                    var companion = companions[pair.Key];
                    var target = fight.Map.Cells[pair.Value];
                    var occupant = fight.GetOneFighter(target);
                    if (occupant == null || ReferenceEquals(occupant, companion))
                    {
                        companion.ChangePrePlacement(target);
                        pending.Remove(pair.Key);
                        progressed = true;
                    }
                }

                if (progressed)
                    continue;

                var first = pending.First();
                var mover = companions[first.Key];
                var blockedCell = fight.Map.Cells[first.Value];
                var blocker = fight.GetOneFighter(blockedCell);
                if (blocker != null && !ReferenceEquals(blocker, mover))
                    mover.SwapPrePlacement(blocker);

                if (mover.Cell.Id == first.Value)
                    pending.Remove(first.Key);
                else if (blocker is CompanionActor blockingCompanion &&
                         pending.TryGetValue(blockingCompanion.Id, out var blockerTarget) &&
                         blockerTarget == mover.Cell.Id)
                {
                    pending.Remove(first.Key);
                    pending.Remove(blockingCompanion.Id);
                }
                else
                    pending.Remove(first.Key);
            }
        }

        private static void EmitSuggestion(IFight fight, int speakerId, short cellId)
        {
            var speaker = fight.GetOneFighter(speakerId) as CompanionActor;
            if (speaker == null)
                return;

            var cell = fight.Map.Cells[cellId];
            var message = $"{speaker.Master.Name} : Mets toi ici !";
            var sender = speaker.Master;
            foreach (var ally in speaker.Team.GetAllFighters<CharacterFighter>())
            {
                var client = ally.Character?.Client;
                if (client == null)
                    continue;

                ContextHandler.SendShowCellMessage(client, speaker, cell);
                ChatHandler.SendChatServerMessage(
                    client,
                    sender,
                    ChatActivableChannelsEnum.CHANNEL_TEAM,
                    message);
            }
        }

        private void EnsureSessionHooks(IFight fight)
        {
            var session = GetOrCreateSession(fight);
            if (session.Hooked)
                return;

            session.OnPlayerChanged = (actor, _) =>
            {
                if (actor is CharacterFighter characterFighter)
                    OnPlayerPrePlacementChanged(characterFighter);
            };
            session.OnSwapped = OnPrePlacementSwapped;
            session.OnEnded = OnFightEnded;
            session.OnFighterAdded = (_, __, actor) =>
            {
                actor.PrePlacementChanged += session.OnPlayerChanged;
                actor.PrePlacementSwapped += session.OnSwapped;
            };

            foreach (var fighter in fight.GetAllFighters())
            {
                fighter.PrePlacementChanged += session.OnPlayerChanged;
                fighter.PrePlacementSwapped += session.OnSwapped;
            }

            fight.FighterAdded += session.OnFighterAdded;
            fight.FightEnded += session.OnEnded;
            session.Hooked = true;
        }

        private void Unhook(IFight fight, FightSession session)
        {
            try
            {
                if (session.OnFighterAdded != null)
                    fight.FighterAdded -= session.OnFighterAdded;
                if (session.OnEnded != null)
                    fight.FightEnded -= session.OnEnded;
                foreach (var fighter in fight.GetAllFighters())
                {
                    if (session.OnPlayerChanged != null)
                        fighter.PrePlacementChanged -= session.OnPlayerChanged;
                    if (session.OnSwapped != null)
                        fighter.PrePlacementSwapped -= session.OnSwapped;
                }
            }
            catch (Exception ex)
            {
                Logger.Debug(ex, "[PrepPlacement] Unhook failed for fight {0}", fight.Id);
            }
        }

        private FightSession GetOrCreateSession(IFight fight)
        {
            return m_sessions.GetOrAdd(fight.Id, _ => new FightSession());
        }

        private static bool IsFeatureActive(IFight fight)
        {
            if (fight == null || !AdventurerAISettings.EnablePrepPlacement)
                return false;
            if (fight.IsPvP)
                return false;
            return fight.FightType == FightTypeEnum.FIGHT_TYPE_PvM;
        }

        private static CharacterFighter ResolveOwnerPlayer(IFight fight)
        {
            return fight.GetAllFighters<CharacterFighter>()
                .FirstOrDefault(f => !(f.Character is BotCharacter) &&
                                     fight.GetAllFighters<CompanionActor>()
                                         .Any(c => IsOwnerOfCompanion(f, c)));
        }

        private static bool IsOwnerOfCompanion(CharacterFighter player, CompanionActor companion)
        {
            if (companion.Master is BotCharacter bot)
                return bot.Owner != null && bot.Owner.Id == player.Character.Id;
            return companion.Master != null && companion.Master.Id == player.Character.Id;
        }

        private sealed class FightSession
        {
            public HashSet<int> LockedCompanionIds { get; } = new HashSet<int>();
            public bool SuggestionSent { get; set; }
            public bool Applying { get; set; }
            public bool Hooked { get; set; }
            public TimedTimerEntry DebounceTimer { get; set; }
            public Action<FightActor, ObjectPosition> OnPlayerChanged { get; set; }
            public Action<FightActor, FightActor> OnSwapped { get; set; }
            public Action<IFight, FightTeam, FightActor> OnFighterAdded { get; set; }
            public Action<IFight> OnEnded { get; set; }

            public void DisposeTimer()
            {
                DebounceTimer?.Dispose();
                DebounceTimer = null;
            }
        }
    }
}
