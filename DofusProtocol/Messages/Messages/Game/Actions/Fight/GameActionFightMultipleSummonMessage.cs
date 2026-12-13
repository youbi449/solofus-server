namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameActionFightMultipleSummonMessage : AbstractGameActionMessage
    {
        public new const uint Id = 8549;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GameContextSummonsInformation[] Summons { get; set; }

        public GameActionFightMultipleSummonMessage(GameContextSummonsInformation[] summons)
        {
            this.Summons = summons;
        }

        public GameActionFightMultipleSummonMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            writer.WriteShort((short)(Summons ?? new GameContextSummonsInformation[0]).Length);
            foreach (var item in Summons ?? new GameContextSummonsInformation[0])
            {
                writer.WriteShort(item.TypeId);
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            {
                var count = reader.ReadUShort();
                Summons = new GameContextSummonsInformation[count];
                for (var i = 0; i < count; i++)
                {
                    Summons[i] = ProtocolTypeManager.GetInstance<GameContextSummonsInformation>(reader.ReadShort());
                    Summons[i].Deserialize(reader);
                }
            }
        }
    }
}
