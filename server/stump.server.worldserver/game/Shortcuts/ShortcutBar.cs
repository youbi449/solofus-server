using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Stump.Core.Extensions;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Shortcuts;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Handlers.Shortcuts;
using Shortcut = Stump.Server.WorldServer.Database.Shortcuts.Shortcut;

namespace Stump.Server.WorldServer.Game.Shortcuts
{
    public class ShortcutBar
    {
        public const int MaxSlot = 40;

        private readonly object m_locker = new object();
        private readonly Queue<Shortcut> m_shortcutsToDelete = new Queue<Shortcut>();
        private Dictionary<int, SpellShortcut> m_spellShortcuts = new Dictionary<int, SpellShortcut>();
        private Dictionary<int, SpellShortcut> m_CustomspellShortcuts = new Dictionary<int, SpellShortcut>();
        private Dictionary<int, ItemShortcut> m_itemShortcuts = new Dictionary<int, ItemShortcut>();
        private Dictionary<int, PresetShortcut> m_presetShortcuts = new Dictionary<int, PresetShortcut>();

        public ShortcutBar(Character owner)
        {
            Owner = owner;
        }

        public Character Owner
        {
            get;
            private set;
        }

        public IReadOnlyDictionary<int, SpellShortcut> SpellsShortcuts
        {
            get
            {
                if (m_CustomspellShortcuts.Count > 0) return new ReadOnlyDictionary<int, SpellShortcut>(m_CustomspellShortcuts);
                return new ReadOnlyDictionary<int, SpellShortcut>(m_spellShortcuts);
            }
        }

        public IReadOnlyDictionary<int, ItemShortcut> ItemsShortcuts
        {
            get { return new ReadOnlyDictionary<int, ItemShortcut>(m_itemShortcuts); }
        }

        public IReadOnlyDictionary<int, PresetShortcut> PresetShortcuts
        {
            get { return new ReadOnlyDictionary<int, PresetShortcut>(m_presetShortcuts); }
        }

        internal void Load()
        {
            var database = WorldServer.Instance.DBAccessor.Database;

            m_spellShortcuts = database.Query<SpellShortcut>(string.Format(SpellShortcutRelator.FetchByOwner, Owner.Id)).DistinctBy(x => x.Slot).ToDictionary(x => x.Slot);
            m_itemShortcuts = database.Query<ItemShortcut>(string.Format(ItemShortcutRelator.FetchByOwner, Owner.Id)).DistinctBy(x => x.Slot).ToDictionary(x => x.Slot);
            m_presetShortcuts = database.Query<PresetShortcut>(string.Format(PresetShortcutRelator.FetchByOwner, Owner.Id)).DistinctBy(x => x.Slot).ToDictionary(x => x.Slot);

            var inventoryTemplateIdsByGuid = Owner.Inventory.GetItems()
                .ToDictionary(item => item.Guid, item => item.Template.Id);
            if (ReconcileLoadedItemShortcuts(m_itemShortcuts.Values, inventoryTemplateIdsByGuid))
                Save();
        }

        public void AddShortcut(ShortcutBarEnum barType, DofusProtocol.Types.Shortcut shortcut)
        {
            // do not ask me why i use a sbyte, they are fucking idiots
            if (shortcut is ShortcutSpell && barType == ShortcutBarEnum.SPELL_SHORTCUT_BAR)
                AddSpellShortcut(shortcut.Slot, (short)((ShortcutSpell)shortcut).SpellId);
            else if (shortcut is ShortcutObjectItem && barType == ShortcutBarEnum.GENERAL_SHORTCUT_BAR)
            {
                var item = Owner.Inventory.TryGetItem(((ShortcutObjectItem)shortcut).ItemUID);

                if (item != null)
                    AddItemShortcut(shortcut.Slot, item);
                else
                    ShortcutHandler.SendShortcutBarAddErrorMessage(Owner.Client);
            }
            else if (shortcut is ShortcutObjectPreset && barType == ShortcutBarEnum.GENERAL_SHORTCUT_BAR)
                AddPresetShortcut(shortcut.Slot, ((ShortcutObjectPreset)shortcut).PresetId);
            else
            {
                ShortcutHandler.SendShortcutBarAddErrorMessage(Owner.Client);
            }
        }



