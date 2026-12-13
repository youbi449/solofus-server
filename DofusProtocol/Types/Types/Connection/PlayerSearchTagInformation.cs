namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class PlayerSearchTagInformation : AbstractPlayerSearchInformation
    {
        public new const short Id = 3389;
        public override short TypeId
        {
            get { return Id; }
        }
        public AccountTagInformation Tag { get; set; }

        public PlayerSearchTagInformation(AccountTagInformation tag)
        {
            Tag = tag ?? new AccountTagInformation("", "");
        }

        public PlayerSearchTagInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            (Tag ?? new AccountTagInformation()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Tag = new AccountTagInformation();
            Tag.Deserialize(reader);
        }

        public override string GetSearchName()
        {
            return Tag != null ? Tag.Nickname : null;
        }
    }
}
