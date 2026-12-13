using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.Initialization;
using Stump.Server.WorldServer.Database.Npcs;
using Stump.Server.WorldServer.Database.Npcs.Actions;
using Stump.Server.WorldServer.Database.Npcs.Replies;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers;

namespace Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs
{
    public class NpcManager : DataManager<NpcManager>
    {
        private Dictionary<uint, NpcSpawn> m_npcsSpawns;
        private Dictionary<int, NpcTemplate> m_npcsTemplates;
        private Dictionary<uint, NpcActionRecord> m_npcsActions;

        // Legacy tables removed - use NpcProfileCache for dialog/reply management

        [Initialization(InitializationPass.Fifth)]
        public override void Initialize()
        {
            EnforceDbOnlyDialogSource();

            m_npcsSpawns = Database.Fetch<NpcSpawn>(NpcSpawnRelator.FetchQuery).ToDictionary(entry => entry.Id);
            m_npcsTemplates = Database.Fetch<NpcTemplate>(NpcTemplateRelator.FetchQuery).ToDictionary(entry => entry.Id);
            m_npcsActions = Database.Fetch<NpcActionRecord>(NpcActionRecordRelator.FetchQuery).ToDictionary(entry => entry.Id);

            // Legacy tables (npcs_replies, npcs_messages) are NO LONGER LOADED
            // Use NpcProfileCache for dialog/reply management instead

            // Initialize reply action parsers
            InitializeReplyParsers();
        }

