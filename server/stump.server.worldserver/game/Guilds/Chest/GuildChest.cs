using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Core.Extensions;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Guilds;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Handlers.Inventory;

namespace Stump.Server.WorldServer.Game.Guilds.Chest
{
    /// <summary>Definition d'un onglet du coffre (GuildChestTabs.d2o, serverType -1) : cout de deblocage et droits d'acces.</summary>
    public sealed class GuildChestTabDefinition
    {
        public int Index;
        public long Cost;
        public int OpenRight;
        public int DropRight;
        public int TakeRight;
    }

    public class GuildChestItem : PersistantItem<GuildChestItemRecord>
    {
        public GuildChestItem(GuildChestItemRecord record)
        {
            Record = record;
            if (record.Effects == null)
                record.Effects = ItemManager.Instance.GenerateItemEffects(Record.Template);
        }

        public int TabNumber => Record.TabNumber;

        public int Weight => (int)(Template.RealWeight * Stack);

        public override ObjectItem GetObjectItem()
        {
            return new ObjectItem(63, (ushort)Template.Id, Effects.Select(x => x.GetObjectEffect()).ToArray(), (uint)Guid, (uint)Stack);
        }
    }

    /// <summary>Objets de tous les onglets d'une guilde ; deux piles ne fusionnent que dans le meme onglet.</summary>
    public class GuildChestStorage : ItemsStorage<GuildChestItem>
    {
        readonly GuildChest m_chest;

        public GuildChestStorage(GuildChest chest)
        {
            m_chest = chest;
        }

        public void Load(IEnumerable<GuildChestItemRecord> records)
        {
            lock (Locker)
                foreach (var record in records)
                    Items[record.Id] = new GuildChestItem(record);
        }

        public IEnumerable<GuildChestItem> InTab(int tab) => Items.Values.Where(x => x.TabNumber == tab).ToArray();

        public GuildChestItem Stack(GuildChestItem item, bool sendMessage)
        {
            return AddItem(item, sendMessage);
        }

        public override bool IsStackable(GuildChestItem item, out GuildChestItem stackableWith)
        {
            stackableWith = Items.Values.FirstOrDefault(x => x.TabNumber == item.TabNumber && x.Template.Id == item.Template.Id && item.Effects.CompareEnumerable(x.Effects));
            return stackableWith != null;
        }

        protected override void OnItemAdded(GuildChestItem item, bool sendMessage = true)
        {
            if (sendMessage)
                m_chest.BroadcastUpdate(item);
            base.OnItemAdded(item, sendMessage);
        }

        protected override void OnItemRemoved(GuildChestItem item, bool sendMessage = true)
        {
            if (sendMessage)
                m_chest.BroadcastRemove(item);
            base.OnItemRemoved(item, sendMessage);
        }

        protected override void OnItemStackChanged(GuildChestItem item, int difference, bool sendMessage = true)
        {
            if (sendMessage)
                m_chest.BroadcastUpdate(item);
            base.OnItemStackChanged(item, difference, sendMessage);
        }
    }

    /// <summary>
    /// Coffre de guilde 2.73 : jusqu'a quatre onglets (le premier est offert, les suivants se debloquent par contributions en kamas),
    /// droits d'ouverture / depot / retrait par onglet donnes par les rangs, objets partages en direct entre les membres qui l'ont ouvert.
    /// </summary>
    public class GuildChest
    {
        /// <summary>ExchangeTypeEnum.GUILD_CHEST du client 2.73 (l'enum du serveur garde l'ancienne numerotation).</summary>
        public const sbyte ClientExchangeType = 29;
        public const int MaxTabs = 4;
        public const int MaxSlotsPerTab = 100;
        public const string DefaultTabNamePrefix = "guild.chest.tab";

        public static readonly GuildChestTabDefinition[] Definitions =
        {
            new GuildChestTabDefinition { Index = 1, Cost = 0, OpenRight = 8, DropRight = 24, TakeRight = 23 },
            new GuildChestTabDefinition { Index = 2, Cost = 7500000, OpenRight = 31, DropRight = 30, TakeRight = 29 },
            new GuildChestTabDefinition { Index = 3, Cost = 15000000, OpenRight = 32, DropRight = 33, TakeRight = 34 },
            new GuildChestTabDefinition { Index = 4, Cost = 30000000, OpenRight = 35, DropRight = 36, TakeRight = 37 },
        };

