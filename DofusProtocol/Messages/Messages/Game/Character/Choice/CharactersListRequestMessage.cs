namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class CharactersListRequestMessage : Message
    {
        // Dofus 2.73 protocol id (was 150 in 2.51)
        public const uint Id = 2412;
        public override uint MessageId
        {
            get { return Id; }
        }

        public CharactersListRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }

    }
}
