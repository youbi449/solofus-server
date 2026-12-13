namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildMemberStopWarnOnConnectionMessage : Message
    {
        public const uint Id = 8625;
        public override uint MessageId
        {
            get { return Id; }
        }

        public GuildMemberStopWarnOnConnectionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
