namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class BasicWhoIsRequestMessage : Message
    {
        public const uint Id = 6759;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Verbose { get; set; }
        public AbstractPlayerSearchInformation Target { get; set; }
        public string Search
        {
            get { return Target != null ? Target.GetSearchName() : null; }
        }

        public BasicWhoIsRequestMessage(bool verbose, AbstractPlayerSearchInformation target)
        {
            this.Verbose = verbose;
            this.Target = target;
        }

        public BasicWhoIsRequestMessage(bool verbose, string search)
        {
            this.Verbose = verbose;
            this.Target = AbstractPlayerSearchInformation.FromName(search);
        }

        public BasicWhoIsRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Verbose);
            var target = Target ?? new AbstractPlayerSearchInformation();
            writer.WriteShort(target.TypeId);
            target.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Verbose = reader.ReadBoolean();
            Target = AbstractPlayerSearchInformation.ReadPolymorphic(reader);
        }

    }
}
