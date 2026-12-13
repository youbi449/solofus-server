using Stump.Server.WorldServer.Game.Adventurers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NLog;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Handlers.Context.RolePlay;
using Spell = Stump.Server.WorldServer.Game.Spells.Spell;
using Stump.Core.Extensions;
using Stump.Server.WorldServer.Game.Arena;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Population;
using Stump.Core.Threading;
using System.Threading.Tasks;
using Stump.Server.WorldServer.Game.Companions;

namespace Stump.Server.WorldServer.Handlers.Context
{
    public partial class ContextHandler
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private static readonly AsyncRandom challengeRandom = new AsyncRandom();

        [WorldHandler(GameActionFightCastRequestMessage.Id)]
        public static void HandleGameActionFightCastRequestMessage(WorldClient client, GameActionFightCastRequestMessage message)
        {
            if (!client.Character.IsFighting())
                return;

            var fighter = client.Character.Fighter;
            if (client.Character.Fight.FighterPlaying is CompanionActor)
            {
                var adventurerActor = client.Character.Fight.FighterPlaying as CompanionActor;
                var spell = message.SpellId == 0 ? new Spell(0, 1) : adventurerActor.GetSpell((int)message.SpellId);
                if (spell != null)
                {
                    adventurerActor.CastSpell(spell, client.Character.Fight.Map.Cells[message.CellId]);
                }
                return;
            }
            else
            {
                var spell = message.SpellId == 0 ? new Spell(0, 1) : (fighter.IsSlaveTurn() ?
                fighter.GetSlave().GetSpell(message.SpellId) : fighter.GetSpell(message.SpellId));

                if (spell == null)
                    return;

                if (fighter.IsSlaveTurn())
                    fighter.GetSlave().CastSpell(spell, client.Character.Fight.Map.Cells[message.CellId]);
                else
                    fighter.CastSpell(spell, client.Character.Fight.Map.Cells[message.CellId]);
            }
        }

        [WorldHandler(GameActionFightCastOnTargetRequestMessage.Id)]
        public static void HandleGameActionFightCastOnTargetRequestMessage(WorldClient client, GameActionFightCastOnTargetRequestMessage message)
        {
            if (!client.Character.IsFighting())
                return;

            var fighter = client.Character.Fighter;

            if (client.Character.Fight.FighterPlaying is CompanionActor)
            {
                var adventurerActor = client.Character.Fight.FighterPlaying as CompanionActor;
                var spell = message.SpellId == 0 ? new Spell(0, 1) : adventurerActor.GetSpell(message.SpellId);

                if (spell == null)
                    return;

                var target = client.Character.Fight.GetOneFighter((int)message.TargetId);
                if (target == null)
                    return;

                if (target.GetVisibleStateFor(adventurerActor) == GameActionFightInvisibilityStateEnum.INVISIBLE)
                {
                    //Impossible de lancer ce sort : la cellule visée n'est pas valide !
                    client.Character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 193);
                    return;
                }

                adventurerActor.CastSpell(spell, target.Cell);
                return;
            }

            var spellMain = message.SpellId == 0 ? new Spell(0, 1) : (fighter.IsSlaveTurn() ?
                fighter.GetSlave().GetSpell(message.SpellId) : fighter.GetSpell(message.SpellId));

            if (spellMain == null)
                return;

            var targetMain = client.Character.Fight.GetOneFighter((int)message.TargetId);

            if (targetMain == null)
                return;

