namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ShortcutEmote : Shortcut
    {
        public new const short Id = 1189;
        public override short TypeId
        {
            get { return Id; }
        }
        public ushort EmoteId { get; set; }

        public ShortcutEmote(sbyte slot, ushort emoteId)
        {
            this.Slot = slot;
            this.EmoteId = emoteId;
        }

        public ShortcutEmote() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort((short)EmoteId);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            EmoteId = reader.ReadUShort();
        }

    }
}
