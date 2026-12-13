namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AcquaintanceSearchMessage : Message
    {
        public const uint Id = 1642;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AccountTagInformation Tag { get; set; }

        public string Nickname
        {
            get { return Tag != null ? Tag.Nickname : null; }
            set
            {
                if (Tag == null)
                    Tag = new AccountTagInformation();
                Tag.Nickname = value;
            }
        }

        public AcquaintanceSearchMessage(AccountTagInformation tag)
        {
            this.Tag = tag ?? new AccountTagInformation();
        }

        public AcquaintanceSearchMessage(string nickname)
        {
            this.Tag = new AccountTagInformation(nickname, "");
        }

        public AcquaintanceSearchMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (Tag ?? new AccountTagInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Tag = new AccountTagInformation();
            Tag.Deserialize(reader);
        }

    }
}
