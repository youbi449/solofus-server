using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stump.DofusProtocol.D2oClasses;
using Stump.DofusProtocol.D2oClasses.Tools.D2o;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Spells;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public enum ClientServerSpellDiffKind
    {
        ExactMatch,
        ExpectedServerEffectFix,
        ExpectedCustomHandlerOverride,
        UnexplainedDrift,
        ClientDataMissing,
        ServerDataMissing
    }

    public sealed class ClientServerSpellContractDiffReport
    {
        public string Status { get; set; }
        public string ClientSpellLevelsPath { get; set; }
        public int ComparedLevelCount { get; set; }
        public int ExactMatchCount { get; set; }
        public int ExpectedServerEffectFixCount { get; set; }
        public int ExpectedCustomHandlerOverrideCount { get; set; }
        public int UnexplainedDriftCount { get; set; }
        public int MissingClientLevelCount { get; set; }
        public int MissingServerLevelCount { get; set; }
        public List<string> BlockingIssues { get; } = new List<string>();
        public List<ClientServerSpellLevelDiff> Levels { get; } = new List<ClientServerSpellLevelDiff>();
    }

    public sealed class ClientServerSpellLevelDiff
    {
        public int SpellId { get; set; }
        public int SpellLevel { get; set; }
        public uint SpellLevelRowId { get; set; }
        public string SpellName { get; set; }
        public string Classification { get; set; }
        public bool HasCustomCastHandler { get; set; }
        public List<ClientServerSpellFieldDiff> Differences { get; } = new List<ClientServerSpellFieldDiff>();
    }

    public sealed class ClientServerSpellFieldDiff
    {
        public string Field { get; set; }
        public string ClientValue { get; set; }
        public string ServerValue { get; set; }
        public string Classification { get; set; }
    }

    public sealed class ClientServerSpellContractDiff
    {
        private const string DefaultSpellLevelsPath = @"Tools\d2o_extractor\input\SpellLevels.d2o";

        public static string ResolveDefaultSpellLevelsPath()
        {
            return ResolveSpellLevelsPath(DefaultSpellLevelsPath);
        }

        public ClientServerSpellContractDiffReport BuildReport(string spellLevelsPath = null)
        {
            var path = ResolveSpellLevelsPath(string.IsNullOrWhiteSpace(spellLevelsPath) ? DefaultSpellLevelsPath : spellLevelsPath);
            if (!File.Exists(path))
            {
                var report = new ClientServerSpellContractDiffReport
                {
                    ClientSpellLevelsPath = path,
                    Status = "blocked"
                };
                report.BlockingIssues.Add("Missing client D2O file: " + path);
                return report;
            }

            var clientLevels = LoadClientSpellLevels(path);
            return BuildReportFromClientLevels(clientLevels.Values, path);
        }

        public ClientServerSpellContractDiffReport BuildReportFromClientLevels(
            IEnumerable<SpellLevel> clientLevels,
            string spellLevelsPath = "<in-memory>")
        {
            var report = new ClientServerSpellContractDiffReport
            {
                ClientSpellLevelsPath = spellLevelsPath
            };

            var clientLevelsById = (clientLevels ?? Enumerable.Empty<SpellLevel>())
                .Where(level => level != null)
                .GroupBy(level => (int)level.id)
                .ToDictionary(group => group.Key, group => group.First());
            var registry = new AdventurerSpellInventoryBuilder().BuildRegistry();
            var adventurerSpellIds = new HashSet<uint>(registry.Spells.Select(spell => (uint)spell.SpellId));
            var spellNamesById = registry.Spells
                .GroupBy(spell => spell.SpellId)
                .ToDictionary(group => group.Key, group => group.First().SpellName);
            var serverLevelRowIds = new HashSet<uint>();

            foreach (var spell in registry.Spells.OrderBy(spell => spell.SpellId))
            {
                foreach (var serverLevel in spell.Levels.OrderBy(level => level.SpellLevel))
                {
                    serverLevelRowIds.Add(serverLevel.SpellLevelRowId);
                    var levelDiff = new ClientServerSpellLevelDiff
                    {
                        SpellId = serverLevel.SpellId,
                        SpellLevel = serverLevel.SpellLevel,
                        SpellLevelRowId = serverLevel.SpellLevelRowId,
                        SpellName = serverLevel.SpellName,
                        HasCustomCastHandler = spell.HasCustomCastHandler
                    };

                    SpellLevel clientLevel;
                    if (!clientLevelsById.TryGetValue((int)serverLevel.SpellLevelRowId, out clientLevel))
                    {
                        AddDiff(levelDiff, "level", "<missing>", "present", ClientServerSpellDiffKind.ClientDataMissing);
                        levelDiff.Classification = Classify(levelDiff.Differences).ToString();
                        report.Levels.Add(levelDiff);
                        continue;
                    }

                    CompareConstraints(levelDiff, clientLevel, serverLevel);
                    CompareEffects(levelDiff, "normalEffects", clientLevel.effects, serverLevel.NormalEffects, spell.HasCustomCastHandler);
                    CompareEffects(levelDiff, "criticalEffects", clientLevel.criticalEffect, serverLevel.CriticalEffects, spell.HasCustomCastHandler);

                    if (levelDiff.Differences.Count == 0)
                        levelDiff.Classification = ClientServerSpellDiffKind.ExactMatch.ToString();
                    else
                        levelDiff.Classification = Classify(levelDiff.Differences).ToString();

                    report.Levels.Add(levelDiff);
                }
            }

            AddMissingServerLevels(report, clientLevelsById.Values, adventurerSpellIds, spellNamesById, serverLevelRowIds);
            FinalizeReport(report);
            return report;
        }

        private static string ResolveSpellLevelsPath(string spellLevelsPath)
        {
            if (Path.IsPathRooted(spellLevelsPath))
                return Path.GetFullPath(spellLevelsPath);

            var directPath = Path.GetFullPath(spellLevelsPath);
            if (File.Exists(directPath))
                return directPath;

            var currentDirectoryMatch = FindUpward(Directory.GetCurrentDirectory(), spellLevelsPath);
            if (currentDirectoryMatch != null)
                return currentDirectoryMatch;

            var baseDirectoryMatch = FindUpward(AppDomain.CurrentDomain.BaseDirectory, spellLevelsPath);
            return baseDirectoryMatch ?? directPath;
        }

        private static string FindUpward(string startDirectory, string relativePath)
        {
            var directory = new DirectoryInfo(startDirectory);
            while (directory != null)
            {
                var candidate = Path.GetFullPath(Path.Combine(directory.FullName, relativePath));
                if (File.Exists(candidate))
                    return candidate;

                directory = directory.Parent;
            }

            return null;
        }

        private static Dictionary<int, SpellLevel> LoadClientSpellLevels(string path)
        {
            var reader = new D2OReader(path);
            try
            {
                return reader.ReadObjects<SpellLevel>(false);
            }
            finally
            {
                reader.Close();
            }
        }

        private static void AddMissingServerLevels(
            ClientServerSpellContractDiffReport report,
            IEnumerable<SpellLevel> clientLevels,
            HashSet<uint> adventurerSpellIds,
            IDictionary<int, string> spellNamesById,
            HashSet<uint> serverLevelRowIds)
        {
            foreach (var clientLevel in (clientLevels ?? Enumerable.Empty<SpellLevel>())
                .Where(level => level != null
                    && adventurerSpellIds.Contains(level.spellId)
                    && !serverLevelRowIds.Contains(level.id))
                .OrderBy(level => level.spellId)
                .ThenBy(level => level.grade)
                .ThenBy(level => level.id))
            {
                string spellName;
                spellNamesById.TryGetValue((int)clientLevel.spellId, out spellName);

                var levelDiff = new ClientServerSpellLevelDiff
                {
                    SpellId = (int)clientLevel.spellId,
                    SpellLevel = (int)clientLevel.grade,
                    SpellLevelRowId = clientLevel.id,
                    SpellName = spellName ?? "<client-only>",
                    HasCustomCastHandler = false
                };
                AddDiff(levelDiff, "level", "present", "<missing>", ClientServerSpellDiffKind.ServerDataMissing);
                levelDiff.Classification = Classify(levelDiff.Differences).ToString();
                report.Levels.Add(levelDiff);
            }
        }

        private static void CompareConstraints(ClientServerSpellLevelDiff diff, SpellLevel client, SpellLevelMechanicalContract server)
        {
            Compare(diff, "apCost", client.apCost, server.Constraints.ApCost);
            Compare(diff, "minRange", client.minRange, server.Constraints.MinRange);
            Compare(diff, "range", client.range, server.Constraints.MaxRange);
            Compare(diff, "castTestLos", client.castTestLos, server.Constraints.LineOfSight);
            Compare(diff, "castInLine", client.castInLine, server.Constraints.CastInLine);
            Compare(diff, "castInDiagonal", client.castInDiagonal, server.Constraints.CastInDiagonal);
            Compare(diff, "rangeCanBeBoosted", client.rangeCanBeBoosted, server.Constraints.RangeCanBeBoosted);
            Compare(diff, "needFreeCell", client.needFreeCell, server.Constraints.NeedFreeCell);
            Compare(diff, "needTakenCell", client.needTakenCell, server.Constraints.NeedTakenCell);
            Compare(diff, "needVisibleEntity", client.needVisibleEntity, server.Constraints.NeedVisibleEntity);
            Compare(diff, "needCellWithoutPortal", client.needCellWithoutPortal, server.Constraints.NeedCellWithoutPortal);
            Compare(diff, "portalProjectionForbidden", client.portalProjectionForbidden, server.Constraints.PortalProjectionForbidden);
            Compare(diff, "needFreeTrapCell", client.needFreeTrapCell, server.Constraints.NeedFreeTrapCell);
            Compare(diff, "maxCastPerTurn", client.maxCastPerTurn, server.Constraints.MaxCastPerTurn);
            Compare(diff, "maxCastPerTarget", client.maxCastPerTarget, server.Constraints.MaxCastPerTarget);
            Compare(diff, "initialCooldown", client.initialCooldown, server.Constraints.InitialCooldown);
            Compare(diff, "globalCooldown", client.globalCooldown, server.Constraints.GlobalCooldown);
            Compare(diff, "minCastInterval", client.minCastInterval, server.Constraints.MinCastInterval);
            CompareStateCriterion(diff, client.statesCriterion, server.Constraints.StatesCriterion);
            Compare(diff, "statesRequired", JoinInts(client.statesRequired), JoinInts(server.Constraints.StatesRequired));
            Compare(diff, "statesAuthorized", JoinInts(client.statesAuthorized), JoinInts(server.Constraints.StatesAuthorized));
            Compare(diff, "statesForbidden", JoinInts(client.statesForbidden), JoinInts(server.Constraints.StatesForbidden));
        }

        private static void CompareEffects(
            ClientServerSpellLevelDiff diff,
            string field,
            IEnumerable<EffectInstanceDice> clientEffects,
            IEnumerable<SpellEffectContract> serverEffects,
            bool hasCustomHandler)
        {
            var clientSignature = BuildClientEffectSignature(clientEffects);
            var serverSignature = BuildServerEffectSignature(serverEffects);
            if (clientSignature == serverSignature)
                return;

            AddDiff(
                diff,
                field,
                clientSignature,
                serverSignature,
                hasCustomHandler
                    ? ClientServerSpellDiffKind.ExpectedCustomHandlerOverride
                    : ClientServerSpellDiffKind.ExpectedServerEffectFix);
        }

        private static string BuildClientEffectSignature(IEnumerable<EffectInstanceDice> effects)
        {
            return string.Join(";", (effects ?? Enumerable.Empty<EffectInstanceDice>())
                .Select(BuildClientEffectEntry)
                .OrderBy(entry => entry));
        }

        private static string BuildClientEffectEntry(EffectInstanceDice effect)
        {
            var zone = ParseRawZone(effect.rawZone);
            return string.Join("|", new[]
                {
                    effect.effectId.ToString(),
                    effect.diceNum.ToString(),
                    effect.diceSide.ToString(),
                    effect.value.ToString(),
                    effect.duration.ToString(),
                    effect.delay.ToString(),
                    effect.random.ToString(),
                    effect.group.ToString(),
                    effect.trigger.ToString(),
                    effect.triggers ?? string.Empty,
                    effect.dispellable.ToString(),
                    effect.forClientOnly.ToString(),
                    effect.effectElement.ToString(),
                    effect.targetMask ?? string.Empty,
                    zone.Shape,
                    zone.Size.ToString(),
                    zone.MinSize.ToString(),
                    zone.EfficiencyPercent.ToString(),
                    zone.MaxEfficiency.ToString()
                });
        }

        private static string BuildServerEffectSignature(IEnumerable<SpellEffectContract> effects)
        {
            return string.Join(";", (effects ?? Enumerable.Empty<SpellEffectContract>())
                .Select(BuildServerEffectEntry)
                .OrderBy(entry => entry));
        }

        private static string BuildServerEffectEntry(SpellEffectContract effect)
        {
            return string.Join("|", new[]
                {
                    effect.RawEffectId.ToString(),
                    effect.DiceNum.ToString(),
                    effect.DiceFace.ToString(),
                    effect.Value.ToString(),
                    effect.Duration.ToString(),
                    effect.Delay.ToString(),
                    effect.Random.ToString(),
                    effect.Group.ToString(),
                    effect.Trigger.ToString(),
                    effect.Triggers ?? string.Empty,
                    effect.Dispellable.ToString(),
                    effect.ForClientOnly.ToString(),
                    effect.EffectElement.ToString(),
                    effect.TargetMask ?? string.Empty,
                    effect.ZoneShape ?? string.Empty,
                    effect.ZoneSize.ToString(),
                    effect.ZoneMinSize.ToString(),
                    effect.ZoneEfficiencyPercent.ToString(),
                    effect.ZoneMaxEfficiency.ToString()
                });
        }

        private static void Compare<T>(ClientServerSpellLevelDiff diff, string field, T client, T server)
        {
            var clientValue = Convert.ToString(client);
            var serverValue = Convert.ToString(server);
            if (clientValue == serverValue)
                return;

            AddDiff(diff, field, clientValue, serverValue, ClientServerSpellDiffKind.UnexplainedDrift);
        }

        private static void CompareStateCriterion(ClientServerSpellLevelDiff diff, string client, string server)
        {
            var clientValue = NormalizeStateCriterion(client);
            var serverValue = NormalizeStateCriterion(server);
            if (clientValue == serverValue)
                return;

            AddDiff(diff, "statesCriterion", clientValue, serverValue, ClientServerSpellDiffKind.UnexplainedDrift);
        }

        private static string NormalizeStateCriterion(string value)
        {
            var normalized = (value ?? string.Empty).Trim();
            return string.Equals(normalized, "null", StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : normalized;
        }

        private static void AddDiff(
            ClientServerSpellLevelDiff diff,
            string field,
            string client,
            string server,
            ClientServerSpellDiffKind kind)
        {
            diff.Differences.Add(new ClientServerSpellFieldDiff
            {
                Field = field,
                ClientValue = client ?? string.Empty,
                ServerValue = server ?? string.Empty,
                Classification = kind.ToString()
            });
        }

        private static ClientServerSpellDiffKind Classify(IEnumerable<ClientServerSpellFieldDiff> diffs)
        {
            var kinds = diffs.Select(diff => diff.Classification).Distinct().ToList();
            if (kinds.Contains(ClientServerSpellDiffKind.UnexplainedDrift.ToString()))
                return ClientServerSpellDiffKind.UnexplainedDrift;
            if (kinds.Contains(ClientServerSpellDiffKind.ClientDataMissing.ToString()))
                return ClientServerSpellDiffKind.ClientDataMissing;
            if (kinds.Contains(ClientServerSpellDiffKind.ServerDataMissing.ToString()))
                return ClientServerSpellDiffKind.ServerDataMissing;
            if (kinds.Contains(ClientServerSpellDiffKind.ExpectedCustomHandlerOverride.ToString()))
                return ClientServerSpellDiffKind.ExpectedCustomHandlerOverride;
            if (kinds.Contains(ClientServerSpellDiffKind.ExpectedServerEffectFix.ToString()))
                return ClientServerSpellDiffKind.ExpectedServerEffectFix;

            return ClientServerSpellDiffKind.ExactMatch;
        }

        private static void FinalizeReport(ClientServerSpellContractDiffReport report)
        {
            report.ComparedLevelCount = report.Levels.Count;
            report.ExactMatchCount = Count(report, ClientServerSpellDiffKind.ExactMatch);
            report.ExpectedServerEffectFixCount = Count(report, ClientServerSpellDiffKind.ExpectedServerEffectFix);
            report.ExpectedCustomHandlerOverrideCount = Count(report, ClientServerSpellDiffKind.ExpectedCustomHandlerOverride);
            report.UnexplainedDriftCount = Count(report, ClientServerSpellDiffKind.UnexplainedDrift);
            report.MissingClientLevelCount = Count(report, ClientServerSpellDiffKind.ClientDataMissing);
            report.MissingServerLevelCount = Count(report, ClientServerSpellDiffKind.ServerDataMissing);
            report.Status = report.UnexplainedDriftCount == 0
                && report.MissingClientLevelCount == 0
                && report.MissingServerLevelCount == 0
                    ? "pass"
                    : "fail";
        }

        private static int Count(ClientServerSpellContractDiffReport report, ClientServerSpellDiffKind kind)
        {
            return report.Levels.Count(level => level.Classification == kind.ToString());
        }

        private static string JoinInts(IEnumerable<int> values)
        {
            return string.Join(",", (values ?? Enumerable.Empty<int>()).OrderBy(value => value));
        }

        private static ParsedZone ParseRawZone(string rawZone)
        {
            if (string.IsNullOrEmpty(rawZone))
                return new ParsedZone("0", 0, 0, 0, 0);

            var shape = (SpellShapeEnum)rawZone[0];
            byte size = 0;
            byte minSize = 0;
            int zoneEfficiency = 0;
            int zoneMaxEfficiency = 0;
            var data = rawZone
                .Remove(0, 1)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var hasMinSize = shape == SpellShapeEnum.C ||
                shape == SpellShapeEnum.X ||
                shape == SpellShapeEnum.Q ||
                shape == SpellShapeEnum.R ||
                shape == SpellShapeEnum.plus ||
                shape == SpellShapeEnum.sharp;

            if (data.Length >= 4)
            {
                size = byte.Parse(data[0]);
                minSize = byte.Parse(data[1]);
                zoneEfficiency = byte.Parse(data[2]);
                zoneMaxEfficiency = byte.Parse(data[3]);
            }
            else
            {
                if (data.Length >= 1)
                    size = byte.Parse(data[0]);

                if (data.Length >= 2)
                {
                    if (hasMinSize)
                        minSize = byte.Parse(data[1]);
                    else
                        zoneEfficiency = byte.Parse(data[1]);
                }

                if (data.Length >= 3)
                {
                    if (hasMinSize)
                        zoneEfficiency = byte.Parse(data[2]);
                    else
                        zoneMaxEfficiency = byte.Parse(data[2]);
                }
            }

            return new ParsedZone(shape.ToString(), size, minSize, zoneEfficiency, zoneMaxEfficiency);
        }

        private sealed class ParsedZone
        {
            public ParsedZone(string shape, byte size, byte minSize, int efficiencyPercent, int maxEfficiency)
            {
                Shape = shape;
                Size = size;
                MinSize = minSize;
                EfficiencyPercent = efficiencyPercent;
                MaxEfficiency = maxEfficiency;
            }

            public string Shape { get; private set; }
            public byte Size { get; private set; }
            public byte MinSize { get; private set; }
            public int EfficiencyPercent { get; private set; }
            public int MaxEfficiency { get; private set; }
        }
    }
}
