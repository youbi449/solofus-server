namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameActionItemConsumedMessage : Message
    {
        public const uint Id = 5525;
        public override uint MessageId
        {
            get { return Id; }
        }
        public bool Success { get; set; }
        public int ActionId { get; set; }
        public bool AutomaticAction { get; set; }

        public GameActionItemConsumedMessage(bool success, int actionId, bool automaticAction)
        {
            this.Success = success;
            this.ActionId = actionId;
            this.AutomaticAction = automaticAction;
        }

        public GameActionItemConsumedMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            byte box0 = 0;
            box0 = BooleanByteWrapper.SetFlag(box0, 0, Success);
            box0 = BooleanByteWrapper.SetFlag(box0, 1, AutomaticAction);
            writer.WriteByte(box0);
            writer.WriteInt(ActionId);
        }

        public override void Deserialize(IDataReader reader)
        {
            var box0 = reader.ReadByte();
            Success = BooleanByteWrapper.GetFlag(box0, 0);
            AutomaticAction = BooleanByteWrapper.GetFlag(box0, 1);
            ActionId = reader.ReadInt();
        }
    }
}
