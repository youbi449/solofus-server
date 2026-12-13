using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Guilds;

namespace Stump.Server.WorldServer.Game.Guilds
{
    /// <summary>Un rang de guilde 2.73 : nom, icône, ordre et liste d'ids de droits (D2O GuildRights).</summary>
    public class GuildRank
    {
        public const int BossRankId = 1;
        public const int DefaultRankId = 4;
        public const int MaxRanks = 30;
        public const int MinNameLength = 1;
        public const int MaxNameLength = 24;

        // ids de droits (D2O GuildRights)
        public const int RightManageRanks = 1;
        public const int RightManageChest = 2;
        public const int RightManageOwnXp = 3;
        public const int RightManageMembersXp = 4;
        public const int RightManageRecruitment = 5;
        public const int RightManageApplications = 6;
        public const int RightEditMotd = 7;
        public const int RightKick = 13;
        public const int RightEditMemberNotes = 14;
        public const int RightEditGuildInfo = 15;
        public const int RightUsePaddocks = 10;
        public const int RightArrangePaddocks = 20;
        public const int RightTakeOthersMounts = 21;
        public const int RightShowNameInTransactions = 25;
        public const int RightAssignRanks = 26;
        public const int RightBuyPaddock = 27;
        public const int RightSellPaddock = 28;

        /// <summary>Tous les ids de droits connus du client 2.73 (GuildRights.d2o).</summary>
        public static readonly int[] AllRights =
        {
            1, 2, 3, 4, 5, 6, 7, 8, 10, 13, 14, 15, 20, 21, 23, 24, 25, 26, 27, 28,
            29, 30, 31, 32, 33, 34, 35, 36, 37,
        };

        static readonly int[] OfficerRights =
        {
            2, 3, 4, 5, 6, 7, 8, 10, 13, 14, 15, 20, 21, 23, 24, 25, 26,
            29, 30, 31, 32, 33, 34,
        };

        static readonly int[] MemberRights = { 3, 8, 10, 24, 31 };

        public GuildRank(GuildRankRecord record)
        {
            Record = record;
        }

        public GuildRankRecord Record { get; }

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

        /// <summary>Les quatre rangs de GuildRanks.d2o, créés pour chaque nouvelle guilde.</summary>
        public static IEnumerable<GuildRankRecord> CreateDefaults(int guildId)
        {
            yield return NewRecord(guildId, 1, "Maître de guilde", 0, 116, false, AllRights);
            yield return NewRecord(guildId, 2, "Officier", 1, 115, true, OfficerRights);
            yield return NewRecord(guildId, 3, "Initié", 2, 114, true, MemberRights);
            yield return NewRecord(guildId, 4, "À l'essai", 3, 117, false, new int[0]);
        }

        public static GuildRankRecord NewRecord(int guildId, int rankId, string name, int order, int gfxId, bool modifiable, int[] rights)
        {
            var record = new GuildRankRecord
            {
                GuildId = guildId,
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

        /// <summary>Correspondance entre l'ancien modèle de droits (bits) et les ids 2.73.</summary>
        public static int MapLegacyRight(GuildRightsBitEnum right)
        {
            switch (right)
            {
                case GuildRightsBitEnum.GUILD_RIGHT_MANAGE_RIGHTS: return RightManageRanks;
                case GuildRightsBitEnum.GUILD_RIGHT_INVITE_NEW_MEMBERS: return RightManageApplications;
                case GuildRightsBitEnum.GUILD_RIGHT_BAN_MEMBERS: return RightKick;
                case GuildRightsBitEnum.GUILD_RIGHT_MANAGE_XP_CONTRIBUTION: return RightManageMembersXp;
                case GuildRightsBitEnum.GUILD_RIGHT_MANAGE_RANKS: return RightAssignRanks;
                case GuildRightsBitEnum.GUILD_RIGHT_MANAGE_MY_XP_CONTRIBUTION: return RightManageOwnXp;
                case GuildRightsBitEnum.GUILD_RIGHT_USE_PADDOCKS: return RightUsePaddocks;
                case GuildRightsBitEnum.GUILD_RIGHT_ORGANIZE_PADDOCKS: return RightArrangePaddocks;
                case GuildRightsBitEnum.GUILD_RIGHT_TAKE_OTHERS_MOUNTS_IN_PADDOCKS: return RightTakeOthersMounts;
                case GuildRightsBitEnum.GUILD_RIGHT_COLLECT_MY_TAX_COLLECTOR: return RightManageOwnXp;
                case GuildRightsBitEnum.GUILD_RIGHT_TALK_IN_ALLIANCE_CHAN: return RightEditMotd;
                default: return RightEditGuildInfo;   // boosts, percepteurs, priorité de défense, prisme
            }
        }
    }
}
