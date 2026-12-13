namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AccountSubscriptionElapsedDurationMessage : Message
    {
        public const uint Id = 5336;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double SubscriptionElapsedDuration { get; set; }

        public AccountSubscriptionElapsedDurationMessage(double subscriptionElapsedDuration)
        {
            this.SubscriptionElapsedDuration = subscriptionElapsedDuration;
        }

        public AccountSubscriptionElapsedDurationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(SubscriptionElapsedDuration);
        }

        public override void Deserialize(IDataReader reader)
        {
            SubscriptionElapsedDuration = reader.ReadDouble();
        }
    }
}
