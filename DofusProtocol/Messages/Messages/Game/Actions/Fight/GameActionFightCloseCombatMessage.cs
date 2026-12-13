namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameActionFightCloseCombatMessage : AbstractGameActionFightTargetedAbilityMessage
    {
        public new const uint Id = 2405;
        public override uint MessageId
        {
            get { return Id; }
        }
        public uint WeaponGenericId { get; set; }

        public GameActionFightCloseCombatMessage(ushort actionId, double sourceId, bool silentCast, bool verboseCast, double targetId, short destinationCellId, sbyte critical, uint weaponGenericId)
        {
            this.ActionId = actionId;
            this.SourceId = sourceId;
            this.SilentCast = silentCast;
            this.VerboseCast = verboseCast;
            this.TargetId = targetId;
            this.DestinationCellId = destinationCellId;
            this.Critical = critical;
            this.WeaponGenericId = weaponGenericId;
        }

        public GameActionFightCloseCombatMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteVarUInt(WeaponGenericId);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            WeaponGenericId = reader.ReadVarUInt();
        }

    }
}
