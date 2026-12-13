namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public static class SacrieurTacticalRules
    {
        public const int AttractionSpellId = 12735;
        public const int TranspositionSpellId = 12736;
        public const int SacrificeSpellId = 12739;
        public const int PunitionSpellId = 12741;
        // Libation (12759) is the base profile of the Châtiment pair; 12760 is
        // the alternate variant and is never learned by a companion.
        public const int ChatimentSpellId = 12759;
        public const int ChatimentSufferingSpellId = 14087;
        public const int ChatimentSufferingFirstTierSpellId = 13981;
        public const int ChatimentSufferingTierCount = 10;
        public const int ChatimentSufferingFirstStateId = 616;
        public const int MinimumPunitionErosion = 100;
        public const double CriticalLifeRatio = 0.35d;
        public const double ShieldRecastLifeRatio = 0.55d;
        public const double RescueSurvivalRatio = 0.45d;

        public static bool ShouldUseChatiment(
            int lifePoints,
            int maxLifePoints,
            int vitalityCostPercent,
            int affectedEnemyCount,
            double estimatedEnemyDamage)
        {
            if (lifePoints <= 0
                || maxLifePoints <= 0
                || vitalityCostPercent <= 0
                || affectedEnemyCount <= 0
                || estimatedEnemyDamage <= 0d)
            {
                return false;
            }

            var projectedLifeRatio = ProjectedLifeRatioAfterVitalityCost(
                lifePoints,
                maxLifePoints,
                vitalityCostPercent);
            return projectedLifeRatio > CriticalLifeRatio;
        }

        public static bool ShouldUseChatimentSetup(
            int lifePoints,
            int maxLifePoints,
            int vitalityCostPercent,
            int damageBonusPercent,
            int followUpDamage,
            double bestSimpleActionScore)
        {
            var projectedLifeRatio = ProjectedLifeRatioAfterVitalityCost(
                lifePoints,
                maxLifePoints,
                vitalityCostPercent);
            if (projectedLifeRatio <= CriticalLifeRatio
                || damageBonusPercent <= 0
                || followUpDamage <= 0)
            {
                return false;
            }

            var sequenceScore = followUpDamage
                + followUpDamage * damageBonusPercent / 100d;
            return sequenceScore > bestSimpleActionScore;
        }

        public static double ProjectedLifeRatioAfterVitalityCost(
            int lifePoints,
            int maxLifePoints,
            int vitalityCostPercent)
        {
            if (lifePoints <= 0 || maxLifePoints <= 0 || vitalityCostPercent <= 0)
                return 0d;

            var lifeCost = (int)System.Math.Floor(lifePoints * vitalityCostPercent / 100d);
            return System.Math.Max(0, lifePoints - lifeCost) / (double)maxLifePoints;
        }

        public static int GetChatimentSufferingTierIndex(double projectedLifeRatio)
        {
            var ratio = System.Math.Max(0d, System.Math.Min(1d, projectedLifeRatio));
            if (ratio > 0.90d)
                return 0;
            if (ratio > 0.80d)
                return 1;
            if (ratio > 0.70d)
                return 2;
            if (ratio > 0.60d)
                return 3;
            if (ratio > 0.50d)
                return 4;
            if (ratio > 0.40d)
                return 5;
            if (ratio > 0.30d)
                return 6;
            if (ratio > 0.20d)
                return 7;
            if (ratio > 0.10d)
                return 8;

            return 9;
        }

        public static bool IsChatimentSufferingState(int stateId)
        {
            return stateId >= ChatimentSufferingFirstStateId
                && stateId < ChatimentSufferingFirstStateId + ChatimentSufferingTierCount;
        }

        public static bool ShouldChainPunition(
            double lifeRatio,
            int permanentDamages)
        {
            return lifeRatio > CriticalLifeRatio
                && permanentDamages >= MinimumPunitionErosion;
        }

        public static bool ShouldUseMutilation(
            double lifeRatio,
            bool hasActiveMutilation,
            bool hasImmediateDominantFollowUp,
            double setupSequenceScore,
            double bestSimpleActionScore)
        {
            return lifeRatio > CriticalLifeRatio
                && !hasActiveMutilation
                && hasImmediateDominantFollowUp
                && setupSequenceScore > bestSimpleActionScore;
        }

        /// <summary>
        /// Mutilation is worth recasting while its buff is still live only when
        /// the cast buys a shield: low life makes the shield matter, and a
        /// missing charge stack means the previous cast already spent its
        /// setup without leaving a payoff.
        /// </summary>
        public static bool ShouldRecastMutilationForShield(
            double lifeRatio,
            bool hasActiveMutilation,
            bool hasCoagulationState)
        {
            return hasActiveMutilation
                && lifeRatio > CriticalLifeRatio
                && (lifeRatio <= ShieldRecastLifeRatio || !hasCoagulationState);
        }

        public static bool ShouldUseRescue(
            int spellId,
            double allyLifeRatio,
            double projectedSacrieurLifeRatio,
            bool hasRealRescuePayoff)
        {
            return IsRescueSpell(spellId)
                && allyLifeRatio <= CriticalLifeRatio
                && projectedSacrieurLifeRatio >= RescueSurvivalRatio
                && hasRealRescuePayoff;
        }

        public static bool ShouldUsePlacement(
            int spellId,
            double projectedSacrieurLifeRatio,
            bool opensImmediateDominantHit,
            bool performsSafeRescue)
        {
            if (spellId == AttractionSpellId)
                return opensImmediateDominantHit;

            return spellId == TranspositionSpellId
                && projectedSacrieurLifeRatio >= RescueSurvivalRatio
                && (opensImmediateDominantHit || performsSafeRescue);
        }

        private static bool IsRescueSpell(int spellId)
        {
            return spellId == SacrificeSpellId
                || spellId == TranspositionSpellId;
        }
    }
}
