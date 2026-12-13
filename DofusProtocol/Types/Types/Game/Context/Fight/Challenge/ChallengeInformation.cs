namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.Core.IO;

    [Serializable]
    public class ChallengeInformation
    {
        public const short Id = 1494;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public uint ChallengeId { get; set; }
        public ChallengeTargetInformation[] TargetsList { get; set; }
        public uint DropBonus { get; set; }
        public uint XpBonus { get; set; }
        public byte State { get; set; }

        public ChallengeInformation(uint challengeId, ChallengeTargetInformation[] targetsList, uint dropBonus, uint xpBonus, byte state)
        {
            this.ChallengeId = challengeId;
            this.TargetsList = targetsList ?? new ChallengeTargetInformation[0];
            this.DropBonus = dropBonus;
            this.XpBonus = xpBonus;
            this.State = state;
        }

        public ChallengeInformation()
        {
            TargetsList = new ChallengeTargetInformation[0];
        }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteVarUInt(ChallengeId);
            writer.WriteShort((short)TargetsList.Count());
            for (var i = 0; i < TargetsList.Count(); i++)
            {
                var objectToSend = TargetsList[i];
                writer.WriteShort(objectToSend.TypeId);
                objectToSend.Serialize(writer);
            }
            writer.WriteVarUInt(DropBonus);
            writer.WriteVarUInt(XpBonus);
            writer.WriteByte(State);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ChallengeId = reader.ReadVarUInt();
            var count = reader.ReadUShort();
            TargetsList = new ChallengeTargetInformation[count];
            for (var i = 0; i < count; i++)
            {
                var objectToAdd = ProtocolTypeManager.GetInstance<ChallengeTargetInformation>(reader.ReadShort());
                objectToAdd.Deserialize(reader);
                TargetsList[i] = objectToAdd;
            }
            DropBonus = reader.ReadVarUInt();
            XpBonus = reader.ReadVarUInt();
            State = reader.ReadByte();
        }
    }
}
