namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderStateMessage : Message
    {
        public const uint Id = 6944;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool CanSurrender { get; set; }
        public bool PermitVote { get; set; }

        public SurrenderStateMessage(bool canSurrender, bool permitVote)
        {
            this.CanSurrender = canSurrender;
            this.PermitVote = permitVote;
        }

        public SurrenderStateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            byte box0 = 0;
            box0 = BooleanByteWrapper.SetFlag(box0, 0, CanSurrender);
            box0 = BooleanByteWrapper.SetFlag(box0, 1, PermitVote);
            writer.WriteByte(box0);
        }

        public override void Deserialize(IDataReader reader)
        {
            var box0 = reader.ReadByte();
            CanSurrender = BooleanByteWrapper.GetFlag(box0, 0);
            PermitVote = BooleanByteWrapper.GetFlag(box0, 1);
        }
    }
}
