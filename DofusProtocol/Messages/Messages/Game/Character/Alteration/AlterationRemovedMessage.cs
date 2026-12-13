namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AlterationRemovedMessage : Message
    {
        public const uint Id = 9284;
        public override uint MessageId
        {
            get { return Id; }
        }
        public AlterationInfo Alteration { get; set; }

        public AlterationRemovedMessage(AlterationInfo alteration)
        {
            this.Alteration = alteration;
        }

        public AlterationRemovedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (Alteration ?? new AlterationInfo()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Alteration = new AlterationInfo();
            Alteration.Deserialize(reader);
        }
    }
}
