namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class FriendDeleteResultMessage : Message
    {
        public const uint Id = 4930;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Success { get; set; }
        public AccountTagInformation Tag { get; set; }
        public string Name
        {
            get { return Tag != null ? Tag.Nickname : null; }
            set { Tag = new AccountTagInformation(value ?? "", ""); }
        }

        public FriendDeleteResultMessage(bool success, string name)
        {
            this.Success = success;
            this.Name = name;
        }

        public FriendDeleteResultMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteBoolean(Success);
            var tag = Tag ?? new AccountTagInformation("", "");
            tag.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Success = reader.ReadBoolean();
            Tag = new AccountTagInformation();
            Tag.Deserialize(reader);
        }

    }
}
