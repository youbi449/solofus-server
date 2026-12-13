namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class GameRolePlayArenaSwitchToFightServerMessage : Message
    {
        public const uint Id = 4751;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string Address { get; set; }
        public ushort[] Ports { get; set; }
        public string Token { get; set; }
        public sbyte[] Ticket { get; set; }

        public GameRolePlayArenaSwitchToFightServerMessage(string address, ushort[] ports, sbyte[] ticket)
        {
            this.Address = address;
            this.Ports = ports;
            this.Token = ticket == null ? "" : Convert.ToBase64String(Array.ConvertAll(ticket, b => (byte)b));
            this.Ticket = ticket;
        }

        public GameRolePlayArenaSwitchToFightServerMessage(string address, ushort[] ports, string token)
        {
            this.Address = address;
            this.Ports = ports;
            this.Token = token;
        }

        public GameRolePlayArenaSwitchToFightServerMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(Address);
            writer.WriteShort((short)Ports.Count());
            for (var portsIndex = 0; portsIndex < Ports.Count(); portsIndex++)
            {
                writer.WriteVarUShort(Ports[portsIndex]);
            }
            writer.WriteUTF(Token ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            Address = reader.ReadUTF();
            var portsCount = reader.ReadUShort();
            Ports = new ushort[portsCount];
            for (var portsIndex = 0; portsIndex < portsCount; portsIndex++)
            {
                Ports[portsIndex] = reader.ReadVarUShort();
            }
            Token = reader.ReadUTF();
        }

    }
}
