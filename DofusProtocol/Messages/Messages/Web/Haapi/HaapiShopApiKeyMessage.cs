namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class HaapiShopApiKeyMessage : Message
    {
        public const uint Id = 1934;
        public override uint MessageId
        {
            get { return Id; }
        }
        public string Token { get; set; }

        public HaapiShopApiKeyMessage(string token)
        {
            this.Token = token;
        }

        public HaapiShopApiKeyMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteUTF(Token ?? "");
        }

        public override void Deserialize(IDataReader reader)
        {
            Token = reader.ReadUTF();
        }
    }
}
