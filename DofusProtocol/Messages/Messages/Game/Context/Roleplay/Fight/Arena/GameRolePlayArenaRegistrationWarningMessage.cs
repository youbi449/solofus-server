namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameRolePlayArenaRegistrationWarningMessage : Message
    {
        public const uint Id = 8542;
        public override uint MessageId
        {
            get { return Id; }
        }
        public int BattleMode { get; set; }

        public GameRolePlayArenaRegistrationWarningMessage(int battleMode)
        {
            this.BattleMode = battleMode;
        }

        public GameRolePlayArenaRegistrationWarningMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteInt(BattleMode);
        }

        public override void Deserialize(IDataReader reader)
        {
            BattleMode = reader.ReadInt();
        }
    }
}
