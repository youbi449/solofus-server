namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildMemberStartWarnOnConnectionMessage : Message
    {
        public const uint Id = 6143;
        public override uint MessageId
        {
            get { return Id; }
        }

        public GuildMemberStartWarnOnConnectionMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
