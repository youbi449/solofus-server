namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.Core.IO;

    [Serializable]
    public class BidExchangerObjectInfo
    {
        public const short Id  = 2811;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public uint ObjectUID { get; set; }
        public uint ObjectGID { get; set; }
        public int ObjectType { get; set; }
        public ObjectEffect[] Effects { get; set; }
        public ulong[] Prices { get; set; }

        public BidExchangerObjectInfo(uint objectUID, uint objectGID, int objectType, ObjectEffect[] effects, ulong[] prices)
        {
            this.ObjectUID = objectUID;
            this.ObjectGID = objectGID;
            this.ObjectType = objectType;
            this.Effects = effects ?? new ObjectEffect[0];
            this.Prices = prices ?? new ulong[0];
        }

        public BidExchangerObjectInfo()
        {
            Effects = new ObjectEffect[0];
            Prices = new ulong[0];
        }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(ObjectUID);
            writer.WriteVarUInt(ObjectGID);
            writer.WriteInt(ObjectType);
            writer.WriteShort((short)Effects.Count());
            for (var effectsIndex = 0; effectsIndex < Effects.Count(); effectsIndex++)
            {
                var objectToSend = Effects[effectsIndex];
                writer.WriteShort(objectToSend.TypeId);
                objectToSend.Serialize(writer);
            }
            writer.WriteShort((short)Prices.Count());
            for (var pricesIndex = 0; pricesIndex < Prices.Count(); pricesIndex++)
            {
                writer.WriteVarULong(Prices[pricesIndex]);
            }
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ObjectUID = reader.ReadVarUInt();
            ObjectGID = reader.ReadVarUInt();
            ObjectType = reader.ReadInt();
            var effectsCount = reader.ReadUShort();
            Effects = new ObjectEffect[effectsCount];
            for (var effectsIndex = 0; effectsIndex < effectsCount; effectsIndex++)
            {
                var objectToAdd = ProtocolTypeManager.GetInstance<ObjectEffect>(reader.ReadShort());
                objectToAdd.Deserialize(reader);
                Effects[effectsIndex] = objectToAdd;
            }
            var pricesCount = reader.ReadUShort();
            Prices = new ulong[pricesCount];
            for (var pricesIndex = 0; pricesIndex < pricesCount; pricesIndex++)
            {
                Prices[pricesIndex] = reader.ReadVarULong();
            }
        }

    }
}
