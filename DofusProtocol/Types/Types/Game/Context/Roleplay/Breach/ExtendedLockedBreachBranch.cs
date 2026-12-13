namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExtendedLockedBreachBranch : ExtendedBreachBranch
    {
        public new const short Id = 4080;
        public override short TypeId
        {
            get { return Id; }
        }
        public int UnlockPrice { get; set; }

        public ExtendedLockedBreachBranch(int unlockPrice)
        {
            this.UnlockPrice = unlockPrice;
        }

        public ExtendedLockedBreachBranch() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarInt(UnlockPrice);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            UnlockPrice = reader.ReadVarInt();
        }
    }
}
