namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildGetChestTabContributionsRequestMessage : Message
    {
        public const uint Id = 5518;
        public override uint MessageId
        {
            get { return Id; }
        }

        public GuildGetChestTabContributionsRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
