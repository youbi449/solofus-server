using System;
using System.Collections.Generic;
using Stump.Server.WorldServer.Database.Npcs.Profiles;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class NpcDialogProfileBankerTests
    {
        [Fact]
        public void GetDefaultScene_UsesBankSceneForBankerEvenWhenGreetingExists()
        {
            var profile = new NpcDialogProfile(
                new NpcProfileRecord { TemplateId = 100, Kind = "banker" },
                new[]
                {
                    CreateScene(1, "bank:default", 1000),
                    CreateScene(2, "greeting", null)
                },
                Array.Empty<DialogReplyRecord>(),
                null);

            var selectedScene = profile.GetDefaultScene();

            Assert.NotNull(selectedScene);
            Assert.Equal("bank:default", selectedScene.SceneKey);
        }

        private static DialogSceneRecord CreateScene(int id, string sceneKey, int? priority)
        {
            return new DialogSceneRecord
            {
                Id = id,
                NpcTemplateId = 100,
                SceneKey = sceneKey,
                PriorityOverride = priority,
                MessageLangId = id,
                ParametersJson = "[]",
                IsEnabled = true,
                UpdatedAt = DateTime.UtcNow
            };
        }
    }
}
