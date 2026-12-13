namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderRefusedBeforeVote : SurrenderRefused
    {
        public new const short Id = 2726;
        public override short TypeId
        {
            get { return Id; }
        }

        public SurrenderRefusedBeforeVote() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
