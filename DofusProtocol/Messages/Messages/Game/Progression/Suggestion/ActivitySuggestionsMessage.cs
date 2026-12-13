namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ActivitySuggestionsMessage : Message
    {
        public const uint Id = 5717;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short[] LockedActivitiesIds { get; set; }
        public short[] UnlockedActivitiesIds { get; set; }

        public ActivitySuggestionsMessage(short[] lockedActivitiesIds, short[] unlockedActivitiesIds)
        {
            this.LockedActivitiesIds = lockedActivitiesIds;
            this.UnlockedActivitiesIds = unlockedActivitiesIds;
        }

        public ActivitySuggestionsMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(LockedActivitiesIds ?? new short[0]).Length);
            foreach (var item in LockedActivitiesIds ?? new short[0])
            {
                writer.WriteVarShort(item);
            }
            writer.WriteShort((short)(UnlockedActivitiesIds ?? new short[0]).Length);
            foreach (var item in UnlockedActivitiesIds ?? new short[0])
            {
                writer.WriteVarShort(item);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                LockedActivitiesIds = new short[count];
                for (var i = 0; i < count; i++)
                {
                    LockedActivitiesIds[i] = reader.ReadVarShort();
                }
            }
            {
                var count = reader.ReadUShort();
                UnlockedActivitiesIds = new short[count];
                for (var i = 0; i < count; i++)
                {
                    UnlockedActivitiesIds[i] = reader.ReadVarShort();
                }
            }
        }
    }
}
