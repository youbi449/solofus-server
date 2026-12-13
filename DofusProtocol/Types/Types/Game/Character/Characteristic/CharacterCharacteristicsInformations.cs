namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class CharacterCharacteristicsInformations
    {
        public const short Id = 4504;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public ulong Experience { get; set; }
        public ulong ExperienceLevelFloor { get; set; }
        public ulong ExperienceNextLevelFloor { get; set; }
        public ulong ExperienceBonusLimit { get; set; }
        public ulong Kamas { get; set; }
        public ActorExtendedAlignmentInformations AlignmentInfos { get; set; }
        public ushort CriticalHitWeapon { get; set; }
        public CharacterCharacteristic[] Characteristics { get; set; }
        public SpellModifierMessage[] SpellModifiers { get; set; }
        public double ProbationTime { get; set; }

        public CharacterCharacteristicsInformations(
            ulong experience,
            ulong experienceLevelFloor,
            ulong experienceNextLevelFloor,
            ulong experienceBonusLimit,
            ulong kamas,
            ActorExtendedAlignmentInformations alignmentInfos,
            ushort criticalHitWeapon,
            CharacterCharacteristic[] characteristics,
            SpellModifierMessage[] spellModifiers,
            double probationTime)
        {
            Experience = experience;
            ExperienceLevelFloor = experienceLevelFloor;
            ExperienceNextLevelFloor = experienceNextLevelFloor;
            ExperienceBonusLimit = experienceBonusLimit;
            Kamas = kamas;
            AlignmentInfos = alignmentInfos ?? new ActorExtendedAlignmentInformations();
            CriticalHitWeapon = criticalHitWeapon;
            Characteristics = characteristics ?? new CharacterCharacteristic[0];
            SpellModifiers = spellModifiers ?? new SpellModifierMessage[0];
            ProbationTime = probationTime;
        }

        public CharacterCharacteristicsInformations()
        {
            AlignmentInfos = new ActorExtendedAlignmentInformations();
            Characteristics = new CharacterCharacteristic[0];
            SpellModifiers = new SpellModifierMessage[0];
        }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarULong(Experience);
            writer.WriteVarULong(ExperienceLevelFloor);
            writer.WriteVarULong(ExperienceNextLevelFloor);
            writer.WriteVarULong(ExperienceBonusLimit);
            writer.WriteVarULong(Kamas);
            AlignmentInfos.Serialize(writer);
            writer.WriteVarUShort(CriticalHitWeapon);
            var characteristics = Characteristics ?? new CharacterCharacteristic[0];
            writer.WriteShort((short)characteristics.Length);
            for (var i = 0; i < characteristics.Length; i++)
            {
                var item = characteristics[i];
                writer.WriteShort(item.TypeId);
                item.Serialize(writer);
            }
            var spellModifiers = SpellModifiers ?? new SpellModifierMessage[0];
            writer.WriteShort((short)spellModifiers.Length);
            for (var i = 0; i < spellModifiers.Length; i++)
            {
                spellModifiers[i].Serialize(writer);
            }
            writer.WriteDouble(ProbationTime);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Experience = reader.ReadVarULong();
            ExperienceLevelFloor = reader.ReadVarULong();
            ExperienceNextLevelFloor = reader.ReadVarULong();
            ExperienceBonusLimit = reader.ReadVarULong();
            Kamas = reader.ReadVarULong();
            AlignmentInfos = new ActorExtendedAlignmentInformations();
            AlignmentInfos.Deserialize(reader);
            CriticalHitWeapon = reader.ReadVarUShort();
            var characteristicsCount = reader.ReadUShort();
            Characteristics = new CharacterCharacteristic[characteristicsCount];
            for (var i = 0; i < characteristicsCount; i++)
            {
                var objectToAdd = ProtocolTypeManager.GetInstance<CharacterCharacteristic>(reader.ReadShort());
                objectToAdd.Deserialize(reader);
                Characteristics[i] = objectToAdd;
            }
            var spellModifiersCount = reader.ReadUShort();
            SpellModifiers = new SpellModifierMessage[spellModifiersCount];
            for (var i = 0; i < spellModifiersCount; i++)
            {
                var objectToAdd = new SpellModifierMessage();
                objectToAdd.Deserialize(reader);
                SpellModifiers[i] = objectToAdd;
            }
            ProbationTime = reader.ReadDouble();
        }
    }
}
