namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ActivityHideRequestMessage : Message
    {
        public const uint Id = 5903;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short ActivityId { get; set; }

        public ActivityHideRequestMessage(short activityId)
        {
            this.ActivityId = activityId;
        }

        public ActivityHideRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarShort(ActivityId);
        }

        public override void Deserialize(IDataReader reader)
        {
            ActivityId = reader.ReadVarShort();
        }
    }
}