        public void RemoveShortcut(ShortcutBarEnum barType, int slot)
        {
            var shortcut = GetShortcut(barType, slot);

            if (shortcut == null)
                return;

            switch (barType)
            {
                case ShortcutBarEnum.SPELL_SHORTCUT_BAR:
                    m_spellShortcuts.Remove(slot);
                    break;
                case ShortcutBarEnum.GENERAL_SHORTCUT_BAR:
                    {
                        if (shortcut is ItemShortcut)
                            m_itemShortcuts.Remove(slot);
                        else if (shortcut is PresetShortcut)
                            m_presetShortcuts.Remove(slot);
                    }

                    break;
            }
            m_shortcutsToDelete.Enqueue(shortcut);

            ShortcutHandler.SendShortcutBarRemovedMessage(Owner.Client, barType, slot);
        }

        public void AddSpellShortcut(int slot, short spellId, bool Custom = false)
        {
            if (!IsSlotFree(slot, ShortcutBarEnum.SPELL_SHORTCUT_BAR))
                RemoveShortcut(ShortcutBarEnum.SPELL_SHORTCUT_BAR, slot);

            var shortcut = new SpellShortcut(Owner.Record, slot, spellId);

            if (Custom) m_CustomspellShortcuts.Add(slot, shortcut);
            else m_spellShortcuts.Add(slot, shortcut);

            if (m_CustomspellShortcuts.Count < 1) ShortcutHandler.SendShortcutBarRefreshMessage(Owner.Client, ShortcutBarEnum.SPELL_SHORTCUT_BAR, shortcut);
        }

        public void SwapSpellShortcuts(short previousspellId, short newspellId)
        {
            var previouslist = GetShortcuts(ShortcutBarEnum.SPELL_SHORTCUT_BAR).Where(x => (x as SpellShortcut).SpellId == previousspellId);

            if (previouslist == null || previouslist.Count() == 0) return;

            foreach (var shortcut in previouslist)
            {
                (shortcut as SpellShortcut).SpellId = newspellId;
                ShortcutHandler.SendShortcutBarRefreshMessage(Owner.Client, ShortcutBarEnum.SPELL_SHORTCUT_BAR, shortcut);
            }
        }

        public void ResetCustomSpellsShortcuts()
        {
            m_CustomspellShortcuts.Clear();
        }

        public void AddItemShortcut(int slot, BasePlayerItem item)
        {
            if (!IsSlotFree(slot, ShortcutBarEnum.GENERAL_SHORTCUT_BAR))
                RemoveShortcut(ShortcutBarEnum.GENERAL_SHORTCUT_BAR, slot);

            var shortcut = new ItemShortcut(Owner.Record, slot, item.Template.Id, item.Guid);

            m_itemShortcuts.Add(slot, shortcut);
            ShortcutHandler.SendShortcutBarRefreshMessage(Owner.Client, ShortcutBarEnum.GENERAL_SHORTCUT_BAR, shortcut);
        }

        public void MarkItemShortcutUnavailable(BasePlayerItem item)
        {
            if (item == null)
                return;

            var shortcuts = FindShortcutsForRemovedItem(m_itemShortcuts.Values, item.Guid);
            if (shortcuts.Length == 0)
                return;

            foreach (var shortcut in shortcuts)
            {
                shortcut.ItemGuid = 0;
                ShortcutHandler.SendShortcutBarRefreshMessage(Owner.Client, ShortcutBarEnum.GENERAL_SHORTCUT_BAR, shortcut);
            }

            Save();
            SendGeneralShortcutBarContent();
        }

        public void RefreshItemShortcut(BasePlayerItem item)
        {
            if (item == null)
                return;

            foreach (var shortcut in FindShortcutsForRemovedItem(m_itemShortcuts.Values, item.Guid))
                ShortcutHandler.SendShortcutBarRefreshMessage(Owner.Client, ShortcutBarEnum.GENERAL_SHORTCUT_BAR, shortcut);

            SendGeneralShortcutBarContent();
        }

        public void RebindUnavailableItemShortcut(BasePlayerItem item)
        {
            if (item == null)
                return;

            var shortcuts = FindShortcutsForAddedItem(m_itemShortcuts.Values, item.Template.Id);
            if (shortcuts.Length == 0)
                return;

            foreach (var shortcut in shortcuts)
            {
                shortcut.ItemGuid = item.Guid;
                ShortcutHandler.SendShortcutBarRefreshMessage(Owner.Client, ShortcutBarEnum.GENERAL_SHORTCUT_BAR, shortcut);
            }

            // Persist on the IO pool: harvest EndExecute runs on the area timer and
            // must not touch the shared MySQL connection (open DataReader races).
            WorldServer.Instance.IOTaskPool.AddMessage(Save);
            SendGeneralShortcutBarContent();
        }

