namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class GameRolePlayArenaSwitchToGameServerMessage : Message
    {
        public const uint Id = 6763;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool ValidToken { get; set; }
        public string Token { get; set; }
        public short HomeServerId { get; set; }
        public sbyte[] Ticket { get; set; }

        public GameRolePlayArenaSwitchToGameServerMessage(bool validToken, sbyte[] ticket, short homeServerId)
        {
            this.ValidToken = validToken;
            this.Ticket = ticket;
            this.Token = ticket == null ? "" : Convert.ToBase64String(Array.ConvertAll(ticket, b => (byte)b));
            this.HomeServerId = homeServerId;
        }

        public GameRolePlayArenaSwitchToGameServerMessage(bool validToken, string token, short homeServerId)
        {
            this.ValidToken = validToken;
            this.Token = token;
            this.HomeServerId = homeServerId;
        }

        public GameRolePlayArenaSwitchToGameServerMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(ValidToken);
            writer.WriteUTF(Token ?? "");
            writer.WriteShort(HomeServerId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ValidToken = reader.ReadBoolean();
            Token = reader.ReadUTF();
            HomeServerId = reader.ReadShort();
        }

    }
}
