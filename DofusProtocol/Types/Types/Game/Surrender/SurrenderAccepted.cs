namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class SurrenderAccepted : SurrenderResponse
    {
        public new const short Id = 8859;
        public override short TypeId
        {
            get { return Id; }
        }

        public SurrenderAccepted() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }
    }
}
