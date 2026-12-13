using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.Game.Adventurers
{
    public static class AdventurerElementAnalyzer
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        // EffectElement int → primary stat: Earth(1)→Str, Fire(2)→Int, Water(3)→Cha, Air(4)→Agi
        private static readonly Dictionary<int, EffectsEnum> ElementToStat = new Dictionary<int, EffectsEnum>
        {
            { 1, EffectsEnum.Effect_AddStrength },
            { 2, EffectsEnum.Effect_AddIntelligence },
            { 3, EffectsEnum.Effect_AddChance },
            { 4, EffectsEnum.Effect_AddAgility },
        };

        // Tiebreaker: Earth > Fire > Water > Air
        private static readonly int[] TiebreakerOrder = { 1, 2, 3, 4 };

        /// <summary>
        /// Analyzes a adventurer's spells and returns the EffectsEnum of the dominant element's primary stat.
        /// Fallback: EffectsEnum.Effect_AddStrength (Earth) if no elemental effects found.
        /// </summary>
        /// <param name="spells">The adventurer's spell list (from BotCharacter.Spells or CompanionActor.CompanionSpell)</param>
        /// <returns>The dominant stat EffectsEnum (e.g. Effect_AddStrength for an Earth adventurer)</returns>
        public static EffectsEnum Detect(IEnumerable<Spell> spells)
        {
            if (spells == null)
            {
                logger.Warn("AdventurerElementAnalyzer.Detect called with null spells, defaulting to Earth");
                return EffectsEnum.Effect_AddStrength;
            }

            var votes = new Dictionary<int, int>
            {
                { 1, 0 },
                { 2, 0 },
                { 3, 0 },
                { 4, 0 },
            };

            foreach (var spell in spells)
            {
                if (spell == null)
                    continue;

                var spellLevel = spell.CurrentSpellLevel;
                if (spellLevel?.Effects == null)
                    continue;

                foreach (var effect in spellLevel.Effects)
                {
                    var element = effect.EffectElement;
                    if (element > 0 && votes.ContainsKey(element))
                    {
                        votes[element]++;
                    }
                }
            }

            var totalVotes = votes.Values.Sum();
            if (totalVotes == 0)
            {
                logger.Debug("AdventurerElementAnalyzer: no elemental effects found, defaulting to Earth");
                return EffectsEnum.Effect_AddStrength;
            }

            var maxVotes = votes.Values.Max();
            var winnerElement = TiebreakerOrder.First(e => votes[e] == maxVotes);

            var result = ElementToStat[winnerElement];
            logger.Debug($"AdventurerElementAnalyzer: detected element={GetElementName(result)} (element={winnerElement}, votes={votes[winnerElement]}/{totalVotes})");

            return result;
        }

        /// <summary>
        /// Returns a human-readable element name for debug commands.
        /// </summary>
        public static string GetElementName(EffectsEnum stat)
        {
            switch (stat)
            {
                case EffectsEnum.Effect_AddStrength:
                    return "Earth (Strength)";
                case EffectsEnum.Effect_AddIntelligence:
                    return "Fire (Intelligence)";
                case EffectsEnum.Effect_AddChance:
                    return "Water (Chance)";
                case EffectsEnum.Effect_AddAgility:
                    return "Air (Agility)";
                default:
                    return $"Unknown ({stat})";
            }
        }
    }
}
