namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class GameContextActorPositionInformations
    {
        public const short Id = 3056;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public double ContextualId { get; set; }
        public EntityDispositionInformations Disposition { get; set; }

        public GameContextActorPositionInformations(double contextualId, EntityDispositionInformations disposition)
        {
            this.ContextualId = contextualId;
            this.Disposition = disposition;
        }

        public GameContextActorPositionInformations() { }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(ContextualId);
            writer.WriteShort(Disposition.TypeId);
            Disposition.Serialize(writer);
        }

        public virtual void Deserialize(IDataReader reader)
        {
            ContextualId = reader.ReadDouble();
            Disposition = ProtocolTypeManager.GetInstance<EntityDispositionInformations>(reader.ReadShort());
            Disposition.Deserialize(reader);
        }
    }
}