        internal static DofusProtocol.Types.Shortcut[] CreateNetworkSnapshot(IEnumerable<Shortcut> shortcuts)
        {
            return (shortcuts ?? Enumerable.Empty<Shortcut>())
                .Where(shortcut => shortcut != null)
                .OrderBy(shortcut => shortcut.Slot)
                .Select(shortcut => shortcut.GetNetworkShortcut())
                .ToArray();
        }

        internal static ItemShortcut[] FindShortcutsForRemovedItem(IEnumerable<ItemShortcut> shortcuts, int itemGuid)
        {
            return (shortcuts ?? Enumerable.Empty<ItemShortcut>())
                .Where(shortcut => shortcut != null && shortcut.ItemGuid == itemGuid)
                .ToArray();
        }

        internal static ItemShortcut[] FindShortcutsForAddedItem(IEnumerable<ItemShortcut> shortcuts, int itemTemplateId)
        {
            return (shortcuts ?? Enumerable.Empty<ItemShortcut>())
                .Where(shortcut => shortcut != null
                    && shortcut.ItemGuid == 0
                    && shortcut.ItemTemplateId == itemTemplateId)
                .ToArray();
        }

        internal static bool ReconcileLoadedItemShortcuts(
            IEnumerable<ItemShortcut> shortcuts,
            IReadOnlyDictionary<int, int> inventoryTemplateIdsByGuid)
        {
            var currentItems = inventoryTemplateIdsByGuid ??
                new ReadOnlyDictionary<int, int>(new Dictionary<int, int>());
            var itemGuidsByTemplate = currentItems
                .GroupBy(item => item.Value)
                .ToDictionary(
                    group => group.Key,
                    group => group.OrderBy(item => item.Key).First().Key);
            var changed = false;

            foreach (var shortcut in shortcuts ?? Enumerable.Empty<ItemShortcut>())
            {
                if (shortcut == null)
                    continue;

                int currentTemplateId;
                if (currentItems.TryGetValue(shortcut.ItemGuid, out currentTemplateId) &&
                    currentTemplateId == shortcut.ItemTemplateId)
                {
                    continue;
                }

                int replacementGuid;
                var expectedGuid = itemGuidsByTemplate.TryGetValue(shortcut.ItemTemplateId, out replacementGuid)
                    ? replacementGuid
                    : 0;
                if (shortcut.ItemGuid == expectedGuid)
                    continue;

                shortcut.ItemGuid = expectedGuid;
                changed = true;
            }

            return changed;
        }

        public void AddPresetShortcut(int slot, int presetId)
        {
            if (!IsSlotFree(slot, ShortcutBarEnum.GENERAL_SHORTCUT_BAR))
                RemoveShortcut(ShortcutBarEnum.GENERAL_SHORTCUT_BAR, slot);

            var shortcut = new PresetShortcut(Owner.Record, slot, presetId);

            m_presetShortcuts.Add(slot, shortcut);
            ShortcutHandler.SendShortcutBarRefreshMessage(Owner.Client, ShortcutBarEnum.GENERAL_SHORTCUT_BAR, shortcut);
        }

        public void SwapShortcuts(ShortcutBarEnum barType, int slot, int newSlot)
        {
            if (IsSlotFree(slot, barType))
                return;

            var shortcutToSwitch = GetShortcut(barType, slot);
            var shortcutDestination = GetShortcut(barType, newSlot);

            RemoveInternal(shortcutToSwitch);
            RemoveInternal(shortcutDestination);

            SwapShortcutSlots(shortcutToSwitch, shortcutDestination, slot, newSlot);

            if (shortcutDestination != null)
                AddInternal(shortcutDestination);

            AddInternal(shortcutToSwitch);

            // Send one final snapshot. The client redraws after every shortcut
            // message, so intermediate remove/refresh packets create a stale
            // tooltip and make the icon disappear during the drag.
            ShortcutHandler.SendShortcutBarContentMessage(Owner.Client, barType);
        }

        internal static void SwapShortcutSlots(Shortcut source, Shortcut destination, int sourceSlot, int destinationSlot)
        {
            if (destination != null)
                destination.Slot = sourceSlot;

            source.Slot = destinationSlot;
        }



        private void AddInternal(Shortcut shortcut)
        {
            if (shortcut is SpellShortcut && !m_spellShortcuts.ContainsKey(shortcut.Slot))
                m_spellShortcuts.Add(shortcut.Slot, (SpellShortcut)shortcut);
            else if (shortcut is ItemShortcut && !m_itemShortcuts.ContainsKey(shortcut.Slot))
                m_itemShortcuts.Add(shortcut.Slot, (ItemShortcut)shortcut);
            else if (shortcut is PresetShortcut && !m_presetShortcuts.ContainsKey(shortcut.Slot))
                m_presetShortcuts.Add(shortcut.Slot, (PresetShortcut)shortcut);
        }

