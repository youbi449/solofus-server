namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using Stump.DofusProtocol.Types;
    using Stump.Core.IO;

    [Serializable]
    public class GameActionUpdateEffectTriggerCountMessage : Message
    {
        public const uint Id = 6014;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GameFightEffectTriggerCount[] TargetIds { get; set; }

        public GameActionUpdateEffectTriggerCountMessage(GameFightEffectTriggerCount[] targetIds)
        {
            this.TargetIds = targetIds;
        }

        public GameActionUpdateEffectTriggerCountMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)(TargetIds ?? new GameFightEffectTriggerCount[0]).Length);
            foreach (var item in TargetIds ?? new GameFightEffectTriggerCount[0])
            {
                item.Serialize(writer);
            }
        }

        public override void Deserialize(IDataReader reader)
        {
            {
                var count = reader.ReadUShort();
                TargetIds = new GameFightEffectTriggerCount[count];
                for (var i = 0; i < count; i++)
                {
                    TargetIds[i] = new GameFightEffectTriggerCount();
                    TargetIds[i].Deserialize(reader);
                }
            }
        }
    }
}
