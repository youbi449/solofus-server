namespace Stump.DofusProtocol.Types
{
    using System;
    using Stump.Core.IO;

    [Serializable]
    public class GameContextActorInformations : GameContextActorPositionInformations
    {
        public new const short Id = 9060;
        public override short TypeId
        {
            get { return Id; }
        }
        public EntityLook Look { get; set; }

        public GameContextActorInformations(double contextualId, EntityLook look, EntityDispositionInformations disposition)
            : base(contextualId, disposition)
        {
            this.Look = look;
        }

        public GameContextActorInformations() { }

        public override void Serialize(IDataWriter writer)
        {
            base.Serialize(writer);
            Look.Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            base.Deserialize(reader);
            Look = new EntityLook();
            Look.Deserialize(reader);
        }
    }
}
