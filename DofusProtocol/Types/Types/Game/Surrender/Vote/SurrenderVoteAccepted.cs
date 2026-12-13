namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderVoteAccepted : SurrenderVoteResponse
    {
        public new const short Id = 8687;
        public override short TypeId
        {
            get { return Id; }
        }

        public SurrenderVoteAccepted() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
