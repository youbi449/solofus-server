namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderVoteRefused : SurrenderVoteResponse
    {
        public new const short Id = 1140;
        public override short TypeId
        {
            get { return Id; }
        }

        public SurrenderVoteRefused() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
