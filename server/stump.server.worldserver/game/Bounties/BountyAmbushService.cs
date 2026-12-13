using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Adventurers;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Handlers.Context;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public sealed class BountyAmbushService
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private readonly Character owner;
        private readonly Random random = new Random(Guid.NewGuid().GetHashCode());
        private readonly Dictionary<int, BountyAmbushPreference> preferences;
        private BountyAmbushState encounter;
        private BountyPvpTargetBot hunter;
        private BountySlotRecord rewardContract;
        private bool stopped;
        private int generation;
        private readonly List<string> warningPool = new List<string>();
        private static readonly string[] Warnings =
        {
            "Vous sentez une ombre derrière vous… mais personne.",
            "Des pas semblent suivre les vôtres, puis s'arrêtent.",
            "Une silhouette se glisse au coin de votre regard.",
            "Un frisson vous parcourt. Quelqu'un vous observe.",
            "Un bruit tout proche… Vous vous retournez, sans rien apercevoir."
        };

        public static void EnsureTable()
        {
            Db(() => WorldServer.Instance.DBAccessor.Database.Execute(@"
CREATE TABLE IF NOT EXISTS bounty_ambush_preferences (
 Id INT AUTO_INCREMENT PRIMARY KEY, CharacterId INT NOT NULL, AreaId INT NOT NULL,
 Enabled TINYINT(1) NOT NULL DEFAULT 0, NextEligibleAt DATETIME NOT NULL,
 UNIQUE KEY uniq_bounty_ambush (CharacterId, AreaId)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4"));
            // The ORM can create this table before this initializer, without the composite index.
            Db(() =>
            {
                var database = WorldServer.Instance.DBAccessor.Database;
                var indexed = database.Query<int>(@"SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS
WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='bounty_ambush_preferences'
AND INDEX_NAME='uniq_bounty_ambush' AND NON_UNIQUE=0").First();
                if (indexed != 0) return true;
                // Recover earlier rows using the latest choice and the longest reserved respite.
                database.Execute(@"UPDATE bounty_ambush_preferences p JOIN
(SELECT CharacterId,AreaId,MAX(Id) AS KeepId,MAX(NextEligibleAt) AS DueAt
 FROM bounty_ambush_preferences GROUP BY CharacterId,AreaId) latest ON p.Id=latest.KeepId
SET p.NextEligibleAt=latest.DueAt");
                database.Execute(@"DELETE older FROM bounty_ambush_preferences older
JOIN bounty_ambush_preferences newer ON older.CharacterId=newer.CharacterId
AND older.AreaId=newer.AreaId AND older.Id<newer.Id");
                database.Execute("ALTER TABLE bounty_ambush_preferences ADD UNIQUE KEY uniq_bounty_ambush (CharacterId,AreaId)");
                return true;
            });
        }

        public BountyAmbushService(Character character)
        {
            owner = character;
            preferences = Db(() => WorldServer.Instance.DBAccessor.Database
                .Query<BountyAmbushPreference>("SELECT * FROM bounty_ambush_preferences WHERE CharacterId = @0", owner.Id)
                .ToDictionary(entry => entry.AreaId));
            owner.EnterMap += OnEnterMap;
            Schedule();
        }

        public bool IsEnabled(int areaId) => preferences.TryGetValue(areaId, out var value) && value.Enabled;

        public bool SetEnabled(int areaId, bool enabled)
        {
            if (stopped || owner.Map?.Area?.Id != areaId || !BountySlotManager.CanAccessWarBounties(owner))
                return false;
            if (!preferences.TryGetValue(areaId, out var preference))
            {
                preference = new BountyAmbushPreference { CharacterId = owner.Id, AreaId = areaId,
                    NextEligibleAt = DateTime.UtcNow.AddMinutes(random.Next(5, 13)) };
                preferences.Add(areaId, preference);
            }
            var oldEnabled = preference.Enabled;
            preference.Enabled = enabled;
            try { Save(preference); }
            catch { preference.Enabled = oldEnabled; throw; }
            if (!enabled && encounter?.Step != BountyAmbushStep.Fighting)
                CancelEncounter();
            owner.SendServerMessage(enabled
                ? "Vous défiez les chasseurs de cette zone. Restez sur vos gardes…"
                : "Vous ne défiez plus les chasseurs de cette zone.");
            return true;
        }

        private void OnEnterMap(Stump.Server.WorldServer.Game.Actors.RolePlay.RolePlayActor character, Map map)
        {
            // Empty areas stop ticking. Transfer the wake-up now, without waiting on the old area.
            Schedule();
            if (encounter == null || encounter.Step == BountyAmbushStep.Fighting) return;
            if (!encounter.CanContinueInArea(map.Area.Id))
                CancelEncounter();
            else if (hunter != null && hunter.Map != map)
            {
                RemoveHunter();
                encounter.FollowToNextMap(DateTime.UtcNow);
            }
        }

        private void Schedule()
        {
            var area = owner.Area;
            if (stopped || area == null) return;
            var ticket = ++generation;
            area.CallDelayed(2000, () =>
            {
                if (stopped || ticket != generation) return;
                if (owner.Area != area)
                {
                    owner.Area?.AddMessage(Schedule);
                    return;
                }
                try { Tick(DateTime.UtcNow); }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[BountyAmbush] Tick failed for {0}", owner.Id);
                    CancelEncounter();
                }
                Schedule();
            });
        }

        private bool Available()
        {
            return owner.IsInWorld && !owner.IsDisposed && !owner.IsFighting() && !owner.IsSpectator() &&
                   !owner.IsBusy() && !owner.IsGhost() && owner.Map != null && owner.Map.Outdoor &&
                   !owner.Map.Record.SpawnDisabled &&
                   BountySlotManager.Instance.GetDungeonByMapId(owner.Map.Id) == null &&
                   BountySlotManager.CanAccessWarBounties(owner);
        }

        private void Tick(DateTime now)
        {
            var areaId = owner.Map?.Area?.Id ?? 0;
            if (encounter?.Step == BountyAmbushStep.Fighting) return;
            if (!IsEnabled(areaId))
            {
                CancelEncounter();
                return;
            }
            var preference = preferences[areaId];
            if (encounter == null)
            {
                if (!Available() || now < preference.NextEligibleAt) return;
                // Reserve the respite before warning/spawning; relogging and toggling cannot reset it.
                preference.NextEligibleAt = now.AddMinutes(random.Next(10, 19));
                Save(preference);
                encounter = new BountyAmbushState(areaId, now, random.Next(2, 4));
                warningPool.Clear();
                warningPool.AddRange(Warnings);
            }
            var step = encounter.Advance(now, Available(), TimeSpan.FromSeconds(
                encounter.WarningsRemaining > 0 ? random.Next(18, 46) : 4));
            if (step == BountyAmbushStep.Warning)
            {
                var index = random.Next(warningPool.Count);
                owner.SendServerMessage(warningPool[index], System.Drawing.Color.SlateGray);
                warningPool.RemoveAt(index);
                Logger.Info("[BountyAmbush] Warning Character={0} Remaining={1}", owner.Id, encounter.WarningsRemaining);
            }
            else if (step == BountyAmbushStep.Arrival)
                SpawnHunter();
            else if (step == BountyAmbushStep.Attack)
            {
                if (hunter == null || hunter.IsDisposed || hunter.Map != owner.Map)
                {
                    CancelEncounter();
                    return;
                }
                owner.SendServerMessage(hunter.Name + " vous prend en chasse !", System.Drawing.Color.OrangeRed);
                ContextHandler.StartBountyPvpFight(owner, hunter, rewardContract, Finish);
            }
        }

        private void SpawnHunter()
        {
            var map = owner.Map;
            var cells = map.Cells.Where(candidate => candidate != null && candidate.Walkable && !candidate.NonWalkableDuringFight &&
                candidate.Id != owner.Cell.Id).OrderBy(candidate => Math.Abs(candidate.Id - owner.Cell.Id)).Take(80).ToList();
            var pathfinder = new Pathfinder(map.CellsInfoProvider);
            var cell = cells.FirstOrDefault(candidate =>
            {
                var path = pathfinder.FindPath(candidate.Id, owner.Cell.Id, true);
                return path != null && !path.IsEmpty() && path.Cells.Count() >= 3 && path.Cells.Count() <= 9;
            });
            if (cell == null) { CancelEncounter(); return; }
            var breeds = Breeds.BreedManager.AvailableBreeds.Where(b => Breeds.BreedManager.Instance.GetBreed(b) != null).ToArray();
            if (breeds.Length == 0) { CancelEncounter(); return; }
            rewardContract = new BountySlotRecord { CharacterId = owner.Id, SubAreaId = map.SubArea.Id,
                ObjectiveType = (int)BountyObjectiveType.PvpHunt, Rarity = BountyRarity.Rare,
                Status = BountySlotStatus.Active, DisplayName = "Défier les chasseurs",
                Targets = new List<BountyTarget> { new BountyTarget(0, 1) } };
            hunter = new BountyPvpTargetBot(owner, breeds[random.Next(breeds.Length)],
                (ushort)Math.Max(1, owner.Level - 2), "Chasseur de primes",
                owner.AlignmentSide == AlignmentSideEnum.ALIGNMENT_EVIL
                    ? AlignmentSideEnum.ALIGNMENT_ANGEL : AlignmentSideEnum.ALIGNMENT_EVIL, 0);
            AdventurerEquipmentSelector.EnsureEquipped(hunter, hunter.ForcedElement);
            hunter.Teleport(new ObjectPosition(map, cell), false);
            if (!map.IsActor(hunter)) map.Enter(hunter);
            if (!hunter.IsInWorld) World.Instance.Enter(hunter);
            BountyPvpTargetManager.MarkBotInWorld(hunter);
            var approach = pathfinder.FindPath(cell.Id, owner.Cell.Id, true);
            if (approach != null && !approach.IsEmpty()) hunter.StartMove(approach);
            Logger.Info("[BountyAmbush] Hunter appeared for {0} on {1}", owner.Id, map.Id);
        }

        private void Finish(bool won)
        {
            try
            {
                if (preferences.TryGetValue(encounter.AreaId, out var preference))
                {
                    preference.NextEligibleAt = DateTime.UtcNow.AddMinutes(random.Next(8, 16));
                    Save(preference);
                }
                if (won)
                {
                    BountyCycleService.EnsureAreaInitialized(owner, rewardContract.SubAreaId);
                    if (!BountyContractCompletionService.TryRecordCompletion(owner, rewardContract))
                        throw new InvalidOperationException("Defensive bounty completion could not be recorded for " + owner.Id);
                    BountyReputationService.RecordCompletion(owner, rewardContract, sendOverlay: false);
                    var state = BountyCycleService.RecordNormalCompletion(owner, rewardContract);
                    BountySlotManager.Instance.EnsurePendingCycleMilestone(owner, state);
                    owner.Client?.RefreshBountyAchievementProgressSnapshot();
                    owner.Achievement.OnBountyContractCompleted();
                    BountyReputationService.SendCurrentZoneUiOverlay(owner);
                    owner.SendServerMessage("Vous avez repoussé le chasseur. Une prime de guerre accomplie !");
                    owner.SaveLater();
                }
            }
            finally
            {
                Logger.Info("[BountyAmbush] Resolved Character={0} Won={1}", owner.Id, won);
                CancelEncounter();
            }
        }

        internal string Describe()
        {
            var areaId = owner.Map?.Area?.Id ?? 0;
            return $"Area={areaId} Enabled={IsEnabled(areaId)} Available={Available()} Step={encounter?.Step.ToString() ?? "Idle"} WarningsLeft={encounter?.WarningsRemaining} Hunter={hunter?.Id}";
        }

        internal bool RequestProbe()
        {
            var areaId = owner.Map?.Area?.Id ?? 0;
            Logger.Info("[BountyAmbush] Probe request Character={0} {1} Outdoor={2} InWorld={3} Busy={4}",
                owner.Id, Describe(), owner.Map?.Outdoor, owner.IsInWorld, owner.IsBusy());
            if (!IsEnabled(areaId) || encounter != null || !Available()) return false;
            preferences[areaId].NextEligibleAt = DateTime.UtcNow;
            Save(preferences[areaId]);
            return true;
        }

        public void Stop()
        {
            stopped = true;
            generation++;
            owner.EnterMap -= OnEnterMap;
            // The fight owns the hunter until its result, including disconnect losses.
            if (encounter?.Step != BountyAmbushStep.Fighting) CancelEncounter();
        }

        private void CancelEncounter()
        {
            RemoveHunter();
            encounter = null;
            rewardContract = null;
        }

        private void RemoveHunter()
        {
            if (hunter != null)
            {
                hunter.Map?.Leave(hunter);
                if (hunter.IsInWorld) World.Instance.Leave(hunter);
                hunter.Dispose();
                hunter = null;
            }
        }

        private static void Save(BountyAmbushPreference preference)
        {
            Db(() => WorldServer.Instance.DBAccessor.Database.Execute(@"
INSERT INTO bounty_ambush_preferences (CharacterId, AreaId, Enabled, NextEligibleAt)
VALUES (@0,@1,@2,@3) ON DUPLICATE KEY UPDATE Enabled=VALUES(Enabled), NextEligibleAt=VALUES(NextEligibleAt)",
                preference.CharacterId, preference.AreaId, preference.Enabled, preference.NextEligibleAt));
        }

        private static T Db<T>(Func<T> action)
        {
            var pool = WorldServer.Instance.IOTaskPool;
            if (pool == null || pool.IsInContext || !pool.IsRunning) return action();
            T result = default(T);
            ExceptionDispatchInfo error = null;
            using (var done = new ManualResetEventSlim())
            {
                pool.AddMessage(() =>
                {
                    try { result = action(); }
                    catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); }
                    finally { done.Set(); }
                });
                done.Wait();
            }
            error?.Throw();
            return result;
        }
    }
}