        readonly Dictionary<int, GuildChestTabRecord> m_tabRecords = new Dictionary<int, GuildChestTabRecord>();
        readonly List<GuildChestContributionRecord> m_contributions = new List<GuildChestContributionRecord>();
        readonly Dictionary<Character, int> m_viewers = new Dictionary<Character, int>();
        readonly HashSet<Character> m_contributors = new HashSet<Character>();
        readonly object m_locker = new object();

        public GuildChest(Guild guild, GuildChestRecord record, IEnumerable<GuildChestTabRecord> tabs, IEnumerable<GuildChestItemRecord> items,
            IEnumerable<GuildChestContributionRecord> contributions)
        {
            Guild = guild;
            Record = record ?? new GuildChestRecord { GuildId = guild.Id, IsNew = true };
            Storage = new GuildChestStorage(this);

            foreach (var tab in tabs)
                m_tabRecords[tab.TabNumber] = tab;
            m_contributions.AddRange(contributions);
            Storage.Load(items);
        }

        public Guild Guild { get; }

        public GuildChestRecord Record { get; }

        public GuildChestStorage Storage { get; }

        public int UnlockedTabs => Math.Max(1, Math.Min(MaxTabs, Record.UnlockedTabs));

        public long Progress => Record.Progress;

        public bool IsDirty { get; private set; }

        public IEnumerable<Character> Viewers
        {
            get { lock (m_locker) return m_viewers.Keys.ToArray(); }
        }

        public static GuildChestTabDefinition GetDefinition(int tab) => tab >= 1 && tab <= MaxTabs ? Definitions[tab - 1] : null;

        public bool IsUnlocked(int tab) => tab >= 1 && tab <= UnlockedTabs;

        /// <summary>Cout du prochain onglet a debloquer, 0 si tous le sont.</summary>
        public long NextTabCost => UnlockedTabs >= MaxTabs ? 0 : Definitions[UnlockedTabs].Cost;

        public long TotalContributions => m_contributions.Sum(x => x.Amount);

        // ---- Droits -----------------------------------------------------------------------------

        static bool HasRight(Character character, int rightId) => character.GuildMember?.Rank?.HasRight(rightId) ?? false;

        public bool CanOpen(Character character, int tab) => IsUnlocked(tab) && HasRight(character, GetDefinition(tab).OpenRight);

        public bool CanDrop(Character character, int tab) => CanOpen(character, tab) && HasRight(character, GetDefinition(tab).DropRight);

        public bool CanTake(Character character, int tab) => CanOpen(character, tab) && HasRight(character, GetDefinition(tab).TakeRight);

        public bool CanManage(Character character) => HasRight(character, GuildRank.RightManageChest);

        // ---- Onglets ----------------------------------------------------------------------------

        public string GetTabName(int tab)
        {
            return m_tabRecords.TryGetValue(tab, out var record) && !string.IsNullOrEmpty(record.Name) ? record.Name : DefaultTabNamePrefix + tab;
        }

        public int[] GetDropTypes(int tab)
        {
            if (m_tabRecords.TryGetValue(tab, out var record) && !string.IsNullOrEmpty(record.DropTypes))
                return record.GetDropTypes();
            return ItemManager.Instance.GetItemTypeIds().ToArray();
        }

        public StorageTabInformation GetTabInformation(int tab)
        {
            var definition = GetDefinition(tab);
            return new StorageTabInformation
            {
                Name = GetTabName(tab),
                TabNumber = tab,
                Picto = m_tabRecords.TryGetValue(tab, out var record) ? record.Picto : 0,
                OpenRight = definition.OpenRight,
                DropRight = definition.DropRight,
                TakeRight = definition.TakeRight,
                DropTypeLimitation = GetDropTypes(tab),
            };
        }

        public StorageTabInformation[] GetNetworkTabs()
        {
            return Enumerable.Range(1, UnlockedTabs).Select(GetTabInformation).ToArray();
        }

