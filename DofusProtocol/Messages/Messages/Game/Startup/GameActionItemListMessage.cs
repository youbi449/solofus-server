namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameActionItemListMessage : Message
    {
        public const uint Id = 6041;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GameActionItem[] Actions { get; set; }

        public GameActionItemListMessage(GameActionItem[] actions)
        {
            this.Actions = actions;
        }

        public GameActionItemListMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(Actions ?? new GameActionItem[0]).Length);
            foreach (var item in Actions ?? new GameActionItem[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                Actions = new GameActionItem[count];
                for (var i = 0; i < count; i++)
                {
                    Actions[i] = new GameActionItem();
                    Actions[i].Deserialize(reader);
                }
            }
        }
    }
}
