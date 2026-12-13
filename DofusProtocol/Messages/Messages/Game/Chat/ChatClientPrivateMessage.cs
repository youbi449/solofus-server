namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChatClientPrivateMessage : ChatAbstractClientMessage
    {
        public new const uint Id = 7053;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AbstractPlayerSearchInformation Receiver { get; set; }
        public string ReceiverName
        {
            get { return Receiver != null ? Receiver.GetSearchName() : null; }
        }

        public ChatClientPrivateMessage(string content, AbstractPlayerSearchInformation receiver)
        {
            this.Content = content;
            this.Receiver = receiver;
        }

        public ChatClientPrivateMessage(string content, string receiver)
        {
            this.Content = content;
            this.Receiver = AbstractPlayerSearchInformation.FromName(receiver);
        }

        public ChatClientPrivateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            var receiver = Receiver ?? new AbstractPlayerSearchInformation();
            writer.WriteShort(receiver.TypeId);
            receiver.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Receiver = AbstractPlayerSearchInformation.ReadPolymorphic(reader);
        }

    }
}
