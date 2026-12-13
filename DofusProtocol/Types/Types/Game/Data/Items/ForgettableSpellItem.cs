namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ForgettableSpellItem : SpellItem
    {
        public new const short Id = 2798;
        public override short TypeId
        {
            get { return Id; }
        }
        public bool Available { get; set; }

        public ForgettableSpellItem(bool available)
        {
            this.Available = available;
        }

        public ForgettableSpellItem() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteBoolean(Available);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Available = reader.ReadBoolean();
        }
    }
}
