namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PartyInvitationRequestMessage : Message
    {
        public const uint Id = 7920;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AbstractPlayerSearchInformation Target { get; set; }

        public string Name
        {
            get { return Target != null ? Target.GetSearchName() : null; }
            set { Target = AbstractPlayerSearchInformation.FromName(value); }
        }

        public PartyInvitationRequestMessage(AbstractPlayerSearchInformation target)
        {
            this.Target = target;
        }

        public PartyInvitationRequestMessage(string name)
        {
            this.Target = AbstractPlayerSearchInformation.FromName(name);
        }

        public PartyInvitationRequestMessage() { }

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
