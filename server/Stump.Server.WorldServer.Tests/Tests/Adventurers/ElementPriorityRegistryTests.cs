using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Adventurers
{
    public sealed class ElementPriorityRegistryTests
    {
        [Theory]
        [InlineData(PlayableBreedEnum.Feca, AdventurerElement.Water, AdventurerElement.Air, 12976)]
        [InlineData(PlayableBreedEnum.Feca, AdventurerElement.Air, AdventurerElement.Fire, 12993)]
        [InlineData(PlayableBreedEnum.Cra, AdventurerElement.Air, AdventurerElement.Fire, 13065)]
        [InlineData(PlayableBreedEnum.Sram, AdventurerElement.Water, AdventurerElement.Air, 12940)]
        [InlineData(PlayableBreedEnum.Sram, AdventurerElement.Earth, AdventurerElement.Fire, 12905)]
        [InlineData(PlayableBreedEnum.Sram, AdventurerElement.Fire, AdventurerElement.Earth, 12902)]
        [InlineData(PlayableBreedEnum.Sram, AdventurerElement.Water, AdventurerElement.Earth, 12938)]
        public void PriorityTable_UsesActualElementForKnownDamageSpells(
            PlayableBreedEnum breed,
            AdventurerElement wrongElement,
            AdventurerElement actualElement,
            int spellId)
        {
            var wrongContext = AdventurerContext.CreateTest(breed, wrongElement);
            var actualContext = AdventurerContext.CreateTest(breed, actualElement);

            Assert.DoesNotContain(
                spellId,
                BreedElementPriorityRegistry.GetDominantElementSpells(wrongContext));
            Assert.Contains(
                spellId,
                BreedElementPriorityRegistry.GetDominantElementSpells(actualContext));
        }

        [Fact]
        public void SramFireRoute_HoldsBothLearnableFireSpells()
        {
            var context = AdventurerContext.CreateTest(PlayableBreedEnum.Sram, AdventurerElement.Fire);
            var route = BreedElementPriorityRegistry.GetDominantElementSpells(context).ToArray();

            Assert.Contains(12904, route); // Sournoiserie
            Assert.Contains(12905, route); // Fourberie
            // Coupe-gorge is the alternate of Sournoiserie and never learned.
            Assert.DoesNotContain(12935, route);
        }

        [Fact]
        public void SramEarthRoute_HoldsOnlyEarthDamageSpells()
        {
            var context = AdventurerContext.CreateTest(PlayableBreedEnum.Sram, AdventurerElement.Earth);
            var route = BreedElementPriorityRegistry.GetDominantElementSpells(context).ToArray();

            Assert.Contains(12902, route); // Truanderie
            Assert.Contains(12938, route); // Extorsion
            // Larcin is Water and Fourvoiement is Air, so neither belongs to the
            // Earth slot even though their 2.73 alternates are Earth.
            Assert.DoesNotContain(12937, route);
            Assert.DoesNotContain(12909, route);
        }

        [Theory]
        [InlineData(PlayableBreedEnum.Cra, 12841)]
        [InlineData(PlayableBreedEnum.Pandawa, 12846)]
        [InlineData(PlayableBreedEnum.Pandawa, 12857)]
        [InlineData(PlayableBreedEnum.Osamodas, 13062)]
        public void PriorityTable_DoesNotContainSpellsFromAnotherBreed(
            PlayableBreedEnum breed,
            int spellId)
        {
            var context = AdventurerContext.CreateTest(breed, AdventurerElement.Unknown);

            Assert.DoesNotContain(spellId, BreedElementPriorityRegistry.GetOrderedSpells(context));
        }

        [Theory]
        [InlineData(AdventurerElement.Fire)]
        [InlineData(AdventurerElement.Water)]
        [InlineData(AdventurerElement.Air)]
        public void Cra_NeutralPoisonOnlyBelongsToEarthRoute(AdventurerElement element)
        {
            var context = AdventurerContext.CreateTest(PlayableBreedEnum.Cra, element);

            Assert.DoesNotContain(13060, BreedElementPriorityRegistry.GetDominantElementSpells(context));
        }

        [Fact]
        public void Cra_NeutralPoisonIsAvailableInEarthRoute()
        {
            var context = AdventurerContext.CreateTest(PlayableBreedEnum.Cra, AdventurerElement.Earth);

            Assert.Contains(13060, BreedElementPriorityRegistry.GetDominantElementSpells(context));
        }
    }
}
