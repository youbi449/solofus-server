namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class BasicWhoIsNoMatchMessage : Message
    {
        public const uint Id = 4629;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AbstractPlayerSearchInformation Target { get; set; }
        public string Search
        {
            get { return Target != null ? Target.GetSearchName() : null; }
        }

        public BasicWhoIsNoMatchMessage(AbstractPlayerSearchInformation target)
        {
            this.Target = target;
        }

        public BasicWhoIsNoMatchMessage(string search)
        {
            this.Target = AbstractPlayerSearchInformation.FromName(search);
        }

        public BasicWhoIsNoMatchMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            var target = Target ?? new AbstractPlayerSearchInformation();
            writer.WriteShort(target.TypeId);
            target.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Target = AbstractPlayerSearchInformation.ReadPolymorphic(reader);
        }

    }
}
