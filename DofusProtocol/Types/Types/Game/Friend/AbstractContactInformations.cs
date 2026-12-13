namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AbstractContactInformations
    {
        public const short Id  = 8841;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public int AccountId { get; set; }
        public AccountTagInformation AccountTag { get; set; }
        public string AccountName
        {
            get { return AccountTag != null ? AccountTag.Nickname : null; }
            set
            {
                if (AccountTag == null)
                    AccountTag = new AccountTagInformation("", "");
                AccountTag.Nickname = value ?? "";
                if (AccountTag.TagNumber == null)
                    AccountTag.TagNumber = "";
            }
        }

        public AbstractContactInformations(int accountId, string accountName)
        {
            this.AccountId = accountId;
            this.AccountName = accountName;
        }

        public AbstractContactInformations() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteInt(AccountId);
            var tag = AccountTag ?? new AccountTagInformation("", "");
            tag.Serialize(writer);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            AccountId = reader.ReadInt();
            AccountTag = new AccountTagInformation();
            AccountTag.Deserialize(reader);
        }

    }
}
