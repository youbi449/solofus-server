namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class TaxCollectorInformations
    {
        public const short Id  = 4158;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public double UniqueId { get; set; }
        public ushort FirtNameId { get; set; }
        public ushort LastNameId { get; set; }
        public AllianceInformation AllianceIdentity { get; set; }
        public AdditionalTaxCollectorInformation AdditionalInfos { get; set; }
        public short WorldX { get; set; }
        public short WorldY { get; set; }
        public ushort SubAreaId { get; set; }
        public byte State { get; set; }
        public EntityLook Look { get; set; }
        public TaxCollectorComplementaryInformations[] Complements { get; set; }
        public CharacterCharacteristics Characteristics { get; set; }
        public ObjectItem[] Equipments { get; set; }
        public TaxCollectorOrderedSpell[] Spells { get; set; }

        public TaxCollectorInformations(double uniqueId, ushort firtNameId, ushort lastNameId, AdditionalTaxCollectorInformation additionalInfos, short worldX, short worldY, ushort subAreaId, sbyte state, EntityLook look, TaxCollectorComplementaryInformations[] complements)
        {
            this.UniqueId = uniqueId;
            this.FirtNameId = firtNameId;
            this.LastNameId = lastNameId;
            this.AdditionalInfos = additionalInfos;
            this.WorldX = worldX;
            this.WorldY = worldY;
            this.SubAreaId = subAreaId;
            this.State = (byte)state;
            this.Look = look;
            this.Complements = complements;
            this.AllianceIdentity = new AllianceInformation(new SocialEmblem())
            {
                AllianceId = 0,
                AllianceTag = string.Empty,
                AllianceName = string.Empty
            };
            this.Characteristics = new CharacterCharacteristics();
            this.Equipments = new ObjectItem[0];
            this.Spells = new TaxCollectorOrderedSpell[0];
        }

        public TaxCollectorInformations() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(UniqueId);
            writer.WriteVarUShort(FirtNameId);
            writer.WriteVarUShort(LastNameId);
            (AllianceIdentity ?? new AllianceInformation()).Serialize(writer);
            AdditionalInfos.Serialize(writer);
            writer.WriteShort(WorldX);
            writer.WriteShort(WorldY);
            writer.WriteVarUShort(SubAreaId);
            writer.WriteByte(State);
            Look.Serialize(writer);
            writer.WriteShort((short)Complements.Count());
            for (var complementsIndex = 0; complementsIndex < Complements.Count(); complementsIndex++)
            {
                var objectToSend = Complements[complementsIndex];
                writer.WriteShort(objectToSend.TypeId);
                objectToSend.Serialize(writer);
            }
            (Characteristics ?? new CharacterCharacteristics()).Serialize(writer);
            writer.WriteShort((short)(Equipments ?? new ObjectItem[0]).Count());
            for (var equipmentsIndex = 0; equipmentsIndex < (Equipments ?? new ObjectItem[0]).Count(); equipmentsIndex++)
            {
                Equipments[equipmentsIndex].Serialize(writer);
            }
            writer.WriteShort((short)(Spells ?? new TaxCollectorOrderedSpell[0]).Count());
            for (var spellsIndex = 0; spellsIndex < (Spells ?? new TaxCollectorOrderedSpell[0]).Count(); spellsIndex++)
            {
                Spells[spellsIndex].Serialize(writer);
            }
        }

        public virtual void Deserialize(IDataReader reader)
        {
            UniqueId = reader.ReadDouble();
            FirtNameId = reader.ReadVarUShort();
            LastNameId = reader.ReadVarUShort();
            AllianceIdentity = new AllianceInformation();
            AllianceIdentity.Deserialize(reader);
            AdditionalInfos = new AdditionalTaxCollectorInformation();
            AdditionalInfos.Deserialize(reader);
            WorldX = reader.ReadShort();
            WorldY = reader.ReadShort();
            SubAreaId = reader.ReadVarUShort();
            State = reader.ReadByte();
            Look = new EntityLook();
            Look.Deserialize(reader);
            var complementsCount = reader.ReadUShort();
            Complements = new TaxCollectorComplementaryInformations[complementsCount];
            for (var complementsIndex = 0; complementsIndex < complementsCount; complementsIndex++)
            {
                var objectToAdd = ProtocolTypeManager.GetInstance<TaxCollectorComplementaryInformations>(reader.ReadShort());
                objectToAdd.Deserialize(reader);
                Complements[complementsIndex] = objectToAdd;
            }
            Characteristics = new CharacterCharacteristics();
            Characteristics.Deserialize(reader);
            var equipmentsCount = reader.ReadUShort();
            Equipments = new ObjectItem[equipmentsCount];
            for (var equipmentsIndex = 0; equipmentsIndex < equipmentsCount; equipmentsIndex++)
            {
                var objectToAdd = new ObjectItem();
                objectToAdd.Deserialize(reader);
                Equipments[equipmentsIndex] = objectToAdd;
            }
            var spellsCount = reader.ReadUShort();
            Spells = new TaxCollectorOrderedSpell[spellsCount];
            for (var spellsIndex = 0; spellsIndex < spellsCount; spellsIndex++)
            {
                var objectToAdd = new TaxCollectorOrderedSpell();
                objectToAdd.Deserialize(reader);
                Spells[spellsIndex] = objectToAdd;
            }
        }

    }
}
