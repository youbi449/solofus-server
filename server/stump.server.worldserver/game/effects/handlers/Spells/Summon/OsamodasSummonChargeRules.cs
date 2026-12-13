using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Summon
{
    public enum OsamodasSummonFamily
    {
        Tofu = 0,
        Bouftou = 1,
        Crapaud = 2,
        Dragonnet = 3,
    }

    public sealed class OsamodasSummonChargeResult
    {
        public OsamodasSummonChargeResult(OsamodasSummonFamily family, int rank, int morphoseTriggers)
        {
            Family = family;
            Rank = rank;
            MorphoseTriggers = morphoseTriggers;
        }

        public OsamodasSummonFamily Family { get; }

        public int Rank { get; }

        public int MorphoseTriggers { get; }
    }

    /// <summary>
    /// Osamodas 2.73 summoning charges (Tofucharge, Bouftocharge, Crapocharge,
    /// Dragocharge). The D2O encodes the four ranks per family as silent spell
    /// states and implements gains with effect 666, which carries no data.
    /// This class keeps the rank transitions testable outside the fight loop.
    /// </summary>
    public static class OsamodasSummonChargeRules
    {
        public const int DepletedStateId = 1212;
        public const int ConsumeSpellId = 14179;
        public const int MorphoseSpellId = 14157;
        public const int InformoMonsterId = 5813;
        public const int AscendantSpellId = 14235;

        static readonly int[] s_invocationSpellIds =
        {
            13998, // Prime
            14006, // Second
            14007, // Tierce
            14008, // Quart
            14009, // Quint
            14010, // Sixte
        };

        static readonly int[] s_ascendantSpellIds =
        {
            14159, // Ascendant Tofu
            14160, // Ascendant Bouftou
            14161, // Ascendant Crapaud
            14162, // Ascendant Dragonnet
        };

        static readonly int[][] s_rankStates =
        {
            new[] { 1213, 1214, 1215, 1216 },
            new[] { 1217, 1218, 1219, 1220 },
            new[] { 1221, 1222, 1223, 1224 },
            new[] { 1225, 1226, 1227, 1228 },
        };

        public static IEnumerable<int> AllRankStateIds => s_rankStates.SelectMany(x => x);

        static readonly Dictionary<int, int> s_invocationSpellByMarker = new Dictionary<int, int>
        {
            { 1235, 13998 }, // Prime
            { 1236, 14006 }, // Second
            { 1237, 14007 }, // Tierce
            { 1238, 14008 }, // Quart
            { 1239, 14009 }, // Quint
            { 1240, 14010 }, // Sixte
        };

        // 2.73 grants the summoning charges from the element damage line: each
        // base damage spell whips the target (24658) and converts the hit into
        // one charge of its own family (14175-14178 through 13992). Keep the
        // mapping next to the charge tables so callers do not re-declare it.
        static readonly int[] s_tofuChargeDamageSpells = { 12549, 12560, 12600 };
        static readonly int[] s_bouftouChargeDamageSpells = { 12555, 12563, 14019 };
        static readonly int[] s_crapaudChargeDamageSpells = { 12605, 12615, 14018 };
        static readonly int[] s_dragonnetChargeDamageSpells = { 12548, 12551, 14022 };

        public static IEnumerable<int> GetChargeGrantingDamageSpells(OsamodasSummonFamily family)
        {
            switch (family)
            {
                case OsamodasSummonFamily.Tofu:
                    return s_tofuChargeDamageSpells;
                case OsamodasSummonFamily.Crapaud:
                    return s_crapaudChargeDamageSpells;
                case OsamodasSummonFamily.Dragonnet:
                    return s_dragonnetChargeDamageSpells;
                default:
                    return s_bouftouChargeDamageSpells;
            }
        }

        public static bool IsInvocationSpell(int spellId) => s_invocationSpellIds.Contains(spellId);

        public static int GetAscendantSpellId(OsamodasSummonFamily family)
        {
            return s_ascendantSpellIds[(int)family];
        }

        public static int ResolveAscendantSpellId(FightActor summoner)
        {
            if (summoner == null)
                return 0;

            return ResolveAscendantSpellId(
                AllRankStateIds.Where(summoner.HasState).ToList());
        }

        public static int ResolveAscendantSpellId(ICollection<int> activeStates)
        {
            var family = activeStates == null ? (OsamodasSummonFamily?)null : GetCurrentFamily(activeStates);
            return family.HasValue ? GetAscendantSpellId(family.Value) : 0;
        }

        public static bool IsRankState(int stateId)
            => s_rankStates.Any(states => states.Contains(stateId));

        public static bool ShouldClearDepletedStateWhenApplying(int stateId)
            => IsRankState(stateId);

        /// <summary>
        /// Native 13992 rank transitions only add the next state, so several ranks
        /// of the same family can be active at once. Summon variants must resolve
        /// on the highest owned rank, otherwise a rank-2 summon still matches the
        /// rank-1 creature that is declared first.
        /// </summary>
        public static bool IsFamilyTopRank(ICollection<int> activeStates, int stateId)
        {
            foreach (var states in s_rankStates)
            {
                if (!states.Contains(stateId))
                    continue;

                for (var rank = states.Length - 1; rank >= 0; rank--)
                {
                    if (activeStates.Contains(states[rank]))
                        return states[rank] == stateId;
                }

                return false;
            }

            return true;
        }

        public static int[] GetRankStates(OsamodasSummonFamily family) => s_rankStates[(int)family];

        /// <summary>
        /// Native 13992 only adds the next state, so a family that took three
        /// whips keeps rank 1, 2 and 3 active at once (1225+1226+1227 for
        /// Dragonnet). The effective rank is the highest owned one: the
        /// invocation resolves on it and the next whip is what overflows it.
        /// </summary>
        public static int GetRank(ICollection<int> activeStates, OsamodasSummonFamily family)
        {
            var states = s_rankStates[(int)family];

            for (var rank = states.Length - 1; rank >= 0; rank--)
            {
                if (activeStates.Contains(states[rank]))
                    return rank + 1;
            }

            return 0;
        }

        public static OsamodasSummonFamily? GetCurrentFamily(ICollection<int> activeStates)
        {
            for (var family = 0; family < s_rankStates.Length; family++)
            {
                if (s_rankStates[family].Any(activeStates.Contains))
                    return (OsamodasSummonFamily)family;
            }

            return null;
        }

        public static int ResolveInvocationSpellId(FightActor summoner)
        {
            if (summoner != null)
            {
                foreach (var pair in s_invocationSpellByMarker)
                {
                    if (summoner.HasState(pair.Key))
                        return pair.Value;
                }
            }

            return 13998;
        }

        public static void ReinvokeAfterAscendant(SummonedFighter informo, bool transferMotivatingShot = false)
        {
            if (informo == null)
                return;

            var summoner = informo.Summoner;

            if (summoner == null || summoner.IsDead())
                return;

            var invocationId = s_invocationSpellByMarker.Values.Contains(informo.InvocationSpellId)
                ? informo.InvocationSpellId
                : 13998;

            var known = summoner.GetSpell(invocationId);
            var spell = known != null && known.Template != null
                ? new Spell(known.Template, (byte)known.CurrentLevel)
                : new Spell(invocationId, 1);

            var previousSummonIds = new HashSet<int>(summoner.Summons.Select(entry => entry.Id));
            summoner.CastAutoSpell(spell, informo.Cell);

            if (!transferMotivatingShot)
                return;

            // Informo transforms by death + re-invocation in this server,
            // whereas the 2.73 mechanic preserves Piqure Motivante on the
            // transformed summon. Reapply the real root spell to the freshly
            // created summon so all of its direct AP/MP/vitality/final damage
            // and heal effects are transmitted instead of dying with Informo.
            var transformed = summoner.Summons
                .OfType<SummonedMonster>()
                .FirstOrDefault(entry => entry.IsAlive()
                    && !previousSummonIds.Contains(entry.Id)
                    && entry.Cell == informo.Cell);
            var motivatingShot = summoner.GetSpell(12554);
            if (transformed == null || motivatingShot == null || motivatingShot.Template == null)
                return;

            summoner.CastAutoSpell(
                new Spell(motivatingShot.Template, (byte)motivatingShot.CurrentLevel),
                transformed.Cell);
        }

        public static OsamodasSummonChargeResult Apply(
            ICollection<int> activeStates,
            OsamodasSummonFamily family,
            int count)
        {
            var currentFamily = GetCurrentFamily(activeStates);
            var rank = currentFamily == family ? GetRank(activeStates, family) : 0;

            if (currentFamily.HasValue && currentFamily.Value != family)
            {
                // Casting another family switches while keeping the current rank;
                // the switch spends the first charge.
                rank = GetRank(activeStates, currentFamily.Value);
                count = System.Math.Max(0, count - 1);
            }

            var morphoseTriggers = 0;

            for (var i = 0; i < count; i++)
            {
                rank++;

                if (rank >= 4)
                {
                    morphoseTriggers++;
                    rank = 0;
                }
            }

            return new OsamodasSummonChargeResult(family, rank, morphoseTriggers);
        }

        public static bool TryResolveChargeSpell(
            int spellId,
            out OsamodasSummonFamily family,
            out int minCount,
            out int maxCount)
        {
            switch (spellId)
            {
                case 14175: family = OsamodasSummonFamily.Tofu; minCount = maxCount = 1; return true;
                case 14176: family = OsamodasSummonFamily.Bouftou; minCount = maxCount = 1; return true;
                case 14177: family = OsamodasSummonFamily.Crapaud; minCount = maxCount = 1; return true;
                case 14178: family = OsamodasSummonFamily.Dragonnet; minCount = maxCount = 1; return true;
                case 18531: family = OsamodasSummonFamily.Crapaud; minCount = maxCount = 2; return true;
                case 21148: family = OsamodasSummonFamily.Bouftou; minCount = maxCount = 3; return true;
                case 21149: family = OsamodasSummonFamily.Crapaud; minCount = maxCount = 3; return true;
                case 21150: family = OsamodasSummonFamily.Dragonnet; minCount = maxCount = 3; return true;
                case 21151: family = OsamodasSummonFamily.Tofu; minCount = maxCount = 3; return true;
                case 24845: family = OsamodasSummonFamily.Bouftou; minCount = 1; maxCount = 2; return true;
                case 24846: family = OsamodasSummonFamily.Dragonnet; minCount = 1; maxCount = 2; return true;
                case 25471: family = OsamodasSummonFamily.Tofu; minCount = 1; maxCount = 2; return true;
                case 28735: family = OsamodasSummonFamily.Crapaud; minCount = 1; maxCount = 2; return true;
                default: family = OsamodasSummonFamily.Tofu; minCount = maxCount = 0; return false;
            }
        }
    }
}
