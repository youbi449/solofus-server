namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameActionItem
    {
        public const short Id = 7527;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public int Uid { get; set; }
        public string Title { get; set; }
        public string Text { get; set; }
        public string DescUrl { get; set; }
        public string PictureUrl { get; set; }
        public ObjectItemInformationWithQuantity[] Items { get; set; }

        public GameActionItem(int uid, string title, string text, string descUrl, string pictureUrl, ObjectItemInformationWithQuantity[] items)
        {
            this.Uid = uid;
            this.Title = title;
            this.Text = text;
            this.DescUrl = descUrl;
            this.PictureUrl = pictureUrl;
            this.Items = items;
        }

        public GameActionItem() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteInt(Uid);
            writer.WriteUTF(Title ?? "");
            writer.WriteUTF(Text ?? "");
            writer.WriteUTF(DescUrl ?? "");
            writer.WriteUTF(PictureUrl ?? "");
            writer.WriteShort((short)(Items ?? new ObjectItemInformationWithQuantity[0]).Length);
            foreach (var item in Items ?? new ObjectItemInformationWithQuantity[0])
            {
                item.Serialize(writer);
            }
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Uid = reader.ReadInt();
            Title = reader.ReadUTF();
            Text = reader.ReadUTF();
            DescUrl = reader.ReadUTF();
            PictureUrl = reader.ReadUTF();
            {
                var count = reader.ReadUShort();
                Items = new ObjectItemInformationWithQuantity[count];
                for (var i = 0; i < count; i++)
                {
                    Items[i] = new ObjectItemInformationWithQuantity();
                    Items[i].Deserialize(reader);
                }
            }
        }
    }
}
