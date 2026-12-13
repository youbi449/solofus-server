using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.TaxCollectors;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Guilds;
using Stump.Server.WorldServer.Handlers.Context;

namespace Stump.Server.WorldServer.Handlers.TaxCollector
{
    public class TaxCollectorHandler : WorldHandlerContainer
    {
        [WorldHandler(GameRolePlayTaxCollectorFightRequestMessage.Id)]
        public static void HandleGameRolePlayTaxCollectorFightRequestMessage(WorldClient client, GameRolePlayTaxCollectorFightRequestMessage message)
        {
            var taxCollector = client.Character.Map.GetActor<TaxCollectorNpc>(x => x.Map == client.Character.Map);
            
            if(taxCollector != null)
            {
                var result = client.Character.CanAttack(taxCollector);

                if (result != FighterRefusedReasonEnum.FIGHTER_ACCEPTED)
                {
                    ContextHandler.SendChallengeFightJoinRefusedMessage(client, client.Character, result);
                    return;
                }

                var fight = FightManager.Instance.CreatePvTFight(client.Character.Map);

                fight.ChallengersTeam.AddFighter(client.Character.CreateFighter(fight.ChallengersTeam));
                fight.DefendersTeam.AddFighter(taxCollector.CreateFighter(fight.DefendersTeam));

                fight.StartPlacement();
            }
            else
            {
                ContextHandler.SendChallengeFightJoinRefusedMessage(client, client.Character, FighterRefusedReasonEnum.WRONG_MAP);
            }
        }

        [WorldHandler(SocialFightJoinRequestMessage.Id)]
        public static void HandleSocialFightJoinRequestMessage(WorldClient client, SocialFightJoinRequestMessage message)
        {
            var taxCollector = FindGuildTaxCollectorFight(client, message.SocialFightInfo);
            if (taxCollector == null)
                return;

            var fight = taxCollector.Fighter.Fight as FightPvT;
            if (fight == null)
                return;

            var result = fight.AddDefender(client.Character);
            if (result != FighterRefusedReasonEnum.FIGHTER_ACCEPTED)
                ContextHandler.SendChallengeFightJoinRefusedMessage(client, client.Character, result);
        }

        [WorldHandler(SocialFightLeaveRequestMessage.Id)]
        public static void HandleSocialFightLeaveRequestMessage(WorldClient client, SocialFightLeaveRequestMessage message)
        {
            var taxCollector = FindGuildTaxCollectorFight(client, message.SocialFightInfo);
            if (taxCollector == null)
                return;

            var fight = taxCollector.Fighter.Fight as FightPvT;
            if (fight == null)
                return;

            fight.RemoveDefender(client.Character);
        }

        [WorldHandler(SocialFightTakePlaceRequestMessage.Id)]
        public static void HandleSocialFightTakePlaceRequestMessage(WorldClient client, SocialFightTakePlaceRequestMessage message)
        {
            HandleSocialFightJoinRequestMessage(client, new SocialFightJoinRequestMessage(message.SocialFightInfo));
        }

        private static TaxCollectorNpc FindGuildTaxCollectorFight(WorldClient client, SocialFightInfo info)
        {
            if (client?.Character?.Guild == null || info == null)
                return null;
            // AS3 SocialFightTypeEnum.TaxCollectorFight = 0
            if (info.FightType != 0)
                return null;
            return client.Character.Guild.TaxCollectors.FirstOrDefault(x =>
                x.IsFighting && x.Map != null && x.Map.Id == (int)info.MapId);
        }

        // ---- Consultation et sorts ordonnes (2.73) ---------------------------------------------------------

        private static TaxCollectorNpc FindOwnTaxCollector(WorldClient client, double uniqueId)
            => client?.Character?.Guild?.TaxCollectors.FirstOrDefault(x => x.UniqueId == uniqueId);

        private static bool CanManageTaxCollector(WorldClient client, TaxCollectorNpc taxCollector)
        {
            var member = client.Character.GuildMember;
            return member != null && (member.HasRight(GuildRightsBitEnum.GUILD_RIGHT_HIRE_TAX_COLLECTOR)
                                      || (taxCollector.Record.CallerId == client.Character.Id && member.HasRight(GuildRightsBitEnum.GUILD_RIGHT_COLLECT_MY_TAX_COLLECTOR)));
        }

