namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class BreachInvitationRequestMessage : Message
    {
        public const uint Id = 4414;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ulong[] Guests { get; set; }

        public BreachInvitationRequestMessage(ulong guest)
        {
            this.Guests = new[] { guest };
        }

        public BreachInvitationRequestMessage(ulong[] guests)
        {
            this.Guests = guests;
        }

        public BreachInvitationRequestMessage() { }

        public ulong Guest
        {
            get { return Guests != null && Guests.Length > 0 ? Guests[0] : 0; }
            set { Guests = new[] { value }; }
        }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)Guests.Count());
            for (var guestsIndex = 0; guestsIndex < Guests.Count(); guestsIndex++)
            {
                writer.WriteVarULong(Guests[guestsIndex]);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            var guestsCount = reader.ReadUShort();
            Guests = new ulong[guestsCount];
            for (var guestsIndex = 0; guestsIndex < guestsCount; guestsIndex++)
            {
                Guests[guestsIndex] = reader.ReadVarULong();
            }
        }

    }
}
