namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameActionItemAddMessage : Message
    {
        public const uint Id = 8509;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GameActionItem NewAction { get; set; }

        public GameActionItemAddMessage(GameActionItem newAction)
        {
            this.NewAction = newAction;
        }

        public GameActionItemAddMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            (NewAction ?? new GameActionItem()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            NewAction = new GameActionItem();
            NewAction.Deserialize(reader);
        }
    }
}