        public bool UpdateTab(Character character, UpdatedStorageTabInformation info)
        {
            if (!CanManage(character) || !IsUnlocked(info.TabNumber))
                return false;

            var name = (info.Name ?? string.Empty).Trim();
            if (name.Length < 1 || name.Length > 32)
                return false;

            lock (m_locker)
            {
                if (!m_tabRecords.TryGetValue(info.TabNumber, out var record))
                {
                    record = new GuildChestTabRecord { GuildId = Guild.Id, TabNumber = info.TabNumber, IsNew = true };
                    m_tabRecords[info.TabNumber] = record;
                }

                record.Name = name;
                record.Picto = info.Picto;
                record.DropTypes = string.Join(",", (info.DropTypeLimitation ?? new int[0]).Distinct().OrderBy(x => x));
                record.IsDirty = true;
                IsDirty = true;
            }

            SendTabs();
            return true;
        }

        public void SendTabs()
        {
            foreach (var viewer in Viewers)
                viewer.Client.Send(new MultiTabStorageMessage(GetNetworkTabs()));
        }

        // ---- Visionnage -------------------------------------------------------------------------

        public int GetViewedTab(Character character)
        {
            lock (m_locker)
                return m_viewers.TryGetValue(character, out var tab) ? tab : 0;
        }

        public bool Open(Character character, int tab)
        {
            if (!CanOpen(character, tab))
            {
                character.SendServerMessage("Vous n'avez pas les droits de consulter cet onglet du coffre de guilde.");
                return false;
            }

            var first = false;
            lock (m_locker)
            {
                first = !m_viewers.ContainsKey(character);
                m_viewers[character] = tab;
            }

            if (first)
            {
                character.Client.Send(new MultiTabStorageMessage(GetNetworkTabs()));
                foreach (var viewer in Viewers.Where(x => x != character))
                    viewer.Client.Send(new AddListenerOnSynchronizedStorageMessage(character.Name));
            }

            character.Client.Send(new ExchangeStartedWithMultiTabStorageMessage(MaxSlotsPerTab, tab) { ExchangeType = ClientExchangeType });
            SendTabContent(character, tab);
            character.Client.Send(new ListenersOfSynchronizedStorageMessage(Viewers.Select(x => x.Name).ToArray()));
            character.Client.Send(new GuildChestTabLastContributionMessage(0));
            return true;
        }

        public void Leave(Character character)
        {
            bool removed;
            lock (m_locker)
            {
                removed = m_viewers.Remove(character);
                m_contributors.Remove(character);
            }

            if (removed)
                foreach (var viewer in Viewers)
                    viewer.Client.Send(new RemoveListenerOnSynchronizedStorageMessage(character.Name));
        }

        void SendTabContent(Character character, int tab)
        {
            var items = Storage.InTab(tab).ToArray();
            InventoryHandler.SendItemTemplateOverlay(character.Client, items);
            character.Client.Send(new StorageInventoryContentMessage(items.Select(x => x.GetObjectItem()).ToArray(), 0));
        }

        public void BroadcastUpdate(GuildChestItem item)
        {
            foreach (var viewer in Viewers.Where(x => GetViewedTab(x) == item.TabNumber))
                InventoryHandler.SendStorageObjectUpdateMessage(viewer.Client, item);
        }

        public void BroadcastRemove(GuildChestItem item)
        {
            foreach (var viewer in Viewers.Where(x => GetViewedTab(x) == item.TabNumber))
                InventoryHandler.SendStorageObjectRemoveMessage(viewer.Client, item);
        }

        // ---- Objets -----------------------------------------------------------------------------