        [WorldHandler(StartListenTaxCollectorUpdatesMessage.Id)]
        public static void HandleStartListenTaxCollectorUpdatesMessage(WorldClient client, StartListenTaxCollectorUpdatesMessage message)
        {
            var taxCollector = FindOwnTaxCollector(client, message.TaxCollectorId);
            if (taxCollector == null)
            {
                client.Send(new TaxCollectorErrorMessage((sbyte)TaxCollectorErrorReasonEnum.TAX_COLLECTOR_NOT_FOUND));
                return;
            }

            taxCollector.AddListener(client);
            client.Send(new ConfirmationOfListeningTaxCollectorUpdatesMessage(taxCollector.GetNetworkTaxCollector()));
        }

        [WorldHandler(StopListenTaxCollectorUpdatesMessage.Id)]
        public static void HandleStopListenTaxCollectorUpdatesMessage(WorldClient client, StopListenTaxCollectorUpdatesMessage message)
        {
            FindOwnTaxCollector(client, message.TaxCollectorId)?.RemoveListener(client);
        }

        private static TaxCollectorNpc FindManagedTaxCollector(WorldClient client, double uniqueId)
        {
            var taxCollector = FindOwnTaxCollector(client, uniqueId);
            if (taxCollector == null)
            {
                client.Send(new TaxCollectorErrorMessage((sbyte)TaxCollectorErrorReasonEnum.TAX_COLLECTOR_NOT_FOUND));
                return null;
            }

            if (!CanManageTaxCollector(client, taxCollector))
            {
                client.Send(new TaxCollectorErrorMessage((sbyte)TaxCollectorErrorReasonEnum.TAX_COLLECTOR_NO_RIGHTS));
                return null;
            }

            return taxCollector;
        }

        [WorldHandler(AddTaxCollectorOrderedSpellMessage.Id)]
        public static void HandleAddTaxCollectorOrderedSpellMessage(WorldClient client, AddTaxCollectorOrderedSpellMessage message)
        {
            var taxCollector = FindManagedTaxCollector(client, message.TaxCollectorId);
            if (taxCollector == null || message.Spell == null)
                return;

            var level = Game.Spells.SpellManager.Instance.GetSpellLevel((int)message.Spell.SpellId);
            var spells = taxCollector.GetOrderedSpells().ToList();
            // Un meme sort ne peut pas etre choisi deux fois, l'emplacement doit etre libre et le sort doit etre un sort de percepteur.
            if (level == null || message.Spell.Slot >= TaxCollectorNpc.MaxOrderedSpells
                || spells.Any(x => x.Slot == message.Spell.Slot || SpellOf(x.SpellId) == (int)level.SpellId))
                return;

            spells.Add(new TaxCollectorOrderedSpell { SpellId = message.Spell.SpellId, Slot = message.Spell.Slot });
            taxCollector.SetOrderedSpells(spells);
        }

        private static int SpellOf(uint levelId) => (int)(Game.Spells.SpellManager.Instance.GetSpellLevel((int)levelId)?.SpellId ?? 0);

        [WorldHandler(RemoveTaxCollectorOrderedSpellMessage.Id)]
        public static void HandleRemoveTaxCollectorOrderedSpellMessage(WorldClient client, RemoveTaxCollectorOrderedSpellMessage message)
        {
            var taxCollector = FindManagedTaxCollector(client, message.TaxCollectorId);
            if (taxCollector == null)
                return;

            var spells = taxCollector.GetOrderedSpells().Where(x => x.Slot != message.Slot).ToList();
            taxCollector.SetOrderedSpells(spells);
        }

