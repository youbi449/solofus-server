using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.TreasureHunts;

namespace Stump.Server.WorldServer.Handlers.Context
{
    /// <summary>Chasses au tresor 2.73 : drapeaux, creusement, abandon et demarrage des chasses legendaires.</summary>
    public class TreasureHuntHandler : WorldHandlerContainer
    {
        [WorldHandler(TreasureHuntFlagRequestMessage.Id)]
        public static void HandleTreasureHuntFlagRequestMessage(WorldClient client, TreasureHuntFlagRequestMessage message) =>
            TreasureHuntManager.Instance.Flag(client.Character, message.QuestType, message.Index);

        [WorldHandler(TreasureHuntFlagRemoveRequestMessage.Id)]
        public static void HandleTreasureHuntFlagRemoveRequestMessage(WorldClient client, TreasureHuntFlagRemoveRequestMessage message) =>
            TreasureHuntManager.Instance.RemoveFlag(client.Character, message.QuestType, message.Index);

        [WorldHandler(TreasureHuntDigRequestMessage.Id)]
        public static void HandleTreasureHuntDigRequestMessage(WorldClient client, TreasureHuntDigRequestMessage message) =>
            TreasureHuntManager.Instance.Dig(client.Character, message.QuestType);

        [WorldHandler(TreasureHuntGiveUpRequestMessage.Id)]
        public static void HandleTreasureHuntGiveUpRequestMessage(WorldClient client, TreasureHuntGiveUpRequestMessage message) =>
            TreasureHuntManager.Instance.GiveUp(client.Character, message.QuestType);

        [WorldHandler(TreasureHuntLegendaryRequestMessage.Id)]
        public static void HandleTreasureHuntLegendaryRequestMessage(WorldClient client, TreasureHuntLegendaryRequestMessage message)
        {
            var result = TreasureHuntManager.Instance.StartLegendary(client.Character, message.LegendaryId);
            if (result != TreasureHuntManager.RequestOk)
                client.Send(new TreasureHuntRequestAnswerMessage(TreasureHuntManager.TypeLegendary, (sbyte)result));
        }
    }
}
