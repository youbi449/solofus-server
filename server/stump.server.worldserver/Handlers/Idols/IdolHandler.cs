using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Idols;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Handlers.Idols
{
    public class IdolHandler : WorldHandlerContainer
    {
        public static void SendIdolListMessage(WorldClient client, IEnumerable<PlayerIdol> chosenIdols, IEnumerable<PlayerIdol> partyChosenIdols, IEnumerable<PartyIdol> partyIdols)
        {
        }

        public static void SendIdolSelectedMessage(IPacketReceiver client, bool activate, bool party, short idolId)
        {
        }

        public static void SendIdolSelectErrorMessage(WorldClient client, bool activate, bool party, short idolId, sbyte reason)
        {
        }

        public static void SendIdolFightPreparationUpdate(IPacketReceiver client, IEnumerable<Idol> idols)
        {
        }

        public static void SendIdolPartyLostMessage(IPacketReceiver client, short idolId)
        {
        }

        public static void SendIdolPartyRefreshMessage(WorldClient client, PartyIdol idol)
        {
        }
    }
}
