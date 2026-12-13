namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GuildPlayerNoApplicationInformationMessage : GuildPlayerApplicationAbstractMessage
    {
        public new const uint Id = 6961;
        public override uint MessageId
        {
            get { return Id; }
        }

        public GuildPlayerNoApplicationInformationMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
