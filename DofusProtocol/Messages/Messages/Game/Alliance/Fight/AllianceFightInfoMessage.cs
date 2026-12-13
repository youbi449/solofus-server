namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class AllianceFightInfoMessage : Message
    {
        public const uint Id = 5386;
        public override uint MessageId
        {
            get { return Id; }
        }
        public SocialFight[] AllianceFights { get; set; }

        public AllianceFightInfoMessage(SocialFight[] allianceFights)
        {
            this.AllianceFights = allianceFights;
        }

        public AllianceFightInfoMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(AllianceFights ?? new SocialFight[0]).Length);
            foreach (var item in AllianceFights ?? new SocialFight[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                AllianceFights = new SocialFight[count];
                for (var i = 0; i < count; i++)
                {
                    AllianceFights[i] = new SocialFight();
                    AllianceFights[i].Deserialize(reader);
                }
            }
        }
    }
}
