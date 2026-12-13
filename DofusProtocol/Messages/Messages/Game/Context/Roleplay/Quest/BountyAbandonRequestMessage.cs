namespace Stump.DofusProtocol.Messages
{
    using System;
    using Stump.Core.IO;

    /// <summary>
    /// Requests abandonment of the bounty pseudo-quest currently selected in
    /// the quest book. This is a client-to-server endpoint; it is deliberately
    /// not routed through the chat command system.
    /// </summary>
    [Serializable]
    public class BountyAbandonRequestMessage : Message
    {
        // Solofus overlay (2.51 Client/src id 9002). Unused in AS3 2.73 MessageReceiver.
        public const uint Id = 9002;

        public override uint MessageId
        {
            get { return Id; }
        }

        public ushort QuestId { get; set; }

        public BountyAbandonRequestMessage(ushort questId)
        {
            QuestId = questId;
        }

        public BountyAbandonRequestMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteVarUShort(QuestId);
        }

        public override void Deserialize(IDataReader reader)
        {
            QuestId = reader.ReadVarUShort();
        }
    }
}
