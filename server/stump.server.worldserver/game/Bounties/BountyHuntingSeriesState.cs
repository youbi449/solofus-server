using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public sealed class BountyHuntingSeriesMonster
    {
        public BountyHuntingSeriesMonster(int monsterId, int familyId)
        {
            MonsterId = monsterId;
            FamilyId = familyId;
        }

        public int MonsterId { get; }
        public int FamilyId { get; }
    }

    public sealed class BountyHuntingSeriesSubArea
    {
        public BountyHuntingSeriesSubArea(int subAreaId, int level,
            IEnumerable<BountyHuntingSeriesMonster> monsters)
        {
            SubAreaId = subAreaId;
            Level = Math.Max(1, level);
            Monsters = (monsters ?? Enumerable.Empty<BountyHuntingSeriesMonster>())
                .Where(monster => monster != null && monster.MonsterId > 0)
                .ToArray();
        }

        public int SubAreaId { get; }
        public int Level { get; }
        public IReadOnlyList<BountyHuntingSeriesMonster> Monsters { get; }
    }

    public sealed class BountyHuntingSeriesState
    {
        public BountyHuntingSeriesState(int characterId, int areaId, int mainFamilyId,
            int mainMonsterId, int subAreaAId, int subAreaBId, int step,
            int completedInChapter, int finalDungeonId = 0, DateTime? updatedAt = null)
        {
            CharacterId = characterId;
            AreaId = areaId;
            MainFamilyId = mainFamilyId;
            MainMonsterId = mainMonsterId;
            SubAreaAId = subAreaAId;
            SubAreaBId = subAreaBId;
            Step = Math.Max(0, Math.Min(10, step));
            CompletedInChapter = Math.Max(0, Math.Min(2, completedInChapter));
            FinalDungeonId = Math.Max(0, finalDungeonId);
            UpdatedAt = updatedAt ?? DateTime.UtcNow;
        }

        public int CharacterId { get; }
        public int AreaId { get; }
        public int MainFamilyId { get; }
        public int MainMonsterId { get; }
        public int SubAreaAId { get; }
        public int SubAreaBId { get; }
        public int Step { get; }
        public int CompletedInChapter { get; }
        public int FinalDungeonId { get; }
        public DateTime UpdatedAt { get; }

        public bool IsInitialized => CharacterId > 0 && AreaId > 0 &&
            MainFamilyId > 0 && MainMonsterId > 0 &&
            SubAreaAId > 0 && SubAreaBId > 0 && SubAreaAId != SubAreaBId;

        public bool IsComplete => Step == 10;

        public bool IsFinale => Step >= 9;

        public bool ChapterJustCompleted => Step > 0 && Step < 10 && Step % 3 == 0;

        public int CurrentChapter
        {
            get
            {
                if (Step >= 9)
                    return 4;
                if (Step >= 6)
                    return 3;
                if (Step >= 3)
                    return 2;
                return 1;
            }
        }

        public BountyHuntingSeriesState With(int? step = null, int? completedInChapter = null,
            int? finalDungeonId = null)
        {
            return new BountyHuntingSeriesState(
                CharacterId,
                AreaId,
                MainFamilyId,
                MainMonsterId,
                SubAreaAId,
                SubAreaBId,
                step ?? Step,
                completedInChapter ?? CompletedInChapter,
                finalDungeonId ?? FinalDungeonId);
        }
    }
}