        [WorldHandler(MoveTaxCollectorOrderedSpellMessage.Id)]
        public static void HandleMoveTaxCollectorOrderedSpellMessage(WorldClient client, MoveTaxCollectorOrderedSpellMessage message)
        {
            var taxCollector = FindManagedTaxCollector(client, message.TaxCollectorId);
            if (taxCollector == null || message.MovedTo >= TaxCollectorNpc.MaxOrderedSpells)
                return;

            var spells = taxCollector.GetOrderedSpells().ToList();
            var moved = spells.FirstOrDefault(x => x.Slot == message.MovedFrom);
            if (moved == null || message.MovedFrom == message.MovedTo)
                return;

            // Le Flash echange deux sorts quand l'emplacement d'arrivee est occupe.
            var other = spells.FirstOrDefault(x => x.Slot == message.MovedTo);
            if (other != null)
                other.Slot = message.MovedFrom;
            moved.Slot = message.MovedTo;
            taxCollector.SetOrderedSpells(spells);
        }

        public static void SendTaxCollectorListMessage(IPacketReceiver client, Guild guild)
        {
            var world = guild.TaxCollectors.Select(x => x.GetNetworkTaxCollector()).ToArray();
            client.Send(new TopTaxCollectorListMessage(new TaxCollectorInformations[0], world));
        }

        public static void SendTaxCollectorAttackedMessage(IPacketReceiver client, TaxCollectorNpc taxCollector)
        {
            client.Send(new TaxCollectorAttackedMessage((ushort)taxCollector.FirstNameId, (ushort)taxCollector.LastNameId, (short) taxCollector.Map.Position.X, (short) taxCollector.Map.Position.Y,
                taxCollector.Map.Id, (ushort)taxCollector.Map.SubArea.Id, taxCollector.Guild.GetBasicGuildInformations()));
        }

        public static void SendGuildFightPlayersHelpersJoinMessage(IPacketReceiver client, TaxCollectorNpc taxCollector, Character character)
        {
            // 2.73: GuildFightPlayersHelpersJoinMessage is parked at 60049 (not in protocol).
        }

        public static void SendGuildFightPlayersHelpersLeaveMessage(IPacketReceiver client, TaxCollectorNpc taxCollector, Character character)
        {
            // 2.73: GuildFightPlayersHelpersLeaveMessage is parked at 60050 (not in protocol).
        }

        public static void SendGuildFightPlayersEnemyRemoveMessage(IPacketReceiver client, TaxCollectorNpc taxCollector, Character character)
        {
            // 2.73: GuildFightPlayersEnemyRemoveMessage is parked at 60048 (not in protocol).
        }

        public static void SendGuildFightPlayersEnemiesListMessage(IPacketReceiver client, TaxCollectorNpc taxCollector, IEnumerable<Character> characters)
        {
            // 2.73: GuildFightPlayersEnemiesListMessage is parked at 60047 (not in protocol).
        }

        public static void SendTaxCollectorAttackedResultMessage(IPacketReceiver client, bool deadOrAlive, TaxCollectorNpc taxCollector)
        {
            client.Send(new TaxCollectorAttackedResultMessage(deadOrAlive, taxCollector.GetTaxCollectorBasicInformations(), taxCollector.Guild.GetBasicGuildInformations()));
        }

        public static void SendGetExchangeGuildTaxCollectorMessage(IPacketReceiver client, ExchangeTaxCollectorGetMessage message)
        {
            if (client == null || message == null)
                return;
            client.Send(message);
        }

        public static void SendTaxCollectorMovementMessage(IPacketReceiver client, TaxCollectorMovementTypeEnum movementType, TaxCollectorNpc taxCollector, int playerId,  string name)
        {
            if (movementType == TaxCollectorMovementTypeEnum.TAX_COLLECTOR_HIRED)
                SendTaxCollectorMovementAddMessage(client, taxCollector);
            else
                SendTaxCollectorMovementRemoveMessage(client, taxCollector);
        }

        public static void SendTaxCollectorMovementAddMessage(IPacketReceiver client, TaxCollectorNpc taxCollector)
        {
            client.Send(new TaxCollectorAddedMessage(taxCollector.Record.CallerId, taxCollector.GetNetworkTaxCollector()));
        }

        public static void SendTaxCollectorMovementRemoveMessage(IPacketReceiver client, TaxCollectorNpc taxCollector)
        {
            client.Send(new TaxCollectorRemovedMessage(taxCollector.UniqueId));
        }
    }
}
