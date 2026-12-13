namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class ApplySpellModifierMessage : Message
    {
        public const uint Id = 1373;
        public override uint MessageId
        {
            get { return Id; }
        }
        public double ActorId { get; set; }
        public SpellModifierMessage Modifier { get; set; }

        public ApplySpellModifierMessage(double actorId, SpellModifierMessage modifier)
        {
            this.ActorId = actorId;
            this.Modifier = modifier;
        }

        public ApplySpellModifierMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(ActorId);
            (Modifier ?? new SpellModifierMessage()).Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            ActorId = reader.ReadDouble();
            Modifier = new SpellModifierMessage();
            Modifier.Deserialize(reader);
        }
    }
}
