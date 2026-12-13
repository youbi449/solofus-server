namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class MoveTaxCollectorPresetSpellMessage : Message
    {
        public const uint Id = 6548;
        public override uint MessageId
        {
            get { return Id; }
        }
        public Uuid PresetId { get; set; }
        public byte MovedFrom { get; set; }
        public byte MovedTo { get; set; }

        public MoveTaxCollectorPresetSpellMessage(Uuid presetId, byte movedFrom, byte movedTo)
        {
            this.PresetId = presetId;
            this.MovedFrom = movedFrom;
            this.MovedTo = movedTo;
        }

        public MoveTaxCollectorPresetSpellMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (PresetId ?? new Uuid()).Serialize(writer);
            writer.WriteByte(MovedFrom);
            writer.WriteByte(MovedTo);
        }

        public override void Deserialize(IDataReader reader)
        {
            PresetId = new Uuid();
            PresetId.Deserialize(reader);
            MovedFrom = reader.ReadByte();
            MovedTo = reader.ReadByte();
        }
    }
}
