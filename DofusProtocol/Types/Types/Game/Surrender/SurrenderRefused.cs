namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderRefused : SurrenderResponse
    {
        public new const short Id = 8906;
        public override short TypeId
        {
            get { return Id; }
        }

        public SurrenderRefused() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
