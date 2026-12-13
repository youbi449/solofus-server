namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class UpdateMapPlayersAgressableStatusMessage : Message
    {
        public const uint Id = 1751;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AgressableStatusMessage[] PlayerAvAMessages { get; set; }

        public UpdateMapPlayersAgressableStatusMessage(ulong[] playerIds, byte[] enable)
        {
            if (playerIds == null)
            {
                PlayerAvAMessages = new AgressableStatusMessage[0];
                return;
            }

            PlayerAvAMessages = new AgressableStatusMessage[playerIds.Length];
            for (var i = 0; i < playerIds.Length; i++)
            {
                PlayerAvAMessages[i] = new AgressableStatusMessage
                {
                    PlayerId = playerIds[i],
                    Enable = enable != null && i < enable.Length ? enable[i] : (byte)0
                };
            }
        }

        public UpdateMapPlayersAgressableStatusMessage(AgressableStatusMessage[] playerAvAMessages)
        {
            PlayerAvAMessages = playerAvAMessages;
        }

        public UpdateMapPlayersAgressableStatusMessage() { }

        public ulong[] PlayerIds
        {
            get { return PlayerAvAMessages == null ? new ulong[0] : PlayerAvAMessages.Select(p => p.PlayerId).ToArray(); }
        }

        public byte[] Enable
        {
            get { return PlayerAvAMessages == null ? new byte[0] : PlayerAvAMessages.Select(p => p.Enable).ToArray(); }
        }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(PlayerAvAMessages ?? new AgressableStatusMessage[0]).Count());
            foreach (var message in PlayerAvAMessages ?? new AgressableStatusMessage[0])
                message.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            var count = reader.ReadUShort();
            PlayerAvAMessages = new AgressableStatusMessage[count];
            for (var i = 0; i < count; i++)
            {
                PlayerAvAMessages[i] = new AgressableStatusMessage();
                PlayerAvAMessages[i].Deserialize(reader);
            }
        }

    }
}
