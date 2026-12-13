namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AccountTagInformation
    {
        // Dofus 2.73 type (id 3196): nickname UTF + tagNumber UTF
        public const short Id = 3196;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public string Nickname { get; set; }
        public string TagNumber { get; set; }

        public AccountTagInformation(string nickname, string tagNumber)
        {
            this.Nickname = nickname;
            this.TagNumber = tagNumber;
        }

        public AccountTagInformation() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(Nickname ?? "");
            writer.WriteUTF(TagNumber ?? "");
        }

        public virtual void Deserialize(IDataReader reader)
        {
            Nickname = reader.ReadUTF();
            TagNumber = reader.ReadUTF();
        }

    }
}
