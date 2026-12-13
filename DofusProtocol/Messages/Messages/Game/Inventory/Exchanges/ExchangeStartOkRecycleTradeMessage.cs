namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ExchangeStartOkRecycleTradeMessage : Message
    {
        public const uint Id = 1067;
        public override uint MessageId
        {
            get { return Id; }
        }
        public short PercentToPrism { get; set; }
        public short PercentToPlayer { get; set; }
        public int[] AdjacentSubareaPossessed { get; set; }
        public int[] AdjacentSubareaUnpossessed { get; set; }

        public ExchangeStartOkRecycleTradeMessage(short percentToPrism, short percentToPlayer, int[] adjacentSubareaPossessed, int[] adjacentSubareaUnpossessed)
        {
            this.PercentToPrism = percentToPrism;
            this.PercentToPlayer = percentToPlayer;
            this.AdjacentSubareaPossessed = adjacentSubareaPossessed;
            this.AdjacentSubareaUnpossessed = adjacentSubareaUnpossessed;
        }

        public ExchangeStartOkRecycleTradeMessage(short percentToPrism, short percentToPlayer)
            : this(percentToPrism, percentToPlayer, new int[0], new int[0])
        {
        }

        public ExchangeStartOkRecycleTradeMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort(PercentToPrism);
            writer.WriteShort(PercentToPlayer);
            writer.WriteShort((short)AdjacentSubareaPossessed.Count());
            for (var index = 0; index < AdjacentSubareaPossessed.Count(); index++)
            {
                writer.WriteInt(AdjacentSubareaPossessed[index]);
            }
            writer.WriteShort((short)AdjacentSubareaUnpossessed.Count());
            for (var index = 0; index < AdjacentSubareaUnpossessed.Count(); index++)
            {
                writer.WriteInt(AdjacentSubareaUnpossessed[index]);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            PercentToPrism = reader.ReadShort();
            PercentToPlayer = reader.ReadShort();
            var possessedCount = reader.ReadUShort();
            AdjacentSubareaPossessed = new int[possessedCount];
            for (var index = 0; index < possessedCount; index++)
            {
                AdjacentSubareaPossessed[index] = reader.ReadInt();
            }
            var unpossessedCount = reader.ReadUShort();
            AdjacentSubareaUnpossessed = new int[unpossessedCount];
            for (var index = 0; index < unpossessedCount; index++)
            {
                AdjacentSubareaUnpossessed[index] = reader.ReadInt();
            }
        }

    }
}
