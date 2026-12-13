namespace Stump.Server.WorldServer.Game.Bounties
{
    public static class BountyAchievementConstants
    {
        public const uint RootCategoryId = 990;
        public const uint GeneralCategoryId = 995;
        public const uint PrestigeCategoryId = 996;
        public const uint ZoneCategoryBaseId = 10000;
        public const uint ZoneCategoryMaxId = 19999;

        public static readonly uint[] CategoryIds =
        {
            RootCategoryId,
            GeneralCategoryId,
            PrestigeCategoryId
        };

        public static bool IsBountyCategory(uint categoryId)
        {
            return categoryId == RootCategoryId
                || categoryId == GeneralCategoryId
                || categoryId == PrestigeCategoryId
                || categoryId >= ZoneCategoryBaseId && categoryId <= ZoneCategoryMaxId;
        }

        public static uint GetZoneCategoryId(int areaId)
        {
            return ZoneCategoryBaseId + (uint)areaId;
        }
    }
}
