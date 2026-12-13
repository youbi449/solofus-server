namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class AbstractPlayerSearchInformation
    {
        public const short Id = 1300;
        public virtual short TypeId
        {
            get { return Id; }
        }

        public AbstractPlayerSearchInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
        }

        public virtual void Deserialize(IDataReader reader)
        {
        }

        public virtual string GetSearchName()
        {
            return null;
        }

        public static AbstractPlayerSearchInformation FromName(string name)
        {
            return new PlayerSearchCharacterNameInformation(name ?? "");
        }

        public static void WritePolymorphic(IDataWriter writer, AbstractPlayerSearchInformation target)
        {
            if (target == null)
                target = new AbstractPlayerSearchInformation();
            writer.WriteShort(target.TypeId);
            target.Serialize(writer);
        }

        public static AbstractPlayerSearchInformation ReadPolymorphic(IDataReader reader)
        {
            var instance = ProtocolTypeManager.GetInstance<AbstractPlayerSearchInformation>(reader.ReadShort());
            instance.Deserialize(reader);
            return instance;
        }
    }
}
