namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.Core.IO;

    [Serializable]
    public class ObjectEffects
    {
        public const short Id = 6602;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public ObjectEffect[] Effects { get; set; }

        public ObjectEffects(ObjectEffect[] effects)
        {
            this.Effects = effects ?? new ObjectEffect[0];
        }

        public ObjectEffects()
        {
            this.Effects = new ObjectEffect[0];
        }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)Effects.Count());
            for (var i = 0; i < Effects.Count(); i++)
            {
                writer.WriteShort(Effects[i].TypeId);
                Effects[i].Serialize(writer);
            }
        }

        public virtual void Deserialize(IDataReader reader)
        {
            var count = reader.ReadUShort();
            Effects = new ObjectEffect[count];
            for (var i = 0; i < count; i++)
            {
                var item = ProtocolTypeManager.GetInstance<ObjectEffect>(reader.ReadShort());
                item.Deserialize(reader);
                Effects[i] = item;
            }
        }
    }
}