        public bool Deposit(Character character, int guid, int amount)
        {
            var tab = GetViewedTab(character);
            if (tab == 0 || amount <= 0 || !CanDrop(character, tab))
            {
                character.SendServerMessage("Vous n'avez pas le droit de déposer un objet dans le coffre de guilde.");
                return false;
            }

            var item = character.Inventory.TryGetItem(guid);
            if (item == null || item.IsLinkedToPlayer() || item.IsEquiped())
                return false;

            if (!GetDropTypes(tab).Contains(item.Template.Type.Id))
            {
                character.SendServerMessage("Ce type d'objet ne peut pas être déposé dans cet onglet.");
                return false;
            }

            amount = Math.Min(amount, (int)item.Stack);
            var template = item.Template;
            var effects = new List<EffectBase>(item.Effects);
            var existing = Storage.InTab(tab).FirstOrDefault(x => x.Template.Id == template.Id && effects.CompareEnumerable(x.Effects));
            if (existing == null && Storage.InTab(tab).Count() >= MaxSlotsPerTab)
            {
                character.SendServerMessage("Vous ne pouvez pas déposer d'objet dans le coffre de guilde car il est plein.");
                return false;
            }

            character.Inventory.RemoveItem(item, amount);
            Storage.AddItem(ItemManager.Instance.CreateGuildChestItem(Guild.Id, tab, template, effects, amount));
            IsDirty = true;
            Guild.Logbook.LogChest(character.Id, character.Record.Name, 0, template.Id, amount, 0, tab);
            return true;
        }

        public bool Withdraw(Character character, int guid, int amount)
        {
            var tab = GetViewedTab(character);
            if (tab == 0 || amount <= 0 || !CanTake(character, tab))
            {
                character.SendServerMessage("Vous n'avez pas le droit de retirer un objet du coffre de guilde.");
                return false;
            }

            var item = Storage.TryGetItem(guid);
            if (item == null || item.TabNumber != tab)
                return false;

            amount = Math.Min(amount, (int)item.Stack);
            amount = character.Inventory.GetMaxAddableQuantity(item.Template, amount);
            if (amount <= 0)
                return false;

            var template = item.Template;
            var effects = new List<EffectBase>(item.Effects);
            Storage.RemoveItem(item, amount);
            var returned = character.Inventory.AddItem(ItemManager.Instance.CreatePlayerItem(character, template, amount, effects));
            if (returned != null)
                character.Shortcuts.RebindUnavailableItemShortcut(returned);
            IsDirty = true;
            Guild.Logbook.LogChest(character.Id, character.Record.Name, 1, template.Id, amount, tab, 0);
            return true;
        }

        /// <summary>Deplace une pile vers un autre onglet : meme regles de retrait (onglet source) et de depot (onglet cible).</summary>
        public bool MoveToTab(Character character, int guid, int amount, int targetTab)
        {
            var tab = GetViewedTab(character);
            if (tab == 0 || targetTab == tab || amount <= 0 || !CanTake(character, tab) || !CanDrop(character, targetTab))
                return false;

            var item = Storage.TryGetItem(guid);
            if (item == null || item.TabNumber != tab || !GetDropTypes(targetTab).Contains(item.Template.Type.Id))
                return false;

            amount = Math.Min(amount, (int)item.Stack);
            var template = item.Template;
            var effects = new List<EffectBase>(item.Effects);
            var existing = Storage.InTab(targetTab).FirstOrDefault(x => x.Template.Id == template.Id && effects.CompareEnumerable(x.Effects));
            if (existing == null && Storage.InTab(targetTab).Count() >= MaxSlotsPerTab)
                return false;

            Storage.RemoveItem(item, amount);
            Storage.AddItem(ItemManager.Instance.CreateGuildChestItem(Guild.Id, targetTab, template, effects, amount));
            IsDirty = true;
            Guild.Logbook.LogChest(character.Id, character.Record.Name, 2, template.Id, amount, tab, targetTab);
            return true;
        }

        public void SelectTab(Character character, int tab)
        {
            if (!CanOpen(character, tab))
            {
                character.SendServerMessage("Vous n'avez pas les droits de consulter le coffre de guilde.");
                return;
            }

            lock (m_locker)
                m_viewers[character] = tab;

            character.Client.Send(new ExchangeStartedWithMultiTabStorageMessage(MaxSlotsPerTab, tab) { ExchangeType = ClientExchangeType });
            SendTabContent(character, tab);
        }

        // ---- Contributions ----------------------------------------------------------------------

        public void StartContribution(Character character)
        {
            lock (m_locker)
                m_contributors.Add(character);
            SendContributionState(character);
        }

        public void StopContribution(Character character)
        {
            lock (m_locker)
                m_contributors.Remove(character);
        }

        public void SendContributionState(Character character)
        {
            // Le suivi d'anciennete et de delai quotidien n'existe pas cote serveur : les deux delais sont envoyes a 0 (aucune limite).
            character.Client.Send(new GuildChestTabContributionMessage(UnlockedTabs + 1 > MaxTabs ? MaxTabs : UnlockedTabs + 1, NextTabCost, Record.Progress, 0, 0));
        }

