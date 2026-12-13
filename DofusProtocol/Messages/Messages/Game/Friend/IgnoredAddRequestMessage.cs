namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class IgnoredAddRequestMessage : Message
    {
        public const uint Id = 5112;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AbstractPlayerSearchInformation Target { get; set; }
        public bool Session { get; set; }
        public string Name
        {
            get { return Target != null ? Target.GetSearchName() : null; }
        }

        public IgnoredAddRequestMessage(AbstractPlayerSearchInformation target, bool session)
        {
            this.Target = target;
            this.Session = session;
        }

        public IgnoredAddRequestMessage(string name, bool session)
        {
            this.Target = AbstractPlayerSearchInformation.FromName(name);
            this.Session = session;
        }

        public IgnoredAddRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            var target = Target ?? new AbstractPlayerSearchInformation();
            writer.WriteShort(target.TypeId);
            target.Serialize(writer);
            writer.WriteBoolean(Session);
        }

        public override void Deserialize(IDataReader reader)
        {
            Target = AbstractPlayerSearchInformation.ReadPolymorphic(reader);
            Session = reader.ReadBoolean();
        }

    }
}
