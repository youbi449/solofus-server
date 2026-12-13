using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Alliances.Prisms;

namespace Stump.Server.WorldServer.Handlers.Alliances
{
    /// <summary>Prismes d'alliance 2.73 : attaque depuis le menu contextuel du prisme.</summary>
    public class PrismHandler : WorldHandlerContainer
    {
        [WorldHandler(StartListenAllianceFightMessage.Id)]
        public static void HandleStartListenAllianceFightMessage(WorldClient client, StartListenAllianceFightMessage message) =>
            PrismManager.Instance.StartListening(client.Character);

        [WorldHandler(StopListenAllianceFightMessage.Id)]
        public static void HandleStopListenAllianceFightMessage(WorldClient client, StopListenAllianceFightMessage message) =>
            PrismManager.Instance.StopListening(client.Character);

        [WorldHandler(SocialFightJoinRequestMessage.Id)]
        public static void HandleSocialFightJoinRequestMessage(WorldClient client, SocialFightJoinRequestMessage message)
        {
            var refused = PrismManager.Instance.JoinDefense(client.Character, message.SocialFightInfo);
            if (refused != Stump.DofusProtocol.Enums.FighterRefusedReasonEnum.FIGHTER_ACCEPTED)
                client.Character.SendServerMessage("Impossible de rejoindre ce combat (" + refused + ").", System.Drawing.Color.OrangeRed);
        }

        [WorldHandler(SocialFightLeaveRequestMessage.Id)]
        public static void HandleSocialFightLeaveRequestMessage(WorldClient client, SocialFightLeaveRequestMessage message) =>
            PrismManager.Instance.LeaveDefense(client.Character, message.SocialFightInfo);

        [WorldHandler(PrismAttackRequestMessage.Id)]
        public static void HandlePrismAttackRequestMessage(WorldClient client, PrismAttackRequestMessage message)
        {
            var character = client.Character;
            var error = PrismManager.Instance.Attack(character, out _);
            if (error == PrismAttackError.Ok)
                return;

            string reason;
            switch (error)
            {
                case PrismAttackError.NoAlliance: reason = "Vous devez appartenir à une alliance pour attaquer un prisme."; break;
                case PrismAttackError.OwnPrism: reason = "Vous ne pouvez pas attaquer le prisme de votre alliance."; break;
                case PrismAttackError.Level: reason = "Il faut être niveau " + PrismManager.MinAttackLevel + " pour attaquer un prisme."; break;
                case PrismAttackError.State: reason = "Ce prisme n'est pas attaquable dans son état actuel."; break;
                case PrismAttackError.AlreadyFighting: reason = "Ce prisme est déjà attaqué."; break;
                case PrismAttackError.Busy: reason = "Vous êtes occupé."; break;
                default: reason = "Aucun prisme à attaquer ici."; break;
            }

            character.SendServerMessage(reason, System.Drawing.Color.OrangeRed);
        }
    }
}
