namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameRolePlayArenaFighterStatusMessage : Message
    {
        public const uint Id = 3114;
        public override uint MessageId
        {
            get { return Id; }
        }
        public ushort FightId { get; set; }
        public ulong PlayerId { get; set; }
        public bool Accepted { get; set; }

        public GameRolePlayArenaFighterStatusMessage(ushort fightId, double playerId, bool accepted)
        {
            this.FightId = fightId;
            this.PlayerId = (ulong)playerId;
            this.Accepted = accepted;
        }

        public GameRolePlayArenaFighterStatusMessage(ushort fightId, ulong playerId, bool accepted)
        {
            this.FightId = fightId;
            this.PlayerId = playerId;
            this.Accepted = accepted;
        }

        public GameRolePlayArenaFighterStatusMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUShort(FightId);
            writer.WriteVarULong(PlayerId);
            writer.WriteBoolean(Accepted);
        }

        public override void Deserialize(IDataReader reader)
        {
            FightId = reader.ReadVarUShort();
            PlayerId = reader.ReadVarULong();
            Accepted = reader.ReadBoolean();
        }

    }
}
