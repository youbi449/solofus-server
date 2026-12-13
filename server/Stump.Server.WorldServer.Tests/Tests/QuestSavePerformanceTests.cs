using System;
using System.IO;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class QuestSavePerformanceTests
    {
        [Fact]
        public void QuestSave_UsesRecordIdInsteadOfQueryingTheOwnerForEveryQuest()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Quests/Quest.cs");

            Assert.Contains("database.Save(m_record);", source);
            Assert.DoesNotContain("database.Query<QuestRecord>(string.Format(QuestRecordRelator.FetchByOwner, Owner.Id))", source);
        }

        [Fact]
        public void ObjectiveSave_UsesRecordIdInsteadOfQueryingTheOwnerForEveryObjective()
        {
            var source = ReadRepositoryFile("server/stump.server.worldserver/game/Quests/QuestObjective.cs");

            Assert.Contains("database.Save(ObjectiveRecord);", source);
            Assert.DoesNotContain("QuestManager.Instance.GetStatusByOwnerId(Character.Id)", source);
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
