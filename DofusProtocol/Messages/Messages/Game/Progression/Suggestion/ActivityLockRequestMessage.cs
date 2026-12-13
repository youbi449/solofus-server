namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ActivityLockRequestMessage : Message
    {
        public const uint Id = 5738;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short ActivityId { get; set; }
        public bool @Lock { get; set; }

        public ActivityLockRequestMessage(short activityId, bool value)
        {
            this.ActivityId = activityId;
            this.@Lock = value;
        }

        public ActivityLockRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarShort(ActivityId);
            writer.WriteBoolean(@Lock);
        }

        public override void Deserialize(IDataReader reader)
        {
            ActivityId = reader.ReadVarShort();
            @Lock = reader.ReadBoolean();
        }
    }
}
