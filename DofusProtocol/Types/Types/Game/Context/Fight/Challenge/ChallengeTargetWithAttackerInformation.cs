namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeTargetWithAttackerInformation : ChallengeTargetInformation
    {
        public new const short Id = 540;
        public override short TypeId
        {
            get { return Id; }
        }
        public double[] AttackersIds { get; set; }

        public ChallengeTargetWithAttackerInformation(double[] attackersIds)
        {
            this.AttackersIds = attackersIds;
        }

        public ChallengeTargetWithAttackerInformation() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort((short)(AttackersIds ?? new double[0]).Length);
            foreach (var item in AttackersIds ?? new double[0])
            {
                writer.WriteDouble(item);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            {
                var count = reader.ReadUShort();
                AttackersIds = new double[count];
                for (var i = 0; i < count; i++)
                {
                    AttackersIds[i] = reader.ReadDouble();
                }
            }
        }
    }
}
