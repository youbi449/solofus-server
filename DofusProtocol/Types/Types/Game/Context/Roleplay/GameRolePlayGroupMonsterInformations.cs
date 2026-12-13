namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameRolePlayGroupMonsterInformations : GameRolePlayActorInformations
    {
        public new const short Id = 7360;
        public override short TypeId
        {
            get { return Id; }
        }
        public bool KeyRingBonus { get; set; }
        public bool HasHardcoreDrop { get; set; }
        public bool HasAVARewardToken { get; set; }
        public GroupMonsterStaticInformations StaticInfos { get; set; }
        public sbyte LootShare { get; set; }
        public sbyte AlignmentSide { get; set; }

        public GameRolePlayGroupMonsterInformations(double contextualId, EntityLook look, EntityDispositionInformations disposition, bool keyRingBonus, bool hasHardcoreDrop, bool hasAVARewardToken, GroupMonsterStaticInformations staticInfos, sbyte lootShare, sbyte alignmentSide)
        {
            this.ContextualId = contextualId;
            this.Look = look;
            this.Disposition = disposition;
            this.KeyRingBonus = keyRingBonus;
            this.HasHardcoreDrop = hasHardcoreDrop;
            this.HasAVARewardToken = hasAVARewardToken;
            this.StaticInfos = staticInfos;
            this.LootShare = lootShare;
            this.AlignmentSide = alignmentSide;
        }

        public GameRolePlayGroupMonsterInformations() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort(StaticInfos.TypeId);
            StaticInfos.Serialize(writer);
            writer.WriteSByte(LootShare);
            writer.WriteSByte(AlignmentSide);
            writer.WriteBoolean(HasHardcoreDrop);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            StaticInfos = ProtocolTypeManager.GetInstance<GroupMonsterStaticInformations>(reader.ReadShort());
            StaticInfos.Deserialize(reader);
            LootShare = reader.ReadSByte();
            AlignmentSide = reader.ReadSByte();
            HasHardcoreDrop = reader.ReadBoolean();
        }

    }
}
