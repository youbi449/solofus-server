namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildRecruitmentInvalidateMessage : Message
    {
        public const uint Id = 5184;
        public override uint MessageId
        {
            get { return Id; }
        }

        public GuildRecruitmentInvalidateMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