        private void SendGeneralShortcutBarContent()
        {
            ShortcutHandler.SendShortcutBarContentMessage(Owner.Client, ShortcutBarEnum.GENERAL_SHORTCUT_BAR);
        }

        private void RemoveInternal(Shortcut shortcut)
        {
            if (shortcut is SpellShortcut)
            {
                m_spellShortcuts.Remove(shortcut.Slot);
                return;
            }

            if (shortcut is ItemShortcut)
            {
                m_itemShortcuts.Remove(shortcut.Slot);
                return;
            }

            if (shortcut is PresetShortcut)
            {
                m_presetShortcuts.Remove(shortcut.Slot);
                return;
            }
        }

        public int GetNextFreeSlot(ShortcutBarEnum barType)
        {
            for (var i = 0; i < MaxSlot; i++)
            {
                if (IsSlotFree(i, barType))
                    return i;
            }

            return MaxSlot;
        }

        public bool IsSlotFree(int slot, ShortcutBarEnum barType)
        {
            switch (barType)
            {
                case ShortcutBarEnum.SPELL_SHORTCUT_BAR:
                    return !m_spellShortcuts.ContainsKey(slot);
                case ShortcutBarEnum.GENERAL_SHORTCUT_BAR:
                    return !m_itemShortcuts.ContainsKey(slot) && !m_presetShortcuts.ContainsKey(slot);
            }

            return true;
        }

        public Shortcut GetShortcut(ShortcutBarEnum barType, int slot)
        {
            switch (barType)
            {
                case ShortcutBarEnum.SPELL_SHORTCUT_BAR:
                    return GetSpellShortcut(slot);
                case ShortcutBarEnum.GENERAL_SHORTCUT_BAR:
                    {
                        var shortcut = GetItemShortcut(slot);
                        if (shortcut == null)
                            return GetPresetShortcut(slot);

                        return shortcut;
                    }
                default:
                    return null;
            }
        }

        public IEnumerable<Shortcut> GetShortcuts(ShortcutBarEnum barType)
        {
            switch (barType)
            {
                case ShortcutBarEnum.SPELL_SHORTCUT_BAR:
                    return m_CustomspellShortcuts.Count > 0 ? m_CustomspellShortcuts.Values : m_spellShortcuts.Values;
                case ShortcutBarEnum.GENERAL_SHORTCUT_BAR:
                    return m_itemShortcuts.Values.Concat<Shortcut>(m_presetShortcuts.Values);
                default:
                    return new Shortcut[0];
            }
        }

        public SpellShortcut GetSpellShortcut(int slot)
        {
            SpellShortcut shortcut;
            if (m_CustomspellShortcuts.Count > 0) return m_CustomspellShortcuts.TryGetValue(slot, out shortcut) ? shortcut : null;
            return m_spellShortcuts.TryGetValue(slot, out shortcut) ? shortcut : null;
        }

        public ItemShortcut GetItemShortcut(int slot)
        {
            ItemShortcut shortcut;
            return m_itemShortcuts.TryGetValue(slot, out shortcut) ? shortcut : null;
        }

        public PresetShortcut GetPresetShortcut(int slot)
        {
            PresetShortcut shortcut;
            return m_presetShortcuts.TryGetValue(slot, out shortcut) ? shortcut : null;
        }

        public void Save()
        {
            lock (m_locker)
            {
                var database = WorldServer.Instance.DBAccessor.Database;
                foreach (var shortcut in m_itemShortcuts.Where(shortcut => shortcut.Value.IsDirty || shortcut.Value.IsNew).ToArray())
                {
                    database.Save(shortcut.Value);
                }

                foreach (var shortcut in m_spellShortcuts.Where(shortcut => shortcut.Value.IsDirty || shortcut.Value.IsNew).ToArray())
                {
                    database.Save(shortcut.Value);
                }

                foreach (var shortcut in m_presetShortcuts.Where(shortcut => shortcut.Value.IsDirty || shortcut.Value.IsNew).ToArray())
                {
                    database.Save(shortcut.Value);
                }

                while (m_shortcutsToDelete.Count > 0)
                {
                    var record = m_shortcutsToDelete.Dequeue();

                    if (record != null)
                        database.Delete(record);
                }
            }
        }
    }
}
