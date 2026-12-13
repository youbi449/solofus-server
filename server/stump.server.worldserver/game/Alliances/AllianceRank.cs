using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Alliances;

namespace Stump.Server.WorldServer.Game.Alliances
{
    /// <summary>Un rang d'alliance 2.73 : nom, icône, ordre et ids de droits (D2O AllianceRights).</summary>
    public class AllianceRank
    {
        public const int BossRankId = 1;
        public const int DefaultRankId = 4;
        public const int MaxRanks = 30;
        public const int MinNameLength = 1;
        public const int MaxNameLength = 24;

        public const int RightManageRanks = 1;
        public const int RightAssignRanks = 2;
        public const int RightEditMotd = 3;
        public const int RightEditBulletin = 13;
        public const int RightManageApplications = 15;
        public const int RightKick = 16;
        public const int RightManageRecruitment = 21;

        /// <summary>Tous les ids de droits connus du client 2.73 (AllianceRights.d2o).</summary>
        public static readonly int[] AllRights = { 1, 2, 3, 4, 6, 7, 8, 9, 10, 11, 12, 13, 15, 16, 17, 18, 19, 21 };

        static readonly int[] LieutenantRights = { 2, 3, 6, 8, 10, 11, 12, 13, 15, 16, 18, 19, 21 };

        static readonly int[] AspirantRights = { 6, 12, 18 };

        public AllianceRank(AllianceRankRecord record)
        {
            Record = record;
        }

        public AllianceRankRecord Record { get; }

        public int Id => Record.RankId;

        public string Name => Record.Name;

        public int Order => Record.RankOrder;

        public int GfxId => Record.GfxId;

        public bool Modifiable => Record.Modifiable;

        public bool IsBoss => Id == BossRankId;

        public bool IsDefault => Id == DefaultRankId;

        public int[] Rights => IsBoss ? AllRights : Record.GetRights();

        public bool HasRight(int rightId) => IsBoss || Record.GetRights().Contains(rightId);

        public void Update(string name, int gfxId)
        {
            Record.Name = name;
            Record.GfxId = gfxId;
            Record.IsDirty = true;
        }

        public void SetOrder(int order)
        {
            if (Record.RankOrder == order)
                return;

            Record.RankOrder = order;
            Record.IsDirty = true;
        }

        public void SetRights(IEnumerable<int> rights)
        {
            Record.SetRights(rights.Where(AllRights.Contains).ToArray());
            Record.IsDirty = true;
        }

        public RankInformation GetNetworkRank() => new RankInformation(Order, GfxId, Modifiable, Rights)
        {
            ObjectId = Id,
            Name = Name,
        };

        public RankPublicInformation GetPublicInformation() => new RankPublicInformation
        {
            ObjectId = Id,
            Name = Name,
            Order = Order,
            GfxId = GfxId,
        };

        /// <summary>Les quatre rangs de AllianceRanks.d2o, créés pour chaque nouvelle alliance.</summary>
        public static IEnumerable<AllianceRankRecord> CreateDefaults(int allianceId)
        {
            yield return NewRecord(allianceId, 1, "Général d'alliance", 0, 116, false, AllRights);
            yield return NewRecord(allianceId, 2, "Lieutenant", 1, 115, true, LieutenantRights);
            yield return NewRecord(allianceId, 3, "Aspirant", 2, 114, true, AspirantRights);
            yield return NewRecord(allianceId, 4, "Bleusaille", 3, 117, false, new int[0]);
        }

        public static AllianceRankRecord NewRecord(int allianceId, int rankId, string name, int order, int gfxId, bool modifiable, int[] rights)
        {
            var record = new AllianceRankRecord
            {
                AllianceId = allianceId,
                RankId = rankId,
                Name = name,
                RankOrder = order,
                GfxId = gfxId,
                Modifiable = modifiable,
                IsNew = true,
                IsDirty = true,
            };
            record.SetRights(rights);
            return record;
        }
    }
}
