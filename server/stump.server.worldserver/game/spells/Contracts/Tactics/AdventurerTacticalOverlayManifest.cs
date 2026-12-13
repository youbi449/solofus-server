using System.Collections.Generic;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.Game.Spells.Contracts.Tactics
{
    public sealed class AdventurerTacticalOverlayManifest
    {
        public int Version { get; set; }
        public List<AdventurerTacticalOverlayEntry> Entries { get; } = new List<AdventurerTacticalOverlayEntry>();

        public static AdventurerTacticalOverlayManifest CreateDefault()
        {
            var manifest = new AdventurerTacticalOverlayManifest { Version = 2 };

            manifest.Entries.Add(new AdventurerTacticalOverlayEntry
            {
                BreedId = (int)PlayableBreedEnum.Osamodas,
                BreedName = PlayableBreedEnum.Osamodas.ToString(),
                SpellId = 12554,
                SpellName = "Piqûre Motivante",
                TacticalPriority = "SummonBuff",
                TargetPolicy = "OwnedSummonOnly",
                RepeatPolicy = "DenyIfWouldBeRedundant",
                PayoffHorizonTurns = 0,
                MinimumUtility = 1
            }
                .WithRequirement("RequireWouldHaveMeaningfulOutcome")
                .WithRequirement("DenyWouldBeRedundant")
                .WithRequiredEdge("TargetsOwnedEntity", "spell:12554", "entity:owned-summon")
                .WithRequiredEdge("BuffsEntity", "spell:12554", "outcome:buff:1171"));

            AddOsamodasSummon(manifest, 13998, "Prime");
            AddOsamodasSummon(manifest, 14006, "Second");
            AddOsamodasSummon(manifest, 14007, "Tierce");
            AddOsamodasSummon(manifest, 14008, "Quart");
            AddOsamodasSummon(manifest, 14009, "Quint");
            AddOsamodasSummon(manifest, 14010, "Sixte");

            return manifest;
        }

        private static void AddOsamodasSummon(
            AdventurerTacticalOverlayManifest manifest,
            int spellId,
            string spellName)
        {
            manifest.Entries.Add(new AdventurerTacticalOverlayEntry
            {
                BreedId = (int)PlayableBreedEnum.Osamodas,
                BreedName = PlayableBreedEnum.Osamodas.ToString(),
                SpellId = spellId,
                SpellName = spellName,
                TacticalPriority = "SummonSetup",
                TargetPolicy = "FreeCellWithSummonSlot",
                RepeatPolicy = "DenyEquivalentFamilyWhenExistingSummonIsSufficient",
                PayoffHorizonTurns = 1,
                MinimumUtility = 1
            }
                .WithRequirement("RequireSummonSlotAvailable")
                .WithRequirement("RequireValidFreeCell")
                .WithRequiredEdge("TriggersSpell", "spell:" + spellId, "spell:14005"));
        }
    }

    public sealed class AdventurerTacticalOverlayEntry
    {
        public int BreedId { get; set; }
        public string BreedName { get; set; }
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public string TacticalPriority { get; set; }
        public string TargetPolicy { get; set; }
        public string RepeatPolicy { get; set; }
        public int PayoffHorizonTurns { get; set; }
        public int MinimumUtility { get; set; }
        public List<string> PreferredElementFamilies { get; } = new List<string>();
        public List<string> Requirements { get; } = new List<string>();
        public List<int> ReservedFollowUpSpellIds { get; } = new List<int>();
        public List<AdventurerTacticalMechanicEdgeRef> RequiredMechanicEdges { get; } =
            new List<AdventurerTacticalMechanicEdgeRef>();

        public AdventurerTacticalOverlayEntry WithPreferredElementFamily(string family)
        {
            PreferredElementFamilies.Add(family);
            return this;
        }

        public AdventurerTacticalOverlayEntry WithRequirement(string requirement)
        {
            Requirements.Add(requirement);
            return this;
        }

        public AdventurerTacticalOverlayEntry WithReservedFollowUpSpell(int spellId)
        {
            ReservedFollowUpSpellIds.Add(spellId);
            return this;
        }

        public AdventurerTacticalOverlayEntry WithRequiredEdge(string kind, string from, string to)
        {
            RequiredMechanicEdges.Add(new AdventurerTacticalMechanicEdgeRef
            {
                Kind = kind,
                From = from,
                To = to
            });
            return this;
        }
    }

    public sealed class AdventurerTacticalMechanicEdgeRef
    {
        public string Kind { get; set; }
        public string From { get; set; }
        public string To { get; set; }
    }
}
