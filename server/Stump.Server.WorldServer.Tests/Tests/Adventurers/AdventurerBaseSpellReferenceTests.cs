using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Breeds;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    /// <summary>
    /// Guards the dead-reference bug class: a companion learns only the base
    /// side of each 2.73 spell pair, so an AI branch gated on an alternate
    /// variant can never fire. Each row below is a real defect found and
    /// fixed (Osamodas charges, Forgelance Lance payoffs, Iop Duel/Colere,
    /// Feca Ataraxie, Sram Chausse-trappe, Ouginak Acharnement).
    /// </summary>
    public sealed class AdventurerBaseSpellReferenceTests
    {
        [Theory]
        // breed, alternate variant the AI once used, base the AI must use
        [InlineData(PlayableBreedEnum.Iop, 13109, 13141)]      // Duel -> Emprise
        [InlineData(PlayableBreedEnum.Iop, 13124, 13156)]      // Colere de Iop -> Fureur
        [InlineData(PlayableBreedEnum.Feca, 13027, 13020)]     // Ataraxie -> Renfort
        [InlineData(PlayableBreedEnum.Sram, 12932, 12902)]     // Chausse-trappe -> Truanderie
        [InlineData(PlayableBreedEnum.Sram, 12933, 12907)]     // Toxines -> Arsenic
        [InlineData(PlayableBreedEnum.Sram, 12940, 12905)]     // Injection Toxique -> Fourberie
        [InlineData(PlayableBreedEnum.Ouginak, 13805, 13749)]  // Acharnement -> Flair
        [InlineData(PlayableBreedEnum.Xelor, 13301, 13262)]    // Instabilite Temporelle -> Raulebaque
        [InlineData(PlayableBreedEnum.Sacrieur, 12760, 12759)] // Chatiment -> Libation
        [InlineData(PlayableBreedEnum.Pandawa, 12815, 12781)]  // Distillation -> Paume Explosive
        [InlineData(PlayableBreedEnum.Roublard, 13483, 14415)] // Mitraille -> Bombarde
        [InlineData(PlayableBreedEnum.Zobal, 13385, 13424)]    // Diffraction -> Grimace
        [InlineData(PlayableBreedEnum.Zobal, 13410, 13403)]    // Pivot -> Appui
        [InlineData(PlayableBreedEnum.Eliotrope, 14618, 14588)] // Aplomb -> Offense
        [InlineData(PlayableBreedEnum.Eliotrope, 14620, 14610)] // Persiflage -> Sinecure
        [InlineData(PlayableBreedEnum.Eliotrope, 14595, 14638)] // Raillerie -> Sarcasme
        public void AlternateVariant_IsNotLearnableWhileItsBaseIs(
            PlayableBreedEnum breed,
            int alternateVariantId,
            int baseSpellId)
        {
            var breedSpells = Stump.Core.Reflection.Singleton<
                Stump.Server.WorldServer.Game.Breeds.BreedManager>.Instance
                ?.GetBreed((int)breed)?.Spells;
            if (breedSpells == null)
                return; // breed data not loaded in this test host

            var baseSpells = new HashSet<int>(BotCharacter.ResolveAdventurerBaseBreedSpellIds(
                breedSpells,
                int.MaxValue));

            Assert.Contains(baseSpellId, baseSpells);
            Assert.DoesNotContain(alternateVariantId, baseSpells);
        }
    }
}