        public void SendContributions(Character character)
        {
            character.Client.Send(new GuildChestTabContributionsMessage(
                m_contributions.Where(x => x.Amount > 0).OrderByDescending(x => x.Amount).Select(x => new Contribution { ContributorId = x.CharacterId, ContributorName = x.CharacterName, Amount = x.Amount }).ToArray()));
        }

        /// <summary>Verse des kamas vers le prochain onglet ; le total est plafonne a ce qui manque. Renvoie le montant reellement prelevé.</summary>
        public long Contribute(Character character, long amount)
        {
            if (UnlockedTabs >= MaxTabs || amount <= 0)
                return 0;

            if (!HasRight(character, GetDefinition(1).OpenRight))
                return 0;

            lock (m_locker)
                if (!m_contributors.Contains(character))
                    return 0;

            amount = Math.Min(amount, NextTabCost - Record.Progress);
            amount = Math.Min(amount, (long)character.Inventory.Kamas);
            if (amount <= 0)
                return 0;

            character.Inventory.SubKamas((ulong)amount);

            lock (m_locker)
            {
                var contribution = m_contributions.FirstOrDefault(x => x.CharacterId == character.Id);
                if (contribution == null)
                {
                    contribution = new GuildChestContributionRecord { GuildId = Guild.Id, CharacterId = character.Id, CharacterName = character.Name, IsNew = true };
                    m_contributions.Add(contribution);
                }

                contribution.Amount += amount;
                contribution.IsDirty = true;
                Record.Progress += amount;
                Record.IsDirty = true;

                var unlocked = false;
                if (Record.Progress >= NextTabCost)
                {
                    Record.UnlockedTabs = UnlockedTabs + 1;
                    Record.Progress = 0;
                    // Les contributions repartent de zero pour l'onglet suivant.
                    foreach (var old in m_contributions)
                    {
                        old.Amount = 0;
                        old.IsDirty = true;
                    }

                    unlocked = true;
                    Guild.Logbook.LogUnlockTab();
                }

                IsDirty = true;

                foreach (var listener in m_contributors.ToArray())
                {
                    SendContributionState(listener);
                    SendContributions(listener);
                }

                if (unlocked)
                    SendTabs();
            }

            return amount;
        }

        /// <summary>Remet le coffre a zero (onglet 1 seul, vide, noms par defaut, contributions effacees) ; commande de test.</summary>
        public void Reset()
        {
            lock (m_locker)
            {
                Storage.DeleteAll(false);
                Record.UnlockedTabs = 1;
                Record.Progress = 0;
                Record.IsDirty = true;
                foreach (var contribution in m_contributions)
                {
                    contribution.Amount = 0;
                    contribution.IsDirty = true;
                }

                foreach (var tab in m_tabRecords.Values)
                {
                    tab.Name = string.Empty;
                    tab.Picto = 0;
                    tab.DropTypes = string.Empty;
                    tab.IsDirty = true;
                }

                IsDirty = true;
            }
        }

        // ---- Persistance ------------------------------------------------------------------------

        public void Save(ORM.Database database)
        {
            if (!IsDirty && !Storage.Any(x => x.Record.IsNew || x.Record.IsDirty))
                return;

            if (Record.IsNew)
                database.Insert(Record);
            else if (Record.IsDirty || IsDirty)
                database.Update(Record);
            Record.IsNew = false;
            Record.IsDirty = false;

            foreach (var tab in m_tabRecords.Values.Where(x => x.IsNew || x.IsDirty).ToList())
            {
                if (tab.IsNew)
                    database.Insert(tab);
                else
                    database.Update(tab);
                tab.IsNew = false;
                tab.IsDirty = false;
            }

            foreach (var contribution in m_contributions.Where(x => x.IsNew || x.IsDirty).ToList())
            {
                if (contribution.IsNew)
                    database.Insert(contribution);
                else
                    database.Update(contribution);
                contribution.IsNew = false;
                contribution.IsDirty = false;
            }

            Storage.Save(database);
            IsDirty = false;
        }
    }
}
