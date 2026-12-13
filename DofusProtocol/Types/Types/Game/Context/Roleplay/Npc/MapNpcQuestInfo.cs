namespace Stump.DofusProtocol.Types
{
    using System;
    using System.Linq;
    using Stump.Core.IO;

    [Serializable]
    public class MapNpcQuestInfo
    {
        public const short Id = 7887;
        public virtual short TypeId
        {
            get { return Id; }
        }
        public double MapId { get; set; }
        public int[] NpcsIdsWithQuest { get; set; }
        public GameRolePlayNpcQuestFlag[] QuestFlags { get; set; }

        public MapNpcQuestInfo(double mapId, int[] npcsIdsWithQuest, GameRolePlayNpcQuestFlag[] questFlags)
        {
            this.MapId = mapId;
            this.NpcsIdsWithQuest = npcsIdsWithQuest ?? new int[0];
            this.QuestFlags = questFlags ?? new GameRolePlayNpcQuestFlag[0];
        }

        public MapNpcQuestInfo()
        {
            NpcsIdsWithQuest = new int[0];
            QuestFlags = new GameRolePlayNpcQuestFlag[0];
        }

        public virtual void Serialize(IDataWriter writer)
        {
            writer.WriteDouble(MapId);
            writer.WriteShort((short)NpcsIdsWithQuest.Count());
            for (var i = 0; i < NpcsIdsWithQuest.Count(); i++)
            {
                writer.WriteInt(NpcsIdsWithQuest[i]);
            }
            writer.WriteShort((short)QuestFlags.Count());
            for (var i = 0; i < QuestFlags.Count(); i++)
            {
                QuestFlags[i].Serialize(writer);
            }
        }

        public virtual void Deserialize(IDataReader reader)
        {
            MapId = reader.ReadDouble();
            var npcCount = reader.ReadUShort();
            NpcsIdsWithQuest = new int[npcCount];
            for (var i = 0; i < npcCount; i++)
            {
                NpcsIdsWithQuest[i] = reader.ReadInt();
            }
            var flagCount = reader.ReadUShort();
            QuestFlags = new GameRolePlayNpcQuestFlag[flagCount];
            for (var i = 0; i < flagCount; i++)
            {
                var flag = new GameRolePlayNpcQuestFlag();
                flag.Deserialize(reader);
                QuestFlags[i] = flag;
            }
        }
    }
}
