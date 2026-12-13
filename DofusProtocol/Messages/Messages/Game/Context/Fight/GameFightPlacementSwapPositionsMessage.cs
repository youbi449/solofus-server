namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class GameFightPlacementSwapPositionsMessage : Message
    {
        public const uint Id = 5606;
        public override uint MessageId
        {
            get { return Id; }
        }

        public IdentifiedEntityDispositionInformations[] Dispositions { get; set; }

        public GameFightPlacementSwapPositionsMessage(IdentifiedEntityDispositionInformations[] dispositions)
        {
            this.Dispositions = dispositions;
        }

        public GameFightPlacementSwapPositionsMessage() { }

        // Les deux dispositions échangées : tableau de longueur fixe 2, sans compteur (GameFightPlacementSwapPositionsMessage.as).
        public override void Serialize(IDataWriter writer)
        {
            for (var dispositionsIndex = 0; dispositionsIndex < 2; dispositionsIndex++)
                Dispositions[dispositionsIndex].Serialize(writer);
        }

        public override void Deserialize(IDataReader reader)
        {
            Dispositions = new IdentifiedEntityDispositionInformations[2];
            for (var dispositionsIndex = 0; dispositionsIndex < 2; dispositionsIndex++)
            {
                var objectToAdd = new IdentifiedEntityDispositionInformations();
                objectToAdd.Deserialize(reader);
                Dispositions[dispositionsIndex] = objectToAdd;
            }
        }

    }
}
