using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class AdventurerAiLabRuntimeProfile
    {
        private static readonly Lazy<AdventurerAiLabRuntimeProfile> s_instance =
            new Lazy<AdventurerAiLabRuntimeProfile>(() => new AdventurerAiLabRuntimeProfile(FindDefaultReportDirectory()));

        private readonly Dictionary<ProfileKey, Dictionary<int, AdventurerAiLabSpellProfile>> m_profiles;

        public static AdventurerAiLabRuntimeProfile Instance
        {
            get { return s_instance.Value; }
        }

        public AdventurerAiLabRuntimeProfile()
            : this(FindDefaultReportDirectory())
        {
        }

        public AdventurerAiLabRuntimeProfile(string reportsDirectory)
        {
            m_profiles = LoadProfiles(reportsDirectory);
        }

        public int ProfileCount
        {
            get { return m_profiles.Values.Sum(entry => entry.Count); }
        }

        public AdventurerAiLabSpellProfile Get(AdventurerContext ctx, int spellId)
        {
            if (ctx == null || spellId <= 0 || ctx.DominantElement == AdventurerElement.Unknown)
                return null;

            Dictionary<int, AdventurerAiLabSpellProfile> bySpell;
            AdventurerAiLabSpellProfile profile;
            return m_profiles.TryGetValue(new ProfileKey(ctx.Breed, ctx.DominantElement), out bySpell)
                && bySpell.TryGetValue(spellId, out profile)
                ? profile
                : null;
        }

        public double GetBonus(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0d;

            var profile = Get(ctx, candidate.SpellId);
            if (profile == null)
                return 0d;

            if (candidate.IsDamage && !candidate.IsSummon && !IsPureRuntimeUtility(candidate))
                return 0d;

            var bonus = candidate.IsSummon
                ? Math.Min(10d, Math.Max(0d, profile.Score / 12d))
                : Math.Min(8d, Math.Max(0d, profile.Score / 18d));

            if (profile.InDocumentedElementRotation)
                bonus += 2d;
            if (profile.InRuntimeElementPriority)
                bonus += 2d;

            if (candidate.IsSummon)
                bonus += ScoreSummonCapabilities(profile);
            if (candidate.IsHeal && profile.HasAny("Heal", "SummonHeal"))
                bonus += 8d;
            if ((candidate.IsControl || candidate.IsDebuff) && profile.HasAny("DebuffAp", "DebuffMp", "SummonApDebuff", "SummonMpDebuff"))
                bonus += 9d;
            if (candidate.IsBuff && profile.HasAny("Buff", "Protection", "Shield", "PowerBuff", "RangeBuff"))
                bonus += 7d;
            if (candidate.IsMovement && profile.HasAny("Teleport", "Push", "Pull", "Positioning", "SummonPositioning"))
                bonus += 7d;
            if (candidate.IsSetup && profile.HasAny("BombSetup", "TurretEvolution", "BeaconLineControl", "SadidaTreeAnchor", "DialPositioning", "SynchroDelayedBurst"))
                bonus += 10d;

            if (profile.HasAny("BombSetup", "TurretEvolution", "BeaconLineControl", "SadidaTreeAnchor", "DialPositioning", "SynchroDelayedBurst"))
                bonus += candidate.IsSummon ? 8d : 4d;

            return Math.Min(candidate.IsSummon ? 45d : 24d, bonus);
        }

        private static bool IsPureRuntimeUtility(AdventurerCandidate candidate)
        {
            return candidate != null
                && (candidate.IsHeal
                    || candidate.IsBuff
                    || candidate.IsControl
                    || candidate.IsDebuff
                    || candidate.IsMovement
                    || (candidate.IsSetup && !candidate.IsDamage));
        }

        private static double ScoreSummonCapabilities(AdventurerAiLabSpellProfile profile)
        {
            var bonus = 10d;

            if (profile.HasAny("SummonDamage"))
                bonus += 10d;
            if (profile.HasAny("SummonHeal"))
                bonus += 14d;
            if (profile.HasAny("SummonApDebuff", "SummonMpDebuff"))
                bonus += 13d;
            if (profile.HasAny("SummonInfectedState"))
                bonus += 18d;
            if (profile.HasAny("SummonPositioning"))
                bonus += 10d;
            if (profile.HasAny("SummonSupport"))
                bonus += 9d;

            return bonus;
        }

        private static Dictionary<ProfileKey, Dictionary<int, AdventurerAiLabSpellProfile>> LoadProfiles(string reportsDirectory)
        {
            var result = new Dictionary<ProfileKey, Dictionary<int, AdventurerAiLabSpellProfile>>();
            if (string.IsNullOrWhiteSpace(reportsDirectory) || !Directory.Exists(reportsDirectory))
                return result;

            foreach (var path in Directory.GetFiles(reportsDirectory, "*.json"))
            {
                try
                {
                    var json = JObject.Parse(File.ReadAllText(path));
                    var breed = ParseBreed((string)json["breed"]);
                    var element = ParseElement((string)json["element"]);
                    if (breed == 0 || element == AdventurerElement.Unknown)
                        continue;

                    var key = new ProfileKey(breed, element);
                    Dictionary<int, AdventurerAiLabSpellProfile> bySpell;
                    if (!result.TryGetValue(key, out bySpell))
                    {
                        bySpell = new Dictionary<int, AdventurerAiLabSpellProfile>();
                        result.Add(key, bySpell);
                    }

                    foreach (var spell in json["spells"] as JArray ?? new JArray())
                    {
                        var profile = AdventurerAiLabSpellProfile.FromJson(spell as JObject);
                        if (profile != null)
                            bySpell[profile.SpellId] = profile;
                    }
                }
                catch
                {
                    // Offline AI Lab reports are advisory; a malformed report must not break combat runtime.
                }
            }

            return result;
        }

        private static PlayableBreedEnum ParseBreed(string value)
        {
            PlayableBreedEnum breed;
            return Enum.TryParse(value ?? string.Empty, true, out breed) ? breed : 0;
        }

        private static AdventurerElement ParseElement(string value)
        {
            AdventurerElement element;
            return Enum.TryParse(value ?? string.Empty, true, out element) ? element : AdventurerElement.Unknown;
        }

        private static string FindDefaultReportDirectory()
        {
            var enabled = Environment.GetEnvironmentVariable("SOLOFUS_ADVENTURER_AILAB_RUNTIME");
            if (string.Equals(enabled, "0", StringComparison.OrdinalIgnoreCase)
                || string.Equals(enabled, "false", StringComparison.OrdinalIgnoreCase))
                return null;

            var root = AppDomain.CurrentDomain.BaseDirectory;
            for (var directory = new DirectoryInfo(root); directory != null; directory = directory.Parent)
            {
                var candidate = Path.Combine(directory.FullName, "Reports", "adventurer-ai");
                if (Directory.Exists(candidate))
                    return candidate;
            }

            return null;
        }

        private struct ProfileKey : IEquatable<ProfileKey>
        {
            private readonly PlayableBreedEnum m_breed;
            private readonly AdventurerElement m_element;

            public ProfileKey(PlayableBreedEnum breed, AdventurerElement element)
            {
                m_breed = breed;
                m_element = element;
            }

            public bool Equals(ProfileKey other)
            {
                return m_breed == other.m_breed && m_element == other.m_element;
            }

            public override bool Equals(object obj)
            {
                return obj is ProfileKey && Equals((ProfileKey)obj);
            }

            public override int GetHashCode()
            {
                return ((int)m_breed * 397) ^ (int)m_element;
            }
        }
    }

    public sealed class AdventurerAiLabSpellProfile
    {
        private readonly HashSet<string> m_classes;

        private AdventurerAiLabSpellProfile(
            int spellId,
            double score,
            bool inDocumentedElementRotation,
            bool inRuntimeElementPriority,
            IEnumerable<string> classifications)
        {
            SpellId = spellId;
            Score = score;
            InDocumentedElementRotation = inDocumentedElementRotation;
            InRuntimeElementPriority = inRuntimeElementPriority;
            m_classes = new HashSet<string>(classifications ?? Enumerable.Empty<string>());
        }

        public int SpellId { get; private set; }

        public double Score { get; private set; }

        public bool InDocumentedElementRotation { get; private set; }

        public bool InRuntimeElementPriority { get; private set; }

        public bool HasAny(params string[] classifications)
        {
            return classifications != null && classifications.Any(value => m_classes.Contains(value));
        }

        public static AdventurerAiLabSpellProfile FromJson(JObject spell)
        {
            if (spell == null)
                return null;

            var spellId = (int?)spell["spellId"] ?? 0;
            if (spellId <= 0)
                return null;

            var classes = (spell["classification"] as JArray ?? new JArray())
                .Select(entry => (string)entry)
                .Where(entry => !string.IsNullOrWhiteSpace(entry))
                .ToList();

            foreach (var summonSpell in spell["summonSpells"] as JArray ?? new JArray())
            {
                foreach (var entry in summonSpell["classification"] as JArray ?? new JArray())
                {
                    var value = (string)entry;
                    if (!string.IsNullOrWhiteSpace(value))
                        classes.Add(value);
                }
            }

            return new AdventurerAiLabSpellProfile(
                spellId,
                (double?)spell["score"] ?? 0d,
                (bool?)spell["inDocumentedElementRotation"] ?? false,
                (bool?)spell["inRuntimeElementPriority"] ?? false,
                classes);
        }
    }
}
