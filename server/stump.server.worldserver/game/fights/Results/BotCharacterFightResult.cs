using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Fights.Results.Data;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Handlers.Characters;
using Stump.Server.WorldServer.Handlers.Inventory;
using NLog;

namespace Stump.Server.WorldServer.Game.Fights.Results
{
    public class BotCharacterFightResult : FightResult<CharacterFighter>
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private readonly Character m_owner;

        public BotCharacterFightResult(CharacterFighter fighter, FightOutcomeEnum outcome, FightLoot loot, Character owner)
            : base(fighter, outcome, loot)
        {
            m_owner = owner;
        }

        public Character Character => Fighter.Character;
        public new ushort Level => Character.Level;

        public override bool CanLoot(FightTeam team) => Fighter.Team == team && (!Fighter.HasLeft() || Fighter.IsDisconnected);

        public override FightResultListEntry GetFightResultListEntry()
        {
            var additionalDatas = new List<DofusProtocol.Types.FightResultAdditionalData>();

            // No experience data for adventurers - they don't gain XP
            // No PvP data for adventurers

            return new FightResultPlayerListEntry((ushort)Outcome, 0, Loot.GetFightLoot(), Id, Alive, (ushort)Level,
                additionalDatas.ToArray());
        }

        public override void Apply()
        {
            try
            {
                if (m_owner == null || m_owner.IsDisposed)
                {
                    logger.Warn($"BotCharacterFightResult: Owner is null or disposed, cannot transfer loot from adventurer {Character.Name}");
                    return;
                }

                logger.Info($"BotCharacterFightResult: Transferring loot from adventurer {Character.Name} to owner {m_owner.Name}");

                // Transfer kamas to owner
                if (Loot.Kamas > 0)
                {
                    m_owner.Inventory.AddKamas((ulong)Loot.Kamas);
                    logger.Debug($"Transferred {Loot.Kamas} kamas from adventurer {Character.Name} to owner {m_owner.Name}");
                }

                // Transfer items to owner
                foreach (var drop in Loot.Items.Values)
                {
                    // Skip display-only items
                    if (drop.IgnoreGeneration)
                        continue;

                    var template = ItemManager.Instance.TryGetTemplate(drop.ItemId);
                    if (template == null)
                    {
                        logger.Warn($"Template not found for item {drop.ItemId}");
                        continue;
                    }

                    try
                    {
                        if (template.Effects.Count > 0)
                        {
                            // Items with effects need to be created individually
                            for (var i = 0; i < drop.ProdigyAmount; i++)
                            {
                                var item = ItemManager.Instance.CreatePlayerItem(m_owner, drop.ItemId, 1, true);
                                m_owner.Inventory.AddItem(item, true);
                            }

                            for (var i = 0; i < drop.NormalAmount; i++)
                            {
                                var item = ItemManager.Instance.CreatePlayerItem(m_owner, drop.ItemId, 1, false);
                                m_owner.Inventory.AddItem(item, true);
                            }
                        }
                        else
                        {
                            // Items without effects can be stacked
                            if (drop.ProdigyAmount > 0)
                            {
                                var item = ItemManager.Instance.CreatePlayerItem(m_owner, drop.ItemId, (int)drop.ProdigyAmount, true);
                                m_owner.Inventory.AddItem(item, true);
                            }

                            if (drop.NormalAmount > 0)
                            {
                                var item = ItemManager.Instance.CreatePlayerItem(m_owner, drop.ItemId, (int)drop.NormalAmount, false);
                                m_owner.Inventory.AddItem(item, true);
                            }
                        }

                        logger.Debug($"Transferred {drop.Amount}x {template.Name} (ID: {drop.ItemId}) from adventurer {Character.Name} to owner {m_owner.Name}");
                    }
                    catch (Exception ex)
                    {
                        logger.Error($"Error transferring item {drop.ItemId} from adventurer {Character.Name} to owner {m_owner.Name}: {ex.Message}");
                    }
                }

                // Refresh owner's inventory and stats
                try
                {
                    if (m_owner.Client != null && m_owner.IsInWorld)
                    {
                        CharacterHandler.SendCharacterStatsListMessage(m_owner.Client);
                        InventoryHandler.SendInventoryContentMessage(m_owner.Client);
                    }
                }
                catch (Exception ex)
                {
                    logger.Error($"Error refreshing owner {m_owner.Name} UI after loot transfer: {ex.Message}");
                }

                // Send notification to owner about the loot transfer
                if (Loot.Kamas > 0 || Loot.Items.Values.Any())
                {
                    m_owner.SendServerMessage($"Your adventurer {Character.Name} collected loot for you!");
                }

                logger.Info($"BotCharacterFightResult: Successfully transferred all loot from adventurer {Character.Name} to owner {m_owner.Name}");
            }
            catch (Exception ex)
            {
                logger.Error($"Exception in BotCharacterFightResult.Apply for adventurer {Character.Name}: {ex.Message}");
                logger.Error($"Stack trace: {ex.StackTrace}");
            }
        }
    }
}