namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderVoteRefusedAlreadyAsked : SurrenderVoteRefused
    {
        public new const short Id = 8978;
        public override short TypeId
        {
            get { return Id; }
        }

        public SurrenderVoteRefusedAlreadyAsked() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
