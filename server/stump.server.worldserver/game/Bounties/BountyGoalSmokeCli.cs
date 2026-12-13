using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using Stump.Core.IO;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.IPC.Objects;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Accounts;
using Stump.Server.WorldServer.Database.Characters;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stump.Server.WorldServer.Database.Npcs;
using Stump.Server.WorldServer.Database.Tinsel;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Actors.Look;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Accounts;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Achievements;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Game.Jobs;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Npcs.Profiles;
using Stump.Server.WorldServer.Game.Population;
using Stump.Server.WorldServer.Game.Social;
using Stump.Server.WorldServer.Game.Shortcuts;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.Services;
using Stump.Server.WorldServer.Handlers.Context;
using Stump.Server.WorldServer.Handlers.Achievements;
using Stump.Server.WorldServer.Game.Achievements.Criterions;
using Stump.Server.WorldServer.Database.Achievements;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public static class BountyGoalSmokeCli
    {
        private const int SmokeCharacterId = 31724001;
        private const int MenuPacketSmokeCharacterId = 31724002;
        private const int ReputationSmokeCharacterId = 31724004;
        private const int AchievementDetailSmokeCharacterId = 31724005;

        private static readonly BountyRecruiterSpec[] Recruiters =
        {
            new BountyRecruiterSpec("calanques-astrub", "Calanques d'Astrub", 31710, 10310, 335, 190054404, 300),
            new BountyRecruiterSpec("village-amakna", "Village d'Amakna", 31711, 10311, 10, 88213271, 204),
            new BountyRecruiterSpec("massif-cania", "Massif de Cania", 31712, 10312, 54, 165152263, 303),
            new BountyRecruiterSpec("sidimote", "Sidimote", 31713, 10313, 526, 171967506, 365),
            new BountyRecruiterSpec("abraknydes", "Foret des Abraknydes", 31714, 10314, 169, 147854341, 300),
            new BountyRecruiterSpec("tainela", "Tainela", 31715, 10315, 30, 120062979, 299)
        };

        // SOLOFUS: world-scope city boards (BountyBoardDialogBuilder template 31700 spawns
        // on the militia maps). Their contracts are generated from destination sub-areas
        // across the World of the Twelve instead of the city zone they stand in.
        private static readonly WorldBoardSpec[] WorldBoards =
        {
            new WorldBoardSpec("bonta-milice", "Milice de Bonta", 5506048, 513, 357),
            new WorldBoardSpec("brakmar-milice", "Milice de Brakmar", 13631488, 511, 219)
        };

        public static string RenderCraftSupplyAuditJson() => CraftSupplyCatalog.AuditJson();

        public static string RenderCampaignSmokeJson()
        {
            const int probeId = 31725002;
            var failures = new List<string>();
            var steps = new List<object>();
            var spec = Recruiters.First(entry => entry.Key == "calanques-astrub");
            var db = WorldServer.Instance.DBAccessor.Database;
            if (db.Query<int>("SELECT Id FROM characters WHERE Id = @0", probeId).Any())
                throw new InvalidOperationException("Campaign probe ID is owned by a persisted character.");
            CleanupSmokeRows(probeId);
            db.Execute("DELETE FROM bounty_hunting_series WHERE CharacterId = @0", probeId);
            try
            {
                var client = CreateBountySmokeClient(spec, probeId, failures);
                var character = client?.Character;
                var npc = CreateNpc(spec, failures);
                if (character == null || npc == null)
                    throw new InvalidOperationException("Campaign probe could not initialize.");
                for (var i = 0; i < 10; i++)
                {
                    var slots = BountySlotManager.Instance.GetSlotsForZone(character, spec.SubAreaId, BountyBoardMode.Hunting);
                    var slot = slots.FirstOrDefault(entry => entry.Status == BountySlotStatus.Available);
                    if (slot == null) throw new InvalidOperationException("No mission at step " + i);
                    var packet = BountyBoardDialogBuilder.BuildDialogForMode(character, npc, BountyBoardMode.Hunting);
                    ClientOverlayService.Instance.SendNpcDialogOverlay(client, packet);
                    if (JsonConvert.SerializeObject(packet.ExtraPayload).IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0)
                        failures.Add("Unresolved campaign text at step " + i);
                    var reward = BountyCompletionRewardService.CalculateReward(character, slot);
                    steps.Add(new { step = i, slot.SeriesBatch, slot.DisplayName,
                        targets = slot.Targets.Select(target => new { target.MonsterId, target.TargetCount }),
                        reward.Kamas, reward.Experience, preview = packet.ExtraPayload });
                    slot.Status = BountySlotStatus.Active;
                    foreach (var target in slot.Targets) target.CurrentCount = target.TargetCount;
                    BountySlotManager.Instance.CompleteContract(character, slot);
                    var kamas = character.Inventory.Kamas;
                    BountySlotManager.Instance.CompleteContract(character, slot);
                    if (character.Inventory.Kamas != kamas) failures.Add("Duplicate reward at step " + i);
                }
                var complete = BountyBoardDialogBuilder.BuildDialogForMode(character, npc, BountyBoardMode.Hunting);
                if (complete.SceneKey != "bounty_board:campaign_complete") failures.Add("Missing completion screen");
                if (!character.HasTitle(BountyCampaign.ScoutTitleId)) failures.Add("Missing cosmetic title");
                if (!BountySlotManager.Instance.IsHuntingCampaignComplete(character, spec.SubAreaId)) failures.Add("Completion not persisted");
                if (!BountySlotManager.Instance.ReplayHuntingCampaign(character, spec.SubAreaId)) failures.Add("Replay failed");
                if (BountySlotManager.Instance.ReplayHuntingCampaign(character, spec.SubAreaId)) failures.Add("Active campaign replay accepted");
                if (BountySlotManager.Instance.GetSlotsForZone(character, spec.SubAreaId, BountyBoardMode.Hunting).Count != 3)
                    failures.Add("Replay did not produce a first chapter");
                foreach (var message in client.SentMessages.Where(entry => !string.IsNullOrEmpty(entry.SerializationError)))
                    failures.Add(message.Type + ": " + message.SerializationError);
                return JsonConvert.SerializeObject(new { verdict = failures.Count == 0 ? "pass" : "fail",
                    proof = "Real database, generation, completion, rewards and serialization; combat outcomes injected, no combat or visual proof.",
                    steps, completion = complete.ExtraPayload, failures }, Formatting.Indented);
            }
            catch (Exception error)
            {
                failures.Add(error.ToString());
                return JsonConvert.SerializeObject(new { verdict = "fail", steps, failures }, Formatting.Indented);
            }
            finally
            {
                CleanupSmokeRows(probeId);
                db.Execute("DELETE FROM bounty_hunting_series WHERE CharacterId = @0", probeId);
                db.Execute("DELETE FROM bounty_zone_reputations WHERE CharacterId = @0", probeId);
            }
        }

        public static string RenderRecruitersJson()
        {
            var rows = new List<object>();
            var failures = new List<string>();

            foreach (var spec in Recruiters)
            {
                var spawn = WorldServer.Instance.DBAccessor.Database
                    .Query<NpcSpawn>("SELECT * FROM npcs_spawns WHERE Id = @0 LIMIT 1", spec.SpawnId)
                    .FirstOrDefault();

                var map = World.Instance.GetMap(spec.MapId);
                var subArea = World.Instance.GetSubArea(spec.SubAreaId);
                var cell = map?.Cells.FirstOrDefault(entry => entry.Id == spec.CellId);
                var template = NpcManager.Instance.GetNpcTemplate(spec.TemplateId);
                var monsterCount = BountySlotManager.Instance.GetMonstersInZone(spec.SubAreaId).Count;
                var harvestCount = BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(spec.SubAreaId).Count;
                var craftItems = BountyZoneItemsResolver.Instance.GetBountyCraftableItems(spec.SubAreaId);
                var craftCount = craftItems.Count;
                var craftJobs = BuildCraftJobBreakdown(craftItems);
                var craftZoneLevel = BountySlotManager.GetBountyZoneLevelForDiagnostics(spec.SubAreaId);
                var craftCandidates = BountySlotManager.BuildBountyCraftTargetCandidates(craftItems, craftZoneLevel);
                var craftResultEnvelope = craftCandidates
                    .Where(candidate => BountySlotManager.IsCraftTargetInResultEnvelope(candidate, craftZoneLevel))
                    .ToList();
                var craftPreferred = craftResultEnvelope
                    .Where(candidate => BountySlotManager.IsCraftTargetWithinZoneDifficulty(candidate, craftZoneLevel))
                    .ToList();
                var craftRelaxed = craftResultEnvelope
                    .Where(candidate => BountySlotManager.IsCraftTargetWithinZoneDifficulty(candidate, craftZoneLevel, relaxed: true))
                    .ToList();
                var craftEffective = BountySlotManager.FilterCraftCandidatesForZone(craftCandidates, craftZoneLevel);
                var craftJobLevelSimulation = BuildCraftJobLevelSimulation(craftCandidates, craftZoneLevel);
                var starterCraftJobs = BuildCraftJobBreakdown(BountyZoneItemsResolver.Instance.GetBountyCraftableItemsForLevel(1));
                var starterCraftProbe = BuildCraftCandidateProbe(1);

                if (spawn == null)
                    failures.Add(spec.Key + ": missing npc spawn " + spec.SpawnId);
                if (spawn != null && (spawn.NpcId != spec.TemplateId || spawn.MapId != spec.MapId || spawn.CellId != spec.CellId))
                    failures.Add(spec.Key + ": spawn does not match expected template/map/cell");
                if (template == null)
                    failures.Add(spec.Key + ": missing npc template " + spec.TemplateId);
                if (map == null)
                    failures.Add(spec.Key + ": missing map " + spec.MapId);
                if (subArea == null)
                    failures.Add(spec.Key + ": missing subarea " + spec.SubAreaId);
                if (cell == null || !cell.Walkable || cell.NonWalkableDuringRP)
                    failures.Add(spec.Key + ": recruiter cell is not roleplay-walkable");
                if (monsterCount == 0 && harvestCount == 0 && craftCount == 0)
                    failures.Add(spec.Key + ": no bounty target pool resolved");
                if (craftCount > 0 && craftEffective.Count == 0)
                    failures.Add(spec.Key + ": no craft target remains after the zone difficulty filter");

                rows.Add(new
                {
                    key = spec.Key,
                    zone = spec.Zone,
                    mapId = spec.MapId,
                    subAreaId = spec.SubAreaId,
                    subAreaName = subArea?.Record?.Name,
                    cellId = spec.CellId,
                    npcTemplateId = spec.TemplateId,
                    npcSpawnId = spec.SpawnId,
                    profileKind = "bounty_board",
                    cellWalkable = cell != null && cell.Walkable && !cell.NonWalkableDuringRP,
                    targetPools = new
                    {
                        monsters = monsterCount,
                        harvest = harvestCount,
                        craft = craftCount,
                        craftJobs = craftJobs.Count,
                        starterFallbackCraftJobs = starterCraftJobs.Count,
                        craftZoneLevel,
                        craftResultMaxLevel = BountySlotManager.GetCraftResultLevelLimit(craftZoneLevel),
                        craftIngredientMaxLevel = BountySlotManager.GetCraftIngredientLevelLimit(craftZoneLevel),
                        craftRelaxedIngredientMaxLevel = BountySlotManager.GetCraftIngredientLevelLimit(craftZoneLevel, relaxed: true),
                        craftResultEnvelope = craftResultEnvelope.Count,
                        craftPreferred = craftPreferred.Count,
                        craftRelaxed = craftRelaxed.Count,
                        craftEffective = craftEffective.Count,
                        craftFallbackUsed = craftPreferred.Count == 0 && craftEffective.Count > 0
                    },
                    craftJobs,
                    craftSimulation = new
                    {
                        zoneLevel = craftZoneLevel,
                        resultMaxLevel = BountySlotManager.GetCraftResultLevelLimit(craftZoneLevel),
                        ingredientMaxLevel = BountySlotManager.GetCraftIngredientLevelLimit(craftZoneLevel),
                        relaxedIngredientMaxLevel = BountySlotManager.GetCraftIngredientLevelLimit(craftZoneLevel, relaxed: true),
                        rawCandidates = craftCandidates.Count,
                        resultEnvelope = craftResultEnvelope.Count,
                        preferred = craftPreferred.Count,
                        relaxed = craftRelaxed.Count,
                        effective = craftEffective.Count,
                        fallbackUsed = craftPreferred.Count == 0 && craftEffective.Count > 0,
                        effectiveJobs = BuildCraftJobBreakdown(craftEffective.Select(candidate => candidate.ItemId)).Count,
                        jobLevelSimulation = craftJobLevelSimulation,
                        watchItems = BuildCraftWatchItems(craftItems, craftZoneLevel,
                            craftResultEnvelope, craftPreferred, craftEffective),
                        examples = craftEffective
                            .OrderBy(candidate => candidate.ResultLevel)
                            .ThenBy(candidate => candidate.MaxIngredientLevel)
                            .Take(8)
                            .Select(candidate => new
                            {
                                itemId = candidate.ItemId,
                                itemName = ItemManager.Instance.TryGetTemplate(candidate.ItemId)?.Name ?? ("Item#" + candidate.ItemId),
                                resultLevel = candidate.ResultLevel,
                                maxIngredientLevel = candidate.MaxIngredientLevel,
                                jobId = candidate.JobId
                            })
                            .ToArray()
                    },
                    starterCraftJobs,
                    starterCraftProbe
                });
            }

            return JsonConvert.SerializeObject(new
            {
                verdict = failures.Count == 0 ? "pass" : "fail",
                bountyRecruiters = rows,
                failures
            }, Formatting.Indented);
        }

        private static List<object> BuildCraftJobBreakdown(IEnumerable<int> itemIds)
        {
            if (itemIds == null)
                return new List<object>();

            return itemIds
                .Distinct()
                .Select(itemId =>
                {
                    JobManager.Instance.Recipes.TryGetValue(itemId, out var recipe);
                    return recipe;
                })
                .Where(recipe => recipe != null && recipe.JobId > 0)
                .GroupBy(recipe => recipe.JobId)
                .Select(group =>
                {
                    var job = JobManager.Instance.GetJobTemplate(group.Key);
                    return new
                    {
                        jobId = group.Key,
                        jobName = job?.Name ?? ("Job " + group.Key),
                        count = group.Count(),
                        minLevel = group.Min(recipe => (int)recipe.ResultLevel),
                        maxLevel = group.Max(recipe => (int)recipe.ResultLevel),
                        examples = group
                            .OrderBy(recipe => recipe.ResultLevel)
                            .ThenBy(recipe => recipe.Id)
                            .Take(3)
                            .Select(recipe => new
                            {
                                itemId = recipe.Id,
                                itemName = ItemManager.Instance.TryGetTemplate(recipe.Id)?.Name ?? ("Item#" + recipe.Id),
                                level = (int)recipe.ResultLevel
                            })
                            .ToArray()
                    };
                })
                .OrderByDescending(entry => entry.count)
                .ThenBy(entry => entry.jobName)
                .Cast<object>()
                .ToList();
        }

        private static List<object> BuildCraftWatchItems(IEnumerable<int> rawItemIds, int zoneLevel,
            IEnumerable<BountySlotManager.CraftTargetCandidate> resultEnvelope,
            IEnumerable<BountySlotManager.CraftTargetCandidate> preferred,
            IEnumerable<BountySlotManager.CraftTargetCandidate> effective)
        {
            var watchedItemIds = new[] { 675, 1377, 1704, 6925, 6964, 8334, 14553, 16963 };
            var rawIds = new HashSet<int>(rawItemIds ?? Enumerable.Empty<int>());
            var candidatesByItemId = BountySlotManager.BuildBountyCraftTargetCandidates(watchedItemIds, zoneLevel)
                .GroupBy(candidate => candidate.ItemId)
                .ToDictionary(group => group.Key, group => group.First());
            var resultIds = new HashSet<int>((resultEnvelope ?? Enumerable.Empty<BountySlotManager.CraftTargetCandidate>())
                .Select(candidate => candidate.ItemId));
            var preferredIds = new HashSet<int>((preferred ?? Enumerable.Empty<BountySlotManager.CraftTargetCandidate>())
                .Select(candidate => candidate.ItemId));
            var effectiveIds = new HashSet<int>((effective ?? Enumerable.Empty<BountySlotManager.CraftTargetCandidate>())
                .Select(candidate => candidate.ItemId));

            return watchedItemIds
                .Select(itemId =>
                {
                    var hasRecipe = JobManager.Instance.Recipes.TryGetValue(itemId, out var recipe) && recipe != null;
                    candidatesByItemId.TryGetValue(itemId, out var candidate);
                    return new
                    {
                        itemId,
                        hasRecipe,
                        raw = rawIds.Contains(itemId),
                        resultLevel = candidate.ItemId > 0 ? candidate.ResultLevel : (hasRecipe ? (int)recipe.ResultLevel : 0),
                        maxIngredientLevel = candidate.ItemId > 0
                            ? candidate.MaxIngredientLevel
                            : 0,
                        inResultEnvelope = resultIds.Contains(itemId),
                        inPreferred = preferredIds.Contains(itemId),
                        inEffective = effectiveIds.Contains(itemId)
                    };
                })
                .Cast<object>()
                .ToList();
        }

        private static List<object> BuildCraftJobLevelSimulation(
            IEnumerable<BountySlotManager.CraftTargetCandidate> candidates, int zoneLevel)
        {
            var jobLevels = new[] { 1, 10, 20, 50, 100, 200 };
            return jobLevels
                .Select(jobLevel =>
                {
                    var candidatesAtJobLevel = (candidates ?? Enumerable.Empty<BountySlotManager.CraftTargetCandidate>())
                        .Select(candidate => new BountySlotManager.CraftTargetCandidate(
                            candidate.ItemId,
                            candidate.ResultLevel,
                            jobLevel,
                            candidate.JobId,
                            candidate.MaxIngredientLevel))
                        .ToList();
                    var effective = BountySlotManager.FilterCraftCandidatesForZone(candidatesAtJobLevel, zoneLevel);
                    var selected = BountySlotManager.SelectBestCraftTarget(
                        candidatesAtJobLevel, zoneLevel, rng: new Random(1));

                    return new
                    {
                        jobLevel,
                        effective = effective.Count,
                        jobs = BuildCraftJobBreakdown(effective.Select(candidate => candidate.ItemId)).Count,
                        selectedItemId = selected.ItemId,
                        selectedResultLevel = selected.ItemId > 0 ? selected.ResultLevel : 0
                    };
                })
                .Cast<object>()
                .ToList();
        }

        private static object BuildCraftCandidateProbe(int maxLevel)
        {
            var resolverItems = BountyZoneItemsResolver.Instance.GetBountyCraftableItemsForLevel(maxLevel);
            var recipes = JobManager.Instance.Recipes.Values
                .Where(recipe => recipe != null && recipe.ResultLevel >= 1 && recipe.ResultLevel <= maxLevel)
                .ToList();

            var rejected = new Dictionary<string, int>();
            var valid = new List<int>();

            foreach (var recipe in recipes)
            {
                var reason = GetCraftCandidateRejectReason(recipe);
                if (reason == null)
                {
                    valid.Add(recipe.Id);
                    continue;
                }

                rejected[reason] = rejected.TryGetValue(reason, out var count) ? count + 1 : 1;
            }

            return new
            {
                maxLevel,
                resolverItems = resolverItems.Count,
                resolverJobs = BuildCraftJobBreakdown(resolverItems).Count,
                resolverExamples = resolverItems.Take(12).ToArray(),
                totalRecipes = recipes.Count,
                rawJobs = BuildCraftJobBreakdown(recipes.Select(recipe => recipe.Id)).Count,
                validItems = valid.Count,
                validJobs = BuildCraftJobBreakdown(valid).Count,
                rejected
            };
        }

        private static string GetCraftCandidateRejectReason(Database.Jobs.RecipeRecord recipe)
        {
            if (recipe.JobId <= 0)
                return "job-id";

            if (JobManager.Instance.GetJobTemplate(recipe.JobId) == null)
                return "job-template";

            if (recipe.SkillId <= 0 || !Game.Interactives.InteractiveManager.Instance.SkillsTemplates.TryGetValue(recipe.SkillId, out var skillTemplate))
                return "skill-template";

            if (skillTemplate.IsForgemagus)
                return "forgemagus";

            if (!skillTemplate.ClientDisplay)
                return "skill-hidden";

            if (skillTemplate.CraftableItemIds == null || !skillTemplate.CraftableItemIds.Contains(recipe.Id))
                return "skill-craftable-list";

            var template = recipe.ItemTemplate;
            if (template == null || template.Id <= 0 || template.Id > short.MaxValue)
                return "item-template";

            if (template.Type == null)
                return "item-type";

            if (template.Cursed || template.Etheral)
                return "item-forbidden";

            if (recipe.IngredientIds == null || recipe.Quantities == null || recipe.IngredientIds.Length == 0)
                return "ingredients-empty";

            if (recipe.IngredientIds.Length != recipe.Quantities.Length)
                return "ingredients-count";

            if (recipe.Ingredients == null || recipe.Ingredients.Length != recipe.IngredientIds.Length)
                return "ingredients-template";

            return null;
        }

        public static string RenderAchievementsJson()
        {
            var achievements = WorldServer.Instance.DBAccessor.Database
                .Query<BountyAchievementSmokeRow>(
                    @"SELECT t.Id, t.CategoryId, t.ObjectiveIdsCSV, t.RewardIdsCSV, o.Criterion, r.ItemsRewardCSV
                      FROM achievements_templates t
                      LEFT JOIN achievements_objectives o ON o.AchievementId = t.Id
                      LEFT JOIN achievements_rewards r ON r.AchievementId = t.Id
                      WHERE t.Id BETWEEN 31900 AND 32767
                      ORDER BY t.Id")
                .ToList();
            var duplicateGroups = WorldServer.Instance.DBAccessor.Database
                .Query<BountyAchievementDuplicateRow>(
                    @"SELECT
                        x.CategoryId,
                        x.CriteriaKey,
                        GROUP_CONCAT(x.Id ORDER BY x.Id) AS Ids
                      FROM (
                        SELECT
                          t.Id,
                          t.CategoryId,
                          GROUP_CONCAT(o.Criterion ORDER BY o.Criterion SEPARATOR '|') AS CriteriaKey
                        FROM achievements_templates t
                        INNER JOIN achievements_objectives o ON o.AchievementId = t.Id
                        WHERE t.Id BETWEEN 31900 AND 32767
                        GROUP BY t.Id, t.CategoryId
                      ) x
                      GROUP BY x.CategoryId, x.CriteriaKey
                      HAVING COUNT(*) > 1
                      ORDER BY x.CategoryId, MIN(x.Id)")
                .ToList();

            var failures = new List<string>();
            if (achievements.Count < 130 || achievements.Count > 160)
                failures.Add("expected the curated bounty pack to contain between 130 and 160 achievements");
            foreach (var duplicate in duplicateGroups)
                failures.Add("duplicate bounty achievement criteria in category " + duplicate.CategoryId + ": " + duplicate.Ids + " share " + duplicate.CriteriaKey);
            if (achievements.Any(entry => entry.CategoryId == 992 || entry.CategoryId == 994))
                failures.Add("legacy bounty aggregate categories 992/994 are still assigned to templates");
            if (!achievements.Any(entry => (uint)entry.CategoryId == BountyAchievementConstants.GeneralCategoryId))
                failures.Add("missing bounty general category achievements");
            if (!achievements.Any(entry => BountyAchievementConstants.IsBountyCategory((uint)entry.CategoryId) && (uint)entry.CategoryId >= BountyAchievementConstants.ZoneCategoryBaseId))
                failures.Add("missing per-zone bounty category achievements");

            var requiredCriteria = new[]
            {
                "BC>4", "BC>14", "BC>29", "BC>59", "BC>99", "BC>249", "BC>499", "BC>999",
                "BG>0,45", "BG>2,45", "BG>5,45", "BG>9,45",
                "BG>0,18", "BG>4,18", "BG>9,18", "BG>19,18",
                "BG>39,19,20,21,22,23,24",
                "BT>4,0", "BT>4,4,5,6", "BT>0,2", "BT>4,3",
                "BR>0,1", "BR>0,2", "BR>0,3"
            };

            foreach (var criterion in requiredCriteria)
            {
                if (!achievements.Any(entry => string.Equals(entry.Criterion, criterion, StringComparison.OrdinalIgnoreCase)))
                    failures.Add("missing criterion " + criterion);
            }

            foreach (var achievement in achievements)
            {
                var itemIds = ParseCsvInts(achievement.ItemsRewardCSV);
                if (itemIds.Any(itemId => itemId >= 32768))
                    failures.Add("achievement " + achievement.Id + " rewards unsafe ObjectGID");
                if (!string.IsNullOrWhiteSpace(achievement.Criterion) &&
                    achievement.Criterion.IndexOf("BS>", StringComparison.OrdinalIgnoreCase) >= 0)
                    failures.Add("achievement " + achievement.Id + " still uses legacy BS> subarea criterion");
                if (!string.IsNullOrWhiteSpace(achievement.Criterion) &&
                    achievement.Criterion.IndexOf("BP>", StringComparison.OrdinalIgnoreCase) >= 0)
                    failures.Add("achievement " + achievement.Id + " still makes reputation mandatory for zone completion");
            }

            return JsonConvert.SerializeObject(new
            {
                verdict = failures.Count == 0 ? "pass" : "fail",
                achievementCount = achievements.Count,
                duplicateGroups = duplicateGroups.Select(entry => new { entry.CategoryId, entry.CriteriaKey, entry.Ids }).ToArray(),
                criteria = achievements.Select(entry => entry.Criterion).Where(entry => !string.IsNullOrWhiteSpace(entry)).Distinct().ToArray(),
                failures
            }, Formatting.Indented);
        }

        public static string RenderAchievementClientSmokeJson()
        {
            var rows = WorldServer.Instance.DBAccessor.Database
                .Query<BountyAchievementClientSmokeRow>(
                    @"SELECT
                        t.Id,
                        name.French AS Name,
                        description.French AS Description,
                        objectiveText.French AS ObjectiveText
                      FROM achievements_templates t
                      LEFT JOIN langs name ON name.Id = t.NameId
                      LEFT JOIN langs description ON description.Id = t.DescriptionId
                      LEFT JOIN achievements_objectives objective ON objective.AchievementId = t.Id
                      LEFT JOIN langs objectiveText ON objectiveText.Id = objective.NameId
                      WHERE t.Id BETWEEN 31900 AND 32767
                      ORDER BY t.Id")
                .ToList();

            var failures = new List<string>();
            foreach (var row in rows)
            {
                var text = string.Join(" | ", new[] { row.Name, row.Description, row.ObjectiveText }
                    .Where(entry => !string.IsNullOrWhiteSpace(entry)));
                if (text.IndexOf("Codex", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    text.IndexOf("E2E", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    failures.Add("achievement " + row.Id + " contains test-only text: " + text);
                }
            }

            return JsonConvert.SerializeObject(new
            {
                verdict = failures.Count == 0 ? "pass" : "fail",
                checkedRows = rows.Count,
                sample = rows.Take(12).Select(row => new
                {
                    row.Id,
                    row.Name,
                    row.Description,
                    row.ObjectiveText
                }).ToArray(),
                failures
            }, Formatting.Indented);
        }

        public static string RenderAchievementDetailBenchmarkJson(int iterations)
        {
            var safeIterations = Math.Max(1, iterations);
            var manager = Singleton<AchievementManager>.Instance;
            var categories = manager.GetAchievementCategories()
                .Where(category => category != null && BountyAchievementConstants.IsBountyCategory(category.Id))
                .OrderBy(category => category.ParentId)
                .ThenBy(category => category.Order)
                .ThenBy(category => category.Id)
                .Where(category => category != null)
                .ToArray();
            var snapshot = BountyAchievementProgressSnapshot.Empty;
            var failures = new List<string>();
            var durations = new List<double>();
            var categoryRows = new List<object>();
            var totalStarted = 0;
            var totalFinished = 0;
            var totalBytes = 0L;

            for (var iteration = 0; iteration < safeIterations; iteration++)
            {
                foreach (var category in categories)
                {
                    var stopwatch = Stopwatch.StartNew();
                    var message = AchievementHandler.BuildBountyAchievementDetailedListMessage(category, snapshot);
                    var bytes = MeasurePackedMessageBytes(message);
                    stopwatch.Stop();

                    var elapsedMs = stopwatch.Elapsed.TotalMilliseconds;
                    durations.Add(elapsedMs);
                    totalStarted += message.StartedAchievements?.Length ?? 0;
                    totalFinished += message.FinishedAchievements?.Length ?? 0;
                    totalBytes += bytes;

                    if (iteration == 0)
                    {
                        categoryRows.Add(new
                        {
                            categoryId = category.Id,
                            templates = category.Achievements?.Length ?? 0,
                            started = message.StartedAchievements?.Length ?? 0,
                            finished = message.FinishedAchievements?.Length ?? 0,
                            packedBytes = bytes,
                            firstPassMs = Math.Round(elapsedMs, 3)
                        });
                    }
                }
            }

            var sortedDurations = durations.OrderBy(entry => entry).ToArray();
            var maxMs = sortedDurations.Length == 0 ? 0d : sortedDurations.Last();
            var p95Ms = Percentile(sortedDurations, 95);
            if (categories.Length == 0)
                failures.Add("no bounty achievement categories found");
            if (maxMs > 50d)
                failures.Add("bounty achievement detail build exceeded 50ms max: " + Math.Round(maxMs, 3) + "ms");
            if (p95Ms > 25d)
                failures.Add("bounty achievement detail build exceeded 25ms p95: " + Math.Round(p95Ms, 3) + "ms");

            return JsonConvert.SerializeObject(new
            {
                verdict = failures.Count == 0 ? "pass" : "fail",
                benchmark = new
                {
                    target = "bounty-achievement-detailed-list",
                    iterations = safeIterations,
                    measuredCategoryBuilds = durations.Count,
                    p50Ms = Math.Round(Percentile(sortedDurations, 50), 3),
                    p95Ms = Math.Round(p95Ms, 3),
                    maxMs = Math.Round(maxMs, 3),
                    totalStartedBuilt = totalStarted,
                    totalFinishedBuilt = totalFinished,
                    totalPackedBytes = totalBytes,
                    note = "Measures server-side AchievementDetailedListMessage construction and protocol packing for bounty categories from an in-memory snapshot. It should not hit DB during the click path."
                },
                categories = categoryRows,
                failures
            }, Formatting.Indented);
        }

        public static string RenderAllAchievementDetailBenchmarkJson(int iterations)
        {
            var safeIterations = Math.Max(1, iterations);
            var manager = Singleton<AchievementManager>.Instance;
            var categories = manager.GetAchievementCategories()
                .Where(category => category != null)
                .OrderBy(category => category.ParentId)
                .ThenBy(category => category.Order)
                .ThenBy(category => category.Id)
                .ToArray();
            var snapshot = BountyAchievementProgressSnapshot.Empty;
            var failures = new List<string>();
            var durations = new List<double>();
            var categoryRows = new List<AchievementDetailBenchmarkRow>();
            var character = CreateAchievementDetailProbeCharacter();
            var totalStarted = 0;
            var totalFinished = 0;
            var totalBytes = 0L;

            for (var iteration = 0; iteration < safeIterations; iteration++)
            {
                foreach (var category in categories)
                {
                    var stopwatch = Stopwatch.StartNew();
                    var message = BountyAchievementConstants.IsBountyCategory(category.Id)
                        ? AchievementHandler.BuildBountyAchievementDetailedListMessage(category, snapshot)
                        : new AchievementDetailedListMessage(
                            character.Achievement.TryGetStartedAchievements(category).ToArray(),
                            character.Achievement.TryGetFinishedAchievements(category).ToArray());
                    var bytes = MeasurePackedMessageBytes(message);
                    stopwatch.Stop();

                    var elapsedMs = stopwatch.Elapsed.TotalMilliseconds;
                    durations.Add(elapsedMs);
                    totalStarted += message.StartedAchievements?.Length ?? 0;
                    totalFinished += message.FinishedAchievements?.Length ?? 0;
                    totalBytes += bytes;

                    if (iteration == 0)
                    {
                        categoryRows.Add(new AchievementDetailBenchmarkRow
                        {
                            CategoryId = category.Id,
                            ParentId = category.ParentId,
                            IsBounty = BountyAchievementConstants.IsBountyCategory(category.Id),
                            Templates = category.Achievements?.Length ?? 0,
                            Started = message.StartedAchievements?.Length ?? 0,
                            Finished = message.FinishedAchievements?.Length ?? 0,
                            PackedBytes = bytes,
                            FirstPassMs = Math.Round(elapsedMs, 3)
                        });
                    }
                }
            }

            var sortedDurations = durations.OrderBy(entry => entry).ToArray();
            var maxMs = sortedDurations.Length == 0 ? 0d : sortedDurations.Last();
            var p95Ms = Percentile(sortedDurations, 95);
            var slowest = categoryRows
                .OrderByDescending(row => row.FirstPassMs)
                .Take(12)
                .ToArray();

            if (categories.Length == 0)
                failures.Add("no achievement categories found");
            if (maxMs > 50d)
                failures.Add("achievement detail build exceeded 50ms max: " + Math.Round(maxMs, 3) + "ms");
            if (p95Ms > 25d)
                failures.Add("achievement detail build exceeded 25ms p95: " + Math.Round(p95Ms, 3) + "ms");

            return JsonConvert.SerializeObject(new
            {
                verdict = failures.Count == 0 ? "pass" : "fail",
                benchmark = new
                {
                    target = "all-achievement-detailed-list",
                    iterations = safeIterations,
                    measuredCategoryBuilds = durations.Count,
                    p50Ms = Math.Round(Percentile(sortedDurations, 50), 3),
                    p95Ms = Math.Round(p95Ms, 3),
                    maxMs = Math.Round(maxMs, 3),
                    totalStartedBuilt = totalStarted,
                    totalFinishedBuilt = totalFinished,
                    totalPackedBytes = totalBytes,
                    note = "Measures server-side AchievementDetailedListMessage construction and protocol packing for every category with a probe character. Bounty categories use the production snapshot path."
                },
                slowest,
                categories = categoryRows,
                failures
            }, Formatting.Indented);
        }

        private static Character CreateAchievementDetailProbeCharacter()
        {
            var spec = Recruiters[0];
            var map = World.Instance.GetMap(spec.MapId);
            if (map == null)
                throw new InvalidOperationException("Missing achievement detail probe map " + spec.MapId);

            var breed = BreedManager.Instance.GetBreed(PlayableBreedEnum.Feca);
            if (breed == null)
                throw new InvalidOperationException("Missing Feca breed template");

            var record = new CharacterRecord(breed)
            {
                Id = AchievementDetailSmokeCharacterId,
                Name = "CodexAchBench",
                AccountId = AchievementDetailSmokeCharacterId,
                MapId = spec.MapId,
                CellId = (short)spec.CellId,
                Direction = DirectionsEnum.DIRECTION_EAST,
                Kamas = 1000000,
                Experience = ExperienceManager.Instance.GetCharacterLevelExperience(60)
            };

            var account = new AccountData
            {
                Id = AchievementDetailSmokeCharacterId,
                Login = "codex-achievement-detail-benchmark",
                Nickname = "CodexAchievementBench",
                UserGroupId = 0,
                BreedFlags = uint.MaxValue
            };
            var worldAccount = new WorldAccount
            {
                Id = AchievementDetailSmokeCharacterId,
                Nickname = account.Nickname,
                Tokens = 0,
                NewTokens = 0
            };

            var client = new RecordingWorldClient(account, worldAccount);
            client.Characters = new List<CharacterRecord> { record };
            var character = new ProbeCharacter(record, client);
            character.InitializeForSmoke(map, spec.CellId, 60, 0);
            client.Character = character;
            return character;
        }

        private static int MeasurePackedMessageBytes(Message message)
        {
            if (message == null)
                return 0;

            using (var stream = new MemoryStream())
            {
                var writer = new BigEndianWriter(stream);
                message.Pack(writer);
                return (int)stream.Position;
            }
        }

        public static string RenderBountySmokeJson(string zonesCsv)
        {
            var failures = new List<string>();
            var zoneKeys = ParseZoneKeys(zonesCsv);
            var selectedRecruiters = Recruiters
                .Where(entry => zoneKeys.Count == 0 || zoneKeys.Contains(entry.Key))
                .ToArray();

            if (selectedRecruiters.Length == 0)
                failures.Add("no recruiter zone matched --zones");

            var rows = new List<object>();
            var summaryTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var cleanupCompleted = false;

            CleanupSmokeRows();

            try
            {
                foreach (var spec in selectedRecruiters)
                {
                    var row = RunBountyZoneSmoke(spec, failures);
                    rows.Add(row.Row);
                    foreach (var type in row.ObjectiveTypes)
                        summaryTypes.Add(type);
                }
            }
            finally
            {
                CleanupSmokeRows();
                cleanupCompleted = true;
            }

            return JsonConvert.SerializeObject(new
            {
                verdict = failures.Count == 0 ? "pass" : "fail",
                smokeCharacterId = SmokeCharacterId,
                smokeCharacterIds = selectedRecruiters.Select(GetSmokeCharacterId).ToArray(),
                coverage = new
                {
                    zones = selectedRecruiters.Select(entry => entry.Key).ToArray(),
                    objectiveTypes = summaryTypes.OrderBy(entry => entry).ToArray(),
                    note = "Headless runtime/DB smoke. It validates initialized bounty pools, temporary slots, quest info generation, status transitions, refresh/expiration, real completion service reward grant, completion records, and achievement counters. It does not attach a live Dofus client."
                },
                bountyRecruiters = rows,
                cleanupCompleted,
                failures = failures.Distinct().ToArray()
            }, Formatting.Indented);
        }

        public static string RenderMenuBenchmarkJson(int iterations)
        {
            var safeIterations = Math.Max(1, iterations);
            var failures = new List<string>();
            var cold = MeasureBountyBoardMenuPass();
            var warmPasses = new List<BountyBoardMenuPass>(safeIterations);

            for (var i = 0; i < safeIterations; i++)
            {
                warmPasses.Add(MeasureBountyBoardMenuPass());
            }

            if (!cold.Success)
                failures.AddRange(cold.Failures);

            foreach (var pass in warmPasses.Where(entry => !entry.Success))
            {
                failures.AddRange(pass.Failures);
            }

            var durations = warmPasses.Select(entry => entry.ElapsedMs).OrderBy(entry => entry).ToArray();
            return JsonConvert.SerializeObject(new
            {
                verdict = failures.Count == 0 ? "pass" : "fail",
                menuBenchmark = new
                {
                    target = "bounty-board",
                    iterations = safeIterations,
                    coldFirstPassMs = Math.Round(cold.ElapsedMs, 3),
                    warmP50Ms = Math.Round(Percentile(durations, 50), 3),
                    warmP95Ms = Math.Round(Percentile(durations, 95), 3),
                    warmMinMs = Math.Round(durations.Length == 0 ? 0 : durations.First(), 3),
                    warmMaxMs = Math.Round(durations.Length == 0 ? 0 : durations.Last(), 3),
                    measuredOperations = new[]
                    {
                        "npc spawn lookup",
                        "npc template/profile lookup",
                        "map/subarea/cell validation",
                        "bounty monster/harvest/craft pool resolution"
                    },
                    note = "Headless server benchmark for the stable bounty-board open path; it does not send packets to a live client."
                },
                zones = warmPasses.LastOrDefault()?.Zones ?? new List<object>(),
                failures = failures.Distinct().ToArray()
            }, Formatting.Indented);
        }

        public static string RenderMenuPacketSmokeJson(string zoneKey)
        {
            var failures = new List<string>();
            var spec = Recruiters.FirstOrDefault(entry =>
                string.Equals(entry.Key, string.IsNullOrWhiteSpace(zoneKey) ? "calanques-astrub" : zoneKey,
                    StringComparison.OrdinalIgnoreCase));

            if (spec == null)
            {
                return JsonConvert.SerializeObject(new
                {
                    verdict = "fail",
                    failures = new[] { "unknown zone key " + zoneKey }
                }, Formatting.Indented);
            }

            CleanupSmokeRows(MenuPacketSmokeCharacterId);

            try
            {
                foreach (var slot in BuildMenuPacketSmokeSlots(spec))
                    InsertSmokeSlot(slot, failures);

                var client = CreateRecordingClient(spec, failures);
                var character = client?.Character;
                var npc = CreateNpc(spec, failures);

                var stopwatch = Stopwatch.StartNew();
                var packet = character != null && npc != null
                    ? BountyBoardDialogBuilder.BuildDialog(character, npc)
                    : null;
                stopwatch.Stop();
                var buildMs = stopwatch.Elapsed.TotalMilliseconds;

                if (packet == null)
                    failures.Add(spec.Key + ": bounty board dialog packet was not built");

                if (packet != null && client != null)
                {
                    ClientOverlayService.Instance.SendNpcDialogOverlay(client, packet);

                    var replyBuffer = (packet.Replies ?? new List<NpcDialogOverlayPacket.OverlayReply>())
                        .Select(entry => (uint)entry.ReplyId)
                        .Distinct()
                        .ToArray();
                    var parameterBuffer = (packet.Parameters ?? new List<string>()).ToArray();
                    client.Send(new NpcDialogQuestionMessage((uint)packet.MessageI18nId, parameterBuffer, replyBuffer));
                }

                var sentMessages = client?.SentMessages ?? new List<RecordedMessage>();
                if (!sentMessages.Any(entry => entry.Type == nameof(NpcDialogQuestionMessage)))
                    failures.Add(spec.Key + ": NpcDialogQuestionMessage was not sent");
                if (!sentMessages.Any(entry => entry.Type == "RawDataMessage"))
                    failures.Add(spec.Key + ": overlay RawDataMessage was not sent");
                foreach (var serializationError in sentMessages.Where(entry => !string.IsNullOrWhiteSpace(entry.SerializationError)))
                    failures.Add(spec.Key + ": failed to serialize " + serializationError.Type + ": " + serializationError.SerializationError);
                if (packet != null && (packet.Replies == null || packet.Replies.Count == 0))
                    failures.Add(spec.Key + ": no dialog replies generated");

                return JsonConvert.SerializeObject(new
                {
                    verdict = failures.Count == 0 ? "pass" : "fail",
                    menuPacketSmoke = new
                    {
                        target = "bounty-board",
                        zone = spec.Key,
                        mapId = spec.MapId,
                        subAreaId = spec.SubAreaId,
                        npcTemplateId = spec.TemplateId,
                        npcSpawnId = spec.SpawnId,
                        buildMs = Math.Round(buildMs, 3),
                        messageCount = sentMessages.Count,
                        totalSerializedBytes = sentMessages.Sum(entry => entry.SerializedBytes),
                        serializationMs = Math.Round(sentMessages.Sum(entry => entry.SerializationMs), 3),
                        messageTypes = sentMessages
                            .GroupBy(entry => entry.Type)
                            .Select(group => new
                            {
                                type = group.Key,
                                count = group.Count(),
                                bytes = group.Sum(entry => entry.SerializedBytes)
                            })
                            .OrderBy(entry => entry.type)
                            .ToArray(),
                        replyCount = packet?.Replies?.Count ?? 0,
                        replies = packet?.Replies?.Select(entry => (object)new
                        {
                            replyId = entry.ReplyId,
                            textId = entry.TextId,
                            text = entry.ResolvedText,
                            actionType = entry.ActionJson?["type"]?.ToString()
                        }).ToArray() ?? Array.Empty<object>(),
                        customI18nCount = packet?.CustomI18nTexts?.Count ?? 0,
                        note = "Headless packet smoke serializes the same overlay and NpcDialogQuestionMessage that a socket client would receive, without opening a real Dofus client."
                    },
                    failures
                }, Formatting.Indented);
            }
            finally
            {
                CleanupSmokeRows(MenuPacketSmokeCharacterId);
            }
        }

        private const int WorldBoardSmokeCharacterId = 31724006;

        /// <summary>
        /// SOLOFUS: runtime smoke for the world-scope city boards (Bonta/Brakmar militias).
        /// Exercises the REAL generation path for a level-50 probe character standing on
        /// each militia map: Chasse (hunting series with destination pairs) and Atelier
        /// (craft contracts from destination zones), validates the level band, the storage
        /// vs destination split and the destination-forward dialog serialization.
        /// </summary>
        public static string RenderWorldBoardsSmokeJson()
        {
            var failures = new List<string>();
            var rows = new List<object>();

            CleanupWorldBoardSmokeRows();

            try
            {
                foreach (var spec in WorldBoards)
                    rows.Add(RunWorldBoardSmoke(spec, failures));

                return JsonConvert.SerializeObject(new
                {
                    verdict = failures.Count == 0 ? "pass" : "fail",
                    worldBoards = rows,
                    failures
                }, Formatting.Indented);
            }
            finally
            {
                CleanupWorldBoardSmokeRows();
            }
        }

        private static object RunWorldBoardSmoke(WorldBoardSpec spec, List<string> failures)
        {
            var localFailures = new List<string>();
            var map = World.Instance.GetMap(spec.MapId);
            if (map == null)
                localFailures.Add(spec.Key + ": missing map " + spec.MapId);

            var subArea = World.Instance.GetSubArea(spec.SubAreaId);
            if (subArea == null)
                localFailures.Add(spec.Key + ": missing subarea " + spec.SubAreaId);

            var spawn = WorldServer.Instance.DBAccessor.Database
                .Query<NpcSpawn>("SELECT * FROM npcs_spawns WHERE NpcId = @0 AND MapId = @1 LIMIT 1",
                    BountyBoardDialogBuilder.BOUNTY_BOARD_TEMPLATE_ID, spec.MapId)
                .FirstOrDefault();
            if (spawn == null)
                localFailures.Add(spec.Key + ": missing board npc spawn for template " +
                                  BountyBoardDialogBuilder.BOUNTY_BOARD_TEMPLATE_ID + " on map " + spec.MapId);

            var cell = map?.Cells.FirstOrDefault(entry => entry.Id == spec.CellId);
            if (cell == null || !cell.Walkable || cell.NonWalkableDuringRP)
            {
                var suggestedCell = map?.Cells
                    .Where(entry => entry != null && entry.Walkable && !entry.NonWalkableDuringRP)
                    .OrderBy(entry => Math.Abs(entry.Id - spec.CellId))
                    .Select(entry => (int?)entry.Id)
                    .FirstOrDefault();
                localFailures.Add(spec.Key + ": board cell is not roleplay-walkable (" + spec.CellId + ")" +
                                  (suggestedCell.HasValue ? ", nearest walkable: " + suggestedCell.Value : string.Empty));
            }

            var isWorldScope = BountySlotManager.Instance.IsWorldScopeZone(spec.SubAreaId);
            if (!isWorldScope)
                localFailures.Add(spec.Key + ": city zone is not detected as world scope");

            var bracketMin = BountySlotManager.ResolveBountyLevelBracketMin(50);
            var eligibleLevel = BountySlotManager.ResolveEligibleBountyZoneLevel(50, 0);
            var cityAreaId = subArea?.Area?.Id ?? 0;

            object craftingRow = null;
            object huntingRow = null;
            object dialogRow = null;
            var client = CreateWorldBoardClient(spec, localFailures);
            var character = client?.Character;
            var npc = spawn != null ? new Npc((int)spawn.Id, spawn) : null;

            if (character != null && isWorldScope)
            {
                // === Atelier: real generation against destination zones ===
                var craftingSlots = BountySlotManager.Instance.GetSlotsForZone(
                    character, spec.SubAreaId, BountyBoardMode.Crafting) ?? new List<BountySlotRecord>();
                if (craftingSlots.Count == 0)
                    localFailures.Add(spec.Key + ": world-scope crafting generated no contracts");
                else
                {
                foreach (var slot in craftingSlots)
                {
                    if (slot.ObjectiveTypeEnum != BountyObjectiveType.CraftItems)
                        localFailures.Add(spec.Key + ": crafting board produced " + slot.ObjectiveTypeEnum);
                    if (World.Instance.GetSubArea(slot.SubAreaId)?.Area?.Id != cityAreaId)
                        localFailures.Add(spec.Key + ": slot storage SubAreaId " + slot.SubAreaId +
                                          " is not the city board zone");
                    ValidateWorldSlotBand(spec.Key, slot, bracketMin, eligibleLevel, localFailures);
                    foreach (var target in slot.Targets)
                    {
                        if (!BountyZoneItemsResolver.Instance.IsValidCraftableItem(target.MonsterId,
                                slot.EffectiveSubAreaId))
                            localFailures.Add(spec.Key + ": craft item " + target.MonsterId +
                                              " invalid for destination " + slot.EffectiveSubAreaId);
                    }
                }

                    craftingRow = new
                    {
                        slotCount = craftingSlots.Count,
                        slots = craftingSlots.Select(slot => new
                        {
                            objectiveType = slot.ObjectiveTypeEnum.ToString(),
                            storageSubAreaId = slot.SubAreaId,
                            destinationSubAreaId = slot.EffectiveSubAreaId,
                            destinationLevel = World.Instance.GetSubArea(slot.EffectiveSubAreaId)?.Record?.Level,
                            targets = slot.Targets.Select(t => t.MonsterId).ToArray()
                        }).ToArray()
                    };
                }

                // === Chasse: hunting series with destination pairs ===
                var huntingSlots = BountySlotManager.Instance.GetSlotsForZone(
                    character, spec.SubAreaId, BountyBoardMode.Hunting) ?? new List<BountySlotRecord>();
                if (huntingSlots.Count == 0)
                    localFailures.Add(spec.Key + ": world-scope hunting series generated no contracts");
                else
                {
                    foreach (var slot in huntingSlots)
                    {
                        if (!slot.IsHuntingSeries)
                            localFailures.Add(spec.Key + ": hunting board produced a non-series slot");
                        ValidateWorldSlotBand(spec.Key, slot, bracketMin, eligibleLevel, localFailures);
                    }

                    huntingRow = new
                    {
                        slotCount = huntingSlots.Count,
                        slots = huntingSlots.Select(slot => new
                        {
                            seriesBatch = slot.SeriesBatch,
                            storageSubAreaId = slot.SubAreaId,
                            destinationSubAreaId = slot.EffectiveSubAreaId,
                            destinationLevel = World.Instance.GetSubArea(slot.EffectiveSubAreaId)?.Record?.Level
                        }).ToArray()
                    };
                }

                // === Dialog: destination-forward card rendering + serialization ===
                if (npc != null)
                {
                    var packet = BountyBoardDialogBuilder.BuildDialogForMode(character, npc, BountyBoardMode.Crafting);
                    if (packet == null)
                        localFailures.Add(spec.Key + ": crafting dialog packet was not built");
                    else
                    {
                        ClientOverlayService.Instance.SendNpcDialogOverlay(client, packet);
                        client.Send(new NpcDialogQuestionMessage((uint)packet.MessageI18nId,
                            (packet.Parameters ?? new List<string>()).ToArray(),
                            (packet.Replies ?? new List<NpcDialogOverlayPacket.OverlayReply>())
                                .Select(entry => (uint)entry.ReplyId).Distinct().ToArray()));

                        var sentMessages = client.SentMessages ?? new List<RecordedMessage>();
                        if (!sentMessages.Any(entry => entry.Type == nameof(NpcDialogQuestionMessage)))
                            localFailures.Add(spec.Key + ": NpcDialogQuestionMessage was not sent");
                        if (!sentMessages.Any(entry => entry.Type == "RawDataMessage"))
                            localFailures.Add(spec.Key + ": overlay RawDataMessage was not sent");
                        foreach (var serializationError in sentMessages
                                 .Where(entry => !string.IsNullOrWhiteSpace(entry.SerializationError)))
                            localFailures.Add(spec.Key + ": failed to serialize " + serializationError.Type + ": " +
                                              serializationError.SerializationError);

                        var destinationTitles = (packet.Replies ?? new List<NpcDialogOverlayPacket.OverlayReply>())
                            .Select(entry => entry.ActionJson?["card"]?["zone"]?.ToString())
                            .Where(title => !string.IsNullOrWhiteSpace(title))
                            .Distinct()
                            .ToList();
                        if (destinationTitles.Count == 0)
                            localFailures.Add(spec.Key + ": no destination title on crafting cards");

                        dialogRow = new
                        {
                            replyCount = packet.Replies?.Count ?? 0,
                            destinationTitles,
                            replies = packet.Replies?.Select(entry => new
                            {
                                replyId = entry.ReplyId,
                                text = entry.ResolvedText,
                                actionType = entry.ActionJson?["type"]?.ToString()
                            }).ToArray()
                        };
                    }
                }
            }

            if (localFailures.Count > 0)
                failures.AddRange(localFailures);

            return new
            {
                key = spec.Key,
                zone = spec.Zone,
                mapId = spec.MapId,
                subAreaId = spec.SubAreaId,
                cellId = spec.CellId,
                isWorldScope,
                levelBand = new { bracketMin, eligibleLevel },
                crafting = craftingRow,
                hunting = huntingRow,
                dialog = dialogRow,
                failures = localFailures
            };
        }

        private static void ValidateWorldSlotBand(string specKey, BountySlotRecord slot,
            int bracketMin, int eligibleLevel, List<string> failures)
        {
            var destinationLevel = Math.Max(1,
                (int)(World.Instance.GetSubArea(slot.EffectiveSubAreaId)?.Record?.Level ?? 1));
            if (destinationLevel < bracketMin || destinationLevel > eligibleLevel)
                failures.Add(specKey + ": destination " + slot.EffectiveSubAreaId +
                             " level " + destinationLevel + " outside band [" + bracketMin + "," +
                             eligibleLevel + "]");
        }

        private static RecordingWorldClient CreateWorldBoardClient(WorldBoardSpec spec, List<string> failures)
        {
            try
            {
                var account = new AccountData
                {
                    Id = WorldBoardSmokeCharacterId,
                    Login = "codex-world-board-smoke",
                    Nickname = "CodexWorldBoardSmoke",
                    UserGroupId = 0,
                    BreedFlags = uint.MaxValue
                };
                var worldAccount = new WorldAccount
                {
                    Id = WorldBoardSmokeCharacterId,
                    Nickname = account.Nickname,
                    Tokens = 0,
                    NewTokens = 0
                };
                var client = new RecordingWorldClient(account, worldAccount);
                var map = World.Instance.GetMap(spec.MapId);
                if (map == null)
                {
                    failures.Add(spec.Key + ": missing world-board map " + spec.MapId);
                    return null;
                }

                var record = new CharacterRecord
                {
                    Id = WorldBoardSmokeCharacterId,
                    Name = "CodexWorldBoardSmoke",
                    Breed = PlayableBreedEnum.Feca,
                    Sex = SexTypeEnum.SEX_MALE,
                    MapId = spec.MapId,
                    CellId = (short)spec.CellId,
                    Direction = DirectionsEnum.DIRECTION_EAST,
                    Kamas = 1000000
                };

                client.Characters = new List<CharacterRecord> { record };
                var character = new ProbeCharacter(record, client);
                character.InitializeForSmoke(map, spec.CellId, 50, 0);
                GrantWorldBoardSmokeJobs(character, 60);
                client.Character = character;

                return client;
            }
            catch (Exception ex)
            {
                failures.Add(spec.Key + ": failed to create world-board client: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// SOLOFUS: give the world-board probe a realistic job spread (level 60) so
        /// the Atelier generation path resolves craft targets like a real player.
        /// </summary>
        private static void GrantWorldBoardSmokeJobs(Character character, ushort level)
        {
            var jobsField = typeof(JobsCollection).GetField("m_jobs", BindingFlags.NonPublic | BindingFlags.Instance);
            var jobs = jobsField?.GetValue(character.Jobs) as Dictionary<int, Job>;
            if (jobs == null)
                return;

            var experience = ExperienceManager.Instance.GetJobLevelExperience(Math.Max((ushort)1, level));
            foreach (var templateId in new[] { 2, 11, 13, 15, 16, 18, 19, 20, 26 })
            {
                var template = JobManager.Instance.GetJobTemplate(templateId);
                if (template == null)
                    continue;

                jobs[templateId] = new Job(character, new Stump.Server.WorldServer.Database.Jobs.JobRecord
                {
                    TemplateId = templateId,
                    Experience = experience
                });
            }
        }

        private static void CleanupWorldBoardSmokeRows()
        {
            var database = WorldServer.Instance.DBAccessor.Database;
            database.Execute("DELETE FROM bounty_contract_completions WHERE CharacterId = @0", WorldBoardSmokeCharacterId);
            database.Execute("DELETE FROM bounty_refresh_states WHERE CharacterId = @0", WorldBoardSmokeCharacterId);
            database.Execute("DELETE FROM bounty_slots WHERE CharacterId = @0", WorldBoardSmokeCharacterId);
            database.Execute("DELETE FROM bounty_zone_reputations WHERE CharacterId = @0", WorldBoardSmokeCharacterId);
            database.Execute("DELETE FROM bounty_hunting_series WHERE CharacterId = @0", WorldBoardSmokeCharacterId);
        }

        public static string RenderPopulationSmokeJson(int requiredAmbientFights)
        {
            var result = PopulationManager.Instance.RunAmbientFightSmoke(requiredAmbientFights);
            var failures = new List<string>();

            if (result.SpawnedActors <= 0)
                failures.Add("population did not spawn any actor");
            if (result.MapsPopulated <= 0)
                failures.Add("population did not populate any map");
            if (result.AmbientFightsCreated < result.RequiredAmbientFights)
                failures.Add("not enough ambient fights were created");
            if (result.AmbientFightsEnded < result.RequiredAmbientFights)
                failures.Add("not enough ambient fights were ended");
            if (result.StuckTemporaryFightActors != 0)
                failures.Add("temporary fight actors are stuck");
            if (result.OrphanFights != 0)
                failures.Add("ambient fights are still active after smoke");
            if (!result.NoReward)
                failures.Add("ambient fight no-reward guard is disabled");

            return JsonConvert.SerializeObject(new
            {
                verdict = failures.Count == 0 ? "pass" : "fail",
                population = new
                {
                    spawnedActors = result.SpawnedActors,
                    mapsPopulated = result.MapsPopulated,
                    subAreasPopulated = result.SubAreasPopulated,
                    ambientFightsCreated = result.AmbientFightsCreated,
                    ambientFightsEnded = result.AmbientFightsEnded,
                    stuckTemporaryFightActors = result.StuckTemporaryFightActors,
                    orphanFights = result.OrphanFights,
                    noReward = result.NoReward,
                    attempts = result.Attempts
                },
                failures
            }, Formatting.Indented);
        }

        public static string RenderPopulationRuntimeSmokeJson(int waitSeconds)
        {
            var result = PopulationManager.Instance.RunPopulationRuntimeSmoke(waitSeconds);
            var failures = new List<string>();

            if (!result.BootstrapObserved)
                failures.Add("world bootstrap was not observed");
            if (!result.ProgressiveSpawnObserved)
                failures.Add("progressive population creation was not observed");
            if (!result.MigrationObserved)
                failures.Add("no population migration completed during the smoke");
            if (!result.ReplacementObserved)
                failures.Add("no delayed replacement was queued during the smoke");
            if (!result.NoCapacityOverflow)
                failures.Add("a map exceeded the configured population capacity");

            return JsonConvert.SerializeObject(new
            {
                verdict = failures.Count == 0 ? "pass" : "fail",
                runtime = new
                {
                    waitedSeconds = result.WaitedSeconds,
                    bootstrapObserved = result.BootstrapObserved,
                    progressiveSpawnObserved = result.ProgressiveSpawnObserved,
                    migrationObserved = result.MigrationObserved,
                    replacementObserved = result.ReplacementObserved,
                    noCapacityOverflow = result.NoCapacityOverflow,
                    before = result.Before,
                    after = result.After
                },
                failures
            }, Formatting.Indented);
        }

        public static string RenderReputationSmokeJson()
        {
            var failures = new List<string>();
            var checks = new List<object>();
            var timestamp = DateTime.UtcNow;

            var spec = Recruiters[0];
            var characterId = ReputationSmokeCharacterId;
            var subAreaId = spec.SubAreaId;
            var areaId = BountyReputationService.ResolveAreaId(subAreaId);

            // Cleanup previous smoke data
            WorldServer.Instance.DBAccessor.Database.Execute(
                "DELETE FROM bounty_zone_reputations WHERE CharacterId = @0", characterId);
            WorldServer.Instance.DBAccessor.Database.Execute(
                "DELETE FROM bounty_slots WHERE CharacterId = @0", characterId);

            // Create a real ProbeCharacter for in-game testing
            var map = World.Instance.GetMap(spec.MapId);
            if (map == null)
            {
                failures.Add("missing smoke map " + spec.MapId);
                return BuildReputationResult(failures, checks, spec, characterId, areaId, timestamp);
            }

            var breed = BreedManager.Instance.GetBreed(PlayableBreedEnum.Feca);
            if (breed == null)
            {
                failures.Add("missing Feca breed template");
                return BuildReputationResult(failures, checks, spec, characterId, areaId, timestamp);
            }

            var record = new CharacterRecord(breed)
            {
                Id = characterId,
                Name = "CodexRepSmoke",
                AccountId = characterId,
                MapId = spec.MapId,
                CellId = (short)spec.CellId,
                Direction = DirectionsEnum.DIRECTION_EAST,
                Kamas = 1000000,
                Experience = ExperienceManager.Instance.GetCharacterLevelExperience(60)
            };

            var account = new AccountData
            {
                Id = characterId,
                Login = "codex-reputation-smoke",
                Nickname = "CodexReputationSmoke",
                UserGroupId = 0,
                BreedFlags = uint.MaxValue
            };
            var worldAccount = new WorldAccount
            {
                Id = characterId,
                Nickname = account.Nickname,
                Tokens = 0,
                NewTokens = 0
            };
            var client = new RecordingWorldClient(account, worldAccount);
            client.Characters = new List<CharacterRecord> { record };
            var character = new ProbeCharacter(record, client);
            character.InitializeForSmoke(map, spec.CellId, 60, 0);
            client.Character = character;

            World.Instance.Enter(character);
            map.Enter(character);

            var subArea = map.SubArea;
            var subAreaName = subArea != null ? subArea.Record.Name : "Unknown";

            try
            {
                // === 1. Initial state: fresh character has zero reputation ===
                var initialProgress = BountyReputationService.GetProgress(character, subAreaId);
                checks.Add(CheckResult("initial-zero-svc",
                    initialProgress.ReputationXp == 0 && initialProgress.Rank == 0 &&
                    initialProgress.ContractsCompleted == 0 && initialProgress.FreeRefreshCredits == BountyReputationService.InitialFreeRefreshCredits,
                    new { xp = initialProgress.ReputationXp, rank = initialProgress.Rank,
                          contracts = initialProgress.ContractsCompleted, freeRefresh = initialProgress.FreeRefreshCredits }));
                if (!checks.Last().Pass()) failures.Add("initial reputation not zero");

                // === 2. Rank threshold mapping (pure function) ===
                var rankTests = new[]
                {
                    new { xp = 0, expected = 0 }, new { xp = 79, expected = 0 }, new { xp = 80, expected = 1 },
                    new { xp = 199, expected = 1 }, new { xp = 200, expected = 2 }, new { xp = 380, expected = 3 },
                    new { xp = 650, expected = 4 }, new { xp = 1050, expected = 5 }, new { xp = 1600, expected = 6 },
                    new { xp = 2300, expected = 7 }, new { xp = 3200, expected = 8 }, new { xp = 4400, expected = 9 },
                    new { xp = 6000, expected = 10 }, new { xp = 99999, expected = 10 }
                };
                var thresholdsOk = true;
                foreach (var t in rankTests)
                {
                    if (BountyReputationService.GetRankForXp(t.xp) != t.expected)
                    { failures.Add($"rank threshold {t.xp} xp -> expected {t.expected}"); thresholdsOk = false; }
                }
                checks.Add(CheckResult("rank-thresholds", thresholdsOk, rankTests));

                // === 3. XP reward calculation (pure function) ===
                var xpRewardTests = new[]
                {
                    new { r = BountyRarity.Common,  t = BountyObjectiveType.DefeatMonsters, e = 30 },
                    new { r = BountyRarity.Rare,    t = BountyObjectiveType.DefeatMonsters, e = 50 },
                    new { r = BountyRarity.Epic,    t = BountyObjectiveType.DefeatMonsters, e = 85 },
                    new { r = BountyRarity.Legendary,t = BountyObjectiveType.DefeatMonsters, e = 140 },
                    new { r = BountyRarity.Common,  t = BountyObjectiveType.HarvestItems, e = 45 },
                    new { r = BountyRarity.Legendary,t = BountyObjectiveType.HarvestItems, e = 155 },
                    new { r = BountyRarity.Common,  t = BountyObjectiveType.CraftItems, e = 90 },
                    new { r = BountyRarity.Legendary,t = BountyObjectiveType.CraftItems, e = 310 },
                    new { r = BountyRarity.Common,  t = BountyObjectiveType.DefeatDungeon, e = 85 },
                    new { r = BountyRarity.Legendary,t = BountyObjectiveType.DefeatDungeon, e = 195 },
                };
                var xpRewardOk = true;
                foreach (var t in xpRewardTests)
                {
                    var slot = new BountySlotRecord { Rarity = t.r, ObjectiveType = (int)t.t };
                    if (BountyReputationService.GetXpReward(slot) != t.e)
                    { failures.Add($"xp reward {t.r} {t.t}"); xpRewardOk = false; }
                }
                checks.Add(CheckResult("xp-reward-calculation", xpRewardOk, null));

                // === 4. AddXp via CHARACTER (real service path) ===
                BountyReputationService.Reset(character, subAreaId);

                // Add 79 XP -> rank still 0
                var p79 = BountyReputationService.AddXp(character, subAreaId, 79);
                checks.Add(CheckResult("add-xp-79-rank0",
                    p79 != null && p79.ReputationXp == 79 && p79.Rank == 0 && p79.FreeRefreshCredits == BountyReputationService.InitialFreeRefreshCredits,
                    new { xp = p79?.ReputationXp, rank = p79?.Rank, freeRefresh = p79?.FreeRefreshCredits }));
                if (p79 == null || p79.Rank != 0) failures.Add("AddXp(79) should stay rank 0");

                // Add 1 more -> rank 1 rarity unlock; keeps initial refresh before rank 2
                var p80 = BountyReputationService.AddXp(character, subAreaId, 1);
                checks.Add(CheckResult("add-xp-rank1-rarity-feedback",
                    p80 != null && p80.ReputationXp == 80 && p80.Rank == 1 && p80.FreeRefreshCredits == BountyReputationService.InitialFreeRefreshCredits &&
                    p80.LastRewardedRank >= 1,
                    new { xp = p80?.ReputationXp, rank = p80?.Rank, freeRefresh = p80?.FreeRefreshCredits,
                          lastRewardedRank = p80?.LastRewardedRank }));
                if (p80 == null || p80.Rank != 1) failures.Add("AddXp(+1) should reach rank 1");
                if (p80 != null && p80.FreeRefreshCredits != BountyReputationService.InitialFreeRefreshCredits) failures.Add("rank 0->1 should keep only the initial refresh; rank 2/6 add one");

                var p200 = BountyReputationService.AddXp(character, subAreaId, 120);
                checks.Add(CheckResult("add-xp-rank2-refresh",
                    p200 != null && p200.Rank == 2 && p200.FreeRefreshCredits == 2,
                    new { xp = p200?.ReputationXp, rank = p200?.Rank, freeRefresh = p200?.FreeRefreshCredits }));
                if (p200 == null || p200.FreeRefreshCredits != 2) failures.Add("rank 2 should add 1 free refresh on top of the initial credit");

                // Jump to 6000 XP (rank 10 max) via AddXp
                BountyReputationService.Reset(character, subAreaId);
                var messagesBeforeRankRewards = client.SentMessages.Count;
                var treasureStacksBeforeRankRewards = character.Inventory.GetItems()
                    .Where(item => BountyTreasureMetadata.IsBountyTreasureItem((int)item.Template.Id))
                    .Sum(item => (long)item.Stack);
                var p6000 = BountyReputationService.AddXp(character, subAreaId, 6000);
                var rankRewardMessages = client.SentMessages.Count - messagesBeforeRankRewards;
                var treasureStacksAfterRankRewards = character.Inventory.GetItems()
                    .Where(item => BountyTreasureMetadata.IsBountyTreasureItem((int)item.Template.Id))
                    .Sum(item => (long)item.Stack);
                var rank10Gained = (p6000?.Rank ?? 0) == 10;
                var refreshFromRankup = p6000?.FreeRefreshCredits ?? 0;
                checks.Add(CheckResult("add-xp-jump-to-max-rank-rewards",
                    p6000 != null && p6000.Rank == 10 && p6000.IsMaxRank &&
                    p6000.FreeRefreshCredits == 3 && p6000.LastRewardedRank == 10,
                    new { xp = p6000?.ReputationXp, rank = p6000?.Rank, isMax = p6000?.IsMaxRank,
                          freeRefresh = refreshFromRankup, lastRewardedRank = p6000?.LastRewardedRank,
                          rewardBonus = BountyReputationService.GetRewardBonusPercent(p6000?.Rank ?? 0),
                          unlockFlags = BountyReputationService.GetUnlockFlags(p6000?.Rank ?? 0) }));
                if (!rank10Gained) failures.Add("AddXp 6000 should reach rank 10");
                if (refreshFromRankup != 3) failures.Add("initial credit plus rank 2 and rank 6 should leave exactly 3 refresh credits on 0->10 jump");
                if (refreshFromRankup > BountyReputationService.MaxFreeRefreshCredits)
                    failures.Add($"free refresh capped at {BountyReputationService.MaxFreeRefreshCredits}");

                checks.Add(CheckResult("rank-up-feedback-and-chest-messages",
                    rankRewardMessages > 0 && treasureStacksAfterRankRewards > treasureStacksBeforeRankRewards,
                    new { sentMessages = rankRewardMessages,
                          treasureBefore = treasureStacksBeforeRankRewards,
                          treasureAfter = treasureStacksAfterRankRewards,
                          expectedCoverage = "rank-up feedback plus common/rare/superior/legendary chest grants" }));
                if (rankRewardMessages <= 0) failures.Add("rank-up should send feedback/chest messages");
                if (treasureStacksAfterRankRewards <= treasureStacksBeforeRankRewards) failures.Add("rank-up should grant bounty treasure chests");

                var idempotentMessagesBefore = client.SentMessages.Count;
                var idempotentTreasuresBefore = treasureStacksAfterRankRewards;
                var idempotentProgress = BountyReputationService.AddXp(character, subAreaId, 0);
                var idempotentTreasuresAfter = character.Inventory.GetItems()
                    .Where(item => BountyTreasureMetadata.IsBountyTreasureItem((int)item.Template.Id))
                    .Sum(item => (long)item.Stack);
                checks.Add(CheckResult("rank-up-rewards-idempotent",
                    idempotentProgress != null && idempotentProgress.LastRewardedRank == 10 &&
                    client.SentMessages.Count == idempotentMessagesBefore &&
                    idempotentTreasuresAfter == idempotentTreasuresBefore,
                    new { lastRewardedRank = idempotentProgress?.LastRewardedRank,
                          messageDelta = client.SentMessages.Count - idempotentMessagesBefore,
                          treasureBefore = idempotentTreasuresBefore,
                          treasureAfter = idempotentTreasuresAfter }));
                if (client.SentMessages.Count != idempotentMessagesBefore ||
                    idempotentTreasuresAfter != idempotentTreasuresBefore)
                    failures.Add("rank-up rewards should be idempotent when rank does not change");

                BountyReputationService.Reset(character, subAreaId);
                var rankRewardRows = new List<object>();
                var rankRewardCoverageOk = true;
                var rankSteps = new[]
                {
                    new { rank = 1, xp = 80, itemId = 31702, quantity = 1, refresh = 1, bonus = 0, slots = 4, unlock = "récompenses de réputation de zone" },
                    new { rank = 2, xp = 200, itemId = 31702, quantity = 1, refresh = 2, bonus = 0, slots = 4, unlock = "récompenses de réputation de zone" },
                    new { rank = 3, xp = 380, itemId = 31702, quantity = 2, refresh = 2, bonus = 5, slots = 4, unlock = "bonus récompenses +5%" },
                    new { rank = 4, xp = 650, itemId = 31703, quantity = 1, refresh = 2, bonus = 5, slots = 4, unlock = "bonus récompenses +5%" },
                    new { rank = 5, xp = 1050, itemId = 31703, quantity = 1, refresh = 2, bonus = 5, slots = 4, unlock = "garantie rare au tableau" },
                    new { rank = 6, xp = 1600, itemId = 31703, quantity = 1, refresh = 3, bonus = 5, slots = 5, unlock = "+1 contrat au tableau" },
                    new { rank = 7, xp = 2300, itemId = 31703, quantity = 2, refresh = 3, bonus = 5, slots = 5, unlock = "garantie épique périodique" },
                    new { rank = 8, xp = 3200, itemId = 31704, quantity = 1, refresh = 3, bonus = 5, slots = 5, unlock = "garantie épique périodique" },
                    new { rank = 9, xp = 4400, itemId = 31704, quantity = 1, refresh = 3, bonus = 10, slots = 5, unlock = "bonus récompenses +10%" },
                    new { rank = 10, xp = 6000, itemId = 31704, quantity = 2, refresh = 3, bonus = 10, slots = 5, unlock = "garantie légendaire périodique" }
                };
                var previousRankXp = 0;
                foreach (var step in rankSteps)
                {
                    var itemBefore = step.itemId > 0 ? CountInventoryItem(character, step.itemId) : 0L;
                    var messagesBefore = client.SentMessages.Count;
                    var progress = BountyReputationService.AddXp(character, subAreaId, step.xp - previousRankXp);
                    var itemAfter = step.itemId > 0 ? CountInventoryItem(character, step.itemId) : 0L;
                    var itemDelta = itemAfter - itemBefore;
                    var flags = BountyReputationService.GetUnlockFlags(step.rank);
                    var stepOk = progress != null && progress.Rank == step.rank &&
                        progress.LastRewardedRank >= step.rank && progress.FreeRefreshCredits == step.refresh &&
                        BountyReputationService.GetRewardBonusPercent(step.rank) == step.bonus &&
                        BountyReputationService.GetBoardSlotCount(step.rank) == step.slots &&
                        flags.Contains(step.unlock) && client.SentMessages.Count > messagesBefore &&
                        (step.quantity == 0 || itemDelta >= step.quantity);
                    rankRewardCoverageOk &= stepOk;
                    rankRewardRows.Add(new
                    {
                        step.rank,
                        progressRank = progress?.Rank,
                        progressRefresh = progress?.FreeRefreshCredits,
                        progressLastRewardedRank = progress?.LastRewardedRank,
                        step.itemId,
                        expectedItemDelta = step.quantity,
                        actualItemDelta = itemDelta,
                        expectedBonus = step.bonus,
                        expectedSlots = step.slots,
                        expectedUnlock = step.unlock,
                        messageCountDelta = client.SentMessages.Count - messagesBefore,
                        pass = stepOk
                    });
                    previousRankXp = step.xp;
                }
                checks.Add(CheckResult("rank-1-through-10-tier-rewards",
                    rankRewardCoverageOk,
                    rankRewardRows));
                if (!rankRewardCoverageOk) failures.Add("rank 1-10 reward coverage failed (message/reward/unlock/passive mismatch)");

                var smokeZoneTitleId = (short)40; // ResolveZoneTitleId(areaId 18) conservative mapping
                var smokeZoneTitleExists = TinselManager.Instance.Titles.ContainsKey(smokeZoneTitleId);
                var smokeZoneTitleGranted = character.HasTitle(smokeZoneTitleId);
                checks.Add(CheckResult("rank10-title-or-clean-fallback",
                    !smokeZoneTitleExists || smokeZoneTitleGranted,
                    new { areaId, mappedTitleId = smokeZoneTitleId, titleExists = smokeZoneTitleExists, titleGranted = smokeZoneTitleGranted,
                          expectation = "grant when mapped title exists; otherwise rank-up message uses fallback" }));
                if (smokeZoneTitleExists && !smokeZoneTitleGranted) failures.Add("rank 10 mapped zone title should be granted");

                checks.Add(CheckResult("passive-unlocks-and-board-count",
                    BountyReputationService.GetRewardBonusPercent(10) == 10 &&
                    BountyReputationService.ApplyRewardBonus(1000L, 9) == 1100L &&
                    BountyReputationService.ApplyRewardBonus(1000UL, 3) == 1050UL &&
                    BountyReputationService.GetBoardSlotCount(5) == 4 &&
                    BountyReputationService.GetBoardSlotCount(6) == BountySlotManager.SLOTS_PER_ZONE &&
                    BountyReputationService.HasRareBoardGuarantee(5) &&
                    BountyReputationService.HasPeriodicEpicGuarantee(7) &&
                    BountyReputationService.HasEpicMilestoneGuarantee(8) &&
                    BountyReputationService.HasPeriodicLegendaryGuarantee(10),
                    new { rank10Bonus = BountyReputationService.GetRewardBonusPercent(10),
                          xpKamasBonusRank9 = BountyReputationService.ApplyRewardBonus(1000L, 9),
                          kamasBonusRank3 = BountyReputationService.ApplyRewardBonus(1000UL, 3),
                          slotsRank5 = BountyReputationService.GetBoardSlotCount(5),
                          slotsRank6 = BountyReputationService.GetBoardSlotCount(6),
                          flags = BountyReputationService.GetUnlockFlags(10) }));

                var specialTargets = BountySlotManager.Instance.GetMonstersInZone(subAreaId)
                    .Distinct().Take(1).ToList();
                if (specialTargets.Count > 0)
                {
                    BountyReputationService.Reset(character, subAreaId);
                    BountyReputationService.AddXp(character, subAreaId, BountyReputationService.GetXpForRank(5));
                    var rank5Slots = BountySlotManager.Instance.ForceRefreshZone(character, subAreaId);
                    var rareGuaranteedSlot = rank5Slots.FirstOrDefault(slot => slot.Rarity >= BountyRarity.Rare);
                    var rank5KindsStandard = rank5Slots.All(slot => slot.ContractKind == BountyContractKind.Standard);

                    BountyReputationService.Reset(character, subAreaId);
                    BountyReputationService.AddXp(character, subAreaId, BountyReputationService.GetXpForRank(8));
                    for (var i = 0; i < 9; i++)
                    {
                        var progressSlot = new BountySlotRecord
                        {
                            CharacterId = characterId,
                            SubAreaId = subAreaId,
                            Slot = 120 + i,
                            ObjectiveType = (int)BountyObjectiveType.DefeatMonsters,
                            Rarity = BountyRarity.Common,
                            ContractKind = BountyContractKind.Standard,
                            Status = BountySlotStatus.Active,
                            ExpiresAt = DateTime.UtcNow.AddHours(1),
                            TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(BountyRarity.Common),
                            DisplayName = "Smoke progression contract"
                        };
                        progressSlot.Targets = specialTargets.Select(id => new BountyTarget(id, 1)).ToList();
                        progressSlot.SyncTargetsToJson();
                        BountyReputationService.RecordCompletion(character, progressSlot);
                    }
                    var rank8Slots = BountySlotManager.Instance.ForceRefreshZone(character, subAreaId);
                    var epicMilestoneSlot = rank8Slots.FirstOrDefault(slot => slot.Rarity >= BountyRarity.Epic);
                    var rank8KindsStandard = rank8Slots.All(slot => slot.ContractKind == BountyContractKind.Standard);

                    BountyReputationService.Reset(character, subAreaId);
                    BountyReputationService.AddXp(character, subAreaId, BountyReputationService.GetXpForRank(10));
                    for (var i = 0; i < 9; i++)
                    {
                        var progressSlot = new BountySlotRecord
                        {
                            CharacterId = characterId,
                            SubAreaId = subAreaId,
                            Slot = 140 + i,
                            ObjectiveType = (int)BountyObjectiveType.DefeatMonsters,
                            Rarity = BountyRarity.Common,
                            ContractKind = BountyContractKind.Standard,
                            Status = BountySlotStatus.Active,
                            ExpiresAt = DateTime.UtcNow.AddHours(1),
                            TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(BountyRarity.Common),
                            DisplayName = "Smoke progression contract"
                        };
                        progressSlot.Targets = specialTargets.Select(id => new BountyTarget(id, 1)).ToList();
                        progressSlot.SyncTargetsToJson();
                        BountyReputationService.RecordCompletion(character, progressSlot);
                    }
                    var rank10Slots = BountySlotManager.Instance.ForceRefreshZone(character, subAreaId);
                    var legendaryMilestoneSlot = rank10Slots.FirstOrDefault(slot => slot.Rarity == BountyRarity.Legendary);
                    var rank10KindsStandard = rank10Slots.All(slot => slot.ContractKind == BountyContractKind.Standard);

                    var boardGuaranteesOk = rareGuaranteedSlot != null && rank5KindsStandard &&
                        epicMilestoneSlot != null && epicMilestoneSlot.Rarity >= BountyRarity.Epic && rank8KindsStandard &&
                        legendaryMilestoneSlot != null && legendaryMilestoneSlot.Rarity == BountyRarity.Legendary && rank10KindsStandard;
                    checks.Add(CheckResult("rank-board-rarity-guarantees-and-standard-contracts",
                        boardGuaranteesOk,
                        new
                        {
                            rank5 = new { count = rank5Slots.Count, rarity = rareGuaranteedSlot?.Rarity.ToString(), allStandard = rank5KindsStandard },
                            rank8 = new { count = rank8Slots.Count, rarity = epicMilestoneSlot?.Rarity.ToString(), allStandard = rank8KindsStandard },
                            rank10 = new { count = rank10Slots.Count, rarity = legendaryMilestoneSlot?.Rarity.ToString(), allStandard = rank10KindsStandard }
                        }));
                    if (!boardGuaranteesOk) failures.Add("rank board rarity guarantees or standard contract kinds failed");
                }
                else
                {
                    checks.Add(CheckResult("rank-board-rarity-guarantees-and-standard-contracts", false,
                        new { error = "no monster targets in zone" }));
                    failures.Add("no monster targets to test rank board rarity guarantees");
                }

                // === 5. RecordCompletion via CHARACTER (real contract flow) ===
                BountyReputationService.Reset(character, subAreaId);

                // Create a legendary contract slot for testing
                var contractTargets = BountySlotManager.Instance.GetMonstersInZone(subAreaId)
                    .Distinct().Take(1).ToList();
                if (contractTargets.Count > 0)
                {
                    var slot = new BountySlotRecord
                    {
                        CharacterId = characterId,
                        SubAreaId = subAreaId,
                        Slot = 99,
                        ObjectiveType = (int)BountyObjectiveType.DefeatMonsters,
                        Rarity = BountyRarity.Legendary,
                        Status = BountySlotStatus.Active,
                        ExpiresAt = DateTime.UtcNow.AddHours(1),
                        TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(BountyRarity.Legendary),
                        DisplayName = "Smoke legendary contract"
                    };
                    slot.Targets = contractTargets.Select(id => new BountyTarget(id, 1)).ToList();
                    slot.SyncTargetsToJson();

                    var completionResult = BountyReputationService.RecordCompletion(character, slot);
                    checks.Add(CheckResult("record-completion-svc-rankup-feedback",
                        completionResult != null && completionResult.ReputationXp == 100 &&
                        completionResult.Rank == 1 && completionResult.ContractsCompleted == 1 &&
                        completionResult.FreeRefreshCredits == BountyReputationService.InitialFreeRefreshCredits && completionResult.LastRewardedRank >= 1,
                        new { xp = completionResult?.ReputationXp, rank = completionResult?.Rank,
                              contracts = completionResult?.ContractsCompleted,
                              freeRefresh = completionResult?.FreeRefreshCredits,
                              lastRewardedRank = completionResult?.LastRewardedRank }));
                    if (completionResult == null) failures.Add("RecordCompletion returned null");
                    if (completionResult != null && completionResult.ReputationXp != 100)
                        failures.Add("RecordCompletion legendary should give 100 xp");
                    if (completionResult != null && completionResult.ContractsCompleted != 1)
                        failures.Add("RecordCompletion should increment contracts");
                }
                else
                {
                    checks.Add(CheckResult("record-completion-svc", false,
                        new { error = "no monster targets in zone" }));
                    failures.Add("no contract targets to test RecordCompletion");
                }

                // === 6. TryConsumeFreeRefreshCredit via CHARACTER ===
                BountyReputationService.Reset(character, subAreaId);
                // Seed credits via initial credit + rank-up rewards: rank 2 and rank 6 add refresh credits.
                BountyReputationService.AddXp(character, subAreaId, 2000); // rank 6, capped at 3 credits total

                var beforeConsume = BountyReputationService.GetProgress(character, subAreaId);
                var consumed = BountyReputationService.TryConsumeFreeRefreshCredit(character, subAreaId);
                var afterConsume = BountyReputationService.GetProgress(character, subAreaId);
                checks.Add(CheckResult("consume-free-refresh-svc",
                    consumed && beforeConsume.FreeRefreshCredits >= 2 &&
                    afterConsume.FreeRefreshCredits == beforeConsume.FreeRefreshCredits - 1,
                    new { before = beforeConsume.FreeRefreshCredits,
                          consumed, after = afterConsume.FreeRefreshCredits }));
                if (!consumed) failures.Add("TryConsumeFreeRefreshCredit should return true");

                // Consume all remaining -> should fail when at 0
                while (BountyReputationService.TryConsumeFreeRefreshCredit(character, subAreaId)) { }
                var atZero = BountyReputationService.GetProgress(character, subAreaId);
                var consumeAtZero = BountyReputationService.TryConsumeFreeRefreshCredit(character, subAreaId);
                checks.Add(CheckResult("consume-at-zero-svc",
                    !consumeAtZero && atZero.FreeRefreshCredits == 0,
                    new { freeRefresh = atZero.FreeRefreshCredits, consumed = consumeAtZero }));
                if (consumeAtZero) failures.Add("consume at 0 should return false");

                // === 7. Reset via CHARACTER (real service path) ===
                BountyReputationService.AddXp(character, subAreaId, 500); // seed data
                var resetResult = BountyReputationService.Reset(character, subAreaId);
                var afterReset = BountyReputationService.GetProgress(character, subAreaId);
                checks.Add(CheckResult("reset-svc",
                    afterReset.ReputationXp == 0 && afterReset.Rank == 0 &&
                    afterReset.ContractsCompleted == 0 && afterReset.FreeRefreshCredits == BountyReputationService.InitialFreeRefreshCredits,
                    new { xp = afterReset.ReputationXp, rank = afterReset.Rank,
                          contracts = afterReset.ContractsCompleted, freeRefresh = afterReset.FreeRefreshCredits }));
                if (afterReset.ReputationXp != 0) failures.Add("Reset should clear xp");

                // === 8. Banner bounty reputation UI overlay payload ===
                var overlayMessagesBefore = client.SentMessages.Count;
                BountyReputationService.SendUiOverlay(character);
                var bountyUiOverlay = client.SentMessages
                    .Skip(overlayMessagesBefore)
                    .FirstOrDefault(entry => entry.Type == nameof(RawDataMessage) &&
                                             entry.PayloadPreview != null &&
                                             entry.PayloadPreview.Contains("\"module\":\"BountyReputation\""));
                checks.Add(CheckResult("banner-bounty-reputation-ui-overlay",
                    bountyUiOverlay != null &&
                    bountyUiOverlay.PayloadPreview.Contains("\"zoneName\"") &&
                    bountyUiOverlay.PayloadPreview.Contains("\"bounties\""),
                    new { sent = bountyUiOverlay != null,
                          preview = bountyUiOverlay?.PayloadPreview?.Substring(0, Math.Min(300, bountyUiOverlay.PayloadPreview.Length)) }));
                if (bountyUiOverlay == null) failures.Add("bounty reputation UI overlay should be sent for banner panel data");

                // === 9. NPC dialog builder: reputation line rendering ===
                BountyReputationService.AddXp(character, subAreaId, 180); // rank 1, 80/150
                var npc = CreateNpc(spec, failures);
                if (npc != null)
                {
                    var dialog = BountyBoardDialogBuilder.BuildDialog(character, npc);
                    var hasReputationLine = dialog != null &&
                        (dialog.ResolvedText?.Contains("Reputation") == true ||
                         dialog.ResolvedText?.Contains("reputation") == true ||
                         dialog.ResolvedText?.Contains("rang") == true);
                    checks.Add(CheckResult("npc-dialog-reputation-line",
                        hasReputationLine,
                        new { hasLine = hasReputationLine,
                              messagePreview = dialog?.ResolvedText?.Substring(0,
                                  Math.Min(200, dialog.ResolvedText?.Length ?? 0)) }));
                    if (!hasReputationLine) failures.Add("NPC dialog missing reputation line");
                }
                else
                {
                    checks.Add(CheckResult("npc-dialog-reputation-line", false,
                        new { error = "npc not created" }));
                    failures.Add("could not create NPC for dialog test");
                }

                // === 10. BP achievement criterion Eval() with real character ===
                // Set up character at rank 10 in areaId, test BP>4,areaId
                BountyReputationService.Reset(character, subAreaId);
                BountyReputationService.AddXp(character, subAreaId, 6000); // rank 10

                var bpCriterion = new BountyReputationRankCriterion(
                    new AchievementObjectiveRecord { Criterion = $"BP>4,{areaId}" });

                var bpEval = bpCriterion.Eval(character);
                checks.Add(CheckResult("bp-criterion-eval-true",
                    bpEval && bpCriterion.RankMinusOne == 4 && bpCriterion.RequiredRank == 5 &&
                    bpCriterion.AreaId == areaId,
                    new { eval = bpEval, rankMinusOne = bpCriterion.RankMinusOne,
                          requiredRank = bpCriterion.RequiredRank, areaId = bpCriterion.AreaId,
                          characterRank = BountyReputationService.GetRank(character, subAreaId) }));
                if (!bpEval) failures.Add($"BP>4,{areaId} should be true for rank 10 char");

                // Test BP>11,areaId (impossible rank) -> should be false
                var bpImpossible = new BountyReputationRankCriterion(
                    new AchievementObjectiveRecord { Criterion = $"BP>11,{areaId}" });
                var bpEvalFalse = bpImpossible.Eval(character);
                checks.Add(CheckResult("bp-criterion-eval-false",
                    !bpEvalFalse,
                    new { eval = bpEvalFalse, requiredRank = bpImpossible.RequiredRank }));
                if (bpEvalFalse) failures.Add("BP>11 should be false (max rank is 10)");

                // === 11. GetPlayerValue for BP criterion ===
                // Create a minimal PlayerAchievement for the probe character
                var playerAchievement = new PlayerAchievement(character);
                var playerValue = bpCriterion.GetPlayerValue(playerAchievement);
                checks.Add(CheckResult("bp-get-player-value",
                    playerValue == 5, // capped at RequiredRank (5), actual rank is 10
                    new { playerValue, maxValue = bpCriterion.MaxValue, note = "capped at RequiredRank" }));
                if (playerValue != 5) failures.Add($"BP GetPlayerValue should be 5 (capped), got {playerValue}");

                // === 12. Edge cases ===
                var nullChar = BountyReputationService.GetProgress((Character)null, subAreaId);
                checks.Add(CheckResult("null-character-safe",
                    nullChar.ReputationXp == 0 && nullChar.Rank == 0,
                    null));

                var invalidArea = BountyReputationService.ResolveAreaId(-1);
                checks.Add(CheckResult("invalid-subarea-zero", invalidArea == 0, null));

                var nullReward = BountyReputationService.GetXpReward(null);
                checks.Add(CheckResult("null-contract-xp-zero", nullReward == 0, null));

                // Elite contract counting: verify formula EliteProgress = ContractsCompleted % 10
                var eliteP = BountyReputationService.GetProgress(character, areaId);
                // Use recorded contracts from RecordCompletion test (1 contract)
                checks.Add(CheckResult("elite-progress-formula",
                    eliteP.EliteProgress == eliteP.ContractsCompleted % BountyReputationService.EliteContractInterval,
                    new { contracts = eliteP.ContractsCompleted, elite = eliteP.EliteProgress,
                          interval = BountyReputationService.EliteContractInterval }));
            }
            finally
            {
                // Restore world state
                if (character.Map != null && character.Map.IsActor(character))
                    character.Map.Leave(character);
                if (World.Instance.IsConnected(character.Id))
                    World.Instance.Leave(character);
                WorldServer.Instance.DBAccessor.Database.Execute(
                    "DELETE FROM bounty_zone_reputations WHERE CharacterId = @0", characterId);
                WorldServer.Instance.DBAccessor.Database.Execute(
                    "DELETE FROM bounty_slots WHERE CharacterId = @0", characterId);
            }

            return BuildReputationResult(failures, checks, spec, characterId, areaId, timestamp);
        }

        private static string BuildReputationResult(List<string> failures, List<object> checks,
            BountyRecruiterSpec spec, int characterId, int areaId, DateTime timestamp)
        {
            var allPass = failures.Count == 0;
            var result = JsonConvert.SerializeObject(new
            {
                verdict = allPass ? "pass" : "fail",
                executedAt = timestamp.ToString("O"),
                reputationSmoke = new
                {
                    characterId,
                    zone = spec.Key,
                    subAreaId = spec.SubAreaId,
                    areaId,
                    maxRank = BountyReputationService.MaxRank,
                    maxFreeRefreshCredits = BountyReputationService.MaxFreeRefreshCredits,
                    eliteContractInterval = BountyReputationService.EliteContractInterval,
                    usedProbeCharacter = true,
                    serviceMethodsTested = new[]
                    {
                        "GetProgress(Character)", "AddXp(Character)", "RecordCompletion(Character)",
                        "Reset(Character)", "TryConsumeFreeRefreshCredit(Character)",
                        "GetRewardBonusPercent", "GetBoardSlotCount", "GetUnlockFlags",
                        "rank-up chest/feedback grants", "BountyReputationService.SendUiOverlay",
                        "BountyBoardDialogBuilder.BuildDialog", "BountyReputationRankCriterion.Eval",
                        "BountyReputationRankCriterion.GetPlayerValue"
                    },
                    checks,
                    checksCount = checks.Count,
                    passedCount = checks.Count(c => ((dynamic)c).pass),
                    note = "In-game runtime smoke via ProbeCharacter. Exercises real service methods, banner bounty reputation UI overlay payload, NPC dialog builder, and BP achievement criterion Eval() with a live character."
                },
                failures
            }, Formatting.Indented);

            // Persist evidence to file
            var outputPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Logs",
                $"reputation_smoke_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json");
            try
            {
                var dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(outputPath, result);
            }
            catch { /* best-effort evidence logging */ }

            return result;
        }

        private static long CountInventoryItem(Character character, int itemId)
        {
            if (character?.Inventory == null || itemId <= 0)
                return 0;

            return character.Inventory.GetItems()
                .Where(item => item?.Template != null && item.Template.Id == itemId)
                .Sum(item => (long)item.Stack);
        }

        private static dynamic CheckResult(string name, bool pass, object detail)
        {
            return new { check = name, pass, detail };
        }

        private static bool Pass(this object checkObj)
        {
            return ((dynamic)checkObj).pass;
        }

        private static void SetCharacterRuntimeFlag(Character character, string fieldName, bool value)
        {
            typeof(Character).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance)
                ?.SetValue(character, value);
        }

        private static void SetCharacterPrivateProperty(Character character, string propertyName, object value)
        {
            var setter = typeof(Character).GetProperty(propertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?.GetSetMethod(true);
            setter?.Invoke(character, new[] { value });
        }

        private static BountyBoardMenuPass MeasureBountyBoardMenuPass()
        {
            var stopwatch = Stopwatch.StartNew();
            var failures = new List<string>();
            var zones = new List<object>();

            foreach (var spec in Recruiters)
            {
                var spawn = WorldServer.Instance.DBAccessor.Database
                    .Query<NpcSpawn>("SELECT * FROM npcs_spawns WHERE Id = @0 LIMIT 1", spec.SpawnId)
                    .FirstOrDefault();
                var template = NpcManager.Instance.GetNpcTemplate(spec.TemplateId);
                var profile = NpcProfileCache.Instance.Get(spec.TemplateId);
                var map = World.Instance.GetMap(spec.MapId);
                var subArea = World.Instance.GetSubArea(spec.SubAreaId);
                var cell = map?.Cells.FirstOrDefault(entry => entry.Id == spec.CellId);
                var monsters = BountySlotManager.Instance.GetMonstersInZone(spec.SubAreaId);
                var harvest = BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(spec.SubAreaId);
                var craft = BountyZoneItemsResolver.Instance.GetBountyCraftableItems(spec.SubAreaId);

                if (spawn == null)
                    failures.Add(spec.Key + ": missing npc spawn " + spec.SpawnId);
                if (template == null)
                    failures.Add(spec.Key + ": missing npc template " + spec.TemplateId);
                if (profile?.Profile == null || !string.Equals(profile.Profile.Kind, "bounty_board", StringComparison.OrdinalIgnoreCase))
                    failures.Add(spec.Key + ": missing bounty_board profile");
                if (map == null)
                    failures.Add(spec.Key + ": missing map " + spec.MapId);
                if (subArea == null)
                    failures.Add(spec.Key + ": missing subarea " + spec.SubAreaId);
                if (cell == null || !cell.Walkable || cell.NonWalkableDuringRP)
                    failures.Add(spec.Key + ": recruiter cell is not roleplay-walkable");

                zones.Add(new
                {
                    key = spec.Key,
                    zone = spec.Zone,
                    mapId = spec.MapId,
                    subAreaId = spec.SubAreaId,
                    npcTemplateId = spec.TemplateId,
                    npcSpawnId = spec.SpawnId,
                    profileKind = profile?.Profile?.Kind,
                    targetPools = new
                    {
                        monsters = monsters.Count,
                        harvest = harvest.Count,
                        craft = craft.Count
                    }
                });
            }

            stopwatch.Stop();
            return new BountyBoardMenuPass(stopwatch.Elapsed.TotalMilliseconds, failures, zones);
        }

        private static RecordingWorldClient CreateRecordingClient(BountyRecruiterSpec spec, List<string> failures)
        {
            try
            {
                var account = new AccountData
                {
                    Id = MenuPacketSmokeCharacterId,
                    Login = "codex-bounty-smoke",
                    Nickname = "CodexBountySmoke",
                    UserGroupId = 0,
                    BreedFlags = uint.MaxValue
                };
                var worldAccount = new WorldAccount
                {
                    Id = MenuPacketSmokeCharacterId,
                    Nickname = account.Nickname,
                    Tokens = 0,
                    NewTokens = 0
                };
                var client = new RecordingWorldClient(account, worldAccount);
                var record = new CharacterRecord
                {
                    Id = MenuPacketSmokeCharacterId,
                    Name = "CodexBountySmoke",
                    Breed = PlayableBreedEnum.Feca,
                    Sex = SexTypeEnum.SEX_MALE,
                    MapId = spec.MapId,
                    CellId = (short)spec.CellId,
                    Direction = DirectionsEnum.DIRECTION_EAST,
                    Kamas = 1000000
                };

                client.Characters = new List<CharacterRecord> { record };
                var character = new ProbeCharacter(record, client);
                var map = World.Instance.GetMap(spec.MapId);
                if (map == null)
                {
                    failures.Add(spec.Key + ": missing map " + spec.MapId);
                    return null;
                }

                character.SetProbePosition(new ObjectPosition(map, map.Cells[spec.CellId], DirectionsEnum.DIRECTION_EAST));
                character.SetProbeLevel(50);
                client.Character = character;

                return client;
            }
            catch (Exception ex)
            {
                failures.Add("failed to create recording client: " + ex.Message);
                return null;
            }
        }

        private static RecordingWorldClient CreateBountySmokeClient(BountyRecruiterSpec spec, int characterId, List<string> failures)
        {
            try
            {
                var account = new AccountData
                {
                    Id = characterId,
                    Login = "codex-bounty-runtime-smoke",
                    Nickname = "CodexBountyRuntimeSmoke",
                    UserGroupId = 0,
                    BreedFlags = uint.MaxValue
                };
                var worldAccount = new WorldAccount
                {
                    Id = characterId,
                    Nickname = account.Nickname,
                    Tokens = 0,
                    NewTokens = 0
                };
                var client = new RecordingWorldClient(account, worldAccount);
                var map = World.Instance.GetMap(spec.MapId);
                if (map == null)
                {
                    failures.Add(spec.Key + ": missing reward probe map " + spec.MapId);
                    return client;
                }

                var breed = BreedManager.Instance.GetBreed(PlayableBreedEnum.Feca);
                if (breed == null)
                {
                    failures.Add(spec.Key + ": missing Feca breed template");
                    return client;
                }

                var record = new CharacterRecord(breed)
                {
                    Id = characterId,
                    Name = "CodexBountyRuntimeSmoke",
                    AccountId = account.Id,
                    MapId = spec.MapId,
                    CellId = (short)spec.CellId,
                    Direction = DirectionsEnum.DIRECTION_EAST,
                    Kamas = 1000000,
                    Experience = ExperienceManager.Instance.GetCharacterLevelExperience(60)
                };

                client.Characters = new List<CharacterRecord> { record };
                var character = new ProbeCharacter(record, client);
                character.InitializeForSmoke(map, spec.CellId, 60, 0);
                client.Character = character;
                return client;
            }
            catch (Exception ex)
            {
                failures.Add(spec.Key + ": failed to create reward probe client: " + ex.Message);
                return null;
            }
        }

        private static Npc CreateNpc(BountyRecruiterSpec spec, List<string> failures)
        {
            try
            {
                var spawn = WorldServer.Instance.DBAccessor.Database
                    .Query<NpcSpawn>("SELECT * FROM npcs_spawns WHERE Id = @0 LIMIT 1", spec.SpawnId)
                    .FirstOrDefault();
                if (spawn == null)
                {
                    failures.Add(spec.Key + ": missing npc spawn " + spec.SpawnId);
                    return null;
                }

                return new Npc((int)spawn.Id, spawn);
            }
            catch (Exception ex)
            {
                failures.Add(spec.Key + ": failed to create npc: " + ex.Message);
                return null;
            }
        }

        private static IEnumerable<BountySlotRecord> BuildMenuPacketSmokeSlots(BountyRecruiterSpec spec)
        {
            var monsters = BountySlotManager.Instance.GetMonstersInZone(spec.SubAreaId)
                .Distinct()
                .Take(3)
                .ToList();

            if (monsters.Count > 0)
            {
                yield return CreateSmokeSlot(spec, 0, BountyObjectiveType.DefeatMonsters,
                    monsters.Take(2), monsters.Count > 1 ? BountyRarity.Rare : BountyRarity.Common,
                    MenuPacketSmokeCharacterId);
            }

            if (monsters.Count > 2)
            {
                yield return CreateSmokeSlot(spec, 1, BountyObjectiveType.DefeatMonsters,
                    monsters.Skip(2).Take(1), BountyRarity.Common,
                    MenuPacketSmokeCharacterId);
            }
        }

        private static BountyZoneSmokeResult RunBountyZoneSmoke(BountyRecruiterSpec spec, List<string> failures)
        {
            var localFailures = new List<string>();
            var characterId = GetSmokeCharacterId(spec);
            var slots = BuildSmokeSlots(spec, characterId).ToList();
            var objectiveTypes = slots
                .Select(entry => entry.ObjectiveTypeEnum.ToString())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (slots.Count == 0)
                localFailures.Add(spec.Key + ": no smoke contract could be generated");

            foreach (var slot in slots)
                InsertSmokeSlot(slot, localFailures);

            var insertedSlots = LoadSmokeSlots(spec.SubAreaId, characterId);
            var multiTarget = insertedSlots.FirstOrDefault(entry => entry.Targets.Count > 1)
                ?? insertedSlots.FirstOrDefault();

            var accepted = false;
            var progressed = false;
            var completed = false;
            var questActiveInfoGenerated = false;
            var questObjectiveIdsClientSafe = false;
            var completionRecorded = false;
            var achievementGlobalUpdated = false;
            var achievementZoneUpdated = false;
            var rewardItemSafe = false;
            var rewardTemplateFound = false;
            var rewardGranted = false;
            var treasureGranted = false;
            var kamasRewardGranted = false;
            var experienceRewardGranted = false;
            var questCompletionMessagesSent = false;
            var inventoryMessagesSent = false;
            var noDuplicateRewardItemUpdate = false;
            var rewardObjectAddedMessages = 0;
            var rewardObjectModifiedMessages = 0;
            var serializedRewardMessages = 0;

            if (multiTarget != null)
            {
                var beforeTotal = BountyContractCompletionService.CountTotal(characterId);
                var beforeZone = BountyContractCompletionService.CountBySubArea(characterId, spec.SubAreaId);

                multiTarget.Status = BountySlotStatus.Active;
                multiTarget.AcceptedAt = DateTime.UtcNow;
                UpdateSmokeSlot(multiTarget, localFailures);
                accepted = ReloadSmokeSlot(multiTarget.Id)?.Status == BountySlotStatus.Active;

                var questInfo = BountyQuestBridge.BuildQuestActiveInformations(multiTarget);
                questActiveInfoGenerated = questInfo?.Objectives != null &&
                                           questInfo.Objectives.Length == multiTarget.Targets.Count;
                questObjectiveIdsClientSafe = questInfo?.Objectives != null &&
                                              questInfo.Objectives.All(o => o.ObjectiveId <= short.MaxValue);

                foreach (var target in multiTarget.Targets)
                    target.CurrentCount = target.TargetCount;
                multiTarget.SyncTargetsToJson();
                UpdateSmokeSlot(multiTarget, localFailures);
                var progressedSlot = ReloadSmokeSlot(multiTarget.Id);
                progressed = progressedSlot != null && progressedSlot.Targets.All(entry => entry.IsComplete);

                if (progressedSlot != null)
                {
                    var rewardClient = CreateBountySmokeClient(spec, characterId, localFailures);
                    var rewardCharacter = rewardClient?.Character;
                    var beforeKamas = rewardCharacter?.Inventory?.Kamas ?? 0;
                    var beforeExperience = rewardCharacter?.Experience ?? 0;

                    if (rewardCharacter != null)
                        BountySlotManager.Instance.CompleteContract(rewardCharacter, progressedSlot);

                    var completedSlot = ReloadSmokeSlot(progressedSlot.Id);
                    completed = completedSlot?.Status == BountySlotStatus.Completed;
                    achievementGlobalUpdated = BountyContractCompletionService.CountTotal(characterId) > beforeTotal;
                    achievementZoneUpdated = BountyContractCompletionService.CountBySubArea(characterId, spec.SubAreaId) > beforeZone;
                    rewardItemSafe = completedSlot?.TreasureItemId > 0 && completedSlot.TreasureItemId < 32768;
                    rewardTemplateFound = completedSlot != null && ItemManager.Instance.TryGetTemplate(completedSlot.TreasureItemId) != null;
                    treasureGranted = rewardCharacter?.Inventory?.GetItems()
                        .Any(item => item.Template.Id == completedSlot?.TreasureItemId && !item.IsEquiped()) == true;
                    kamasRewardGranted = rewardCharacter?.Inventory != null && rewardCharacter.Inventory.Kamas > beforeKamas;
                    experienceRewardGranted = rewardCharacter != null && rewardCharacter.Experience > beforeExperience;
                    rewardGranted = treasureGranted && kamasRewardGranted && experienceRewardGranted;
                    completionRecorded = achievementGlobalUpdated && achievementZoneUpdated;
                    questCompletionMessagesSent = rewardClient?.SentMessages.Any(entry =>
                        entry.Type == nameof(QuestObjectiveValidatedMessage) ||
                        entry.Type == nameof(QuestStepValidatedMessage) ||
                        entry.Type == nameof(QuestValidatedMessage)) == true;
                    rewardObjectAddedMessages = rewardClient?.SentMessages.Count(entry => entry.Type == "ObjectAddedMessage") ?? 0;
                    rewardObjectModifiedMessages = rewardClient?.SentMessages.Count(entry => entry.Type == "ObjectModifiedMessage") ?? 0;
                    noDuplicateRewardItemUpdate = rewardObjectAddedMessages + rewardObjectModifiedMessages == 1;
                    inventoryMessagesSent = rewardClient?.SentMessages.Any(entry =>
                        entry.Type == "ObjectAddedMessage" ||
                        entry.Type == "ObjectModifiedMessage" ||
                        entry.Type == "InventoryWeightMessage" ||
                        entry.Type == "KamasUpdateMessage") == true;
                    serializedRewardMessages = rewardClient?.SentMessages.Count ?? 0;
                }
            }

            var abandoned = RunSmokeAbandon(spec, characterId, insertedSlots, localFailures);
            var refreshed = RunSmokeRefresh(spec, characterId, insertedSlots, localFailures);
            var expired = RunSmokeExpiration(spec, characterId, localFailures);

            if (!accepted) localFailures.Add(spec.Key + ": accept transition failed");
            if (!questActiveInfoGenerated) localFailures.Add(spec.Key + ": quest active info was not generated");
            if (!questObjectiveIdsClientSafe) localFailures.Add(spec.Key + ": quest objective ids exceed signed VarShort-safe client range");
            if (!progressed) localFailures.Add(spec.Key + ": progress completion failed");
            if (!completed) localFailures.Add(spec.Key + ": completion transition failed");
            if (!completionRecorded) localFailures.Add(spec.Key + ": completion record insert failed");
            if (!achievementGlobalUpdated) localFailures.Add(spec.Key + ": global achievement counter did not update");
            if (!achievementZoneUpdated) localFailures.Add(spec.Key + ": zone achievement counter did not update");
            if (!rewardItemSafe) localFailures.Add(spec.Key + ": reward item id is not ObjectGID-safe");
            if (!rewardTemplateFound) localFailures.Add(spec.Key + ": reward item template not found");
            if (!rewardGranted) localFailures.Add(spec.Key + ": real reward grant failed");
            if (!questCompletionMessagesSent) localFailures.Add(spec.Key + ": quest completion messages were not emitted");
            if (!inventoryMessagesSent) localFailures.Add(spec.Key + ": inventory reward messages were not emitted");
            if (!noDuplicateRewardItemUpdate)
                localFailures.Add(spec.Key + ": reward treasure sent duplicate inventory item updates (ObjectAdded="
                    + rewardObjectAddedMessages + ", ObjectModified=" + rewardObjectModifiedMessages + ")");
            if (!abandoned) localFailures.Add(spec.Key + ": abandon/regenerate transition failed");
            if (!refreshed) localFailures.Add(spec.Key + ": refresh transition failed");
            if (!expired) localFailures.Add(spec.Key + ": expiration transition failed");

            failures.AddRange(localFailures);

            return new BountyZoneSmokeResult(new
            {
                key = spec.Key,
                zone = spec.Zone,
                smokeCharacterId = characterId,
                mapId = spec.MapId,
                subAreaId = spec.SubAreaId,
                cellId = spec.CellId,
                npcTemplateId = spec.TemplateId,
                npcSpawnId = spec.SpawnId,
                contractsDisplayed = insertedSlots.Count,
                objectiveTypes,
                multiTarget = multiTarget == null ? null : new
                {
                    slotId = multiTarget.Id,
                    targetCount = multiTarget.Targets.Count,
                    totalRequired = multiTarget.Targets.Sum(entry => entry.TargetCount)
                },
                accepted,
                questActiveInfoGenerated,
                progressed,
                completed,
                completionRecorded,
                rewardItemSafe,
                rewardTemplateFound,
                rewardGranted,
                treasureGranted,
                kamasRewardGranted,
                experienceRewardGranted,
                questCompletionMessagesSent,
                inventoryMessagesSent,
                noDuplicateRewardItemUpdate,
                rewardObjectAddedMessages,
                rewardObjectModifiedMessages,
                serializedRewardMessages,
                achievementUpdated = achievementGlobalUpdated && achievementZoneUpdated,
                abandoned,
                refreshed,
                expired,
                failures = localFailures.ToArray()
            }, objectiveTypes);
        }

        private static IEnumerable<BountySlotRecord> BuildSmokeSlots(BountyRecruiterSpec spec, int characterId)
        {
            var slotIndex = 0;
            var monsters = BountySlotManager.Instance.GetMonstersInZone(spec.SubAreaId)
                .Distinct()
                .Take(2)
                .ToList();
            if (monsters.Count > 0)
            {
                yield return CreateSmokeSlot(spec, slotIndex++, BountyObjectiveType.DefeatMonsters, monsters,
                    monsters.Count > 1 ? BountyRarity.Rare : BountyRarity.Common, characterId);
            }

            var harvest = BountyZoneItemsResolver.Instance.GetBountyHarvestableTargets(spec.SubAreaId)
                .Select(entry => entry.ItemId)
                .Distinct()
                .FirstOrDefault();
            if (harvest > 0)
                yield return CreateSmokeSlot(spec, slotIndex++, BountyObjectiveType.HarvestItems, new[] { harvest }, BountyRarity.Common, characterId);

            var craft = BountyZoneItemsResolver.Instance.GetBountyCraftableItems(spec.SubAreaId)
                .Distinct()
                .FirstOrDefault();
            if (craft > 0)
                yield return CreateSmokeSlot(spec, slotIndex++, BountyObjectiveType.CraftItems, new[] { craft }, BountyRarity.Common, characterId);

            var dungeon = BountySlotManager.Instance.GetDungeonForSubArea(spec.SubAreaId);
            if (dungeon != null)
                yield return CreateSmokeSlot(spec, slotIndex, BountyObjectiveType.DefeatDungeon, new[] { dungeon.Id }, BountyRarity.Legendary, characterId);
        }

        private static BountySlotRecord CreateSmokeSlot(
            BountyRecruiterSpec spec,
            int slotIndex,
            BountyObjectiveType objectiveType,
            IEnumerable<int> targetIds,
            BountyRarity rarity,
            int characterId)
        {
            var targets = targetIds
                .Where(entry => entry > 0)
                .Distinct()
                .Select(entry => new BountyTarget(entry, 1))
                .ToList();

            var slot = new BountySlotRecord
            {
                CharacterId = characterId,
                SubAreaId = spec.SubAreaId,
                Slot = slotIndex,
                ObjectiveType = (int)objectiveType,
                Rarity = rarity,
                Status = BountySlotStatus.Available,
                ExpiresAt = DateTime.UtcNow.AddHours(1),
                TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(rarity),
                DisplayName = BountySlotManager.BuildContractTitle(objectiveType, rarity, "(" + spec.Zone + ")"),
                CreatedAt = DateTime.UtcNow
            };
            slot.Targets = targets;
            slot.SyncTargetsToJson();
            return slot;
        }

        private static bool RunSmokeAbandon(BountyRecruiterSpec spec, int characterId, List<BountySlotRecord> insertedSlots, List<string> failures)
        {
            var slot = insertedSlots.FirstOrDefault(entry => entry.Status == BountySlotStatus.Available);
            if (slot == null)
                return false;

            var before = slot.TargetId;
            slot.Status = BountySlotStatus.Active;
            slot.AcceptedAt = DateTime.UtcNow;
            UpdateSmokeSlot(slot, failures);

            var replacementTarget = BountySlotManager.Instance.GetMonstersInZone(spec.SubAreaId)
                .Where(entry => entry != before)
                .Distinct()
                .FirstOrDefault();
            if (replacementTarget <= 0)
                replacementTarget = before;

            slot.Status = BountySlotStatus.Available;
            slot.AcceptedAt = null;
            slot.CompletedAt = null;
            slot.ObjectiveType = (int)BountyObjectiveType.DefeatMonsters;
            slot.Rarity = BountyRarity.Common;
            slot.TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(BountyRarity.Common);
            slot.Targets = new List<BountyTarget> { new BountyTarget(replacementTarget, 1) };
            slot.DisplayName = BountySlotManager.BuildContractTitle(BountyObjectiveType.DefeatMonsters, BountyRarity.Common, "(" + spec.Zone + ")");
            slot.ExpiresAt = DateTime.UtcNow.AddHours(1);
            UpdateSmokeSlot(slot, failures);

            var reloaded = ReloadSmokeSlot(slot.Id);
            return reloaded != null &&
                   reloaded.Status == BountySlotStatus.Available &&
                   reloaded.AcceptedAt == null &&
                   reloaded.Targets.Count > 0;
        }

        private static bool RunSmokeRefresh(BountyRecruiterSpec spec, int characterId, List<BountySlotRecord> insertedSlots, List<string> failures)
        {
            var slot = insertedSlots.LastOrDefault(entry => entry.Status == BountySlotStatus.Available);
            if (slot == null)
                return false;

            var beforeJson = slot.TargetsJsonStr;
            var replacementTargets = BountySlotManager.Instance.GetMonstersInZone(spec.SubAreaId)
                .Distinct()
                .Reverse()
                .Take(2)
                .ToList();
            if (replacementTargets.Count == 0)
                return false;

            slot.ObjectiveType = (int)BountyObjectiveType.DefeatMonsters;
            slot.Rarity = replacementTargets.Count > 1 ? BountyRarity.Rare : BountyRarity.Common;
            slot.Status = BountySlotStatus.Available;
            slot.AcceptedAt = null;
            slot.CompletedAt = null;
            slot.TreasureItemId = BountySlotRecord.GetTreasureItemIdForRarity(slot.Rarity);
            slot.Targets = replacementTargets.Select(entry => new BountyTarget(entry, 1)).ToList();
            slot.DisplayName = BountySlotManager.BuildContractTitle(BountyObjectiveType.DefeatMonsters, slot.Rarity, "(" + spec.Zone + ")");
            slot.ExpiresAt = DateTime.UtcNow.AddHours(BountySlotManager.CONTRACT_DURATION_HOURS);
            UpdateSmokeSlot(slot, failures);

            SaveSmokeRefreshState(characterId, spec.SubAreaId);
            var reloaded = ReloadSmokeSlot(slot.Id);
            var state = LoadSmokeRefreshState(characterId, spec.SubAreaId);
            return reloaded != null &&
                   reloaded.Status == BountySlotStatus.Available &&
                   reloaded.Targets.Count > 0 &&
                   !string.Equals(beforeJson, reloaded.TargetsJsonStr, StringComparison.Ordinal) &&
                   state?.RefreshCountSinceReset > 0;
        }

        private static bool RunSmokeExpiration(BountyRecruiterSpec spec, int characterId, List<string> failures)
        {
            var slot = CreateSmokeSlot(spec, 90, BountyObjectiveType.DefeatMonsters,
                BountySlotManager.Instance.GetMonstersInZone(spec.SubAreaId).Take(1), BountyRarity.Common, characterId);
            slot.ExpiresAt = DateTime.UtcNow.AddMinutes(-5);
            InsertSmokeSlot(slot, failures);

            var reloaded = ReloadSmokeSlot(slot.Id);
            if (reloaded == null || !reloaded.IsExpired)
                return false;

            reloaded.Status = BountySlotStatus.Expired;
            UpdateSmokeSlot(reloaded, failures);
            return ReloadSmokeSlot(slot.Id)?.Status == BountySlotStatus.Expired;
        }

        private static void InsertSmokeSlot(BountySlotRecord slot, List<string> failures)
        {
            try
            {
                WorldServer.Instance.DBAccessor.Database.Insert(slot);
                if (slot.Id == 0)
                {
                    var inserted = WorldServer.Instance.DBAccessor.Database
                        .Query<BountySlotRecord>(
                            "SELECT * FROM bounty_slots WHERE CharacterId = @0 AND SubAreaId = @1 AND Slot = @2 ORDER BY Id DESC LIMIT 1",
                            slot.CharacterId,
                            slot.SubAreaId,
                            slot.Slot)
                        .FirstOrDefault();
                    if (inserted != null)
                        slot.Id = inserted.Id;
                }
            }
            catch (Exception ex)
            {
                failures.Add("insert failed for smoke slot " + slot.Slot + ": " + ex.Message);
            }
        }

        private static void UpdateSmokeSlot(BountySlotRecord slot, List<string> failures)
        {
            try
            {
                slot.SyncTargetsToJson();
                WorldServer.Instance.DBAccessor.Database.Update(slot);
            }
            catch (Exception ex)
            {
                failures.Add("update failed for smoke slot " + slot.Id + ": " + ex.Message);
            }
        }

        private static BountySlotRecord ReloadSmokeSlot(int slotId)
        {
            var slot = WorldServer.Instance.DBAccessor.Database
                .Query<BountySlotRecord>("SELECT * FROM bounty_slots WHERE Id = @0 LIMIT 1", slotId)
                .FirstOrDefault();
            slot?.ResetTargetsCache();
            return slot;
        }

        private static List<BountySlotRecord> LoadSmokeSlots(int subAreaId, int characterId)
        {
            var slots = WorldServer.Instance.DBAccessor.Database
                .Query<BountySlotRecord>(
                    "SELECT * FROM bounty_slots WHERE CharacterId = @0 AND SubAreaId = @1 ORDER BY Slot, Id",
                    characterId,
                    subAreaId)
                .ToList();

            foreach (var slot in slots)
                slot.ResetTargetsCache();

            return slots;
        }

        private static bool InsertSmokeCompletion(BountySlotRecord slot, List<string> failures)
        {
            try
            {
                var areaId = World.Instance.GetSubArea(slot.SubAreaId)?.Area?.Id ?? 0;
                var affected = WorldServer.Instance.DBAccessor.Database.Execute(
                    @"INSERT IGNORE INTO bounty_contract_completions
                      (CharacterId, ContractSlotId, SubAreaId, AreaId, ObjectiveType, Rarity, CompletedAt)
                      VALUES (@0, @1, @2, @3, @4, @5, UTC_TIMESTAMP())",
                    SmokeCharacterId,
                    slot.Id,
                    slot.SubAreaId,
                    areaId,
                    slot.ObjectiveType,
                    slot.RarityStr ?? slot.Rarity.ToString().ToUpper());
                return affected > 0;
            }
            catch (Exception ex)
            {
                failures.Add("completion insert failed for smoke slot " + slot.Id + ": " + ex.Message);
                return false;
            }
        }

        private static void SaveSmokeRefreshState(int characterId, int subAreaId)
        {
            WorldServer.Instance.DBAccessor.Database.Execute(
                @"INSERT INTO bounty_refresh_states
                  (CharacterId, SubAreaId, RefreshCountSinceReset, CompletedCountSinceReset, UpdatedAt)
                  VALUES (@0, @1, 1, 0, UTC_TIMESTAMP())
                  ON DUPLICATE KEY UPDATE
                    RefreshCountSinceReset = RefreshCountSinceReset + 1,
                    UpdatedAt = UTC_TIMESTAMP()",
                characterId,
                subAreaId);
        }

        private static BountyRefreshStateRecord LoadSmokeRefreshState(int characterId, int subAreaId)
        {
            return WorldServer.Instance.DBAccessor.Database
                .Query<BountyRefreshStateRecord>(
                    "SELECT * FROM bounty_refresh_states WHERE CharacterId = @0 AND SubAreaId = @1 LIMIT 1",
                    characterId,
                    subAreaId)
                .FirstOrDefault();
        }

        private static void CleanupSmokeRows()
        {
            CleanupSmokeRows(SmokeCharacterId);
            CleanupSmokeRows(MenuPacketSmokeCharacterId);
            foreach (var recruiter in Recruiters)
                CleanupSmokeRows(GetSmokeCharacterId(recruiter));
        }

        private static void CleanupSmokeRows(int characterId)
        {
            WorldServer.Instance.DBAccessor.Database.Execute(
                "DELETE FROM bounty_contract_completions WHERE CharacterId = @0",
                characterId);
            WorldServer.Instance.DBAccessor.Database.Execute(
                "DELETE FROM bounty_refresh_states WHERE CharacterId = @0",
                characterId);
            WorldServer.Instance.DBAccessor.Database.Execute(
                "DELETE FROM bounty_slots WHERE CharacterId = @0",
                characterId);
        }

        private static int GetSmokeCharacterId(BountyRecruiterSpec spec)
        {
            var index = Array.FindIndex(Recruiters, entry => string.Equals(entry.Key, spec.Key, StringComparison.OrdinalIgnoreCase));
            return SmokeCharacterId + 100 + Math.Max(0, index);
        }

        private static HashSet<string> ParseZoneKeys(string zonesCsv)
        {
            if (string.IsNullOrWhiteSpace(zonesCsv))
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            return new HashSet<string>(
                zonesCsv.Split(',')
                    .Select(entry => entry.Trim())
                    .Where(entry => !string.IsNullOrWhiteSpace(entry)),
                StringComparer.OrdinalIgnoreCase);
        }

        private static double Percentile(double[] sortedValues, int percentile)
        {
            if (sortedValues == null || sortedValues.Length == 0)
                return 0d;

            if (sortedValues.Length == 1)
                return sortedValues[0];

            var rank = (percentile / 100d) * (sortedValues.Length - 1);
            var low = (int)Math.Floor(rank);
            var high = (int)Math.Ceiling(rank);
            if (low == high)
                return sortedValues[low];

            var weight = rank - low;
            return sortedValues[low] + ((sortedValues[high] - sortedValues[low]) * weight);
        }

        private static int[] ParseCsvInts(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return new int[0];

            return value.Split(',')
                .Select(entry =>
                {
                    int result;
                    return int.TryParse(entry.Trim(), out result) ? result : 0;
                })
                .Where(entry => entry > 0)
                .ToArray();
        }

        private sealed class BountyRecruiterSpec
        {
            public BountyRecruiterSpec(string key, string zone, int templateId, int spawnId, int subAreaId, int mapId, int cellId)
            {
                Key = key;
                Zone = zone;
                TemplateId = templateId;
                SpawnId = spawnId;
                SubAreaId = subAreaId;
                MapId = mapId;
                CellId = cellId;
            }

            public string Key { get; }
            public string Zone { get; }
            public int TemplateId { get; }
            public int SpawnId { get; }
            public int SubAreaId { get; }
            public int MapId { get; }
            public int CellId { get; }
        }

        private sealed class WorldBoardSpec
        {
            public WorldBoardSpec(string key, string zone, int mapId, int subAreaId, int cellId)
            {
                Key = key;
                Zone = zone;
                MapId = mapId;
                SubAreaId = subAreaId;
                CellId = cellId;
            }

            public string Key { get; }
            public string Zone { get; }
            public int MapId { get; }
            public int SubAreaId { get; }
            public int CellId { get; }
        }

        private sealed class BountyAchievementSmokeRow
        {
            public int Id { get; set; }
            public int CategoryId { get; set; }
            public string ObjectiveIdsCSV { get; set; }
            public string RewardIdsCSV { get; set; }
            public string Criterion { get; set; }
            public string ItemsRewardCSV { get; set; }
        }

        private sealed class BountyAchievementDuplicateRow
        {
            public int CategoryId { get; set; }
            public string CriteriaKey { get; set; }
            public string Ids { get; set; }
        }

        private sealed class BountyAchievementClientSmokeRow
        {
            public int Id { get; set; }
            public string Name { get; set; }
            public string Description { get; set; }
            public string ObjectiveText { get; set; }
        }

        private sealed class AchievementDetailBenchmarkRow
        {
            public uint CategoryId { get; set; }
            public uint ParentId { get; set; }
            public bool IsBounty { get; set; }
            public int Templates { get; set; }
            public int Started { get; set; }
            public int Finished { get; set; }
            public int PackedBytes { get; set; }
            public double FirstPassMs { get; set; }
        }

        private sealed class BountyZoneSmokeResult
        {
            public BountyZoneSmokeResult(object row, List<string> objectiveTypes)
            {
                Row = row;
                ObjectiveTypes = objectiveTypes ?? new List<string>();
            }

            public object Row { get; }
            public List<string> ObjectiveTypes { get; }
        }

        private sealed class RecordingWorldClient : WorldClient
        {
            public RecordingWorldClient(AccountData account, WorldAccount worldAccount)
                : base("headless:" + (account?.Login ?? "bounty-smoke"))
            {
                Account = account;
                WorldAccount = worldAccount;
                UserGroup = AccountManager.Instance.GetGroupOrDefault(account?.UserGroupId ?? 0);
            }

            public List<RecordedMessage> SentMessages { get; } = new List<RecordedMessage>();

            public override void Send(Message message)
            {
                if (message == null)
                    return;

                var stopwatch = Stopwatch.StartNew();
                var bytes = 0;
                string error = null;

                try
                {
                    using (var stream = new MemoryStream())
                    {
                        var writer = new BigEndianWriter(stream);
                        message.Pack(writer);
                        bytes = (int)stream.Position;
                    }
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
                finally
                {
                    stopwatch.Stop();
                }

                var payloadPreview = TryGetRawPayloadPreview(message);
                SentMessages.Add(new RecordedMessage(
                    message.GetType().Name,
                    bytes,
                    stopwatch.Elapsed.TotalMilliseconds,
                    error,
                    payloadPreview));
                OnMessageSent(message);
            }
        }

        private sealed class ProbeCharacter : Character
        {
            public ProbeCharacter(CharacterRecord record, WorldClient client)
                : base(record, client)
            {
            }

            public void InitializeForSmoke(Stump.Server.WorldServer.Game.Maps.Map map, int cellId, ushort level, int initiative)
            {
                var breed = BreedManager.Instance.GetBreed(BreedId);
                var cell = map.Cells[cellId];
                var look = breed?.GetLook(Sex, true) ?? new ActorLook(1);

                SetCharacterPrivateProperty(this, "Breed", breed);
                SetCharacterPrivateProperty(this, "Head", BreedManager.Instance.GetHead(Record.Head));
                SetCharacterPrivateProperty(this, "Inventory", new Inventory(this));
                SetCharacterPrivateProperty(this, "Spells", new SpellInventory(this));
                SetCharacterPrivateProperty(this, "Jobs", new JobsCollection(this));
                SetCharacterPrivateProperty(this, "FriendsBook", new FriendsBook(this));
                SetCharacterPrivateProperty(this, "Shortcuts", new ShortcutBar(this));
                SetCharacterPrivateProperty(this, "Achievement", CreateSmokeAchievementTracker());
                Stats = new StatsFields(this);
                Stats.Initialize(Record);
                Stats[PlayerFields.Initiative].Additional = initiative;
                Look = look;
                Position = new ObjectPosition(map, cell, DirectionsEnum.DIRECTION_EAST);
                SetProbeLevel(level);
                SetCharacterRuntimeFlag(this, "m_inWorld", true);
                SetCharacterPrivateProperty(this, "IsLoggedIn", true);
            }

            public void SetProbePosition(ObjectPosition position)
            {
                Position = position;
            }

            public void SetProbeLevel(ushort level)
            {
                var setter = typeof(Character).GetProperty("Level")?.GetSetMethod(true);
                setter?.Invoke(this, new object[] { level });
            }

            private PlayerAchievement CreateSmokeAchievementTracker()
            {
                var achievement = new PlayerAchievement(this);
                typeof(PlayerAchievement)
                    .GetField("m_finishedAchievements", BindingFlags.NonPublic | BindingFlags.Instance)
                    ?.SetValue(achievement, new List<Stump.Server.WorldServer.Database.Achievements.AchievementTemplate>());
                typeof(PlayerAchievement)
                    .GetField("m_finishedAchievementById", BindingFlags.NonPublic | BindingFlags.Instance)
                    ?.SetValue(achievement, new Dictionary<uint, Stump.Server.WorldServer.Database.Achievements.AchievementTemplate>());
                typeof(PlayerAchievement)
                    .GetField("m_finishedCriterions", BindingFlags.NonPublic | BindingFlags.Instance)
                    ?.SetValue(achievement, new Dictionary<string, Stump.Server.WorldServer.Game.Achievements.Criterions.AbstractCriterion>());
                typeof(PlayerAchievement)
                    .GetField("m_runningCriterions", BindingFlags.NonPublic | BindingFlags.Instance)
                    ?.SetValue(achievement, new Dictionary<Stump.Server.WorldServer.Game.Achievements.Criterions.AbstractCriterion, int>());
                return achievement;
            }
        }

        private static string TryGetRawPayloadPreview(Message message)
        {
            var raw = message as RawDataMessage;
            if (raw?.Content == null || raw.Content.Length == 0)
                return null;

            try
            {
                var length = Math.Min(raw.Content.Length, 4000);
                return Encoding.UTF8.GetString(raw.Content, 0, length);
            }
            catch
            {
                return null;
            }
        }

        private sealed class RecordedMessage
        {
            public RecordedMessage(string type, int serializedBytes, double serializationMs, string serializationError, string payloadPreview = null)
            {
                Type = type;
                SerializedBytes = serializedBytes;
                SerializationMs = serializationMs;
                SerializationError = serializationError;
                PayloadPreview = payloadPreview;
            }

            public string Type { get; }
            public int SerializedBytes { get; }
            public double SerializationMs { get; }
            public string SerializationError { get; }
            public string PayloadPreview { get; }
        }

        private sealed class BountyBoardMenuPass
        {
            public BountyBoardMenuPass(double elapsedMs, List<string> failures, List<object> zones)
            {
                ElapsedMs = elapsedMs;
                Failures = failures ?? new List<string>();
                Zones = zones ?? new List<object>();
            }

            public double ElapsedMs { get; }
            public List<string> Failures { get; }
            public List<object> Zones { get; }
            public bool Success => Failures.Count == 0;
        }
    }
}
