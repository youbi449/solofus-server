namespace Stump.Server.WorldServer.AI.Fights.Planning
{
    public sealed class KitingSettings
    {
        public CombatRangeProfile Profile { get; set; }
        public bool PreferMaxSpellRange { get; set; } = true;
        public int MinimumEndDistanceFromEnemy { get; set; } = 3;
        public bool AvoidEnemyNextTurnMelee { get; set; } = true;
        public bool PreserveNextTurnCastRange { get; set; } = true;
        public bool PreferBreakLineOfSightAfterCast { get; set; } = true;

        public bool IsBacklineProfile
        {
            get
            {
                return Profile == CombatRangeProfile.LongRange
                    || Profile == CombatRangeProfile.Support;
            }
        }

        public bool IsSetupProfile
        {
            get { return Profile == CombatRangeProfile.Setup; }
        }
    }
}
