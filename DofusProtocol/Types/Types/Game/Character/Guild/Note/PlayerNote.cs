namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class PlayerNote
    {
        public const short Id = 3703;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public string Content { get; set; }
        public double LastEditDate { get; set; }

        public PlayerNote(string content, double lastEditDate)
        {
            this.Content = content;
            this.LastEditDate = lastEditDate;
        }

        public PlayerNote() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(Content ?? "");
            writer.WriteDouble(LastEditDate);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Content = reader.ReadUTF();
            LastEditDate = reader.ReadDouble();
        }
    }
}
