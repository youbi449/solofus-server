namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeSetCraftRecipeMessage : Message
    {
        public const uint Id = 3981;
        public override uint MessageId
        {
            get { return Id; }
        }
        public uint ObjectGID { get; set; }

        public ExchangeSetCraftRecipeMessage(uint objectGID)
        {
            this.ObjectGID = objectGID;
        }

        public ExchangeSetCraftRecipeMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(ObjectGID);
        }

        public override void Deserialize(IDataReader reader)
        {
            ObjectGID = reader.ReadVarUInt();
        }

    }
}
