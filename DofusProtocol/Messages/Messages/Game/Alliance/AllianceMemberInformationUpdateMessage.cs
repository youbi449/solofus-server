namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceMemberInformationUpdateMessage : Message
    {
        public const uint Id = 3877;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AllianceMemberInfo Member { get; set; }

        public AllianceMemberInformationUpdateMessage(AllianceMemberInfo member)
        {
            this.Member = member;
        }

        public AllianceMemberInformationUpdateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (Member ?? new AllianceMemberInfo()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Member = new AllianceMemberInfo();
            Member.Deserialize(reader);
        }
    }
}
