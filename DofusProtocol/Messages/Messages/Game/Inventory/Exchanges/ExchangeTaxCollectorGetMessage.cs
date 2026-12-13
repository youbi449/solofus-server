namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeTaxCollectorGetMessage : Message
    {
        public const uint Id = 3970;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string CollectorName { get; set; }
        public short WorldX { get; set; }
        public short WorldY { get; set; }
        public double MapId { get; set; }
        public short SubAreaId { get; set; }
        public string UserName { get; set; }
        public long CallerId { get; set; }
        public string CallerName { get; set; }
        public short Pods { get; set; }
        public ObjectItemGenericQuantity[] ObjectsInfos { get; set; }
        public EntityLook Look { get; set; }

        public ExchangeTaxCollectorGetMessage(string collectorName, short worldX, short worldY, double mapId, short subAreaId, string userName, long callerId, string callerName, short pods, ObjectItemGenericQuantity[] objectsInfos, EntityLook look)
        {
            this.CollectorName = collectorName;
            this.WorldX = worldX;
            this.WorldY = worldY;
            this.MapId = mapId;
            this.SubAreaId = subAreaId;
            this.UserName = userName;
            this.CallerId = callerId;
            this.CallerName = callerName;
            this.Pods = pods;
            this.ObjectsInfos = objectsInfos;
            this.Look = look;
        }

        public ExchangeTaxCollectorGetMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(CollectorName ?? "");
            writer.WriteShort(WorldX);
            writer.WriteShort(WorldY);
            writer.WriteDouble(MapId);
            writer.WriteVarShort(SubAreaId);
            writer.WriteUTF(UserName ?? "");
            writer.WriteVarLong(CallerId);
            writer.WriteUTF(CallerName ?? "");
            writer.WriteVarShort(Pods);
            writer.WriteShort((short)(ObjectsInfos ?? new ObjectItemGenericQuantity[0]).Length);
            foreach (var item in ObjectsInfos ?? new ObjectItemGenericQuantity[0])
            {
                item.Serialize(writer);
            }
            (Look ?? new EntityLook()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            CollectorName = reader.ReadUTF();
            WorldX = reader.ReadShort();
            WorldY = reader.ReadShort();
            MapId = reader.ReadDouble();
            SubAreaId = reader.ReadVarShort();
            UserName = reader.ReadUTF();
            CallerId = reader.ReadVarLong();
            CallerName = reader.ReadUTF();
            Pods = reader.ReadVarShort();
            {
                var count = reader.ReadUShort();
                ObjectsInfos = new ObjectItemGenericQuantity[count];
                for (var i = 0; i < count; i++)
                {
                    ObjectsInfos[i] = new ObjectItemGenericQuantity();
                    ObjectsInfos[i].Deserialize(reader);
                }
            }
            Look = new EntityLook();
            Look.Deserialize(reader);
        }
    }
}
