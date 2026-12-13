namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class TreasureHuntStepFight : TreasureHuntStep
    {
        public new const short Id = 9719;
        public override short TypeId
        {
            get { return Id; }
        }


        public TreasureHuntStepFight() { }

        public override void Serialize(IDataWriter writer)
        {
        }

        public override void Deserialize(IDataReader reader)
        {
        }

    }
}
