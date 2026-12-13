namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ActivitySuggestionsRequestMessage : Message
    {
        public const uint Id = 5447;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short MinLevel { get; set; }
        public short MaxLevel { get; set; }
        public short AreaId { get; set; }
        public short ActivityCategoryId { get; set; }
        public short NbCards { get; set; }

        public ActivitySuggestionsRequestMessage(short minLevel, short maxLevel, short areaId, short activityCategoryId, short nbCards)
        {
            this.MinLevel = minLevel;
            this.MaxLevel = maxLevel;
            this.AreaId = areaId;
            this.ActivityCategoryId = activityCategoryId;
            this.NbCards = nbCards;
        }

        public ActivitySuggestionsRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarShort(MinLevel);
            writer.WriteVarShort(MaxLevel);
            writer.WriteVarShort(AreaId);
            writer.WriteVarShort(ActivityCategoryId);
            writer.WriteShort(NbCards);
        }

        public override void Deserialize(IDataReader reader)
        {
            MinLevel = reader.ReadVarShort();
            MaxLevel = reader.ReadVarShort();
            AreaId = reader.ReadVarShort();
            ActivityCategoryId = reader.ReadVarShort();
            NbCards = reader.ReadShort();
        }
    }
}
