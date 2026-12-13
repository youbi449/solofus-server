using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Effects.Instances;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public static class BountyTreasureMetadata
    {
        private const EffectsEnum TargetsEffectId = EffectsEnum.Effect_Seek;
        private const string TargetsPrefix = "BountyTargets:";
        private const string AreaPrefix = "BountyArea:";
        private const string SubAreaPrefix = "BountySubArea:";
        private const string ZoneLevelPrefix = "BountyZoneLevel:";

        public static bool IsBountyTreasureItem(int itemId)
        {
            return itemId == 31701 || itemId == 31702 || itemId == 31703 || itemId == 31704;
        }

        public static List<EffectBase> BuildContractEffects(BountySlotRecord contract)
        {
            var effects = new List<EffectBase>();
            if (contract == null)
                return effects;

            var subAreaId = contract.SubAreaId;
            var areaId = ResolveAreaId(subAreaId);
            var scopeSubAreaId = contract.ScopeSubAreaId > 0 ? contract.ScopeSubAreaId : subAreaId;
            var effectiveZoneLevel = contract.EffectiveZoneLevel > 0
                ? contract.EffectiveZoneLevel
                : ResolveAreaLevel(areaId, scopeSubAreaId);
            effects.AddRange(BuildAreaEffects(areaId, scopeSubAreaId, effectiveZoneLevel));

            return effects;
        }

        public static List<EffectBase> BuildAreaEffects(int areaId)
        {
            return BuildAreaEffects(areaId, 0);
        }

        private static List<EffectBase> BuildAreaEffects(int? areaId, int subAreaId)
        {
            return BuildAreaEffects(areaId, subAreaId, ResolveAreaLevel(areaId, subAreaId));
        }

        private static List<EffectBase> BuildAreaEffects(int? areaId, int subAreaId, int zoneLevel)
        {
            var effects = new List<EffectBase>();

            if (areaId.HasValue)
                effects.Add(BuildHiddenString(AreaPrefix + areaId.Value));

            if (subAreaId > 0)
                effects.Add(BuildHiddenString(SubAreaPrefix + subAreaId));

            if (zoneLevel > 0 && areaId.HasValue)
                effects.Add(BuildHiddenString(ZoneLevelPrefix + zoneLevel));

            return effects;
        }

        public static EffectString BuildTargetsEffect(IEnumerable<int> monsterIds)
        {
            var ids = monsterIds?.Where(id => id > 0).Distinct().ToList() ?? new List<int>();
            if (ids.Count == 0)
            {
                return null;
            }

            var effect = new EffectString(TargetsEffectId, TargetsPrefix + string.Join(",", ids))
            {
                Hidden = true
            };

            return effect;
        }

        public static int? TryGetAreaId(IEnumerable<EffectBase> effects)
        {
            return TryGetPrefixedInt(effects, AreaPrefix, allowZero: true);
        }

        public static int? TryGetSubAreaId(IEnumerable<EffectBase> effects)
        {
            return TryGetPrefixedInt(effects, SubAreaPrefix, allowZero: false);
        }

        public static int? TryGetZoneLevel(IEnumerable<EffectBase> effects)
        {
            return TryGetPrefixedInt(effects, ZoneLevelPrefix, allowZero: false);
        }

        public static int? TryGetSingleAreaIdFromCriteria(IEnumerable<string> criteria)
        {
            if (criteria == null)
                return null;

            var areaIds = criteria
                .Select(TryGetAreaIdFromCriterion)
                .Where(id => id.HasValue)
                .Select(id => id.Value)
                .Distinct()
                .ToList();

            return areaIds.Count == 1 ? areaIds[0] : (int?)null;
        }

        public static List<int> TryGetTargets(IEnumerable<EffectBase> effects)
        {
            if (effects == null)
            {
                return new List<int>();
            }

            var effect = effects
                .OfType<EffectString>()
                .FirstOrDefault(e => e.EffectId == TargetsEffectId && e.Text.StartsWith(TargetsPrefix, StringComparison.Ordinal));

            if (effect == null || effect.Text.Length <= TargetsPrefix.Length)
            {
                return new List<int>();
            }

            var raw = effect.Text.Substring(TargetsPrefix.Length);
            return raw.Split(',')
                .Select(ParseInt)
                .Where(id => id > 0)
                .Distinct()
                .ToList();
        }

        public static List<EffectBase> RepeatUnitEffects(IEnumerable<EffectBase> effects, int amount)
        {
            var source = effects?.ToList() ?? new List<EffectBase>();
            if (source.Count == 0 || amount <= 1)
                return CloneEffects(source);

            var result = new List<EffectBase>();
            for (var i = 0; i < amount; i++)
                result.AddRange(CloneEffects(source));

            return result;
        }

        public static List<EffectBase> MergeUnitEffects(IEnumerable<EffectBase> existing, IEnumerable<EffectBase> incoming, int incomingAmount)
        {
            var result = CloneEffects(existing);
            result.AddRange(RepeatUnitEffects(incoming, incomingAmount));
            return result;
        }

        public static List<EffectBase> GetFirstUnitEffects(IEnumerable<EffectBase> effects)
        {
            var allEffects = effects?.ToList() ?? new List<EffectBase>();
            var unitEffects = new List<EffectBase>();

            AddFirstPrefixedEffect(allEffects, unitEffects, AreaPrefix);
            AddFirstPrefixedEffect(allEffects, unitEffects, SubAreaPrefix);
            AddFirstPrefixedEffect(allEffects, unitEffects, ZoneLevelPrefix);
            AddFirstPrefixedEffect(allEffects, unitEffects, TargetsPrefix);

            return unitEffects.Count > 0 ? unitEffects : CloneEffects(allEffects);
        }

        public static List<EffectBase> RemoveFirstUnitEffects(IEnumerable<EffectBase> effects, int amount)
        {
            var remaining = CloneEffects(effects);
            for (var i = 0; i < amount; i++)
            {
                RemoveFirstPrefixedEffect(remaining, AreaPrefix);
                RemoveFirstPrefixedEffect(remaining, SubAreaPrefix);
                RemoveFirstPrefixedEffect(remaining, ZoneLevelPrefix);
                RemoveFirstPrefixedEffect(remaining, TargetsPrefix);
            }

            return remaining;
        }

        private static EffectString BuildHiddenString(string value)
        {
            return new EffectString(TargetsEffectId, value)
            {
                Hidden = true
            };
        }

        private static List<EffectBase> CloneEffects(IEnumerable<EffectBase> effects)
        {
            return effects?.Select(effect => (EffectBase)effect.Clone()).ToList() ?? new List<EffectBase>();
        }

        private static void AddFirstPrefixedEffect(IEnumerable<EffectBase> source, List<EffectBase> destination, string prefix)
        {
            var effect = source
                .OfType<EffectString>()
                .FirstOrDefault(e => e.EffectId == TargetsEffectId && e.Text.StartsWith(prefix, StringComparison.Ordinal));

            if (effect != null)
                destination.Add((EffectBase)effect.Clone());
        }

        private static void RemoveFirstPrefixedEffect(List<EffectBase> effects, string prefix)
        {
            var effect = effects
                .OfType<EffectString>()
                .FirstOrDefault(e => e.EffectId == TargetsEffectId && e.Text.StartsWith(prefix, StringComparison.Ordinal));

            if (effect != null)
                effects.Remove(effect);
        }

        private static int? TryGetPrefixedInt(IEnumerable<EffectBase> effects, string prefix, bool allowZero)
        {
            if (effects == null)
                return null;

            var effect = effects
                .OfType<EffectString>()
                .FirstOrDefault(e => e.EffectId == TargetsEffectId && e.Text.StartsWith(prefix, StringComparison.Ordinal));

            if (effect == null || effect.Text.Length <= prefix.Length)
                return null;

            var value = ParseInt(effect.Text.Substring(prefix.Length));
            if (value > 0 || allowZero && value == 0)
                return value;

            return null;
        }

        private static int? ResolveAreaId(int subAreaId)
        {
            if (subAreaId <= 0)
                return null;

            return World.Instance.GetSubArea(subAreaId)?.Area?.Id;
        }

        private static int? TryGetAreaIdFromCriterion(string criterion)
        {
            if (string.IsNullOrWhiteSpace(criterion) ||
                !criterion.StartsWith("BA>", StringComparison.Ordinal) &&
                !criterion.StartsWith("BG>", StringComparison.Ordinal))
                return null;

            var commaIndex = criterion.IndexOf(',');
            if (commaIndex < 0 || commaIndex + 1 >= criterion.Length)
                return null;

            var remaining = criterion.Substring(commaIndex + 1);
            var nextCommaIndex = remaining.IndexOf(',');
            var areaToken = nextCommaIndex >= 0 ? remaining.Substring(0, nextCommaIndex) : remaining;
            if (!int.TryParse(areaToken, out var areaId))
                return null;

            return areaId >= 0 ? areaId : (int?)null;
        }

        private static int ResolveAreaLevel(int? areaId, int fallbackSubAreaId)
        {
            if (areaId.HasValue)
            {
                var area = World.Instance.GetArea(areaId.Value);
                var levels = area?.SubAreas
                    .Select(subArea => Math.Max(1, (int)subArea.Record.Level))
                    .ToList();

                if (levels != null && levels.Count > 0)
                    return Math.Max(1, (int)Math.Round(levels.Average()));
            }

            var fallbackSubArea = fallbackSubAreaId > 0 ? World.Instance.GetSubArea(fallbackSubAreaId) : null;
            return fallbackSubArea != null ? Math.Max(1, (int)fallbackSubArea.Record.Level) : 1;
        }

        private static int ParseInt(string value)
        {
            return int.TryParse(value, out var id) ? id : 0;
        }
    }
}
