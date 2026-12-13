namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class IgnoredDeleteResultMessage : Message
    {
        public const uint Id = 2365;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Success { get; set; }
        public bool Session { get; set; }
        public AccountTagInformation Tag { get; set; }
        public string Name
        {
            get { return Tag != null ? Tag.Nickname : null; }
            set { Tag = new AccountTagInformation(value ?? "", ""); }
        }

        public IgnoredDeleteResultMessage(bool success, bool session, string name)
        {
            this.Success = success;
            this.Session = session;
            this.Name = name;
        }

        public IgnoredDeleteResultMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            var flag = new byte();
            flag = BooleanByteWrapper.SetFlag(flag, 0, Success);
            flag = BooleanByteWrapper.SetFlag(flag, 1, Session);
            writer.WriteByte(flag);
            var tag = Tag ?? new AccountTagInformation("", "");
            tag.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            var flag = reader.ReadByte();
            Success = BooleanByteWrapper.GetFlag(flag, 0);
            Session = BooleanByteWrapper.GetFlag(flag, 1);
            Tag = new AccountTagInformation();
            Tag.Deserialize(reader);
        }

    }
}
