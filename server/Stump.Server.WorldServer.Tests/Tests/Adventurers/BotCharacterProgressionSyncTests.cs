using System;
using System.IO;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Breeds;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class BotCharacterProgressionSyncTests
    {
        [Fact]
        public void OwnerLevelChange_SynchronizesCompanionProgressionAndEquipment()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/actors/RolePlay/Characters/BotCharacter.cs");

            Assert.Contains("m_owner.LevelChanged += OnOwnerLevelChanged;", source);
            Assert.Contains("Record.Experience = Math.Max(0, m_owner.Experience);", source);
            Assert.Contains("SyncLevelBoundsFromRecordExperience();", source);
            Assert.Contains("AdventurerEquipmentSelector.EnsureEquipped(this, ForcedElement);", source);
        }

        [Fact]
        public void CompanionDisposal_UnsubscribesOwnerLevelChange()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/actors/RolePlay/Characters/BotCharacter.cs");

            Assert.Contains("m_owner.LevelChanged -= OnOwnerLevelChanged;", source);
        }

        [Fact]
        public void RoublardLearnsRoublabotForWallControl()
        {
            var source = ReadRepositoryFile(
                "server/stump.server.worldserver/game/actors/RolePlay/Characters/BotCharacter.cs");
            var companionSource = ReadRepositoryFile(
                "server/stump.server.worldserver/game/actors/Fight/CompanionActor.cs");

            Assert.Contains("LearnDocumentedAdventurerSpellIfAvailable(PlayableBreedEnum.Roublard, 13429);", source);
            Assert.Contains("case PlayableBreedEnum.Roublard:", companionSource);
            Assert.Contains("return new[] { 13429 };", companionSource);
        }

        [Theory]
        [InlineData(25, 0)]
        [InlineData(149, 0)]
        [InlineData(150, 1)]
        public void DocumentedCompanionSpell_RespectsItsMinimumPlayerLevel(
            int characterLevel,
            byte expectedSpellLevel)
        {
            var level = CompanionActor.ResolveDocumentedCompanionSpellLevel(
                new[] { 150 },
                characterLevel);

            Assert.Equal(expectedSpellLevel, level);
        }

        [Fact]
        public void RoublardAdventurer_GetsRoublabotBeforeNormalPlayerUnlock()
        {
            var level = CompanionActor.ResolveDocumentedAdventurerSpellLevel(
                PlayableBreedEnum.Roublard,
                13429,
                new[] { 44, 97, 137 },
                40);

            Assert.Equal((byte)1, level);
        }

        [Theory]
        [InlineData(10)]
        [InlineData(200)]
        public void AdventurerBreedProgression_UsesBaseSpellAndNeverItsVariant(int characterLevel)
        {
            var pair = new BreedSpell
            {
                Spell = 12902,
                ObtainLevel = 1,
                VariantId = 12932,
                VariantLevel = 1
            };

            var spellIds = BotCharacter.ResolveAdventurerBaseBreedSpellIds(
                    new[] { pair },
                    characterLevel)
                .ToArray();

            Assert.Contains(12902, spellIds);
            Assert.DoesNotContain(12932, spellIds);
        }

        [Fact]
        public void RuntimeVariantProfile_UsesUnlockedVariantAndFallsBackToBaseUntilUnlock()
        {
            var unlocked = new BreedSpell
            {
                Spell = 12902,
                ObtainLevel = 1,
                VariantId = 12932,
                VariantLevel = 100
            };
            var locked = new BreedSpell
            {
                Spell = 12903,
                ObtainLevel = 1,
                VariantId = 12933,
                VariantLevel = 200
            };

            var spellIds = BotCharacter.ResolveAdventurerBreedSpellIds(
                    new[] { unlocked, locked },
                    150,
                    true)
                .ToArray();

            Assert.Contains(12932, spellIds);
            Assert.DoesNotContain(12902, spellIds);
            Assert.Contains(12903, spellIds);
            Assert.DoesNotContain(12933, spellIds);
        }

        private static string ReadRepositoryFile(string relativePath)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(directory.FullName, relativePath);
                if (File.Exists(candidate))
                    return File.ReadAllText(candidate);

                directory = directory.Parent;
            }

            throw new FileNotFoundException($"Unable to locate repository file '{relativePath}'.");
        }
    }
}
