namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class FriendJoinRequestMessage : Message
    {
        public const uint Id = 5530;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AbstractPlayerSearchInformation Target { get; set; }
        public string Name
        {
            get { return Target != null ? Target.GetSearchName() : null; }
        }

        public FriendJoinRequestMessage(AbstractPlayerSearchInformation target)
        {
            this.Target = target;
        }

        public FriendJoinRequestMessage(string name)
        {
            this.Target = AbstractPlayerSearchInformation.FromName(name);
        }

        public FriendJoinRequestMessage() { }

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
