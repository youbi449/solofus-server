namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SubareaRewardRateMessage : Message
    {
        public const uint Id = 1678;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short SubAreaRate { get; set; }

        public SubareaRewardRateMessage(short subAreaRate)
        {
            this.SubAreaRate = subAreaRate;
        }

        public SubareaRewardRateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarShort(SubAreaRate);
        }

        public override void Deserialize(IDataReader reader)
        {
            SubAreaRate = reader.ReadVarShort();
        }
    }
}
