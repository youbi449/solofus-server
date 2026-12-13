using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Accounts.Gifts;

namespace Stump.Server.WorldServer.Handlers.Startup
{
    /// <summary>Cadeaux de compte : ConsumeGameActionItem (un cadeau) et ConsumeAllGameActionItem (tous).</summary>
    public class GiftHandler : WorldHandlerContainer
    {
        [WorldHandler(ConsumeGameActionItemMessage.Id, ShouldBeLogged = false, IsGamePacket = false)]
        public static void HandleConsumeGameActionItemMessage(WorldClient client, ConsumeGameActionItemMessage message)
        {
            GiftManager.Instance.Consume(client, message.ActionId, (int)message.CharacterId);
        }

        [WorldHandler(ConsumeAllGameActionItemMessage.Id, ShouldBeLogged = false, IsGamePacket = false)]
        public static void HandleConsumeAllGameActionItemMessage(WorldClient client, ConsumeAllGameActionItemMessage message)
        {
            GiftManager.Instance.ConsumeAll(client, (int)message.CharacterId);
        }
    }
}
