namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class DumpedEntityStatsMessage : Message
    {
        public const uint Id = 2370;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double ActorId { get; set; }
        public CharacterCharacteristics Stats { get; set; }

        public DumpedEntityStatsMessage(double actorId, CharacterCharacteristics stats)
        {
            this.ActorId = actorId;
            this.Stats = stats;
        }

        public DumpedEntityStatsMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(ActorId);
            (Stats ?? new CharacterCharacteristics()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            ActorId = reader.ReadDouble();
            Stats = new CharacterCharacteristics();
            Stats.Deserialize(reader);
        }
    }
}