            if (targetMain.GetVisibleStateFor(fighter) == GameActionFightInvisibilityStateEnum.INVISIBLE)
            {
                //Impossible de lancer ce sort : la cellule vis�e n'est pas valide !
                client.Character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 193);
                return;
            }

            if (fighter.IsSlaveTurn())
                fighter.GetSlave().CastSpell(spellMain, targetMain.Cell);
            else
                fighter.CastSpell(spellMain, targetMain.Cell);
        }


        [WorldHandler(GameFightTurnFinishMessage.Id)]
        public static void HandleGameFightTurnFinishMessage(WorldClient client, GameFightTurnFinishMessage message)
        {
            if (!client.Character.IsFighting())
                return;
            if (client.Character.Fight.FighterPlaying is CompanionActor)
            {
                var adventurerActor = client.Character.Fight.FighterPlaying as CompanionActor;
                adventurerActor.PassTurn();
                return;
            }
            if (client.Character.Fighter.IsSlaveTurn())
            {
                client.Character.Fighter.GetSlave().PassTurn();
                return;
            }
            if (client.Character.Fighter.IsFighterTurn())
            {
                client.Character.Fighter.PassTurn();
                return;
            }
            client.Character.Fighter.PassTurn();
        }

        [WorldHandler(GameFightTurnReadyMessage.Id)]
        public static void HandleGameFightTurnReadyMessage(WorldClient client, GameFightTurnReadyMessage message)
        {
            if (!client.Character.IsFighting())
                return;

            // Instrumentation: tracer réception du TurnReady
            var fight = client.Character.Fight;
            var fighter = client.Character.Fighter;
            NLog.LogManager.GetCurrentClassLogger().Debug(
                "[ContextFightHandler] TurnReady recv — fightId={0}, fighterId={1}, name={2}, isReady={3}, currentId={4}, round={5}",
                fight?.Id, fighter?.Id, client.Character?.Name, message.IsReady, fight?.TimeLine?.Current?.Id, fight?.TimeLine?.RoundNumber
            );

            client.Character.Fighter.ToggleTurnReady(message.IsReady);
            
            // Auto-ready all adventurers when owner gets ready
            if (message.IsReady)
            {
                var adventurerManager = Stump.Server.WorldServer.Game.Adventurers.AdventurerManager.Instance;
                if (adventurerManager != null)
                {
                    var adventurers = adventurerManager.GetAdventurers(client.Character);
                    foreach (var adventurer in adventurers)
                    {
                        if (adventurer != null && adventurer.IsFighting() && adventurer.ActiveAdventurer != null)
                        {
                            NLog.LogManager.GetCurrentClassLogger().Debug(
                                "[ContextFightHandler] Auto-ready adventurer — fightId={0}, adventurerId={1}, name={2}",
                                fight?.Id, adventurer.ActiveAdventurer.Id, adventurer.Name
                            );
                            adventurer.ActiveAdventurer.ToggleReady(true);
                        }
                    }
                }
            }
        }

        [WorldHandler(GameFightReadyMessage.Id)]
        public static void HandleGameFightReadyMessage(WorldClient client, GameFightReadyMessage message)
        {
            if (!client.Character.IsFighting())
                return;

            if (client.Character.Fight is FightPvT)
                return;

            client.Character.Fighter.ToggleReady(message.IsReady);
            
            // Auto-ready all adventurers when owner gets ready
            if (message.IsReady)
            {
                var adventurerManager = Stump.Server.WorldServer.Game.Adventurers.AdventurerManager.Instance;
                if (adventurerManager != null)
                {
                    var adventurers = adventurerManager.GetAdventurers(client.Character);
                foreach (var adventurer in adventurers)
                {
                    if (adventurer != null && adventurer.IsFighting() && adventurer.ActiveAdventurer != null)
                    {
                        adventurer.ActiveAdventurer.ToggleReady(true);
                    }
                }
                }
            }
        }

        [WorldHandler(GameContextQuitMessage.Id)]
        public static void HandleGameContextQuitMessage(WorldClient client, GameContextQuitMessage message)
        {
            if (client.Character.IsFighting())
            {
                // Leave standard adventurer
                client.Character.Fighter.Character?.Companion?.LeaveFight();
                
                // Leave all BotCharacter adventurers
                var adventurerManager = Stump.Server.WorldServer.Game.Adventurers.AdventurerManager.Instance;
                if (adventurerManager != null)
                {
                    // Use the dedicated method to ensure all adventurers leave properly
                    adventurerManager.ForceAdventurersLeaveFight(client.Character);
                }
                
                client.Character.Fighter.LeaveFight();
            }

            else if (client.Character.IsSpectator())
                client.Character.Spectator.Leave();
        }

        [WorldHandler(GameFightPlacementPositionRequestMessage.Id)]
        public static void HandleGameFightPlacementPositionRequestMessage(WorldClient client, GameFightPlacementPositionRequestMessage message)
        {
            if (!client.Character.IsFighting())
                return;

            if (client.Character.Fighter.Position.Cell.Id != message.CellId)
                client.Character.Fighter.ChangePrePlacement(client.Character.Fight.Map.Cells[message.CellId]);
        }

        [WorldHandler(GameRolePlayPlayerFightRequestMessage.Id)]
        public static void HandleGameRolePlayPlayerFightRequestMessage(WorldClient client, GameRolePlayPlayerFightRequestMessage message)
        {
            var populationTarget = client.Character.Map.GetActor<PopulationCharacter>((int)message.TargetId);

            if (message.Friendly && populationTarget != null)
            {
                CreatePopulationDuelRequest(client.Character, populationTarget);
                return;
            }

            var target = client.Character.Map.GetActor<Character>((int)message.TargetId);

            if (target == null)
                return;

            // The incoming hunter is owned by the encounter, never a selectable adventurer duel.
            if (target is Game.Bounties.BountyPvpTargetBot incomingHunter && incomingHunter.BountySlotId == 0)
                return;

            // Adventurer duel: owner challenges one of their own adventurers
            if (message.Friendly && target is BotCharacter bot && bot.Owner == client.Character)
            {
                CreateAdventurerDuel(client.Character, bot);
                return;
            }

            if (message.Friendly)
            {
                var reason = client.Character.CanRequestFight(target);
                if (reason != FighterRefusedReasonEnum.FIGHTER_ACCEPTED)
                {
                    SendChallengeFightJoinRefusedMessage(client, client.Character, reason);
                }
                else
                {
                    var fightRequest = new FightRequest(client.Character, target);
                    fightRequest.Open();
                }
            }
            else // agression
            {
                var reason = client.Character.CanAgress(target);
                if (reason != FighterRefusedReasonEnum.FIGHTER_ACCEPTED)
                {
                    SendChallengeFightJoinRefusedMessage(client, client.Character, reason);
                }
                else
                {

                    foreach (var character in target.Map.GetAllCharacters().Where(x => x != target && x != client.Character))
                        ContextRoleplayHandler.SendGameRolePlayAggressionMessage(character.Client, client.Character, target);
                    //<b>%1</b> agresse <b>%2</b>

                    if (target is Game.Bounties.BountyPvpTargetBot pvpBot)
                    {
                        StartBountyPvpFight(client.Character, pvpBot);
                    }
                    else
                    {
                        var fight = FightManager.Instance.CreateAgressionFight(target.Map,
                            client.Character.AlignmentSide, target.AlignmentSide);

                        fight.ChallengersTeam.AddFighter(client.Character.CreateFighter(fight.ChallengersTeam));
                        fight.DefendersTeam.AddFighter(target.CreateFighter(fight.DefendersTeam));
                        fight.StartPlacement();
                    }
                }
            }
        }

        public static void StartBountyPvpFight(Character owner, Game.Bounties.BountyPvpTargetBot pvpBot,
            Game.Bounties.BountySlotRecord ambushContract = null, Action<bool> onResolved = null)
        {
            var fight = FightManager.Instance.CreateBountyPvpFight(pvpBot.Map,
                owner.AlignmentSide, pvpBot.AlignmentSide);
            fight.BountySlotId = pvpBot.BountySlotId;
            fight.AmbushRewardContract = ambushContract;
            fight.BountyOwnerId = owner.Id;

            fight.ChallengersTeam.AddFighter(owner.CreateFighter(fight.ChallengersTeam));

            AdventurerEquipmentSelector.EnsureEquipped(pvpBot, pvpBot.ForcedElement);
            var pvpBotSpells = pvpBot.Spells.GetSpells()
                .Select(spell => new Spell(spell.Template, (byte)spell.CurrentLevel))
                .ToList();
            var pvpBotFighter = new CompanionActor(
                pvpBot,
                fight.DefendersTeam,
                pvpBot.Look,
                pvpBotSpells,
                CompanionActor.DefaultSolofusCompanionGenericId,
                fight.GetNextContextualId())
            {
                ForcedElement = pvpBot.ForcedElement,
                IsInManualMode = false
            };

            pvpBot.NextMap = pvpBot.Map;
            pvpBot.Map.Leave(pvpBot);
            if (pvpBot.IsInMovement)
                pvpBot.StopMove();

            fight.DefendersTeam.AddFighter(pvpBotFighter);
            pvpBot.Companion = pvpBotFighter;

            var pvpOwner = owner;
            var pvpSlotId = pvpBot.BountySlotId;
            var pvpBotRef = pvpBot;
            var resolved = false;
            fight.FightEnded += _ =>
            {
                if (resolved) return;
                resolved = true;
                try
                {
                    if (onResolved != null)
                    {
                        onResolved(fight.Winners == fight.ChallengersTeam);
                        return;
                    }
                    var slot = Game.Bounties.BountySlotManager.Instance.GetSlotById(pvpSlotId);
                    if (slot == null || slot.Status != Game.Bounties.BountySlotStatus.Active)
                        return;

                    var winners = fight.Winners;
                    var playerTeam = fight.ChallengersTeam;
                    if (winners == playerTeam)
                    {
                        Game.Bounties.BountyContractLifecycle.Instance.Progress(pvpOwner,
                            Game.Bounties.BountyProgressEvent.PvpHuntWin(slot));
                    }
                    else
                    {
                        Game.Bounties.BountyPvpTargetManager.HandleBotDefeated(pvpBotRef);
                    }
                }
                catch (Exception ex)
                {
                    logger.Error(ex, "[ContextFightHandler] Error in PVP bounty fight end handler");
                }
            };

            fight.StartPlacement();
        }

        private static void CreatePopulationDuelRequest(Character challenger, PopulationCharacter population)
        {
            if (challenger.IsFighting() || challenger.IsBusy())
            {
                SendChallengeFightJoinRefusedMessage(challenger.Client, challenger, FighterRefusedReasonEnum.IM_OCCUPIED);
                return;
            }

            if (!PopulationManager.Instance.CanBeChallenged(population))
            {
                SendChallengeFightJoinRefusedMessage(challenger.Client, challenger, FighterRefusedReasonEnum.OPPONENT_OCCUPIED);
                return;
            }

            PopulationManager.Instance.MarkChallengePending(population);

            challenger.Client.Send(new GameRolePlayPlayerFightFriendlyRequestedMessage(
                population.FightRequestToken,
                (ulong)challenger.Id,
                (ulong)population.Id));

            var challengeMap = population.Map;
            var acceptDelayMs = challengeRandom.Next(0, 10001);

            challengeMap.Area.CallDelayed(acceptDelayMs, () =>
            {
                if (challenger.Client == null ||
                    challenger.Map != challengeMap ||
                    population.Map != challengeMap ||
                    challenger.IsFighting() ||
                    challenger.IsBusy() ||
                    population.IsInTemporaryFight ||
                    population.IsMapChangePending ||
                    !population.IsChallengePending)
                {
                    PopulationManager.Instance.CancelChallenge(population);

                    if (challenger.Client != null)
                    {
                        challenger.Client.Send(new GameRolePlayPlayerFightFriendlyAnsweredMessage(
                            population.FightRequestToken,
                            (ulong)challenger.Id,
                            (ulong)population.Id,
                            false));
                    }

                    return;
                }

                CreatePopulationDuel(challenger, population);
            });
        }

        private static void CreatePopulationDuel(Character challenger, PopulationCharacter population)
        {
            var savedPosition = PopulationManager.Instance.PrepareForFight(population);
            if (savedPosition == null)
            {
                PopulationManager.Instance.CancelChallenge(population);
                challenger.Client.Send(new GameRolePlayPlayerFightFriendlyAnsweredMessage(
                    population.FightRequestToken,
                    (ulong)challenger.Id,
                    (ulong)population.Id,
                    false));
                return;
            }

            BotCharacter mirrorBot = null;

            try
            {
                var mirrorBreed = ResolveSupportedPopulationDuelBreed(population, challenger);

                mirrorBot = new BotCharacter(challenger, mirrorBreed, population.Level);
                mirrorBot.Look = population.Look.Clone();
                mirrorBot.Record.Name = population.Name;
                mirrorBot.TeleportToOwner(true);

                if (mirrorBot.Map == null || mirrorBot.Cell == null || mirrorBot.Stats == null)
                    throw new InvalidOperationException("Mirror bot is not fully initialized for fight");

                challenger.Client.Send(new GameRolePlayPlayerFightFriendlyAnsweredMessage(
                    population.FightRequestToken,
                    (ulong)challenger.Id,
                    (ulong)population.Id,
                    true));

                var fight = FightManager.Instance.CreateDuel(challenger.Map);
                fight.IsAdventurerDuel = true;

                fight.FightEnded += _ =>
                {
                    try
                    {
                        mirrorBot?.Dispose();
                    }
                    catch (Exception ex)
                    {
                        logger.Error($"[PopulationDuel] Failed to dispose mirror bot: {ex.Message}");
                    }

                    PopulationManager.Instance.RestoreAfterFight(population, savedPosition);
                };

                var mirrorFighter = new CharacterFighter(mirrorBot, fight.DefendersTeam);
                fight.DefendersTeam.AddFighter(mirrorFighter);

                typeof(Character)
                    .GetProperty("Fighter", BindingFlags.Instance | BindingFlags.Public)
                    ?.SetValue(mirrorBot, mirrorFighter, null);

                fight.ChallengersTeam.AddFighter(challenger.CreateFighter(fight.ChallengersTeam));
                fight.StartPlacement();

                logger.Info($"[PopulationDuel] {challenger.Name} challenged population {population.Name} — fight #{fight.Id}");
            }
            catch (Exception ex)
            {
                logger.Error(ex, $"[PopulationDuel] Failed to create duel for {challenger.Name} vs {population.Name}");

                if (mirrorBot != null)
                {
                    try
                    {
                        mirrorBot.Dispose();
                    }
                    catch
                    {
                    }
                }

                PopulationManager.Instance.RestoreAfterFight(population, savedPosition);

                challenger.Client.Send(new GameRolePlayPlayerFightFriendlyAnsweredMessage(
                    population.FightRequestToken,
                    (ulong)challenger.Id,
                    (ulong)population.Id,
                    false));
            }
        }

        private static PlayableBreedEnum ResolveSupportedPopulationDuelBreed(PopulationCharacter population, Character challenger)
        {
            if (Enum.IsDefined(typeof(PlayableBreedEnum), (int)population.BreedId))
            {
                return (PlayableBreedEnum)population.BreedId;
            }

            return (PlayableBreedEnum)challenger.BreedId;
        }

        /// <summary>
        /// Creates a 1v1 adventurer duel: owner vs one of their adventurers.
        /// The adventurer auto-accepts and the fight starts immediately.
        /// </summary>
        private static FightDuel CreateAdventurerDuel(Character owner, BotCharacter adventurer)
        {
            logger.Info("[AdventurerDuel] Challenge request owner={0}({1}) adventurer={2}({3}) manual={4} forcedElement={5}",
                owner?.Name, owner?.Id, adventurer?.Name, adventurer?.Id,
                adventurer != null && adventurer.AdventurerManualMode,
                adventurer != null ? adventurer.ForcedElement?.ToString() ?? "none" : "none");

            if (owner.IsFighting() || owner.IsBusy())
            {
                SendChallengeFightJoinRefusedMessage(owner.Client, owner, FighterRefusedReasonEnum.IM_OCCUPIED);
                return null;
            }

            if (adventurer.IsFighting() || adventurer.Map == null)
            {
                SendChallengeFightJoinRefusedMessage(owner.Client, owner, FighterRefusedReasonEnum.OPPONENT_OCCUPIED);
                return null;
            }

            try
            {
                // Simulate auto-accept for the client
                ContextRoleplayHandler.SendGameRolePlayPlayerFightFriendlyAnsweredMessage(
                    owner.Client, adventurer, owner, adventurer, true);

                // Stop adventurer movement
                if (adventurer.IsInMovement)
                    adventurer.StopMove();

                var previousMap = adventurer.Map;

                // Create the duel
                var fight = FightManager.Instance.CreateDuel(owner.Map);
                fight.IsAdventurerDuel = true;
                var cleanupDone = 0;

                // Add adventurer to DefendersTeam FIRST (before owner, to avoid OnOwnerEnterFight race)
                AdventurerEquipmentSelector.EnsureEquipped(adventurer, adventurer.ForcedElement);
                var adventurerSpells = adventurer.Spells.GetSpells()
                    .Select(cs => new Spell(cs.Template, (byte)cs.CurrentLevel)).ToList();
                var adventurerFighterId = fight.GetNextContextualId();
                var adventurerFighter = new CompanionActor(
                    adventurer, fight.DefendersTeam, adventurer.Look, adventurerSpells,
                    (byte)adventurer.Id, adventurerFighterId);
                adventurerFighter.IsInManualMode = adventurer.AdventurerManualMode;
                adventurerFighter.ForcedElement = adventurer.ForcedElement;
                fight.DefendersTeam.AddFighter(adventurerFighter);

                // Remove adventurer from map
                adventurer.NextMap = previousMap;
                previousMap?.Leave(adventurer);

                // Link fighter back to adventurer
                adventurer.Companion = adventurerFighter;

                // Add owner to ChallengersTeam
                fight.ChallengersTeam.AddFighter(owner.CreateFighter(fight.ChallengersTeam));

                fight.FightEnded += endedFight =>
                {
                    if (System.Threading.Interlocked.Exchange(ref cleanupDone, 1) != 0)
                        return;

                    try
                    {
                        logger.Info("[AdventurerDuel] Fight ended fightId={0}; restoring adventurer {1}({2})",
                            endedFight.Id, adventurer.Name, adventurer.Id);

                        adventurer.RejoinMap();
                        adventurer.TeleportToOwner(true);

                        if (adventurer.Map != null && !adventurer.Map.IsActor(adventurer))
                            adventurer.Map.Enter(adventurer);

                        if (adventurer.Map != null && adventurer.Map.IsActor(adventurer))
                            adventurer.Map.Refresh(adventurer);

                        adventurer.ReregisterOwnerEvents();
                        logger.Info("[AdventurerDuel] Adventurer restored adventurer={0}({1}) map={2} manual={3}",
                            adventurer.Name, adventurer.Id, adventurer.Map?.Id.ToString() ?? "none", adventurer.AdventurerManualMode);
                    }
                    catch (Exception cleanupEx)
                    {
                        logger.Error(cleanupEx, "[AdventurerDuel] Failed to restore adventurer {0}({1})",
                            adventurer.Name, adventurer.Id);
                    }
                };

                // Start placement phase
                fight.StartPlacement();

                logger.Info("[AdventurerDuel] Duel created fightId={0} owner={1} adventurer={2} adventurerFighterId={3} placementStarted=true manual={4}",
                    fight.Id, owner.Name, adventurer.Name, adventurerFighterId, adventurerFighter.IsInManualMode);
                return fight;
            }
            catch (Exception ex)
            {
                logger.Error(ex, "[AdventurerDuel] Failed to create duel for {0}", owner.Name);
                return null;
            }
        }

        [WorldHandler(GameRolePlayPlayerFightFriendlyAnswerMessage.Id)]
        public static void HandleGameRolePlayPlayerFightFriendlyAnswerMessage(WorldClient client, GameRolePlayPlayerFightFriendlyAnswerMessage message)
        {
            if (!client.Character.IsInRequest() || !(client.Character.RequestBox is FightRequest))
                return;

            if (message.Accept)
                client.Character.RequestBox.Accept();
            else if (client.Character == client.Character.RequestBox.Target)
                client.Character.RequestBox.Deny();
            else
                client.Character.RequestBox.Cancel();
        }

        [WorldHandler(GameFightOptionToggleMessage.Id)]
        public static void HandleGameFightOptionToggleMessage(WorldClient client, GameFightOptionToggleMessage message)
        {
            if (message.Option == (sbyte)FightOptionsEnum.FIGHT_OPTION_SET_TO_PARTY_ONLY && client.Character.IsPartyLeader())
                client.Character.Party.TogglePartyFightRestriction();

            if (!client.Character.IsFighting())
                return;

            if (!client.Character.Fighter.IsTeamLeader())
                return;

            if (!client.Character.Fight.IsStarted)
                client.Character.Team.ToggleOption((FightOptionsEnum)message.Option);

            if (message.Option == (sbyte)FightOptionsEnum.FIGHT_OPTION_SET_SECRET)
                client.Character.Fight.ToggleSpectatorClosed(client.Character, !client.Character.Fight.SpectatorClosed);
        }

        [WorldHandler(GameFightSpectatePlayerRequestMessage.Id)]
        public static void HandleGameFightSpectatePlayerRequestMessage(WorldClient client, GameFightSpectatePlayerRequestMessage message)
        {
            if (client.Character.IsFighting())
                return;

            var player = World.Instance.GetCharacter((int)message.PlayerId);

            if (player == null)
                return;

            if (!client.Character.FriendsBook.IsFriend(player.Account.Id) &&
                (client.Character.Guild == null || !client.Character.Guild.Members.Any(x => x.Character?.Id == player.Id)))
                return;

            if (!player.IsFighting())
            {
                SendChallengeFightJoinRefusedMessage(client, client.Character, FighterRefusedReasonEnum.TOO_LATE);
                return;
            }

            var fight = FightManager.Instance.GetFight(player.Fight.Id);

            if (fight == null)
            {
                SendChallengeFightJoinRefusedMessage(client, client.Character, FighterRefusedReasonEnum.TOO_LATE);
                return;
            }

            if (!fight.IsStarted)
                return;

            if (!fight.CanSpectatorJoin(client.Character) || client.Character.IsInFight())
                return;

            ContextRoleplayHandler.SendCurrentMapMessage(client, fight.Map.Id);
            fight.AddSpectator(client.Character.CreateSpectator(fight));
        }

        [WorldHandler(GameFightJoinRequestMessage.Id)]
        public static void HandleGameFightJoinRequestMessage(WorldClient client, GameFightJoinRequestMessage message)
        {
            if (client.Character.IsFighting())
                return;

            var fight = FightManager.Instance.GetFight(message.FightId);

            if (fight == null)
            {
                SendChallengeFightJoinRefusedMessage(client, client.Character, FighterRefusedReasonEnum.TOO_LATE);
                return;
            }

            if (client.Character.Map.Id != ArenaManager.KolizeumMapId && fight.Map != client.Character.Map)
            {
                SendChallengeFightJoinRefusedMessage(client, client.Character, FighterRefusedReasonEnum.WRONG_MAP);
                return;
            }

            if (message.FighterId == 0 && fight.CanSpectatorJoin(client.Character) && !client.Character.IsInFight())
            {
                if (client.Character.Map.Id == ArenaManager.KolizeumMapId)
                    ContextRoleplayHandler.SendCurrentMapMessage(client, fight.Map.Id);

                fight.AddSpectator(client.Character.CreateSpectator(fight));
            }

            if (fight.IsStarted)
                return;


            FightTeam team;
            
            // Safety check: if team leaders are null, the fight is in an invalid state
            if (fight.ChallengersTeam.Leader == null || fight.DefendersTeam.Leader == null)
            {
                SendChallengeFightJoinRefusedMessage(client, client.Character, FighterRefusedReasonEnum.TEAM_FULL);
                return;
            }
            
            if (fight.ChallengersTeam.Leader.Id == message.FighterId)
            {
                team = fight.ChallengersTeam;
                if (fight is FightAgression)
                {
                    CharacterFighter fighterCannotBeAgressed = (CharacterFighter)fight.DefendersTeam.Fighters.Where(x => x is CharacterFighter).FirstOrDefault(x => client.Character.CanAgress((x as CharacterFighter).Character) != FighterRefusedReasonEnum.FIGHTER_ACCEPTED);
                    if (fighterCannotBeAgressed != null)
                    {
                        SendChallengeFightJoinRefusedMessage(client, client.Character, client.Character.CanAgress(fighterCannotBeAgressed.Character));
                        return;
                    }
                }
            }
            else if (fight.DefendersTeam.Leader.Id == message.FighterId)
            {
                /* if (fight.DefendersTeam.Leader.Id == message.fighterId)
                 {
                     SendChallengeFightJoinRefusedMessage(client, client.Character,
                         FighterRefusedReasonEnum.WRONG_MAP);
                     return;
                 }*/
                team = fight.DefendersTeam;
                if (fight is FightAgression)
                {
                    CharacterFighter fighterCannotBeAgressed = (CharacterFighter)fight.ChallengersTeam.Fighters.Where(x => x is CharacterFighter).FirstOrDefault(x => client.Character.CanAgress((x as CharacterFighter).Character) != FighterRefusedReasonEnum.FIGHTER_ACCEPTED);
                    if (fighterCannotBeAgressed != null)
                    {
                        SendChallengeFightJoinRefusedMessage(client, client.Character, client.Character.CanAgress(fighterCannotBeAgressed.Character));
                        return;
                    }
                }
            }
            else
            {
                SendChallengeFightJoinRefusedMessage(client, client.Character, FighterRefusedReasonEnum.WRONG_MAP);
                return;
            }

            FighterRefusedReasonEnum error;
            if ((error = team.CanJoin(client.Character)) != FighterRefusedReasonEnum.FIGHTER_ACCEPTED)
                SendChallengeFightJoinRefusedMessage(client, client.Character, error);
            else
                team.AddFighter(client.Character.CreateFighter(team));
        }

        [WorldHandler(GameContextKickMessage.Id)]
        public static void HandleGameContextKickMessage(WorldClient client, GameContextKickMessage message)
        {
            if (!client.Character.IsFighting() ||
                !client.Character.Fighter.IsTeamLeader())
                return;

            if (!client.Character.Fight.CanKickPlayer)
                return;

            var target = client.Character.Fight.GetOneFighter<CharacterFighter>((int)message.TargetId);

            if (target == null)
                return;

            if (!target.Character.IsFighting())
                return;

            if (client.Character.Fight != target.Character.Fight)
                return;

            client.Character.Fight.KickFighter(client.Character.Fighter, target);
        }

        public static void SendGameFightStartMessage(IPacketReceiver client, IEnumerable<Idol> idols)
        {
            client.Send(new GameFightStartMessage(idols.ToArray()));
        }

        public static void SendGameFightStartingMessage(IPacketReceiver client, FightTypeEnum
             fightTypeEnum, int attackerId, int defenderId, IFight figth)
        {
            client.Send(new GameFightStartingMessage((sbyte)fightTypeEnum, (ushort)figth.Id,
                attackerId,
                defenderId));
        }

        public static void SendGameRolePlayShowChallengeMessage(IPacketReceiver client, IFight fight)
        {
            client.Send(new GameRolePlayShowChallengeMessage(fight.GetFightCommonInformations()));
        }

        public static void SendGameRolePlayRemoveChallengeMessage(IPacketReceiver client, IFight fight)
        {
            client.Send(new GameRolePlayRemoveChallengeMessage((ushort)fight.Id));
        }

        public static void SendGameFightEndMessage(IPacketReceiver client, IFight fight)
        {
            client.Send(new GameFightEndMessage((int)fight.GetFightDuration().TotalMilliseconds, fight.AgeBonus, 0, new FightResultListEntry[0], fight.GetPartiesNameWithOutcome().ToArray()));
        }

        public static void SendGameFightEndMessage(IPacketReceiver client, IFight fight, IEnumerable<FightResultListEntry> results)
        {
            client.Send(new GameFightEndMessage((int)fight.GetFightDuration().TotalMilliseconds, fight.AgeBonus, 0, results.ToArray(), fight.GetPartiesNameWithOutcome().ToArray()));
        }

        public static void SendGameFightJoinMessage(IPacketReceiver client, bool canBeCancelled, bool canSayReady,
            bool isFightStarted, int timeMaxBeforeFightStart, FightTypeEnum fightTypeEnum)
        {
            client.Send(new GameFightJoinMessage(!isFightStarted, canBeCancelled, canSayReady, isFightStarted,
                                                 (short)timeMaxBeforeFightStart, (sbyte)fightTypeEnum));
        }

        public static void SendGameFightSpectatorJoinMessage(IPacketReceiver client, IFight fight)
        {
            client.Send(new GameFightSpectatorJoinMessage(false, false, false, fight.IsStarted,
                fight.IsStarted ? (short)0 : (short)(fight.GetPlacementTimeLeft().TotalMilliseconds / 100), (sbyte)fight.FightType, fight.GetPartiesName().ToArray()));
        }

        public static void SendGameFightSpectateMessage(IPacketReceiver client, IFight fight)
        {
            client.Send(new GameFightSpectateMessage(
                fight.GetBuffs().Select(entry => entry.GetFightDispellableEffectExtendedInformations()).ToArray(),
                fight.GetTriggers().Select(entry => entry.GetHiddenGameActionMark()).ToArray(),
                (ushort)fight.TimeLine.RoundNumber, !fight.IsStarted ? 0 : fight.StartTime.GetUnixTimeStamp(),
                fight.ActiveIdols.Select(x => x.GetNetworkIdol()).ToArray()));
        }

        public static void SendGameFightTurnResumeMessage(IPacketReceiver client, FightActor fighterPlaying)
        {
            client.Send(new GameFightTurnResumeMessage(fighterPlaying.Id, (uint)fighterPlaying.TurnTime / 100, (uint)fighterPlaying.Fight.GetTurnTimeLeft().TotalMilliseconds / 100));
        }

        public static void SendChallengeFightJoinRefusedMessage(IPacketReceiver client, Character character,
                                                                FighterRefusedReasonEnum reason)
        {
            client.Send(new ChallengeFightJoinRefusedMessage((ulong)character.Id, (sbyte)reason));
        }

        public static void SendGameFightHumanReadyStateMessage(IPacketReceiver client, FightActor fighter)
        {
            client.Send(new GameFightHumanReadyStateMessage((ulong)fighter.Id, fighter.IsReady));
        }


        public static void SendGameFightSynchronizeMessage(WorldClient client, IFight fight)
        {
            client.Send(new GameFightSynchronizeMessage(
                    fight.GetAllFighters().Select(entry => entry.GetGameFightFighterInformations(client)).ToArray()));
        }

        public static void SendFighterStatsListMessage(IPacketReceiver client, Character character)
        {
            client.Send(new FighterStatsListMessage(character.GetCharacterCharacteristicsInformations()));
        }

        public static void SendRefreshCharacterStatsMessage(IPacketReceiver client, FightActor actor)
        {
            if (actor == null)
                return;

            client.Send(new RefreshCharacterStatsMessage(actor.Id, actor.GetGameFightMinimalStats()));
        }

        public static void SendGameFightNewRoundMessage(IPacketReceiver client, int roundNumber)
        {
            client.Send(new GameFightNewRoundMessage((uint)roundNumber));
        }

        public static void SendGameFightTurnListMessage(IPacketReceiver client, IFight fight)
        {
            client.Send(new GameFightTurnListMessage(fight.GetAliveFightersIds().Select(x => (double)x).ToArray(), fight.GetDeadFightersIds().Select(x => (double)x).ToArray()));
        }

        public static void SendGameFightTurnStartMessage(IPacketReceiver client, int id, int waitTime)
        {
            client.Send(new GameFightTurnStartMessage(id, (uint)waitTime));
        }

        public static void SendGameFightTurnStartPlayingMessage(IPacketReceiver client)
        {
            client.Send(new GameFightTurnStartPlayingMessage());
        }

        public static void SendGameFightTurnFinishMessage(IPacketReceiver client)
        {
            client.Send(new GameFightTurnFinishMessage());
        }

        public static void SendGameFightTurnEndMessage(IPacketReceiver client, FightActor fighter)
        {
            client.Send(new GameFightTurnEndMessage(fighter.Id));
        }

        public static void SendGameFightUpdateTeamMessage(IPacketReceiver client, IFight fight, FightTeam team)
        {
            client.Send(new GameFightUpdateTeamMessage(
                            (ushort)fight.Id,
                            team.GetFightTeamInformations()));
        }

        public static void SendGameFightShowFighterMessage(WorldClient client, FightActor fighter)
        {
            client.Send(new GameFightShowFighterMessage(fighter.GetGameFightFighterInformations(client)));
        }

        public static void SendGameFightRefreshFighterMessage(WorldClient client, FightActor fighter)
        {
            client.Send(new GameFightRefreshFighterMessage(fighter.GetGameFightFighterInformations(client)));
        }

        public static void SendGameFightRemoveTeamMemberMessage(IPacketReceiver client, FightActor fighter)
        {
            client.Send(new GameFightRemoveTeamMemberMessage((ushort)fighter.Fight.Id, (sbyte)fighter.Team.Id, fighter.Id));
        }

        public static void SendGameFightLeaveMessage(IPacketReceiver client, FightActor fighter)
        {
            client.Send(new GameFightLeaveMessage(fighter.Id));
        }

        public static void SendGameFightLeaveMessage(IPacketReceiver client, FightSpectator spectator)
        {
            client.Send(new GameFightLeaveMessage(spectator.Character.Id));
        }

        public static void SendGameFightPlacementPossiblePositionsMessage(IPacketReceiver client, IFight fight, sbyte team)
        {
            client.Send(new GameFightPlacementPossiblePositionsMessage(
                            fight.ChallengersTeam.PlacementCells.Select(entry => (ushort)entry.Id).ToArray(),
                            fight.DefendersTeam.PlacementCells.Select(entry => (ushort)entry.Id).ToArray(),
                            team));
        }

        public static void SendGameFightOptionStateUpdateMessage(IPacketReceiver client, FightTeam team, FightOptionsEnum option, bool state)
        {
            client.Send(new GameFightOptionStateUpdateMessage((ushort)team.Fight.Id, (sbyte)team.Id, (sbyte)option, state));
        }

        public static void SendGameActionFightSpellCastMessage(IPacketReceiver client, ActionsEnum actionId, FightActor caster, FightActor target,
                                                               Cell cell, FightSpellCastCriticalEnum critical, bool silentCast,
                                                               Spell spell, short[] portals)
        {
            client.Send(new GameActionFightSpellCastMessage((ushort)actionId, caster.Id, silentCast, true, target == null ? 0 : target.Id, silentCast ? (short)-1 : cell.Id, (sbyte)(critical),
                                                             (ushort)spell.Id, (sbyte)spell.CurrentLevel, portals.AsEnumerable().ToArray()
                                                             ));
        }

        public static void SendGameActionFightSpellCastMessage(IPacketReceiver client, ActionsEnum actionId, FightActor caster, FightActor target,
                                                       Cell cell, FightSpellCastCriticalEnum critical, bool silentCast,
                                                       short spellId, sbyte spellLevel, short[] portals)
        {
            client.Send(new GameActionFightSpellCastMessage((ushort)actionId, caster.Id, silentCast, false, target == null ? 0 : target.Id, cell.Id, (sbyte)(critical),
                                                            (ushort)spellId, spellLevel, portals.AsEnumerable().ToArray()));
        }

        public static void SendGameActionFightNoSpellCastMessage(IPacketReceiver client, Spell spell)
        {
            client.Send(new GameActionFightNoSpellCastMessage(spell.Id == 0 ? 0 : (uint)spell.CurrentSpellLevel.Id));
        }

        public static void SendGameActionFightModifyEffectsDurationMessage(IPacketReceiver client, short actionId, FightActor source, FightActor target, short delta)
        {
            client.Send(new GameActionFightModifyEffectsDurationMessage((ushort)actionId, source.Id, target.Id, delta));
        }

        public static void SendGameActionFightDispellableEffectMessage(IPacketReceiver client, Buff buff, bool update = false)
        {
            client.Send(new GameActionFightDispellableEffectMessage(update ? (ushort)ActionsEnum.ACTION_CHARACTER_UPDATE_BOOST : (ushort)buff.GetActionId(), buff.Caster.Id, buff.GetAbstractFightDispellableEffect()));
        }

        public static void SendGameActionFightMarkCellsMessage(IPacketReceiver client, MarkTrigger trigger, bool visible = true)
        {
            var action = ActionsEnum.ACTION_FIGHT_ADD_GLYPH_CASTING_SPELL;

            switch (trigger.Type)
            {
                case GameActionMarkTypeEnum.WALL:
                case GameActionMarkTypeEnum.GLYPH:
                    action = trigger.TriggerType == TriggerType.OnTurnEnd ?
                        ActionsEnum.ACTION_FIGHT_ADD_GLYPH_CASTING_SPELL_ENDTURN :
                        ActionsEnum.ACTION_FIGHT_ADD_GLYPH_CASTING_SPELL;
                    break;
                case GameActionMarkTypeEnum.TRAP:
                    action = ActionsEnum.ACTION_FIGHT_ADD_TRAP_CASTING_SPELL;
                    break;
            }

            client.Send(new GameActionFightMarkCellsMessage((ushort)action, trigger.Caster.Id, visible ? trigger.GetGameActionMark() : trigger.GetHiddenGameActionMark()));
        }

        public static void SendGameActionFightUnmarkCellsMessage(IPacketReceiver client, MarkTrigger trigger)
        {
            client.Send(new GameActionFightUnmarkCellsMessage(310, trigger.Caster.Id, trigger.Id));
        }

        public static void SendGameActionFightTriggerGlyphTrapMessage(IPacketReceiver client, MarkTrigger trigger, FightActor target, Spell triggeredSpell)
        {
            var action = trigger.Type == GameActionMarkTypeEnum.GLYPH ? ActionsEnum.ACTION_FIGHT_TRIGGER_GLYPH : ActionsEnum.ACTION_FIGHT_TRIGGER_TRAP;
            client.Send(new GameActionFightTriggerGlyphTrapMessage((ushort)action, trigger.Caster.Id, trigger.Id, (ushort)target.Cell.Id, target.Id, (ushort)triggeredSpell.Id));
        }

        public static void SendGameFightTurnReadyRequestMessage(IPacketReceiver client, FightActor current)
        {
            // Instrumentation: tracer envoi du TurnReadyRequest
            var logger = NLog.LogManager.GetCurrentClassLogger();
            var fight = current?.Fight;
            logger.Debug("[ContextFightHandler] TurnReadyRequest send — fightId={0}, toFighterId={1}, currentId={2}, round={3}",
                fight?.Id, (client as WorldClient)?.Character?.Fighter?.Id, current?.Id, fight?.TimeLine?.RoundNumber);

            client.Send(new GameFightTurnReadyRequestMessage(current.Id));
        }

        public static void SendSlaveSwitchContextMessage(IPacketReceiver client, SummonedFighter actor)
        {
            sbyte slotIndex = 0;
            client.Send(new SlaveSwitchContextMessage(actor.Summoner.Id, actor.Id,
                actor.Spells.Select(x => x.Value.GetSpellItem()).ToArray(),
                actor.GetSlaveCharacteristicsInformations(), actor.Spells.Select(x => new ShortcutSpell(slotIndex++, (ushort)x.Value.Template.Id)).ToArray()));
        }
        public static void SendSlaveSwitchContextMessage(IPacketReceiver client, CompanionActor actor)
        {
            // Get the real owner ID: if Master is BotCharacter, use Owner.Id, otherwise use Master.Id
            var realOwnerId = (actor.Master as Stump.Server.WorldServer.Game.Actors.RolePlay.Characters.BotCharacter)?.Owner?.Id ?? actor.Master.Id;
            client.Send(new SlaveSwitchContextMessage(
                realOwnerId,
                actor.Id,
                actor.GetSpellsItem().ToArray(),
                actor.GetAdventurerStatsMessage(),
                actor.GetShortcut()
            ));
        }
        public static void SendGameFightResumeMessage(IPacketReceiver client, CharacterFighter fighter)
        {
            var slaves = fighter.Summons.Where(x => x.IsControlled());

            if (slaves.Any())
            {
                client.Send(new GameFightResumeWithSlavesMessage(
                    fighter.Fight.GetBuffs().Select(entry => entry.GetFightDispellableEffectExtendedInformations()).ToArray(),
                    fighter.Fight.GetTriggers().Select(entry => entry.GetGameActionMark(fighter)).ToArray(),
                    (ushort)fighter.Fight.TimeLine.RoundNumber,
                    !fighter.Fight.IsStarted ? 0 : fighter.Fight.StartTime.GetUnixTimeStamp(),
                    fighter.Fight.ActiveIdols.Select(x => x.GetNetworkIdol()).ToArray(),
                    fighter.SpellHistory.GetCooldowns(),
                    (sbyte)fighter.SummonedCount,
                    (sbyte)fighter.BombsCount,
                    slaves.Select(x => new GameFightResumeSlaveInfo(x.Id, x.SpellHistory.GetCooldowns(), (sbyte)x.SummonedCount, (sbyte)x.BombsCount)).ToArray()));
            }
            else
            {
                client.Send(new GameFightResumeMessage(
                    fighter.Fight.GetBuffs().Select(entry => entry.GetFightDispellableEffectExtendedInformations()).ToArray(),
                    fighter.Fight.GetTriggers().Select(entry => entry.GetGameActionMark(fighter)).ToArray(),
                    (ushort)fighter.Fight.TimeLine.RoundNumber,
                    !fighter.Fight.IsStarted ? 0 : fighter.Fight.StartTime.GetUnixTimeStamp(),
                   fighter.Fight.ActiveIdols.Select(x => x.GetNetworkIdol()).ToArray(),
                    fighter.SpellHistory.GetCooldowns(),
                    (sbyte)fighter.SummonedCount,
                    (sbyte)fighter.BombsCount));
            }
        }

        public static void SendGameActionFightKillMessage(IPacketReceiver client, FightActor source, FightActor target)
        {
            client.Send(new GameActionFightKillMessage((ushort)ActionsEnum.ACTION_CHARACTER_KILL, source.Id, target.Id));
        }
    }
}
