namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ReloginTokenStatusMessage : Message
    {
        public const uint Id = 6539;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool ValidToken { get; set; }
        public string Token { get; set; }
        public sbyte[] Ticket { get; set; }

        public ReloginTokenStatusMessage(bool validToken, sbyte[] ticket)
        {
            this.ValidToken = validToken;
            this.Ticket = ticket;
            this.Token = ticket == null ? "" : Convert.ToBase64String(Array.ConvertAll(ticket, b => (byte)b));
        }

        public ReloginTokenStatusMessage(bool validToken, string token)
        {
            this.ValidToken = validToken;
            this.Token = token;
        }

        public ReloginTokenStatusMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(ValidToken);
            var ticket = Ticket ?? new sbyte[0];
            writer.WriteVarInt(ticket.Length);
            for (var i = 0; i < ticket.Length; i++)
                writer.WriteSByte(ticket[i]);
        }

        public override void Deserialize(IDataReader reader)
        {
            ValidToken = reader.ReadBoolean();
            var ticketLength = reader.ReadVarInt();
            Ticket = new sbyte[ticketLength];
            for (var i = 0; i < ticketLength; i++)
                Ticket[i] = reader.ReadSByte();
            Token = Convert.ToBase64String(Array.ConvertAll(Ticket, b => (byte)b));
        }

    }
}
