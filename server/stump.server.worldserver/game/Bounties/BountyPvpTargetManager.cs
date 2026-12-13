using Stump.Server.WorldServer.Game.Adventurers;
using System;
using System.Linq;
using System.Reflection;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Enums.Custom;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Arena;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Fights.Results;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Companions;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Handlers.PvP;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public static class BountyPvpTargetManager
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly Random RewardRng = new Random();
        internal const double SeekItemDropChance = 0.20d;
        private static readonly System.Collections.Generic.Dictionary<int, string> RewardItemNames =
            Enum.GetValues(typeof(BountyRarity)).Cast<BountyRarity>().SelectMany(GetGaletEntries)
                .GroupBy(entry => entry.ItemId).ToDictionary(group => group.Key, group => group.First().Name);

        internal static bool IsRewardItem(int itemId)
        {
            return itemId == (int)ItemIdEnum.ORDRE_DEXECUTION_10085 || RewardItemNames.ContainsKey(itemId);
        }

        internal static string GetRewardItemName(int itemId)
        {
            return itemId == (int)ItemIdEnum.ORDRE_DEXECUTION_10085 ? "Ordre d'exécution"
                : RewardItemNames.TryGetValue(itemId, out var name) ? name : null;
        }

        public static void EnsureTable()
        {
            try
            {
                var server = WorldServer.Instance;
                if (server?.DBAccessor?.Database == null)
                    return;

                server.IOTaskPool.AddMessage(() =>
                {
                    server.DBAccessor.Database.Execute(@"
CREATE TABLE IF NOT EXISTS bounty_pvp_targets (
    Id INT AUTO_INCREMENT PRIMARY KEY,
    BountySlotId INT NOT NULL,
    TargetMapId INT NOT NULL,
    TargetCellId INT NOT NULL,
    TargetBreed INT NOT NULL,
    TargetLevel INT NOT NULL,
    TargetName VARCHAR(64) NULL,
    TargetAlignmentSide INT NOT NULL,
    BotCharacterId INT NOT NULL,
    Status VARCHAR(20) NOT NULL DEFAULT 'SPAWNED',
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    INDEX idx_bounty_slot (BountySlotId),
    INDEX idx_bot (BotCharacterId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4");
                });
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "[BountyPvpTargetManager] Could not ensure bounty_pvp_targets table");
            }
        }

        public static BountyPvpTargetRecord GetTargetForSlot(int bountySlotId)
        {
            return ExecuteDb(() =>
                WorldServer.Instance.DBAccessor.Database
                    .Query<BountyPvpTargetRecord>(string.Format(BountyPvpTargetRelator.FetchBySlotId, bountySlotId))
                    .FirstOrDefault());
        }

        public static BountyPvpTargetRecord GetTargetForBot(int botCharacterId)
        {
            return ExecuteDb(() =>
                WorldServer.Instance.DBAccessor.Database
                    .Query<BountyPvpTargetRecord>(string.Format(BountyPvpTargetRelator.FetchByBotId, botCharacterId))
                    .FirstOrDefault());
        }

        public static void EnsureActiveTargetsForCharacter(Character owner)
        {
            if (owner == null)
                return;

            foreach (var slot in BountySlotManager.Instance.GetActiveContracts(owner))
            {
                if (slot.ObjectiveTypeEnum != BountyObjectiveType.PvpHunt ||
                    slot.Status != BountySlotStatus.Active)
                    continue;

                var record = GetTargetForSlot(slot.Id);
                if (record == null || record.Status != BountyPvpTargetStatus.Spawned)
                {
                    BountySlotManager.Instance.TryEnsurePvpTarget(owner, slot);
                    continue;
                }

                var existingTarget = World.Instance.GetCharacter(record.BotCharacterId) as BountyPvpTargetBot;
                if (existingTarget != null && !existingTarget.IsDisposed)
                {
                    EnsureTargetInWorld(existingTarget, record);
                    continue;
                }

                if (SpawnTarget(owner, slot) == null)
                    BountySlotManager.Instance.TryEnsurePvpTarget(owner, slot);
            }
        }

        public static bool TryRestoreTarget(Character owner, BountySlotRecord slot,
            BountyPvpTargetRecord previous)
        {
            if (owner == null || slot == null || slot.Id <= 0 || previous == null)
                return false;

            try
            {
                previous.Id = 0;
                previous.BountySlotId = slot.Id;
                previous.BotCharacterId = 0;
                previous.Status = BountyPvpTargetStatus.Spawned;
                previous.CreatedAt = DateTime.UtcNow;

                ExecuteDb(() =>
                {
                    using (var transaction = WorldServer.Instance.DBAccessor.Database.GetTransaction())
                    {
                        WorldServer.Instance.DBAccessor.Database.Execute(
                            "DELETE FROM bounty_pvp_targets WHERE BountySlotId = @0",
                            slot.Id);
                        WorldServer.Instance.DBAccessor.Database.Insert(previous);
                        transaction.Complete();
                    }
                });

                return SpawnTarget(owner, slot) != null;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountyPvpTargetManager] Failed to restore PVP target for slot {0}", slot.Id);
                return false;
            }
        }

        public static BountyPvpTargetBot SpawnTarget(Character owner, BountySlotRecord slot)
        {
            if (owner == null || slot == null)
                return null;

            var record = GetTargetForSlot(slot.Id);
            if (record == null || record.Status != BountyPvpTargetStatus.Spawned)
                return null;

            if (record.TargetLevel <= 0 || record.TargetBreed <= 0)
            {
                Logger.Warn("[BountyPvpTargetManager] Invalid PVP target record for slot {0}", slot.Id);
                return null;
            }

            var breed = (PlayableBreedEnum)record.TargetBreed;
            if (!Enum.IsDefined(typeof(PlayableBreedEnum), breed))
            {
                Logger.Warn("[BountyPvpTargetManager] Unknown breed {0} for slot {1}", record.TargetBreed, slot.Id);
                return null;
            }

            var alignmentSide = (AlignmentSideEnum)record.TargetAlignmentSide;
            if (alignmentSide == AlignmentSideEnum.ALIGNMENT_NEUTRAL)
                alignmentSide = AlignmentSideEnum.ALIGNMENT_EVIL;

            var targetMap = World.Instance.GetMap(record.TargetMapId);
            if (targetMap == null)
            {
                Logger.Warn("[BountyPvpTargetManager] Map {0} not found for slot {1}", record.TargetMapId, slot.Id);
                return null;
            }

            var targetCell = record.TargetCellId >= 0 && record.TargetCellId < targetMap.Cells.Length
                ? targetMap.Cells[record.TargetCellId]
                : targetMap.Cells.FirstOrDefault(c => c != null && c.Walkable && !c.NonWalkableDuringFight);

            if (targetCell == null)
            {
                Logger.Warn("[BountyPvpTargetManager] No walkable cell on map {0} for slot {1}", record.TargetMapId, slot.Id);
                return null;
            }

            try
            {
                var bot = new BountyPvpTargetBot(owner, breed, (ushort)record.TargetLevel, record.TargetName, alignmentSide, slot.Id);
                AdventurerEquipmentSelector.EnsureEquipped(bot, bot.ForcedElement);
                bot.Teleport(new ObjectPosition(targetMap, targetCell), false);
                if (!targetMap.IsActor(bot))
                    targetMap.Enter(bot);
                if (!bot.IsInWorld)
                    World.Instance.Enter(bot);
                MarkBotInWorld(bot);

                record.BotCharacterId = bot.Id;
                UpdateRecord(record);

                owner.SendServerMessage(
                    $"Votre cible de prime de guerre, {bot.Name}, a ete localisee. Utilisez un ordre d'execution pour la traquer.",
                    System.Drawing.Color.Orange);

                Logger.Info("[BountyPvpTargetManager] Spawned PVP bot {0} (ID:{1}) on map {2} cell {3} for slot {4} owner {5}",
                    bot.Name, bot.Id, targetMap.Id, targetCell.Id, slot.Id, owner.Name);

                return bot;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountyPvpTargetManager] Failed to spawn bot for slot {0}", slot.Id);
                return null;
            }
        }

        public static void ApplyWinnerFightResult(FightPlayerResult result, BountySlotRecord slot)
        {
            try
            {
                if (result == null || slot == null)
                    return;

                var winner = result.Character;
                var reward = ResolvePvpReward(
                    slot.Rarity,
                    ResolveBountyZoneLevel(slot),
                    winner.Level,
                    winner.LowerBoundExperience,
                    winner.UpperBoundExperience,
                    NextRewardRoll(),
                    NextRewardRoll(),
                    NextRewardRoll(),
                    NextRewardRoll());

                result.SetEarnedHonor((short)Math.Min(short.MaxValue, reward.Honor), 0);
                result.Loot.Kamas += reward.Kamas;
                if (reward.Experience > 0)
                    result.AddEarnedExperience(reward.Experience);
                if (reward.DropSeekItem)
                    result.Loot.AddItem((int)ItemIdEnum.ORDRE_DEXECUTION_10085, 1);
                if (reward.GaletReward.Quantity > 0)
                    result.Loot.AddItem(reward.GaletReward.ItemId, (uint)reward.GaletReward.Quantity);

                // These legacy rewards are absent from the 2.73 Items.d2o. Publish before FightEnd.
                Services.ClientOverlayService.Instance.SendItemsOverlay(winner.Client,
                    result.Loot.Items.Keys.Select(id => ItemManager.Instance.TryGetTemplate(id)));

                winner.CharacterWinPvp += 1;

                Logger.Info("[BountyPvpTargetManager] Added PVP bounty fight result for {0}: honor={1}, kamas={2}, xp={3}, galet={4}x{5}, seekDrop={6}, rarity={7}",
                    winner.Name, reward.Honor, reward.Kamas, reward.Experience, reward.GaletReward.Quantity, reward.GaletReward.ItemId, reward.DropSeekItem, slot.Rarity);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountyPvpTargetManager] Failed to add PVP bounty fight result");
            }
        }

        public static void GrantWinnerReward(Character winner, BountySlotRecord slot)
        {
            try
            {
                if (winner == null || slot == null)
                    return;

                var reward = ResolvePvpReward(
                    slot.Rarity,
                    ResolveBountyZoneLevel(slot),
                    winner.Level,
                    winner.LowerBoundExperience,
                    winner.UpperBoundExperience,
                    NextRewardRoll(),
                    NextRewardRoll(),
                    NextRewardRoll(),
                    NextRewardRoll());

                if (reward.Honor > 0)
                {
                    winner.AddHonor(reward.Honor);
                    if (winner.Client != null)
                        PvPHandler.SendAlignmentRankUpdateMessage(winner.Client, winner);
                }

                if (reward.Kamas > 0)
                    winner.Inventory.AddKamas((ulong)reward.Kamas);

                if (reward.Experience > 0)
                    winner.AddExperience(reward.Experience);

                if (reward.DropSeekItem)
                {
                    var seekItem = ItemManager.Instance.TryGetTemplate((int)ItemIdEnum.ORDRE_DEXECUTION_10085);
                    if (seekItem != null)
                        winner.Inventory.AddItem(seekItem, 1);
                }

                if (reward.GaletReward.Quantity > 0)
                {
                    var galet = ItemManager.Instance.TryGetTemplate(reward.GaletReward.ItemId);
                    if (galet != null)
                        winner.Inventory.AddItem(galet, reward.GaletReward.Quantity);
                }

                winner.CharacterWinPvp += 1;

                winner.SendServerMessage(
                    $"Prime de guerre terminee : +{reward.Honor} honneur, +{reward.Kamas} kamas, +{reward.Experience} experience, +{reward.GaletReward.Quantity} {reward.GaletReward.Name}.",
                    System.Drawing.Color.Orange);

                Logger.Info("[BountyPvpTargetManager] Granted direct PVP bounty reward for {0}: honor={1}, kamas={2}, xp={3}, galet={4}x{5}, seekDrop={6}, rarity={7}",
                    winner.Name, reward.Honor, reward.Kamas, reward.Experience, reward.GaletReward.Quantity, reward.GaletReward.ItemId, reward.DropSeekItem, slot.Rarity);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountyPvpTargetManager] Failed to grant direct PVP bounty reward");
            }
        }

        internal static BountyPvpReward ResolvePvpReward(
            BountyRarity rarity,
            int zoneLevel,
            ushort level,
            long lowerBoundExperience,
            long upperBoundExperience,
            double seekItemRoll,
            double kamasRoll,
            double galetRoll,
            double galetQuantityRoll)
        {
            return new BountyPvpReward(
                ResolveHonorReward(rarity, zoneLevel),
                ResolveKamasReward(rarity, kamasRoll),
                ResolvePvpExperienceReward(level, lowerBoundExperience, upperBoundExperience),
                ResolveGaletReward(rarity, galetRoll, galetQuantityRoll),
                seekItemRoll < SeekItemDropChance);
        }

        internal static int ResolvePvpExperienceReward(ushort level, long lowerBoundExperience, long upperBoundExperience)
        {
            return ArenaRankFormulas.ComputeWinExperience(level, lowerBoundExperience, upperBoundExperience, arenaMode: 1);
        }

        internal static ushort ResolveHonorReward(BountyRarity rarity, int zoneLevel)
        {
            ushort baseHonor = rarity >= BountyRarity.Epic ? (ushort)300 :
                rarity >= BountyRarity.Rare ? (ushort)150 : (ushort)50;

            return (ushort)Math.Min(ushort.MaxValue,
                baseHonor * (1 + Math.Max(1, zoneLevel) / 100.0));
        }

        internal static int ResolveKamasReward(BountyRarity rarity, double roll)
        {
            int min;
            int max;
            switch (rarity)
            {
                case BountyRarity.Legendary:
                    min = 27000;
                    max = 33000;
                    break;
                case BountyRarity.Epic:
                    min = 13500;
                    max = 16500;
                    break;
                case BountyRarity.Rare:
                    min = 4500;
                    max = 5500;
                    break;
                default:
                    min = 900;
                    max = 1100;
                    break;
            }

            var safeRoll = Math.Max(0d, Math.Min(0.999999d, roll));
            return min + (int)Math.Floor(safeRoll * (max - min + 1));
        }

        internal static BountyPvpGaletReward ResolveGaletReward(BountyRarity rarity, double itemRoll, double quantityRoll)
        {
            var entry = ResolveGaletEntry(rarity, itemRoll);
            return new BountyPvpGaletReward(
                entry.ItemId,
                entry.Name,
                ResolveRandomQuantity(entry.MinQuantity, entry.MaxQuantity, quantityRoll));
        }

        private static BountyPvpGaletEntry ResolveGaletEntry(BountyRarity rarity, double roll)
        {
            var safeRoll = Math.Max(0d, Math.Min(0.999999d, roll));
            var entries = GetGaletEntries(rarity);
            var cursor = 0d;

            foreach (var entry in entries)
            {
                cursor += entry.Chance;
                if (safeRoll < cursor)
                    return entry;
            }

            return entries[entries.Length - 1];
        }

        private static BountyPvpGaletEntry[] GetGaletEntries(BountyRarity rarity)
        {
            switch (rarity)
            {
                case BountyRarity.Legendary:
                    return new[]
                    {
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_RUTILANT_12738, "Galet rutilant", 5, 9, 0.35d),
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_BRASILLANT_12740, "Galet brasillant", 3, 6, 0.35d),
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_SAISONNIER_13365, "Galet saisonnier", 1, 3, 0.10d),
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_LUNAIRE_13366, "Galet lunaire", 1, 3, 0.10d),
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_SOLAIRE_13367, "Galet solaire", 1, 3, 0.10d)
                    };
                case BountyRarity.Epic:
                    return new[]
                    {
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_CRAMOISI_12737, "Galet cramoisi", 3, 6, 0.45d),
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_RUTILANT_12738, "Galet rutilant", 2, 4, 0.35d),
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_BRASILLANT_12740, "Galet brasillant", 1, 3, 0.20d)
                    };
                case BountyRarity.Rare:
                    return new[]
                    {
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_BOUCANE_13061, "Galet boucane", 2, 4, 0.50d),
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_ACAJOU_13062, "Galet acajou", 1, 3, 0.30d),
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_CRAMOISI_12737, "Galet cramoisi", 1, 2, 0.20d)
                    };
                default:
                    return new[]
                    {
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_BISTRE_13060, "Galet bistre", 1, 2, 0.70d),
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_BOUCANE_13061, "Galet boucane", 1, 2, 0.20d),
                        new BountyPvpGaletEntry((int)ItemIdEnum.GALET_ACAJOU_13062, "Galet acajou", 1, 1, 0.10d)
                    };
            }
        }

        private static int ResolveRandomQuantity(int min, int max, double roll)
        {
            var safeRoll = Math.Max(0d, Math.Min(0.999999d, roll));
            return min + (int)Math.Floor(safeRoll * (max - min + 1));
        }

        private static double NextRewardRoll()
        {
            lock (RewardRng)
                return RewardRng.NextDouble();
        }

        private static int ResolveBountyZoneLevel(BountySlotRecord slot)
        {
            return Math.Max(1, BountySlotManager.Instance
                .GetType().GetMethod("ResolveBountyZoneLevel",
                    System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Static)?
                .Invoke(null, new object[] { slot.SubAreaId, slot.ScopeSubAreaId }) as int? ?? 50);
        }

        public static void DespawnTarget(BountySlotRecord slot)
        {
            if (slot == null)
                return;

            var record = GetTargetForSlot(slot.Id);
            if (record == null || record.BotCharacterId <= 0)
                return;

            var bot = World.Instance.GetCharacter(record.BotCharacterId) as BountyPvpTargetBot;
            if (bot != null && !bot.IsDisposed)
            {
                if (bot.Map != null)
                    bot.Map.Leave(bot);
                if (bot.IsInWorld)
                    World.Instance.Leave(bot);
                bot.Dispose();
            }

            record.Status = BountyPvpTargetStatus.Expired;
            UpdateRecord(record);

            Logger.Info("[BountyPvpTargetManager] Despawned PVP target for slot {0}", slot.Id);
        }

        public static void HandleBotDefeated(BountyPvpTargetBot bot)
        {
            try
            {
                var record = GetTargetForSlot(bot.BountySlotId) ?? GetTargetForBot(bot.Id);
                if (record == null)
                    return;

                record.Status = BountyPvpTargetStatus.Defeated;
                UpdateRecord(record);

                bot.NextMap = World.Instance.GetMap(record.TargetMapId);
                bot.RejoinMap();

                var targetMap = World.Instance.GetMap(record.TargetMapId);
                var targetCell = record.TargetCellId >= 0 && targetMap != null &&
                    record.TargetCellId < targetMap.Cells.Length
                    ? targetMap.Cells[record.TargetCellId]
                    : targetMap?.Cells.FirstOrDefault(c => c != null && c.Walkable);

                if (targetMap != null && targetCell != null)
                {
                    bot.Teleport(new ObjectPosition(targetMap, targetCell), false);
                    if (!targetMap.IsActor(bot))
                        targetMap.Enter(bot);
                    if (!bot.IsInWorld)
                        World.Instance.Enter(bot);
                    MarkBotInWorld(bot);
                    AdventurerEquipmentSelector.EnsureEquipped(bot, bot.ForcedElement);
                }

                bot.RefreshStats();
                record.Status = BountyPvpTargetStatus.Spawned;
                UpdateRecord(record);

                Logger.Info("[BountyPvpTargetManager] Bot {0} respawned on map {1}", bot.Name, targetMap?.Id);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[BountyPvpTargetManager] Failed to handle bot defeated for bot {0}", bot.Id);
            }
        }

        public static BountySlotRecord GetActiveContractForTarget(BountyPvpTargetBot bot)
        {
            if (bot == null || bot.BountySlotId <= 0)
                return null;

            var record = GetTargetForSlot(bot.BountySlotId);
            if (record == null || record.Status != BountyPvpTargetStatus.Spawned)
                return null;

            return BountySlotManager.Instance.GetSlotById(bot.BountySlotId);
        }

        private static void UpdateRecord(BountyPvpTargetRecord record)
        {
            if (record == null)
                return;

            ExecuteDb(() =>
            {
                if (record.Id > 0)
                    WorldServer.Instance.DBAccessor.Database.Update(record);
                else
                    WorldServer.Instance.DBAccessor.Database.Insert(record);
            });
        }

        private static void EnsureTargetInWorld(BountyPvpTargetBot target, BountyPvpTargetRecord record)
        {
            if (target == null || target.IsDisposed || record == null)
                return;

            var targetMap = World.Instance.GetMap(record.TargetMapId);
            if (targetMap == null)
            {
                Logger.Warn("[BountyPvpTargetManager] Map {0} not found while ensuring PVP target {1}",
                    record.TargetMapId, target.Id);
                return;
            }

            var targetCell = ResolveTargetCell(targetMap, record.TargetCellId);
            if (targetCell == null)
            {
                Logger.Warn("[BountyPvpTargetManager] No walkable cell on map {0} while ensuring PVP target {1}",
                    record.TargetMapId, target.Id);
                return;
            }

            if (target.Map != targetMap || target.Cell == null || target.Cell.Id != targetCell.Id)
            {
                if (target.Map != null && target.Map.IsActor(target))
                    target.Map.Leave(target);

                target.Teleport(new ObjectPosition(targetMap, targetCell), false);
            }

            if (!targetMap.IsActor(target))
                targetMap.Enter(target);

            if (!target.IsInWorld)
                World.Instance.Enter(target);

            MarkBotInWorld(target);
            AdventurerEquipmentSelector.EnsureEquipped(target, target.ForcedElement);
            target.RefreshStats();
        }

        private static Cell ResolveTargetCell(Map targetMap, int targetCellId)
        {
            if (targetMap == null)
                return null;

            return targetCellId >= 0 && targetCellId < targetMap.Cells.Length
                ? targetMap.Cells[targetCellId]
                : targetMap.Cells.FirstOrDefault(c => c != null && c.Walkable && !c.NonWalkableDuringFight);
        }

        private static T ExecuteDb<T>(Func<T> func)
        {
            var ioPool = WorldServer.Instance?.IOTaskPool;
            if (ioPool == null || ioPool.IsInContext || !ioPool.IsRunning)
                return func();

            T result = default(T);
            System.Runtime.ExceptionServices.ExceptionDispatchInfo captured = null;
            using (var done = new System.Threading.ManualResetEventSlim(false))
            {
                ioPool.AddMessage(() =>
                {
                    try
                    {
                        result = func();
                    }
                    catch (Exception ex)
                    {
                        captured = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex);
                    }
                    finally
                    {
                        done.Set();
                    }
                });

                done.Wait();
            }

            captured?.Throw();
            return result;
        }

        private static void ExecuteDb(Action action)
        {
            ExecuteDb(() =>
            {
                action();
                return true;
            });
        }

        internal static void MarkBotInWorld(BountyPvpTargetBot bot)
        {
            if (bot == null || bot.IsDisposed)
                return;
            typeof(Character)
                .GetField("m_inWorld", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.SetValue(bot, true);
        }
    }

    internal struct BountyPvpReward
    {
        public BountyPvpReward(ushort honor, int kamas, int experience, BountyPvpGaletReward galetReward, bool dropSeekItem)
        {
            Honor = honor;
            Kamas = kamas;
            Experience = experience;
            GaletReward = galetReward;
            DropSeekItem = dropSeekItem;
        }

        public ushort Honor { get; }

        public int Kamas { get; }

        public int Experience { get; }

        public BountyPvpGaletReward GaletReward { get; }

        public bool DropSeekItem { get; }
    }

    internal struct BountyPvpGaletReward
    {
        public BountyPvpGaletReward(int itemId, string name, int quantity)
        {
            ItemId = itemId;
            Name = name;
            Quantity = quantity;
        }

        public int ItemId { get; }

        public string Name { get; }

        public int Quantity { get; }
    }

    internal struct BountyPvpGaletEntry
    {
        public BountyPvpGaletEntry(int itemId, string name, int minQuantity, int maxQuantity, double chance)
        {
            ItemId = itemId;
            Name = name;
            MinQuantity = minQuantity;
            MaxQuantity = maxQuantity;
            Chance = chance;
        }

        public int ItemId { get; }

        public string Name { get; }

        public int MinQuantity { get; }

        public int MaxQuantity { get; }

        public double Chance { get; }
    }
}