        /// <summary>
        /// Register all reply action parsers
        /// Feature: 001-npc-overlay-migration
        /// </summary>
        private void InitializeReplyParsers()
        {
            DialogReplyActionRegistry.Clear();

            // Core dialog actions (Phase 4-5)
            DialogReplyActionRegistry.Register("end", new EndReplyParser());
            DialogReplyActionRegistry.Register("continue", new ContinueReplyParser());

            // Commerce & Utility (Phase 6-7)
            DialogReplyActionRegistry.Register("shop", new ShopReplyParser());
            DialogReplyActionRegistry.Register("bank", new BankReplyParser());
            DialogReplyActionRegistry.Register("teleport", new TeleportReplyParser());
            DialogReplyActionRegistry.Register("auction", new AuctionReplyParser());
            DialogReplyActionRegistry.Register("serverMarket", new ServerMarketReplyParser());
            DialogReplyActionRegistry.Register("bidhouse", new ServerMarketReplyParser());
            DialogReplyActionRegistry.Register("trade", new TradeReplyParser());
            DialogReplyActionRegistry.Register("exchange", new ExchangeReplyParser());

            // Quest & Gameplay (Phase 8-9) - Complete migration
            DialogReplyActionRegistry.Register("quest", new QuestReplyParser());
            DialogReplyActionRegistry.Register("fight", new FightReplyParser());
            DialogReplyActionRegistry.Register("dopeul", new DopeulReplyParser());
            DialogReplyActionRegistry.Register("mine_cart", new MineCartReplyParser());
            var krtekMineParser = new KrtekMineReplyParser();
            DialogReplyActionRegistry.Register("krtek_mine_ask", krtekMineParser);
            DialogReplyActionRegistry.Register("krtek_mine_enter", krtekMineParser);
            DialogReplyActionRegistry.Register("roublard_church_entry", new RoublardChurchEntryReplyParser());
            var adventurerParser = new AdventurerReplyParser();
            DialogReplyActionRegistry.Register("adventurer", adventurerParser);
            // Keep old DB dialogs working after the companion -> adventurer rename.
            DialogReplyActionRegistry.Register("companion", adventurerParser);

            // Character progression & inventory (Phase 9)
            DialogReplyActionRegistry.Register("addSpell", new AddSpellReplyParser());
            DialogReplyActionRegistry.Register("deleteItem", new DeleteItemReplyParser());
            DialogReplyActionRegistry.Register("addItem", new AddItemReplyParser());
            DialogReplyActionRegistry.Register("restat", new RestatReplyParser());
            DialogReplyActionRegistry.Register("prestige", new PrestigeReplyParser());
            DialogReplyActionRegistry.Register("alignment", new AlignmentReplyParser());

            // Rewards & Titles (Phase 10 - T076-T077)
            DialogReplyActionRegistry.Register("giveTitle", new GiveTitleReplyParser());
            DialogReplyActionRegistry.Register("giveOrnament", new GiveOrnamentReplyParser());

            // Character resets (Phase 10 - T078-T079)
            DialogReplyActionRegistry.Register("spellReset", new SpellResetReplyParser());
            DialogReplyActionRegistry.Register("lightRestat", new LightRestatReplyParser());

            // Specialized systems (Phase 10 - T080-T085)
            DialogReplyActionRegistry.Register("ascension", new AscensionReplyParser());
            DialogReplyActionRegistry.Register("angel", new AngelReplyParser());
            DialogReplyActionRegistry.Register("demon", new DemonReplyParser());
            DialogReplyActionRegistry.Register("neutral", new NeutralReplyParser());
            DialogReplyActionRegistry.Register("rankReward", new RankRewardReplyParser());
            DialogReplyActionRegistry.Register("pepiteAdd", new PepiteAddReplyParser());

            // NPC Primary Actions - Map to NpcActionTypeEnum (Phase 11 - Primary Actions System)
            DialogReplyActionRegistry.Register("talk", new TalkReplyParser());
            DialogReplyActionRegistry.Register("petResurrect", new PetResurrectReplyParser());
            DialogReplyActionRegistry.Register("mountTrade", new MountTradeReplyParser());
            DialogReplyActionRegistry.Register("viewHouses", new ViewHousesReplyParser());
            DialogReplyActionRegistry.Register("viewPaddock", new ViewPaddockReplyParser());
            DialogReplyActionRegistry.Register("petDropCollect", new PetDropCollectReplyParser());

            // Adventurer recruitment (NPC-based adventurer summon)
            var recruitAdventurerParser = new RecruitAdventurerReplyParser();
            DialogReplyActionRegistry.Register("recruitAdventurer", recruitAdventurerParser);
            DialogReplyActionRegistry.Register("recruitCompanion", recruitAdventurerParser);

            // Dungeon Guardian System (Phase 12 - Dungeon Entry)
            DialogReplyActionRegistry.Register("dungeon_teleport", new DungeonTeleportReplyParser());
            DialogReplyActionRegistry.Register("blop_entry", new BlopEntryReplyParser());
            DialogReplyActionRegistry.Register("blop_boss_teleport", new BlopBossTeleportReplyParser());
            DialogReplyActionRegistry.Register("guild_temple_access", new GuildTempleAccessReplyParser());

            // Bounty Board System - accepts bounty contracts
            DialogReplyActionRegistry.Register("bounty:board:mode", new BountyBoardModeReplyParser());
            DialogReplyActionRegistry.Register("bounty:ambush:set", new BountyBoardModeReplyParser());
            DialogReplyActionRegistry.Register("bounty:board:menu", new BountyBoardModeReplyParser());
            var bountyCycleParser = new BountyCycleReplyParser();
            DialogReplyActionRegistry.Register("bounty:cycle:select", bountyCycleParser);
            DialogReplyActionRegistry.Register("bounty:cycle:later", bountyCycleParser);
            DialogReplyActionRegistry.Register("bounty:cycle:open", bountyCycleParser);
            DialogReplyActionRegistry.Register("bounty:cycle:gladiator-mode", bountyCycleParser);
            DialogReplyActionRegistry.Register("bounty:accept", new BountyAcceptReplyParser());
            DialogReplyActionRegistry.Register("bounty:progress", new BountyProgressReplyParser());
            DialogReplyActionRegistry.Register("bounty:turnin", new BountyTurnInReplyParser());
            DialogReplyActionRegistry.Register("bounty:refresh", new BountyRefreshReplyParser());
            DialogReplyActionRegistry.Register("bounty:abandon:confirm", new BountyAbandonConfirmReplyParser());
            DialogReplyActionRegistry.Register("bounty:abandon:yes", new BountyAbandonDecisionReplyParser());
            DialogReplyActionRegistry.Register("bounty:abandon:no", new BountyAbandonDecisionReplyParser());

            // All parsers now registered for complete overlay system support
        }

