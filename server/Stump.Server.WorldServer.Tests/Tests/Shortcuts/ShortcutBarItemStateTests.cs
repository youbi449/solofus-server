using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Shortcuts;
using Stump.Server.WorldServer.Game.Shortcuts;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Shortcuts
{
    public sealed class ShortcutBarItemStateTests
    {
        [Fact]
        public void RemovedItem_FindsEveryShortcutBoundToItsUniqueId()
        {
            var expected = new[]
            {
                CreateShortcut(2, 100, 501),
                CreateShortcut(3, 100, 501)
            };
            var shortcuts = new[]
            {
                CreateShortcut(1, 100, 500),
                expected[0],
                expected[1]
            };

            var result = ShortcutBar.FindShortcutsForRemovedItem(shortcuts, 501);

            Assert.Equal(expected, result);
        }

        [Fact]
        public void AddedItem_FindsEveryUnavailableShortcutOfTheSameTemplate()
        {
            var expected = new[]
            {
                CreateShortcut(2, 100, 0),
                CreateShortcut(4, 100, 0)
            };
            var shortcuts = new[]
            {
                CreateShortcut(1, 100, 500),
                CreateShortcut(3, 200, 0),
                expected[0],
                expected[1]
            };

            var result = ShortcutBar.FindShortcutsForAddedItem(shortcuts, 100);

            Assert.Equal(expected, result);
        }

        [Fact]
        public void LoadedShortcuts_RebindStaleIdsAndClearMissingItems()
        {
            var staleFirst = CreateShortcut(2, 312, 302700);
            var staleSecond = CreateShortcut(3, 312, 301602);
            var missing = CreateShortcut(10, 421, 302862);
            var valid = CreateShortcut(11, 999, 900);
            var shortcuts = new[] { staleFirst, staleSecond, missing, valid };
            var inventoryTemplateIdsByGuid = new Dictionary<int, int>
            {
                [303915] = 312,
                [900] = 999
            };

            var changed = ShortcutBar.ReconcileLoadedItemShortcuts(
                shortcuts,
                inventoryTemplateIdsByGuid);

            Assert.True(changed);
            Assert.Equal(303915, staleFirst.ItemGuid);
            Assert.Equal(303915, staleSecond.ItemGuid);
            Assert.Equal(0, missing.ItemGuid);
            Assert.Equal(900, valid.ItemGuid);
        }

        [Fact]
        public void LoadedShortcuts_WithCurrentIdsRemainUnchanged()
        {
            var shortcut = CreateShortcut(2, 312, 303915);
            var inventoryTemplateIdsByGuid = new Dictionary<int, int>
            {
                [303915] = 312
            };

            var changed = ShortcutBar.ReconcileLoadedItemShortcuts(
                new[] { shortcut },
                inventoryTemplateIdsByGuid);

            Assert.False(changed);
            Assert.Equal(303915, shortcut.ItemGuid);
        }

        [Fact]
        public void ClientSnapshot_KeepsAvailableAndUnavailableItemShortcuts()
        {
            var snapshot = ShortcutBar.CreateNetworkSnapshot(new[]
            {
                CreateShortcut(5, 312, 303915),
                CreateShortcut(2, 421, 0)
            });

            var shortcuts = snapshot.Cast<ShortcutObjectItem>().ToArray();

            Assert.Equal(new sbyte[] { 2, 5 }, shortcuts.Select(shortcut => shortcut.Slot).ToArray());
            Assert.Equal(0, shortcuts[0].ItemUID);
            Assert.Equal(421, shortcuts[0].ItemGID);
            Assert.Equal(303915, shortcuts[1].ItemUID);
            Assert.Equal(312, shortcuts[1].ItemGID);
        }

        [Fact]
        public void SwapShortcutSlots_MovesBothShortcutsToTheirFinalSlots()
        {
            var source = CreateShortcut(2, 312, 303915);
            var destination = CreateShortcut(7, 421, 900);

            ShortcutBar.SwapShortcutSlots(source, destination, 2, 7);

            Assert.Equal(7, source.Slot);
            Assert.Equal(2, destination.Slot);
        }

        private static ItemShortcut CreateShortcut(int slot, int templateId, int itemGuid)
        {
            return new ItemShortcut
            {
                Slot = slot,
                ItemTemplateId = templateId,
                ItemGuid = itemGuid
            };
        }
    }
}
