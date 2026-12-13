namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class GameFightStartMessage : Message
    {
        public const uint Id = 9783;
        public override uint MessageId
        {
            get { return Id; }
        }
        public Idol[] Idols { get; set; }

        public GameFightStartMessage(Idol[] idols)
        {
            this.Idols = idols;
        }

        public GameFightStartMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            // 2.73 GameFightStartMessage has an empty body (idols were dropped).
        }

        public override void Deserialize(IDataReader reader)
        {
            Idols = new Idol[0];
        }

    }
}
