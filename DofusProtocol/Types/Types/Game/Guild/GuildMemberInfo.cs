namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildMemberInfo : SocialMember
    {
        public new const short Id = 4949;
        public override short TypeId
        {
            get { return Id; }
        }
        public long GivenExperience { get; set; }
        public byte ExperienceGivenPercent { get; set; }
        public byte AlignmentSide { get; set; }
        public short MoodSmileyId { get; set; }
        public int AchievementPoints { get; set; }
        public bool HavenBagShared { get; set; }
        public PlayerNote Note { get; set; }

        public GuildMemberInfo(long givenExperience, byte experienceGivenPercent, byte alignmentSide, short moodSmileyId, int achievementPoints, bool havenBagShared, PlayerNote note)
        {
            this.GivenExperience = givenExperience;
            this.ExperienceGivenPercent = experienceGivenPercent;
            this.AlignmentSide = alignmentSide;
            this.MoodSmileyId = moodSmileyId;
            this.AchievementPoints = achievementPoints;
            this.HavenBagShared = havenBagShared;
            this.Note = note;
        }

        public GuildMemberInfo() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarLong(GivenExperience);
            writer.WriteByte(ExperienceGivenPercent);
            writer.WriteByte(AlignmentSide);
            writer.WriteVarShort(MoodSmileyId);
            writer.WriteInt(AchievementPoints);
            writer.WriteBoolean(HavenBagShared);
            (Note ?? new PlayerNote()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            GivenExperience = reader.ReadVarLong();
            ExperienceGivenPercent = reader.ReadByte();
            AlignmentSide = reader.ReadByte();
            MoodSmileyId = reader.ReadVarShort();
            AchievementPoints = reader.ReadInt();
            HavenBagShared = reader.ReadBoolean();
            Note = new PlayerNote();
            Note.Deserialize(reader);
        }
    }
}
