namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeOfflineSoldItemsMessage : Message
    {
        public const uint Id = 2524;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ObjectItemQuantityPriceDateEffects[] BidHouseItems { get; set; }

        public ExchangeOfflineSoldItemsMessage(ObjectItemQuantityPriceDateEffects[] bidHouseItems)
        {
            this.BidHouseItems = bidHouseItems ?? new ObjectItemQuantityPriceDateEffects[0];
        }

        public ExchangeOfflineSoldItemsMessage()
        {
            this.BidHouseItems = new ObjectItemQuantityPriceDateEffects[0];
        }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)BidHouseItems.Count());
            for (var i = 0; i < BidHouseItems.Count(); i++)
            {
                BidHouseItems[i].Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            var count = reader.ReadUShort();
            BidHouseItems = new ObjectItemQuantityPriceDateEffects[count];
            for (var i = 0; i < count; i++)
            {
                var item = new ObjectItemQuantityPriceDateEffects();
                item.Deserialize(reader);
                BidHouseItems[i] = item;
            }
        }
    }
}