        /// <summary>
        /// Bloque le démarrage si des CSV legacy sont encore remplis : on impose la base comme unique source.
        /// </summary>
        private void EnforceDbOnlyDialogSource()
        {
            var legacyCount = Database.ExecuteScalar<int>(
                "SELECT COUNT(*) FROM npcs_templates WHERE COALESCE(DialogMessagesIdCSV, '') <> '' OR COALESCE(DialogRepliesIdCSV, '') <> ''");

            if (legacyCount > 0)
            {
                throw new InvalidOperationException(
                    $"NpcManager refuse de démarrer : {legacyCount} templates contiennent encore des DialogMessagesIdCSV/DialogRepliesIdCSV. " +
                    "Lance la migration big bang (migrateLegacyNpcDialogs.js) puis vide ces colonnes pour passer en mode DB unique.");
            }
        }

        public NpcSpawn GetNpcSpawn(uint id)
        {
            NpcSpawn spawn;
            if (m_npcsSpawns.TryGetValue(id, out spawn))
                return spawn;

            return spawn;
        }

        public NpcSpawn GetOneNpcSpawn(Predicate<NpcSpawn> predicate)
        {
            return m_npcsSpawns.Values.SingleOrDefault(entry => predicate(entry));
        }

        public IEnumerable<NpcSpawn> GetNpcSpawns()
        {
            return m_npcsSpawns.Values;
        }

        public IEnumerable<NpcTemplate> GetNpcTemplates()
        {
            return m_npcsTemplates.Values;
        }

        public NpcTemplate GetNpcTemplate(int id)
        {
            NpcTemplate template;
            return m_npcsTemplates.TryGetValue(id, out template) ? template : template;
        }

        public NpcTemplate GetNpcTemplate(string name, bool ignorecase)
        {
            return
                m_npcsTemplates.Values.FirstOrDefault(entry => entry.Name.Equals(name,
                                                                                 ignorecase
                                                                                     ? StringComparison.InvariantCultureIgnoreCase
                                                                                     : StringComparison.InvariantCulture));
        }

        public List<NpcActionRecord> GetNpcActionsRecords(int id)
        {
            return m_npcsActions.Where(entry => entry.Value.NpcId == id).Select(entry => entry.Value).ToList();
        }

        public List<NpcActionDatabase> GetNpcActions(int id)
        {
            return m_npcsActions.Where(entry => entry.Value.NpcId == id).Select(entry => entry.Value.GenerateAction()).ToList();
        }

        /// <summary>
        /// Get a single NpcAction by its action record id
        /// Returns null if not found
        /// </summary>
        public NpcActionDatabase GetNpcAction(int actionId)
        {
            if (m_npcsActions == null)
                return null;

            NpcActionRecord record;
            uint key = (uint)actionId;
            if (m_npcsActions.TryGetValue(key, out record))
            {
                return record.GenerateAction();
            }

            return null;
        }

        public void AddNpcSpawn(NpcSpawn spawn)
        {
            Database.Insert(spawn);
            m_npcsSpawns.Add(spawn.Id, spawn);
        }

        public void RemoveNpcSpawn(NpcSpawn spawn)
        {
            Database.Delete(spawn);
            m_npcsSpawns.Remove(spawn.Id);
        }

        public void AddNpcAction(NpcActionDatabase action)
        {
            Database.Insert(action.Record);
            m_npcsActions.Add(action.Record.Id, action.Record);
        }

        public void RemoveNpcAction(NpcActionDatabase action)
        {
            Database.Delete(action);
            m_npcsActions.Remove(action.Record.Id);
        }
    }
}
