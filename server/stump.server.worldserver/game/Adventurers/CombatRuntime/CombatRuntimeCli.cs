using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stump.Core.IO;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.IPC.Objects;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.AI.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.PrepPlacement;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Accounts;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Accounts;
using Stump.Server.WorldServer.Game.Achievements;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.Look;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Companions;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.States;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Game.Idols;
using Stump.Server.WorldServer.Game.Jobs;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Shortcuts;
using Stump.Server.WorldServer.Game.Social;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Contracts;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.Handlers.Context;
using Pathfinder = Stump.Server.WorldServer.Game.Maps.Pathfinding.Pathfinder;

namespace Stump.Server.WorldServer.Game.Adventurers.CombatRuntime
{
    public sealed class CombatRuntimeFinalActorState
    {
        public double ActorId { get; set; }
        public string Name { get; set; }
        public string ActorType { get; set; }
        public string Breed { get; set; }
        public int LifePoints { get; set; }
        public int MaxLifePoints { get; set; }
        public bool Alive { get; set; }
        public bool Summoned { get; set; }
        public bool Owner { get; set; }
    }

    public sealed class CombatRuntimeResultState
    {
        public string Result { get; set; }
        public string WinningTeam { get; set; }
    }

    public sealed class CombatRuntimeLearnedSpell
    {
        public int SpellId { get; set; }
        public int SpellLevel { get; set; }
        public string Name { get; set; }
    }

    public sealed class CombatRuntimeSpellCoverageActor
    {
        public double ActorId { get; set; }
        public bool Allied { get; set; }
        public string Breed { get; set; }
        public string Element { get; set; }
        public int Level { get; set; }
        public List<CombatRuntimeLearnedSpell> LearnedSpells { get; set; } = new List<CombatRuntimeLearnedSpell>();
        public List<int> DominantElementSpellIds { get; set; } = new List<int>();
    }

    public static class CombatRuntimeResultClassifier
    {
        public static CombatRuntimeResultState Classify(
            bool fightCreated,
            bool fightStarted,
            bool technicalError,
            string stopReason,
            IEnumerable<CombatRuntimeFinalActorState> allies,
            IEnumerable<CombatRuntimeFinalActorState> enemies)
        {
            if (!fightCreated
                || !fightStarted
                || technicalError
                || string.Equals(stopReason, "not-started", StringComparison.OrdinalIgnoreCase)
                || string.Equals(stopReason, "technical-error", StringComparison.OrdinalIgnoreCase)
                || string.Equals(stopReason, "runtime-timeout", StringComparison.OrdinalIgnoreCase))
            {
                return Outcome("invalid", null);
            }

            var alliedPrimary = PrimaryActors(allies);
            var enemyPrimary = PrimaryActors(enemies);
            if (alliedPrimary.Count == 0 || enemyPrimary.Count == 0)
                return Outcome("invalid", null);

            var alliedAlive = alliedPrimary.Any(actor => actor.Alive);
            var enemyAlive = enemyPrimary.Any(actor => actor.Alive);
            if (alliedAlive && !enemyAlive)
                return Outcome("win", "allied");
            if (!alliedAlive && enemyAlive)
                return Outcome("loss", "enemy");

            return Outcome("draw", null);
        }

        private static List<CombatRuntimeFinalActorState> PrimaryActors(
            IEnumerable<CombatRuntimeFinalActorState> actors)
        {
            return (actors ?? Enumerable.Empty<CombatRuntimeFinalActorState>())
                .Where(actor => actor != null && !actor.Summoned && !actor.Owner)
                .ToList();
        }

        private static CombatRuntimeResultState Outcome(string result, string winningTeam)
        {
            return new CombatRuntimeResultState
            {
                Result = result,
                WinningTeam = winningTeam
            };
        }
    }

    public sealed class CombatRuntimeBatchStats
    {
        public int TotalRuns { get; set; }
        public int PlayedCombats { get; set; }
        public int Wins { get; set; }
        public int Losses { get; set; }
        public int Draws { get; set; }
        public int InvalidRuns { get; set; }
        public double WinRatePercent { get; set; }

        public static CombatRuntimeBatchStats Build(IEnumerable<string> results)
        {
            var values = (results ?? Enumerable.Empty<string>())
                .Select(result => (result ?? "invalid").Trim().ToLowerInvariant())
                .ToList();
            var stats = new CombatRuntimeBatchStats
            {
                TotalRuns = values.Count,
                Wins = values.Count(result => result == "win"),
                Losses = values.Count(result => result == "loss"),
                Draws = values.Count(result => result == "draw"),
                InvalidRuns = values.Count(result => result != "win"
                    && result != "loss"
                    && result != "draw")
            };
            stats.PlayedCombats = stats.Wins + stats.Losses + stats.Draws;
            stats.WinRatePercent = stats.PlayedCombats == 0
                ? 0d
                : Math.Round(stats.Wins * 100d / stats.PlayedCombats, 2);
            return stats;
        }
    }

    public sealed class CombatRuntimeBatchRunResult
    {
        public string ReportName { get; set; }
        public int Iteration { get; set; }
        public string Breed { get; set; }
        public string Element { get; set; }
        public int Level { get; set; }
        public string Scenario { get; set; }
        public int? Seed { get; set; }
        public string Result { get; set; }
        public string WinningTeam { get; set; }
    }

    public static class CombatRuntimeCli
    {
        public static string RenderBatchJson(string manifestPath)
        {
            if (string.IsNullOrWhiteSpace(manifestPath))
                throw new ArgumentException("Missing --manifest path.");

            var requests = ParseBatchRequests(File.ReadAllText(manifestPath));
            var reports = new List<string>();
            var verdicts = new List<string>();
            var runResults = new List<CombatRuntimeBatchRunResult>();
            foreach (var request in requests)
            {
                var options = CombatRuntimeOptions.FromArgs(request);
                var report = JObject.Parse(RenderJson(options));
                reports.Add(options.ReportName);
                verdicts.Add((string)report["Verdict"] ?? "fail");
                foreach (var run in report["Runs"] ?? Enumerable.Empty<JToken>())
                {
                    runResults.Add(new CombatRuntimeBatchRunResult
                    {
                        ReportName = options.ReportName,
                        Iteration = (int?)run["Iteration"] ?? 0,
                        Breed = (string)run["Breed"],
                        Element = (string)run["Element"],
                        Level = (int?)run["Level"] ?? 0,
                        Scenario = (string)run["Scenario"],
                        Seed = (int?)run["Seed"],
                        Result = (string)run["Result"] ?? "invalid",
                        WinningTeam = (string)run["WinningTeam"]
                    });
                }
            }

            return JsonConvert.SerializeObject(new
            {
                Verdict = AggregateBatchVerdict(verdicts),
                Completed = reports.Count,
                CombatStats = CombatRuntimeBatchStats.Build(
                    runResults.Select(result => result.Result)),
                RunResults = runResults,
                Reports = reports,
                FailedReports = reports
                    .Where((report, index) => !string.Equals(
                        verdicts[index],
                        "pass",
                        StringComparison.OrdinalIgnoreCase))
                    .ToArray()
            }, Formatting.Indented);
        }

        internal static string AggregateBatchVerdict(IEnumerable<string> verdicts)
        {
            return verdicts != null
                && verdicts.Any()
                && verdicts.All(verdict => string.Equals(
                    verdict,
                    "pass",
                    StringComparison.OrdinalIgnoreCase))
                ? "pass"
                : "fail";
        }

        internal static List<string[]> ParseBatchRequests(string json)
        {
            var requests = JsonConvert.DeserializeObject<List<string[]>>(json);
            if (requests == null || requests.Count == 0 ||
                requests.Any(request => request == null || request.Length == 0))
            {
                throw new ArgumentException(
                    "The combat runtime batch must contain at least one non-empty request.");
            }

            return requests;
        }

        public static string RenderJson(string[] args)
        {
            var options = CombatRuntimeOptions.FromArgs(args);
            return RenderJson(options);
        }

        public static string RenderJson(CombatRuntimeOptions options)
        {
            options = options ?? new CombatRuntimeOptions();

            if (!string.IsNullOrWhiteSpace(options.AlliedTeam))
            {
                var primary = options.ResolveAlliedTeam().First();
                options.Breed = primary.Breed;
                options.Element = primary.Element;
                options.BreedName = primary.Breed.ToString();
                options.ElementName = primary.Element.ToString();
                options.AlliedAdventurerCount = options.EffectiveAlliedAdventurerCount;
            }
            else
            {
                options.Breed = ParseBreed(options.BreedName);
                options.Element = ParseElement(options.ElementName);
            }

            var breeds = options.AllBreeds
                ? Enum.GetValues(typeof(PlayableBreedEnum))
                    .Cast<PlayableBreedEnum>()
                    .Where(entry => entry != PlayableBreedEnum.UNDEFINED)
                    .ToArray()
                : new[] { ParseBreed(options.BreedName) };

            var elements = options.AllElements
                ? new[] { ElementType.Earth, ElementType.Fire, ElementType.Air, ElementType.Water }
                : new[] { ParseElement(options.ElementName) };
            var scenarios = options.AllRoublardScenarios
                ? CombatRuntimeScenario.GetRoublardScenarios()
                : new[] { options.Scenario };

            var failures = new List<CombatRuntimeViolation>();
            var runs = new List<CombatRuntimeRun>();
            var runner = new CombatRuntimeRunner();

            foreach (var breed in breeds)
            {
                foreach (var element in elements)
                {
                    foreach (var scenario in scenarios)
                    {
                        for (var index = 1; index <= options.Iterations; index++)
                        {
                            var runOptions = options.CloneFor(breed, element, index);
                            runOptions.Scenario = scenario;
                            var run = runner.Run(runOptions);
                            if (!options.TraceMode)
                                run.Violations.AddRange(CombatRuntimeRules.FindViolations(run));
                            CombatRuntimeReport.EnrichRunMetadata(run, runOptions);
                            run.Verdict = CombatRuntimeReport.BuildRunVerdict(runOptions, run);
                            runs.Add(run);
                            failures.AddRange(run.Violations);
                        }
                    }
                }
            }

            var report = new CombatRuntimeReport
            {
                Verdict = CombatRuntimeReport.BuildVerdict(options, runs, failures),
                Options = options,
                Runs = runs,
                CombatStats = CombatRuntimeBatchStats.Build(runs.Select(run => run.Result)),
                Violations = failures,
                Stalls = runs.SelectMany(run => run.StallReports).ToList(),
                Summary = CombatRuntimeReport.BuildSummary(options, runs, failures),
                ShortTrace = CombatRuntimeReport.BuildShortTrace(runs)
            };

            return CombatRuntimeReport.SerializeOnceForOutput(
                report,
                current => JsonConvert.SerializeObject(current, Formatting.Indented),
                json => CombatRuntimeReport.WriteWorkflowReport(report, json));
        }

        internal static PlayableBreedEnum ParseBreed(string value)
        {
            PlayableBreedEnum breed;
            return Enum.TryParse(value ?? "Iop", true, out breed) &&
                   Enum.IsDefined(typeof(PlayableBreedEnum), breed) &&
                   breed != PlayableBreedEnum.UNDEFINED
                ? breed
                : PlayableBreedEnum.Iop;
        }

        internal static ElementType ParseElement(string value)
        {
            ElementType element;
            return Enum.TryParse(value ?? "Earth", true, out element) &&
                   Enum.IsDefined(typeof(ElementType), element)
                ? element
                : ElementType.Earth;
        }
    }

    public sealed class CombatRuntimeTeamMember
    {
        public CombatRuntimeTeamMember(PlayableBreedEnum breed, ElementType element, int level)
        {
            Breed = breed;
            Element = element;
            Level = level;
        }

        public PlayableBreedEnum Breed { get; }
        public ElementType Element { get; }
        public int Level { get; }
    }

    public sealed class CombatRuntimeOptions
    {
        public string Mode { get; set; } = "ai";
        public string BreedName { get; set; } = "Iop";
        public string ElementName { get; set; } = "Earth";
        public string Scenario { get; set; } = "duel";
        public string ReportName { get; set; } = "summary";
        public int? Seed { get; set; }
        public string OpponentBreedName { get; set; }
        public string OpponentElementName { get; set; }
        public int OpponentLevel { get; set; } = 60;
        public int OpponentCellId { get; set; } = -1;
        public int Level { get; set; } = 60;
        public int MapId { get; set; } = CombatRuntimeCliDefaults.MapId;
        public int CellId { get; set; } = -1;
        public int AdventurerCellId { get; set; } = -1;
        public int EnemyCellId { get; set; } = -1;
        public bool SmartPrepPlacement { get; set; }
        public int MonsterId { get; set; }
        public int MonsterGrade { get; set; } = 1;
        public int AlliedMonsterCount { get; set; }
        public int EnemyMonsterCount { get; set; } = -1;
        public int AlliedAdventurerCount { get; set; } = 1;
        public int EnemyAdventurerCount { get; set; } = -1;
        public string AlliedTeam { get; set; }
        public string EnemyTeam { get; set; }
        public int TargetHp { get; set; }
        public int AdventurerLifePercent { get; set; } = 100;
        public int Turns { get; set; } = 100;
        public int RuntimeTimeoutMs { get; set; }
        public int Iterations { get; set; } = 1;
        public bool AllBreeds { get; set; }
        public bool AllElements { get; set; }
        public bool AllRoublardScenarios { get; set; }
        public string VariantProfile { get; set; } = "base";
        public int Iteration { get; set; } = 1;
        public PlayableBreedEnum Breed { get; set; } = PlayableBreedEnum.Iop;
        public ElementType Element { get; set; } = ElementType.Earth;

        public bool Manual => string.Equals(Mode, "manual", StringComparison.OrdinalIgnoreCase);
        public bool TraceMode => string.Equals(Mode, "trace", StringComparison.OrdinalIgnoreCase);
        public bool UseAlternateVariants => string.Equals(VariantProfile, "alternate", StringComparison.OrdinalIgnoreCase);
        public int EffectiveEnemyMonsterCount => MonsterId > 0
            ? (EnemyMonsterCount < 0 ? 1 : Math.Max(0, EnemyMonsterCount))
            : 0;

        public int EffectiveEnemyAdventurerCount => !string.IsNullOrWhiteSpace(EnemyTeam)
            ? ParseTeam(EnemyTeam, OpponentLevel).Count
            : EnemyAdventurerCount < 0
            ? (string.IsNullOrWhiteSpace(OpponentBreedName) ? 0 : 1)
            : Math.Max(0, EnemyAdventurerCount);

        public int EffectiveAlliedAdventurerCount => !string.IsNullOrWhiteSpace(AlliedTeam)
            ? ParseTeam(AlliedTeam, Level).Count
            : Math.Max(1, AlliedAdventurerCount);

        public bool AdventurerDuel => MonsterId <= 0 && EffectiveEnemyAdventurerCount > 0;

        public string ResolvedOpponentBreedName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(OpponentBreedName))
                    return OpponentBreedName;

                if (!string.IsNullOrWhiteSpace(EnemyTeam))
                    return ParseTeam(EnemyTeam, OpponentLevel).First().Breed.ToString();

                return BreedName;
            }
        }

        public string ResolvedOpponentElementName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(OpponentElementName))
                    return OpponentElementName;

                if (!string.IsNullOrWhiteSpace(EnemyTeam))
                    return ParseTeam(EnemyTeam, OpponentLevel).First().Element.ToString();

                return ElementName;
            }
        }

        public static CombatRuntimeOptions FromArgs(string[] args)
        {
            return new CombatRuntimeOptions
            {
                Mode = ReadString(args, "--mode", "ai"),
                BreedName = ReadString(args, "--breed", "Iop"),
                ElementName = ReadString(args, "--element", "Earth"),
                Scenario = ReadString(args, "--scenario", ReadScenarioFlag(args)),
                ReportName = ReadString(args, "--report-name", "summary"),
                Seed = ReadNullableInt(args, "--seed"),
                OpponentBreedName = ReadOptionalString(args, "--opponent-breed"),
                OpponentElementName = ReadOptionalString(args, "--opponent-element"),
                OpponentLevel = Math.Max(1, ReadInt(args, "--opponent-level", 60)),
                OpponentCellId = ReadNonNegativeInt(args, "--opponent-cell", -1),
                Level = ReadInt(args, "--level", 60),
                MapId = ReadInt(args, "--map", CombatRuntimeCliDefaults.MapId),
                CellId = ReadNonNegativeInt(args, "--cell", CombatRuntimeCliDefaults.CellId),
                AdventurerCellId = ReadNonNegativeInt(args, "--adventurer-cell", -1),
                EnemyCellId = ReadNonNegativeInt(args, "--enemy-cell", -1),
                SmartPrepPlacement = HasFlag(args, "--smart-prep-placement"),
                MonsterId = ReadInt(args, "--monster-id", 0),
                MonsterGrade = Math.Max(1, ReadInt(args, "--monster-grade", 1)),
                AlliedMonsterCount = ReadNonNegativeInt(args, "--allied-monsters", 0),
                EnemyMonsterCount = ReadNonNegativeInt(args, "--enemy-monsters", -1),
                AlliedAdventurerCount = Math.Max(1, ReadNonNegativeInt(args, "--allied-adventurers", 1)),
                EnemyAdventurerCount = ReadNonNegativeInt(args, "--enemy-adventurers", -1),
                AlliedTeam = ReadOptionalString(args, "--allied-team"),
                EnemyTeam = ReadOptionalString(args, "--enemy-team"),
                TargetHp = ReadTargetHp(args),
                AdventurerLifePercent = Math.Max(
                    1,
                    Math.Min(ReadInt(args, "--adventurer-life-percent", 100), 100)),
                Turns = Math.Max(1, Math.Min(ReadInt(args, "--turns", 100), 100)),
                RuntimeTimeoutMs = Math.Max(
                    0,
                    Math.Min(ReadInt(args, "--runtime-timeout-ms", 0), 300000)),
                Iterations = Math.Max(1, Math.Min(ReadInt(args, "--iterations", 1), 20)),
                AllBreeds = HasFlag(args, "--all-breeds"),
                AllElements = HasFlag(args, "--all-elements"),
                AllRoublardScenarios = HasFlag(args, "--all-roublard-scenarios"),
                VariantProfile = ReadString(args, "--variant-profile", "base")
            };
        }

        public CombatRuntimeOptions CloneFor(PlayableBreedEnum breed, ElementType element, int iteration)
        {
            return new CombatRuntimeOptions
            {
                Mode = Mode,
                BreedName = breed.ToString(),
                ElementName = element.ToString(),
                Scenario = Scenario,
                ReportName = ReportName,
                Seed = GetIterationSeed(Seed, iteration),
                OpponentBreedName = OpponentBreedName,
                OpponentElementName = OpponentElementName,
                OpponentLevel = OpponentLevel,
                OpponentCellId = OpponentCellId,
                Level = Level <= 0 ? 60 : Level,
                MapId = MapId <= 0 ? CombatRuntimeCliDefaults.MapId : MapId,
                CellId = CellId < 0 ? CombatRuntimeCliDefaults.CellId : CellId,
                AdventurerCellId = AdventurerCellId,
                EnemyCellId = EnemyCellId,
                SmartPrepPlacement = SmartPrepPlacement,
                MonsterId = MonsterId,
                MonsterGrade = Math.Max(1, MonsterGrade),
                AlliedMonsterCount = AlliedMonsterCount,
                EnemyMonsterCount = EnemyMonsterCount,
                AlliedAdventurerCount = Math.Max(1, AlliedAdventurerCount),
                EnemyAdventurerCount = EnemyAdventurerCount,
                AlliedTeam = AlliedTeam,
                EnemyTeam = EnemyTeam,
                TargetHp = TargetHp,
                AdventurerLifePercent = AdventurerLifePercent,
                Turns = Math.Max(1, Math.Min(Turns, 100)),
                RuntimeTimeoutMs = RuntimeTimeoutMs,
                Iterations = Iterations,
                AllBreeds = AllBreeds,
                AllElements = AllElements,
                AllRoublardScenarios = AllRoublardScenarios,
                VariantProfile = VariantProfile,
                Iteration = iteration,
                Breed = breed,
                Element = element
            };
        }

        internal static int? GetIterationSeed(int? baseSeed, int iteration)
        {
            if (!baseSeed.HasValue)
                return null;

            return unchecked(baseSeed.Value + Math.Max(1, iteration) - 1);
        }

        public IReadOnlyList<CombatRuntimeTeamMember> ResolveAlliedTeam()
        {
            if (!string.IsNullOrWhiteSpace(AlliedTeam))
                return ParseTeam(AlliedTeam, Level);

            return Enumerable.Range(0, Math.Max(1, AlliedAdventurerCount))
                .Select(_ => new CombatRuntimeTeamMember(Breed, Element, Level))
                .ToArray();
        }

        public IReadOnlyList<CombatRuntimeTeamMember> ResolveEnemyTeam()
        {
            if (!string.IsNullOrWhiteSpace(EnemyTeam))
                return ParseTeam(EnemyTeam, OpponentLevel);

            if (EffectiveEnemyAdventurerCount <= 0)
                return new CombatRuntimeTeamMember[0];

            var breed = CombatRuntimeCli.ParseBreed(ResolvedOpponentBreedName);
            var element = string.IsNullOrWhiteSpace(OpponentElementName)
                ? Element
                : CombatRuntimeCli.ParseElement(OpponentElementName);
            return Enumerable.Range(0, EffectiveEnemyAdventurerCount)
                .Select(_ => new CombatRuntimeTeamMember(breed, element, OpponentLevel))
                .ToArray();
        }

        internal static IReadOnlyList<CombatRuntimeTeamMember> ParseTeam(string value, int defaultLevel)
        {
            var members = (value ?? string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(entry => entry.Trim())
                .Where(entry => entry.Length > 0)
                .Select(entry =>
                {
                    var parts = entry.Split(':');
                    if (parts.Length < 2 || parts.Length > 3)
                        throw new ArgumentException("Team member must use Breed:Element[:Level]: " + entry);

                    var level = Math.Max(1, defaultLevel);
                    var parsedLevel = level;
                    if (parts.Length == 3 && (!int.TryParse(parts[2], out parsedLevel) || parsedLevel <= 0))
                        throw new ArgumentException("Invalid team member level: " + entry);
                    if (parts.Length == 3)
                        level = parsedLevel;

                    return new CombatRuntimeTeamMember(
                        CombatRuntimeCli.ParseBreed(parts[0]),
                        CombatRuntimeCli.ParseElement(parts[1]),
                        level);
                })
                .ToArray();

            if (members.Length == 0)
                throw new ArgumentException("A runtime team must contain at least one member.");
            return members;
        }

        private static string ReadString(string[] args, string name, string defaultValue)
        {
            if (args == null)
                return defaultValue;

            for (var i = 0; i < args.Length - 1; i++)
                if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];

            return defaultValue;
        }

        private static int ReadInt(string[] args, string name, int defaultValue)
        {
            if (args == null)
                return defaultValue;

            for (var i = 0; i < args.Length - 1; i++)
            {
                if (!args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                    continue;

                int value;
                if (int.TryParse(args[i + 1], out value) && value > 0)
                    return value;
            }

            return defaultValue;
        }

        private static string ReadOptionalString(string[] args, string name)
        {
            if (args == null)
                return null;

            for (var i = 0; i < args.Length - 1; i++)
                if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];

            return null;
        }

        private static int ReadNonNegativeInt(string[] args, string name, int defaultValue)
        {
            if (args == null)
                return defaultValue;

            for (var i = 0; i < args.Length - 1; i++)
            {
                if (!args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                    continue;

                int value;
                if (int.TryParse(args[i + 1], out value) && value >= 0)
                    return value;
            }

            return defaultValue;
        }

        private static int? ReadNullableInt(string[] args, string name)
        {
            if (args == null)
                return null;

            for (var i = 0; i < args.Length - 1; i++)
            {
                if (!args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                    continue;

                int value;
                if (int.TryParse(args[i + 1], out value))
                    return value;
            }

            return null;
        }

        private static int ReadTargetHp(string[] args)
        {
            var explicitHp = ReadInt(args, "--target-hp", 0);
            if (explicitHp > 0)
                return Math.Max(1, Math.Min(explicitHp, 50000));

            return HasFlag(args, "--durable-target") ? 5000 : 0;
        }

        private static string ReadScenarioFlag(string[] args)
        {
            if (HasFlag(args, "--adventurer-blocked-los"))
                return "adventurer-blocked-los";
            if (HasFlag(args, "--eliotrope-anti-pass-turn"))
                return "eliotrope-anti-pass-turn";
            if (HasFlag(args, "--eliotrope-build-network"))
                return "eliotrope-build-network";
            if (HasFlag(args, "--eliotrope-long-range"))
                return "eliotrope-long-range";
            if (HasFlag(args, "--eliotrope-full-network"))
                return "eliotrope-full-network";
            if (HasFlag(args, "--eliotrope-portal-priority"))
                return "eliotrope-portal-priority";
            if (HasFlag(args, "--eliotrope-mixed-damage"))
                return "eliotrope-mixed-damage";
            if (HasFlag(args, "--eliotrope-tribulation-convulsion"))
                return "eliotrope-tribulation-convulsion";
            if (HasFlag(args, "--eliotrope-portal-neutralized"))
                return "eliotrope-portal-neutralized";
            if (HasFlag(args, "--eliotrope-projection-blocked"))
                return "eliotrope-projection-blocked";
            if (HasFlag(args, "--osamodas-summon-cycle"))
                return "osamodas-summon-cycle";
            if (HasFlag(args, "--osamodas-informo-transform"))
                return "osamodas-informo-transform";
            if (HasFlag(args, "--xelor-movement"))
                return "xelor-movement";
            if (HasFlag(args, "--zobal-mask-rotation"))
                return "zobal-mask-rotation";

            return HasFlag(args, "--eliotrope-portal-network") ? "eliotrope-portal-network" : "duel";
        }

        private static bool HasFlag(string[] args, string name)
        {
            return args != null && args.Any(entry => entry.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
    }

    internal static class CombatRuntimeCliDefaults
    {
        public const int OwnerId = 31725001;
        public const int MapId = 177475586;
        public const int CellId = -1;
    }

    public sealed class CombatRuntimeRunner
    {
        public static bool ShouldStartFightAfterScenarioSetup(
            CombatRuntimeOptions options,
            CombatRuntimeRun run)
        {
            if (options == null || run == null)
                return false;

            return !CombatRuntimeScenario.IsXelorTelefragScenario(options.Scenario)
                || run.ScenarioXelorTelefragFixtureValid
                    && !string.Equals(
                        run.StopReason,
                        "scenario-setup-failed",
                        StringComparison.OrdinalIgnoreCase);
        }

        public CombatRuntimeRun Run(CombatRuntimeOptions options)
        {
            var run = new CombatRuntimeRun
            {
                Breed = options.Breed,
                Element = options.Element,
                Scenario = options.Scenario,
                Level = options.Level,
                MapId = options.MapId,
                OwnerCellId = options.CellId,
                RequestedAdventurerCellId = options.AdventurerCellId,
                RequestedOpponentCellId = options.OpponentCellId,
                RequestedEnemyCellId = options.EnemyCellId,
                TargetHp = options.TargetHp,
                RequestedTurns = options.Turns,
                Seed = options.Seed,
                Iteration = options.Iteration,
                AlliedMonsterCount = options.AlliedMonsterCount,
                EnemyMonsterCount = options.EffectiveEnemyMonsterCount,
                AlliedAdventurerCount = options.EffectiveAlliedAdventurerCount,
                EnemyAdventurerCount = options.EffectiveEnemyAdventurerCount
            };

            IFight fight = null;
            CombatRuntimeProbeCharacter owner = null;
            BotCharacter adventurer = null;
            var alliedAdventurers = new List<BotCharacter>();
            var enemyAdventurers = new List<BotCharacter>();
            CompanionActor adventurerFighter = null;
            var alliedAdventurerFighters = new List<CompanionActor>();
            var enemyAdventurerFighters = new List<CompanionActor>();
            FightActor enemyFighter = null;
            var enemyFighters = new List<FightActor>();
            CombatRuntimeWorldClient client = null;
            var tracedAdventurers = new List<CompanionActor>();
            var activeTurns = new Dictionary<CompanionActor, Queue<CombatRuntimeTurn>>();
            var turnCounts = new Dictionary<CompanionActor, int>();
            var turnStateSync = new object();

            try
            {
                if (options.MonsterId <= 0 && (options.AlliedMonsterCount > 0 || options.EnemyMonsterCount >= 0))
                {
                    run.Violations.Add(CombatRuntimeViolation.System(
                        "COMBAT_RUNTIME_MONSTER_ID_REQUIRED",
                        "--monster-id is required when a monster count is specified"));
                    return run;
                }
                if (options.MonsterId <= 0 && options.EnemyAdventurerCount == 0)
                {
                    run.Violations.Add(CombatRuntimeViolation.System(
                        "COMBAT_RUNTIME_NO_ENEMY_ACTOR",
                        "At least one enemy adventurer or monster is required"));
                    return run;
                }

                var map = World.Instance.GetMap(options.MapId);
                if (map == null)
                {
                    run.Violations.Add(CombatRuntimeViolation.System("COMBAT_RUNTIME_MISSING_MAP", "Missing map " + options.MapId));
                    return run;
                }

                if (options.CellId < 0)
                {
                    var defaultCell = map.Cells.FirstOrDefault(cell =>
                        cell != null
                        && cell.Walkable
                        && !cell.NonWalkableDuringFight);
                    if (defaultCell == null)
                    {
                        run.Violations.Add(CombatRuntimeViolation.System(
                            "COMBAT_RUNTIME_NO_DEFAULT_CELL",
                            "No walkable default cell found on map " + options.MapId));
                        return run;
                    }

                    options.CellId = defaultCell.Id;
                    run.OwnerCellId = defaultCell.Id;
                }

                if (options.CellId < 0 || options.CellId >= map.Cells.Length || map.Cells[options.CellId] == null)
                {
                    run.Violations.Add(CombatRuntimeViolation.System("COMBAT_RUNTIME_MISSING_CELL", "Missing cell " + options.CellId + " on map " + options.MapId));
                    return run;
                }

                client = CombatRuntimeWorldClient.Create(
                    CombatRuntimeCliDefaults.OwnerId + options.Iteration,
                    map,
                    options.CellId,
                    options.TargetHp,
                    run.Violations);
                owner = client?.Character as CombatRuntimeProbeCharacter;
                if (owner == null)
                {
                    run.Violations.Add(CombatRuntimeViolation.System("COMBAT_RUNTIME_OWNER_CREATE_FAILED", "Failed to create fake owner"));
                    return run;
                }

                World.Instance.Enter(owner);
                map.Enter(owner);

                var alliedTeam = options.ResolveAlliedTeam();
                if (alliedTeam.Count > 0 && !string.IsNullOrWhiteSpace(options.AlliedTeam))
                {
                    // A custom 3v3 team has its own primary breed/element. Keep
                    // report metadata and class validators aligned with the
                    // first allied actor instead of the default Iop/Earth pair.
                    var primary = alliedTeam[0];
                    options.Breed = primary.Breed;
                    options.Element = primary.Element;
                    options.BreedName = primary.Breed.ToString();
                    options.ElementName = primary.Element.ToString();
                    options.AlliedAdventurerCount = alliedTeam.Count;
                    run.Breed = primary.Breed;
                    run.Element = primary.Element;
                    run.AlliedAdventurerCount = alliedTeam.Count;
                }
                for (var index = 0; index < alliedTeam.Count; index++)
                {
                    var member = alliedTeam[index];
                    alliedAdventurers.Add(CreateRuntimeAdventurer(
                        owner,
                        map,
                        member.Breed,
                        member.Element,
                        member.Level,
                        options.Manual,
                        20000 - index));
                }
                adventurer = alliedAdventurers[0];

                if (options.EffectiveEnemyAdventurerCount > 0)
                {
                    var enemyTeam = options.ResolveEnemyTeam();
                    for (var index = 0; index < enemyTeam.Count; index++)
                    {
                        var member = enemyTeam[index];
                        enemyAdventurers.Add(CreateRuntimeAdventurer(
                            owner,
                            map,
                            member.Breed,
                            member.Element,
                            member.Level,
                            options.Manual,
                            19000 - index));
                    }
                }

                if (options.MonsterId > 0)
                {
                    fight = CreateMonsterFight(
                        options,
                        map,
                        owner,
                        alliedAdventurers,
                        enemyAdventurers,
                        run,
                        out adventurerFighter,
                        out alliedAdventurerFighters,
                        out enemyAdventurerFighters,
                        out enemyFighters);
                    enemyFighter = enemyFighters.FirstOrDefault();
                }
                else if (options.AdventurerDuel)
                {
                    fight = CreateAdventurerDuelFight(
                        options,
                        map,
                        owner,
                        alliedAdventurers,
                        enemyAdventurers,
                        run,
                        out adventurerFighter,
                        out alliedAdventurerFighters,
                        out enemyAdventurerFighters);
                    enemyFighter = enemyAdventurerFighters.FirstOrDefault();
                    enemyFighters.AddRange(enemyAdventurerFighters);
                }
                else
                {
                    var createMethod = typeof(ContextHandler).GetMethod("CreateAdventurerDuel", BindingFlags.NonPublic | BindingFlags.Static);
                    if (createMethod == null)
                    {
                        run.Violations.Add(CombatRuntimeViolation.System("COMBAT_RUNTIME_CREATE_DUEL_MISSING", "CreateAdventurerDuel handler method is missing"));
                        return run;
                    }

                    fight = createMethod.Invoke(null, new object[] { owner, adventurer }) as FightDuel;
                    adventurerFighter = adventurer.Companion;
                    alliedAdventurerFighters.Add(adventurerFighter);
                    enemyFighter = owner.Fighter;
                }

                if (fight == null || adventurerFighter == null || enemyFighter == null)
                {
                    run.Violations.Add(CombatRuntimeViolation.System("COMBAT_RUNTIME_CREATE_FIGHT_FAILED", "Failed to create the requested runtime fight"));
                    return run;
                }

                client.Recorder.Fight = fight;

                if (options.Seed.HasValue)
                    fight.PlacementRandom = new Random(options.Seed.Value);

                if (options.AdventurerDuel)
                {
                    var spectator = owner.CreateSpectator(fight);
                    if (!fight.AddSpectator(spectator))
                    {
                        run.Violations.Add(CombatRuntimeViolation.System(
                            "COMBAT_RUNTIME_SPECTATOR_ATTACH_FAILED",
                            "Failed to attach the runtime observer to the adventurer duel"));
                        return run;
                    }
                }

                run.FightCreated = true;
                adventurerFighter.ForcedElement = adventurer.ForcedElement;
                run.FightId = fight.Id;
                run.PlacementStarted = fight.State == FightState.Placement;
                run.OwnerFighterCreated = owner.Fighter != null && owner.Fighter.Fight == fight;
                if (CombatRuntimeScenario.IsXelorAiguilleProc(options.Scenario)
                    || CombatRuntimeScenario.IsFecaEgideIntercept(options.Scenario)
                    || CombatRuntimeScenario.IsSteamerSoulBreakerIntercept(options.Scenario)
                    || CombatRuntimeScenario.IsTriggerFamilyProof(options.Scenario))
                    adventurerFighter.IsInManualMode = true;
                tracedAdventurers.AddRange(alliedAdventurerFighters);
                tracedAdventurers.AddRange(enemyAdventurerFighters);
                run.SpellCoverageActors.AddRange(tracedAdventurers
                    .Where(actor => actor != null)
                    .Select(actor => CaptureSpellCoverageActor(
                        actor,
                        alliedAdventurerFighters.Contains(actor))));

                adventurerFighter.Stats[PlayerFields.Initiative].Additional = 20000;
                owner.Stats[PlayerFields.Initiative].Additional = -10000;
                foreach (var opponentFighter in enemyAdventurerFighters)
                    opponentFighter.Stats[PlayerFields.Initiative].Additional = 19000;

                fight.FightStarted += _ => run.FightStarted = true;
                fight.FightEnded += _ =>
                {
                    run.FightEnded = true;
                    lock (turnStateSync)
                    {
                        foreach (var active in activeTurns.ToArray())
                        {
                            while (active.Value.Count > 0)
                            {
                                CompleteAdventurerTurn(
                                    run,
                                    active.Value.Dequeue(),
                                    active.Key,
                                    fight,
                                    client.Recorder,
                                    "fight-ended",
                                    active.Key == adventurerFighter);
                            }

                            activeTurns.Remove(active.Key);
                        }
                    }
                };
                foreach (var traced in tracedAdventurers)
                {
                    // Every companion in the allied team is part of the
                    // gameplay proof. Enemy adventurers remain observed too,
                    // but are not included in the allied verdict.
                    var analyzed = alliedAdventurerFighters.Contains(traced);
                    traced.TurnAboutToStart += actor =>
                    {
                        int actorTurn;
                        lock (turnStateSync)
                        {
                            run.TimelineTurnCount++;
                            actorTurn = turnCounts.ContainsKey(actor) ? turnCounts[actor] + 1 : 1;
                            turnCounts[actor] = actorTurn;
                            if (!analyzed)
                                run.OpponentTurnCount++;

                            Queue<CombatRuntimeTurn> actorTurns;
                            if (!activeTurns.TryGetValue(actor, out actorTurns))
                            {
                                actorTurns = new Queue<CombatRuntimeTurn>();
                                activeTurns[actor] = actorTurns;
                            }

                            var directAttack = FindDirectLegalDamageOpportunity(actor, fight);

                            actorTurns.Enqueue(new CombatRuntimeTurn
                            {
                                Turn = actorTurn,
                                ActorId = actor.Id,
                                ActorName = actor.Name,
                                ActorRole = analyzed ? "analyzed" : "opponent",
                                ActorBreed = actor.Master?.BreedId.ToString(),
                                ActorElement = actor.ForcedElement?.ToString(),
                                Analyzed = analyzed,
                                TimelineTurn = run.TimelineTurnCount,
                                Start = CombatRuntimeActorState.Capture(actor, fight),
                                HasDirectLegalDamageAtStart = directAttack != null,
                                DirectLegalDamageSpellId = directAttack?.SpellId ?? 0,
                                DirectLegalDamageTargetId = directAttack?.TargetId ?? 0,
                                DirectLegalDamageMovementCost = directAttack?.MovementCost ?? 0
                            });
                        }

                        client.Recorder.RecordTurnStart(
                            actor.Id,
                            actor.Cell?.Id ?? -1,
                            actorTurn,
                            true,
                            actor.AP,
                            actor.MP);
                        if (analyzed
                            && actor == adventurerFighter
                            && actorTurn == 1
                            && CombatRuntimeScenario.IsEffect3792NoGhostScenario(options.Scenario))
                        {
                            CombatRuntimeScenario.TryCastEffect3792Root(run, fight, actor);
                        }
                        if (analyzed
                            && actor == adventurerFighter
                            && CombatRuntimeScenario.IsXelorAiguilleProc(options.Scenario))
                        {
                            CombatRuntimeScenario.RunXelorAiguilleProcTurn(
                                run,
                                fight,
                                actor,
                                actorTurn);
                        }
                        if (analyzed
                            && actor == adventurerFighter
                            && CombatRuntimeScenario.IsFecaEgideIntercept(options.Scenario))
                        {
                            CombatRuntimeScenario.RunFecaEgideInterceptTurn(
                                run,
                                fight,
                                actor,
                                actorTurn);
                        }
                        if (analyzed
                            && actor == adventurerFighter
                            && CombatRuntimeScenario.IsSteamerSoulBreakerIntercept(options.Scenario))
                        {
                            CombatRuntimeScenario.RunSteamerSoulBreakerInterceptTurn(
                                run,
                                fight,
                                actor,
                                actorTurn);
                        }
                        if (analyzed
                            && actor == adventurerFighter
                            && CombatRuntimeScenario.IsTriggerFamilyProof(options.Scenario))
                        {
                            CombatRuntimeScenario.RunTriggerFamilyProofTurn(
                                run,
                                fight,
                                actor,
                                actorTurn,
                                options.Scenario);
                        }
                        if (analyzed)
                            CaptureIopTurnProbe(run, actor, actorTurn);
                    };
                    traced.TurnExecutionFinished += (actor, aiExecuted) =>
                    {
                        lock (turnStateSync)
                        {
                            Queue<CombatRuntimeTurn> actorTurns;
                            if (!activeTurns.TryGetValue(actor, out actorTurns)
                                || actorTurns.Count == 0)
                            {
                                return;
                            }

                            var active = actorTurns.Dequeue();
                            if (actorTurns.Count == 0)
                                activeTurns.Remove(actor);

                            if (analyzed)
                                run.AdventurerTurnCount++;

                            active.AiExecuted = aiExecuted;
                            active.ExecutionStatus = actor.LastTurnExecutionStatus;
                            active.ExecutionError = actor.LastTurnExecutionError;
                            // Keep all mutations of run.Turns/DecisionTrace
                            // behind the same gate as the active-turn queue.
                            // The fight can end while another companion
                            // callback is still flushing its trace; without
                            // this lock batch JSON serialization can enumerate
                            // a List while it is being appended to.
                            CompleteAdventurerTurn(
                                run,
                                active,
                                actor,
                                fight,
                                client.Recorder,
                                aiExecuted ? "ai-completed" : "blocked",
                                actor == adventurerFighter);

                            if (options.AdventurerDuel && run.TimelineTurnCount >= options.Turns)
                            {
                                run.TurnCapReached = true;
                                // ReadyChecker can pass the turn on another
                                // callback before DriveFight observes the cap.
                                // End the runtime fight at the completed actor
                                // boundary so the next companion cannot start
                                // an unrecorded turn concurrently with cleanup.
                                if (fight.State == FightState.Fighting)
                                    fight.EndFight();
                            }
                        }
                    };
                }
                fight.TurnStarted += (_, actor) =>
                {
                    var traced = actor as CompanionActor;

                    if (traced == null)
                    {
                        run.TimelineTurnCount++;
                        if (enemyFighters.Contains(actor) || (options.MonsterId <= 0 && actor == owner.Fighter))
                            run.OpponentTurnCount++;
                        if (options.MonsterId > 0 && enemyFighters.Contains(actor))
                            run.MonsterTurnCount++;
                        client.Recorder.RecordTurnStart(actor.Id, actor.Cell?.Id ?? -1, 0, false);
                    }
                };
                fight.TurnStopped += (_, actor) =>
                {
                    var traced = actor as CompanionActor;
                    if (traced != null)
                    {
                        // StopTurn can be observed while Brain.Play is still
                        // finishing on another callback. Do not consume the
                        // pending turn before TurnExecutionFinished records
                        // its real status and trace.
                        if (ShouldWaitForExecutionCallback(traced.LastTurnExecutionStatus))
                            return;

                        lock (turnStateSync)
                        {
                            Queue<CombatRuntimeTurn> actorTurns;
                            if (!activeTurns.TryGetValue(traced, out actorTurns)
                                || actorTurns.Count == 0)
                                return;

                            var active = actorTurns.Dequeue();
                            if (actorTurns.Count == 0)
                                activeTurns.Remove(traced);

                            active.ExecutionStatus = traced.LastTurnExecutionStatus;
                            active.ExecutionError = traced.LastTurnExecutionError;
                            active.AiExecuted = string.Equals(
                                traced.LastTurnExecutionStatus,
                                "ai_completed",
                                StringComparison.OrdinalIgnoreCase);
                            CompleteAdventurerTurn(
                                run,
                                active,
                                traced,
                                fight,
                                client.Recorder,
                                "turn-ended",
                                traced == adventurerFighter);
                        }
                    }
                };

                var duel = fight as FightDuel;
                if (CombatRuntimeScenario.IsTeamAllyPortal(options.Scenario)
                    || CombatRuntimeScenario.IsTeamAllyTrap(options.Scenario)
                    || CombatRuntimeScenario.IsPandawaTeamCarry(options.Scenario))
                {
                    CombatRuntimeScenario.ApplyTeamScenario(
                        options,
                        run,
                        fight,
                        adventurerFighter,
                        enemyFighter);
                }
                else if (duel != null && CombatRuntimeScenario.ShouldApply(options))
                {
                    // An Adventurer-vs-Adventurer runtime duel has no owner
                    // fighter on the board. Scenario fixtures still need the
                    // opposing Adventurer as their target/placement anchor;
                    // the owner fighter remains the correct target only for
                    // the classic owner-vs-monster path.
                    var scenarioTarget = options.AdventurerDuel
                        ? enemyFighter
                        : owner.Fighter;
                    CombatRuntimeScenario.Apply(
                        options,
                        run,
                        duel,
                        scenarioTarget,
                        adventurerFighter,
                        enemyFighter);
                }

                if (!ShouldStartFightAfterScenarioSetup(options, run))
                    return run;

                CombatRuntimeEdgeScenario.Apply(
                    options,
                    run,
                    fight,
                    adventurerFighter,
                    enemyFighter);
                ApplyAdventurerStartingLife(options, adventurerFighter);
                // Runtime duels already emit their own JSON report; keep the
                // live AIDecisionLogs folder reserved for real prod fights.
                var previousDecisionLogging = AdventurerAISettings.EnableDecisionLogging;
                AdventurerAISettings.EnableDecisionLogging = false;
                try
                {
                    fight.StartFighting();
                }
                finally
                {
                    AdventurerAISettings.EnableDecisionLogging = previousDecisionLogging;
                }
                run.FightStarted = run.FightStarted || fight.State == FightState.Fighting || fight.IsStarted;

                DriveFight(options, run, fight, owner);
                run.StopReason = GetStopReason(options, run, fight);
                lock (turnStateSync)
                {
                    foreach (var active in activeTurns.ToArray())
                    {
                        while (active.Value.Count > 0)
                        {
                            CompleteAdventurerTurn(
                                run,
                                active.Value.Dequeue(),
                                active.Key,
                                fight,
                                client.Recorder,
                                run.StopReason == "fight-ended" ? "fight-ended" : "turn-ended",
                                active.Key == adventurerFighter);
                        }

                        activeTurns.Remove(active.Key);
                    }
                }
                run.FinalOwnedBombCells.AddRange(adventurerFighter.Bombs
                    .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null)
                    .Select(bomb => (int)bomb.Cell.Id));
                run.FinalAdventurerCellId = adventurerFighter.Cell?.Id ?? -1;
                run.FinalAdventurerAp = adventurerFighter.AP;
                run.FinalAdventurerMp = adventurerFighter.MP;
                run.FinalEnemyCellId = enemyFighter?.Cell?.Id ?? -1;
                run.FinalEnemyLife = enemyFighter?.LifePoints ?? 0;
                run.EndTurn = run.TimelineTurnCount;
                var excludedOwner = options.MonsterId > 0 ? owner.Fighter : null;
                run.FinalAlliedActors.AddRange(CaptureFinalActors(
                    adventurerFighter.Team,
                    excludedOwner));
                run.FinalEnemyActors.AddRange(CaptureFinalActors(
                    enemyFighter.Team,
                    excludedOwner));
                var combatResult = CombatRuntimeResultClassifier.Classify(
                    run.FightCreated,
                    run.FightStarted,
                    run.TechnicalError,
                    run.StopReason,
                    run.FinalAlliedActors,
                    run.FinalEnemyActors);
                // La fin de combat remet les acteurs a l'etat de depart (PV, vie) : relire
                // les survivants apres coup donne un faux "draw" quand les perdants sont
                // ressuscites. Le vainqueur determine par le combat lui-meme fait foi.
                if (combatResult.Result != "invalid"
                    && fight.State == FightState.Ended
                    && !fight.Draw
                    && fight.Winners != null)
                {
                    var alliedWon = fight.Winners == adventurerFighter.Team;
                    combatResult = new CombatRuntimeResultState
                    {
                        Result = alliedWon ? "win" : "loss",
                        WinningTeam = alliedWon ? "allied" : "enemy"
                    };
                }
                run.Result = combatResult.Result;
                run.WinningTeam = combatResult.WinningTeam;
                var turnProgress = GetTurnProgress(options, run);
                run.FightEndedBeforeRequestedTurns = turnProgress < options.Turns
                    && (run.FightEnded || fight.State != FightState.Fighting);

                CopyRecorder(run, client.Recorder);
                CopyDecisionTrace(run, adventurerFighter);

                if (!options.Manual
                    && !options.TraceMode
                    && turnProgress < options.Turns
                    && !run.FightEnded
                    && fight.State == FightState.Fighting
                    && !run.FightEndedBeforeRequestedTurns)
                    run.Violations.Add(CombatRuntimeViolation.System("COMBAT_RUNTIME_TURN_COUNT_SHORT", "Runtime turn count was " + turnProgress + " instead of " + options.Turns));
            }
            catch (Exception ex)
            {
                run.TechnicalError = true;
                run.TechnicalErrorMessage = ex.ToString();
                run.StopReason = "technical-error";
                run.Violations.Add(CombatRuntimeViolation.System("COMBAT_RUNTIME_EXCEPTION", ex.ToString()));
            }
            finally
            {
                Cleanup(fight, owner, alliedAdventurers, enemyAdventurers, run);
            }

            if (run.StopReason == "not-started")
                run.StopReason = run.Violations.Count > 0 ? "technical-error" : "runtime-timeout";

            // The FightEnded callback can arrive just after the polling loop
            // computed its stop reason.  In that race the active turn is
            // flushed as "turn-ended" and the old short-count violation is
            // no longer meaningful: the fight really did finish early.
            // Cleanup waits for the fight state to become Ended, so use that
            // state as a second source of truth when the callback flag lost the
            // race with the turn capture.
            var fightEnded = run.FightEnded || fight?.State == FightState.Ended;
            if (fightEnded)
            {
                run.FightEnded = true;
                run.FightEndedBeforeRequestedTurns = options != null
                    && GetTurnProgress(options, run) < options.Turns;
                if (run.FightEndedBeforeRequestedTurns)
                    run.StopReason = "fight-ended";
                run.Violations.RemoveAll(violation => violation != null
                    && violation.Code == "COMBAT_RUNTIME_TURN_COUNT_SHORT");
            }

            run.StallReports.Clear();
            run.StallReports.AddRange(CombatRuntimeRules.FindStalls(run));
            CombatRuntimeRules.PromoteStallsToViolations(run);
            CombatRuntimeReport.EnrichRunMetadata(run, options);
            run.Verdict = CombatRuntimeReport.BuildRunVerdict(options, run);
            return run;
        }

        internal static int CalculateStartingDamageTaken(
            int maximumLife,
            int lifePercent)
        {
            maximumLife = Math.Max(1, maximumLife);
            var desiredLife = Math.Max(
                1,
                maximumLife * Math.Max(1, Math.Min(lifePercent, 100)) / 100);
            return maximumLife - desiredLife;
        }

        private static void ApplyAdventurerStartingLife(
            CombatRuntimeOptions options,
            CompanionActor adventurerFighter)
        {
            if (options == null
                || adventurerFighter?.Stats == null
                || options.AdventurerLifePercent >= 100)
            {
                return;
            }

            var maximumLife = Math.Max(1, adventurerFighter.MaxLifePoints);
            adventurerFighter.Stats.Health.DamageTaken =
                CalculateStartingDamageTaken(
                    maximumLife,
                    options.AdventurerLifePercent);
        }

        private static FightPvM CreateMonsterFight(
            CombatRuntimeOptions options,
            Stump.Server.WorldServer.Game.Maps.Map map,
            CombatRuntimeProbeCharacter owner,
            IReadOnlyList<BotCharacter> alliedAdventurers,
            IReadOnlyList<BotCharacter> enemyAdventurers,
            CombatRuntimeRun run,
            out CompanionActor adventurerFighter,
            out List<CompanionActor> alliedAdventurerFighters,
            out List<CompanionActor> enemyAdventurerFighters,
            out List<FightActor> enemyFighters)
        {
            adventurerFighter = null;
            alliedAdventurerFighters = new List<CompanionActor>();
            enemyAdventurerFighters = new List<CompanionActor>();
            enemyFighters = new List<FightActor>();

            var grade = MonsterManager.Instance.GetMonsterGrade(options.MonsterId, options.MonsterGrade);
            if (grade == null)
            {
                run.Violations.Add(CombatRuntimeViolation.System(
                    "COMBAT_RUNTIME_MISSING_MONSTER",
                    "Missing monster " + options.MonsterId + " grade " + options.MonsterGrade));
                return null;
            }

            var alliedMonsterCount = Math.Max(0, options.AlliedMonsterCount);
            var enemyMonsterCount = options.EffectiveEnemyMonsterCount;
            var usedCells = new HashSet<int> { options.CellId };
            var alliedCells = new List<Cell>();
            var enemyCells = new List<Cell>();
            var adventurerCellId = options.AdventurerCellId;
            for (var index = 0; index < alliedAdventurers.Count; index++)
            {
                var cell = index == 0
                    ? ResolveFightCell(map, adventurerCellId, usedCells, "adventurer", run)
                    : ResolveNearbyFightCell(map, alliedCells[0], usedCells, "adventurer", run);
                if (cell == null)
                    return null;
                alliedCells.Add(cell);
                usedCells.Add(cell.Id);
            }

            for (var index = 0; index < alliedMonsterCount; index++)
            {
                var cell = ResolveNearbyFightCell(map, alliedCells.FirstOrDefault() ?? map.Cells[options.CellId], usedCells, "allied-monster", run);
                if (cell == null)
                    return null;
                alliedCells.Add(cell);
                usedCells.Add(cell.Id);
            }

            for (var index = 0; index < enemyMonsterCount; index++)
            {
                var cell = index == 0
                    ? ResolveFightCell(map, options.EnemyCellId, usedCells, "enemy", run)
                    : ResolveNearbyFightCell(map, enemyCells[0], usedCells, "enemy", run);
                if (cell == null)
                    return null;
                enemyCells.Add(cell);
                usedCells.Add(cell.Id);
            }

            for (var index = 0; index < enemyAdventurers.Count; index++)
            {
                var cell = index == 0 && options.OpponentCellId >= 0
                    ? ResolveFightCell(map, options.OpponentCellId, usedCells, "opponent", run)
                    : ResolveNearbyFightCell(
                        map,
                        enemyCells.FirstOrDefault() ?? map.Cells[options.CellId],
                        usedCells,
                        "opponent",
                        run);
                if (cell == null)
                    return null;
                enemyCells.Add(cell);
                usedCells.Add(cell.Id);
            }

            if (enemyCells.Count == 0)
            {
                run.Violations.Add(CombatRuntimeViolation.System(
                    "COMBAT_RUNTIME_NO_ENEMY_ACTOR",
                    "No enemy monster or adventurer was requested"));
                return null;
            }

            var alliedGroup = alliedMonsterCount > 0
                ? new MonsterGroup(CombatRuntimeCliDefaults.OwnerId + 10000 + options.Iteration, new ObjectPosition(map, alliedCells.First(), DirectionsEnum.DIRECTION_EAST))
                : null;
            var enemyGroup = enemyMonsterCount > 0
                ? new MonsterGroup(CombatRuntimeCliDefaults.OwnerId + options.Iteration, new ObjectPosition(map, enemyCells.First(), DirectionsEnum.DIRECTION_WEST))
                : null;
            var alliedMonsters = new List<Monster>();
            var enemyMonsters = new List<Monster>();
            var alliedMonsterFighters = new List<FightActor>();
            var enemyMonsterFighters = new List<FightActor>();
            for (var index = 0; index < alliedMonsterCount; index++)
            {
                var monster = new Monster(grade, alliedGroup);
                alliedGroup.AddMonster(monster);
                alliedMonsters.Add(monster);
            }
            for (var index = 0; index < enemyMonsterCount; index++)
            {
                var monster = new Monster(grade, enemyGroup);
                enemyGroup.AddMonster(monster);
                enemyMonsters.Add(monster);
            }

            var fight = FightManager.Instance.CreatePvMFight(map);
            if (options.SmartPrepPlacement)
            {
                // Keep real map placement zones so the planner has room to choose.
                var challengerCells = map.GetRedFightPlacement().ToList();
                if (challengerCells.All(cell => cell.Id != options.CellId))
                    challengerCells.Insert(0, map.Cells[options.CellId]);
                foreach (var cell in alliedCells)
                {
                    if (challengerCells.All(existing => existing.Id != cell.Id))
                        challengerCells.Add(cell);
                }

                var defenderCells = map.GetBlueFightPlacement().ToList();
                foreach (var cell in enemyCells)
                {
                    if (defenderCells.All(existing => existing.Id != cell.Id))
                        defenderCells.Add(cell);
                }

                fight.ChallengersTeam.SetPlacementCells(challengerCells.ToArray());
                fight.DefendersTeam.SetPlacementCells(defenderCells.ToArray());
            }
            else
            {
                fight.ChallengersTeam.SetPlacementCells(new[] { map.Cells[options.CellId] }.Concat(alliedCells).ToArray());
                fight.DefendersTeam.SetPlacementCells(enemyCells.ToArray());
            }
            var ownerFighter = owner.CreateFighter(fight.ChallengersTeam);
            fight.ChallengersTeam.AddFighter(ownerFighter);

            for (var index = 0; index < alliedAdventurers.Count; index++)
            {
                var fighter = CreateAdventurerFighter(
                    alliedAdventurers[index],
                    fight.ChallengersTeam,
                    fight,
                    options.UseAlternateVariants);
                if (fighter == null)
                    return null;
                alliedAdventurerFighters.Add(fighter);
                if (index == 0)
                    adventurerFighter = fighter;
            }
            for (var index = 0; index < alliedMonsters.Count; index++)
            {
                var fighter = alliedMonsters[index].CreateFighter(fight.ChallengersTeam);
                fight.ChallengersTeam.AddFighter(fighter);
                alliedMonsterFighters.Add(fighter);
            }
            for (var index = 0; index < enemyMonsters.Count; index++)
            {
                var fighter = enemyMonsters[index].CreateFighter(fight.DefendersTeam);
                fight.DefendersTeam.AddFighter(fighter);
                enemyMonsterFighters.Add(fighter);
                enemyFighters.Add(fighter);
                if (options.TargetHp > 0 && fighter.Stats != null)
                {
                    fighter.Stats.Health.Base = options.TargetHp;
                    fighter.Stats[PlayerFields.Vitality].Base = 0;
                    fighter.Stats.Health.DamageTaken = 0;
                }
            }
            for (var index = 0; index < enemyAdventurers.Count; index++)
            {
                var fighter = CreateAdventurerFighter(enemyAdventurers[index], fight.DefendersTeam, fight, false);
                if (fighter == null)
                    return null;
                enemyAdventurerFighters.Add(fighter);
                enemyFighters.Add(fighter);
            }

            ownerFighter.Position.Cell = map.Cells[options.CellId];
            for (var index = 0; index < alliedAdventurerFighters.Count; index++)
                alliedAdventurerFighters[index].Position.Cell = alliedCells[index];
            for (var index = 0; index < enemyAdventurerFighters.Count; index++)
                enemyAdventurerFighters[index].Position.Cell = enemyCells[enemyMonsterCount + index];
            for (var index = 0; index < alliedMonsters.Count; index++)
                alliedMonsterFighters[index].Position.Cell = alliedCells[alliedAdventurers.Count + index];
            for (var index = 0; index < enemyMonsterFighters.Count; index++)
                enemyMonsterFighters[index].Position.Cell = enemyCells[index];

            run.EnemyMonsterId = options.MonsterId;
            run.EnemyMonsterGrade = options.MonsterGrade;
            run.EnemyFighterCreated = enemyFighters.Count > 0;

            if (options.Seed.HasValue)
                fight.PlacementRandom = new Random(options.Seed.Value);

            var previousSmartPrep = AdventurerAISettings.EnablePrepPlacement;
            // Avoid planning against the pre-owner random cell; enable after owner placement.
            AdventurerAISettings.EnablePrepPlacement = false;

            try
            {
                fight.StartPlacement();
                ownerFighter.ChangePrePlacement(map.Cells[options.CellId]);

                for (var index = 0; index < enemyAdventurerFighters.Count; index++)
                    enemyAdventurerFighters[index].ChangePrePlacement(enemyCells[enemyMonsterCount + index]);
                for (var index = 0; index < alliedMonsterCount; index++)
                {
                    alliedMonsterFighters[index].ChangePrePlacement(alliedCells[alliedAdventurers.Count + index]);
                }
                for (var index = 0; index < enemyMonsterCount; index++)
                    enemyMonsterFighters[index].ChangePrePlacement(enemyCells[index]);

                if (options.SmartPrepPlacement)
                {
                    AdventurerAISettings.EnablePrepPlacement = true;
                    AdventurerPrepPlacementService.Instance.OnPlacementStarted(fight);
                }
                else
                {
                    for (var index = 0; index < alliedAdventurerFighters.Count; index++)
                        alliedAdventurerFighters[index].ChangePrePlacement(alliedCells[index]);
                }
            }
            finally
            {
                AdventurerAISettings.EnablePrepPlacement = previousSmartPrep;
            }

            if (adventurerFighter != null)
                run.PrepAdventurerCellId = adventurerFighter.Cell?.Id ?? -1;

            return fight;
        }

        private static FightDuel CreateAdventurerDuelFight(
            CombatRuntimeOptions options,
            Stump.Server.WorldServer.Game.Maps.Map map,
            CombatRuntimeProbeCharacter owner,
            IReadOnlyList<BotCharacter> alliedAdventurers,
            IReadOnlyList<BotCharacter> enemyAdventurers,
            CombatRuntimeRun run,
            out CompanionActor adventurerFighter,
            out List<CompanionActor> alliedAdventurerFighters,
            out List<CompanionActor> enemyAdventurerFighters)
        {
            adventurerFighter = null;
            alliedAdventurerFighters = new List<CompanionActor>();
            enemyAdventurerFighters = new List<CompanionActor>();

            var usedCells = new HashSet<int>();
            var alliedCells = new List<Cell>();
            var enemyCells = new List<Cell>();
            for (var index = 0; index < alliedAdventurers.Count; index++)
            {
                var cell = index == 0
                    ? ResolveFightCell(map, options.AdventurerCellId >= 0 ? options.AdventurerCellId : options.CellId, usedCells, "adventurer", run)
                    : ResolveNearbyFightCell(map, alliedCells[0], usedCells, "adventurer", run);
                if (cell == null)
                    return null;
                alliedCells.Add(cell);
                usedCells.Add(cell.Id);
            }
            for (var index = 0; index < enemyAdventurers.Count; index++)
            {
                var cell = index == 0
                    ? ResolveDuelOpponentCell(map, options.OpponentCellId, alliedCells.FirstOrDefault(), usedCells, run)
                    : ResolveNearbyFightCell(map, enemyCells[0], usedCells, "opponent", run);
                if (cell == null)
                    return null;
                enemyCells.Add(cell);
                usedCells.Add(cell.Id);
            }

            if (enemyCells.Count == 0)
                return null;

            var fight = FightManager.Instance.CreateDuel(map);
            fight.IsAdventurerDuel = true;
            fight.IsCombatRuntimeDuel = true;
            fight.ChallengersTeam.SetPlacementCells(alliedCells.ToArray());
            fight.DefendersTeam.SetPlacementCells(enemyCells.ToArray());
            foreach (var allied in alliedAdventurers)
            {
                var fighter = CreateAdventurerFighter(
                    allied,
                    fight.ChallengersTeam,
                    fight,
                    options.UseAlternateVariants);
                if (fighter == null)
                    return null;
                alliedAdventurerFighters.Add(fighter);
            }
            foreach (var enemy in enemyAdventurers)
            {
                var fighter = CreateAdventurerFighter(enemy, fight.DefendersTeam, fight, false);
                if (fighter == null)
                    return null;
                enemyAdventurerFighters.Add(fighter);
            }

            if (options.TargetHp > 0)
            {
                foreach (var fighter in alliedAdventurerFighters.Concat(enemyAdventurerFighters))
                {
                    if (fighter?.Stats == null)
                        continue;

                    fighter.Stats.Health.Base = options.TargetHp;
                    fighter.Stats[PlayerFields.Vitality].Base = 0;
                    fighter.Stats.Health.DamageTaken = 0;
                }
            }

            adventurerFighter = alliedAdventurerFighters.FirstOrDefault();
            run.EnemyFighterCreated = enemyAdventurerFighters.Count > 0;

            if (options.Seed.HasValue)
                fight.PlacementRandom = new Random(options.Seed.Value);

            fight.StartPlacement();
            for (var index = 0; index < alliedAdventurerFighters.Count; index++)
                alliedAdventurerFighters[index].ChangePrePlacement(alliedCells[index]);
            for (var index = 0; index < enemyAdventurerFighters.Count; index++)
                enemyAdventurerFighters[index].ChangePrePlacement(enemyCells[index]);
            return fight;
        }

        private static Cell ResolveDuelOpponentCell(
            Stump.Server.WorldServer.Game.Maps.Map map,
            int requestedCellId,
            Cell adventurerCell,
            ISet<int> usedCells,
            CombatRuntimeRun run)
        {
            if (requestedCellId >= 0)
                return ResolveFightCell(map, requestedCellId, usedCells, "opponent", run);

            if (map?.Cells == null || adventurerCell == null)
                return ResolveFightCell(map, requestedCellId, usedCells, "opponent", run);

            var adventurerPoint = new MapPoint(adventurerCell);
            var fallback = map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && !usedCells.Contains(cell.Id))
                .OrderBy(cell => Math.Abs((int)adventurerPoint.ManhattanDistanceTo(new MapPoint(cell)) - 8))
                .ThenBy(cell => cell.Id)
                .FirstOrDefault();
            if (fallback != null)
                return fallback;

            return ResolveFightCell(map, requestedCellId, usedCells, "opponent", run);
        }

        private static BotCharacter CreateRuntimeAdventurer(
            CombatRuntimeProbeCharacter owner,
            Stump.Server.WorldServer.Game.Maps.Map map,
            PlayableBreedEnum breed,
            ElementType element,
            int level,
            bool manual,
            int initiative)
        {
            var adventurer = new BotCharacter(owner, breed, (ushort)Math.Min(ushort.MaxValue, Math.Max(1, level)))
            {
                AdventurerManualMode = manual,
                ForcedElement = element
            };
            adventurer.Stats[PlayerFields.Initiative].Additional = initiative;
            CombatRuntimeReflection.SetCharacterRuntimeFlag(adventurer, "m_inWorld", true);
            CombatRuntimeReflection.SetCharacterPrivateProperty(adventurer, "IsLoggedIn", true);
            map.Enter(adventurer);
            return adventurer;
        }

        private static CompanionActor CreateAdventurerFighter(
            BotCharacter adventurer,
            FightTeam team,
            IFight fight,
            bool useAlternateVariants)
        {
            if (adventurer == null || team == null || fight == null)
                return null;

            AdventurerEquipmentSelector.EnsureEquipped(adventurer, adventurer.ForcedElement);
            var spells = BuildRuntimeAdventurerSpellLoadout(adventurer, useAlternateVariants);
            var fighter = new CompanionActor(
                adventurer,
                team,
                adventurer.Look,
                spells,
                (byte)adventurer.Id,
                fight.GetNextContextualId());
            fighter.IsInManualMode = adventurer.AdventurerManualMode;
            fighter.ForcedElement = adventurer.ForcedElement;
            team.AddFighter(fighter);
            adventurer.NextMap = fight.Map;
            fight.Map.Leave(adventurer);
            adventurer.Companion = fighter;
            return fighter;
        }

        internal static List<Spell> BuildRuntimeAdventurerSpellLoadout(
            BotCharacter adventurer,
            bool useAlternateVariants)
        {
            if (adventurer == null)
                return new List<Spell>();

            var breed = BreedManager.Instance?.GetBreed((int)adventurer.BreedId);
            if (breed?.Spells == null)
            {
                return adventurer.Spells.GetSpells()
                    .Where(spell => spell != null && spell.Template != null)
                    .Select(spell => new Spell(spell.Template, (byte)spell.CurrentLevel))
                    .ToList();
            }

            var pairSpellIds = new HashSet<int>(breed.Spells
                .Where(entry => entry != null)
                .SelectMany(entry => new[] { entry.Spell, entry.VariantId })
                .Where(id => id > 0));
            var selectedIds = BotCharacter.ResolveAdventurerBreedSpellIds(
                    breed.Spells,
                    adventurer.Level,
                    useAlternateVariants)
                .ToArray();
            var result = new List<Spell>();

            foreach (var spellId in selectedIds)
            {
                var template = SpellManager.Instance.GetSpellTemplate(spellId);
                if (template == null)
                    continue;

                var level = ResolveRuntimeSpellLevel(spellId, adventurer.Level);
                if (level > 0)
                    result.Add(new Spell(template, level));
            }

            // Keep documented utility spells that are not one of the selectable
            // breed variant roots (e.g. Roublabot). They are part of the real AI
            // loadout but must not replace either side of a selectable pair.
            result.AddRange(adventurer.Spells.GetSpells()
                .Where(spell => spell != null
                    && spell.Template != null
                    && !pairSpellIds.Contains(spell.Id)
                    && result.All(existing => existing.Id != spell.Id))
                .Select(spell => new Spell(spell.Template, (byte)spell.CurrentLevel)));

            return result.OrderBy(spell => spell.Id).ToList();
        }

        private static byte ResolveRuntimeSpellLevel(int spellId, int characterLevel)
        {
            var count = SpellManager.Instance.GetSpellLevels(spellId)
                .Count(level => level.MinPlayerLevel <= characterLevel);
            return (byte)Math.Min(byte.MaxValue, Math.Max(0, count));
        }

        private static Cell ResolveFightCell(
            Stump.Server.WorldServer.Game.Maps.Map map,
            int requestedCellId,
            ISet<int> usedCells,
            string actorName,
            CombatRuntimeRun run)
        {
            if (requestedCellId >= 0)
            {
                if (requestedCellId >= map.Cells.Length
                    || map.Cells[requestedCellId] == null
                    || !map.Cells[requestedCellId].Walkable
                    || usedCells.Contains(requestedCellId))
                {
                    run.Violations.Add(CombatRuntimeViolation.System(
                        "COMBAT_RUNTIME_INVALID_" + actorName.ToUpperInvariant() + "_CELL",
                        "Invalid " + actorName + " cell " + requestedCellId + " on map " + map.Id));
                    return null;
                }

                return map.Cells[requestedCellId];
            }

            var fallback = map.Cells.FirstOrDefault(cell =>
                cell != null && cell.Walkable && !usedCells.Contains(cell.Id));
            if (fallback == null)
            {
                run.Violations.Add(CombatRuntimeViolation.System(
                    "COMBAT_RUNTIME_NO_" + actorName.ToUpperInvariant() + "_CELL",
                    "No free walkable cell found for " + actorName + " on map " + map.Id));
            }

            return fallback;
        }

        private static Cell ResolveNearbyFightCell(
            Stump.Server.WorldServer.Game.Maps.Map map,
            Cell anchor,
            ISet<int> usedCells,
            string actorName,
            CombatRuntimeRun run)
        {
            if (anchor == null)
                return ResolveFightCell(map, -1, usedCells, actorName, run);

            var anchorPoint = MapPoint.GetPoint(anchor);
            var nearby = map.Cells
                .Where(cell => cell != null && cell.Walkable && !usedCells.Contains(cell.Id))
                .OrderBy(cell => anchorPoint.ManhattanDistanceTo(MapPoint.GetPoint(cell)))
                .FirstOrDefault();
            if (nearby == null)
            {
                run.Violations.Add(CombatRuntimeViolation.System(
                    "COMBAT_RUNTIME_NO_" + actorName.ToUpperInvariant() + "_CELL",
                    "No free walkable cell found for " + actorName + " near cell " + anchor.Id + " on map " + map.Id));
            }

            return nearby;
        }

        private static string GetStopReason(CombatRuntimeOptions options, CombatRuntimeRun run, IFight fight)
        {
            if (run.TechnicalError)
                return "technical-error";
            if (fight == null)
                return "fight-not-created";
            if (run.TurnCapReached || GetTurnProgress(options, run) >= options.Turns)
                return "turn-cap";
            if (fight.State == FightState.Ended || run.FightEnded)
                return "fight-ended";
            return "runtime-timeout";
        }

        internal static IEnumerable<CombatRuntimeFinalActorState> CaptureFinalActors(
            FightTeam team,
            FightActor ownerFighter)
        {
            // Snapshot the team first: the fight can still be settling when the
            // report is built (a summon dying on the final action mutates the
            // collection), and enumerating it live threw
            // "Collection was modified" for the Feca long duel.
            var fighters = (team?.Fighters ?? Enumerable.Empty<FightActor>()).ToArray();

            return fighters
                .Where(actor => actor != null)
                .Select(actor => new CombatRuntimeFinalActorState
                {
                    ActorId = actor.Id,
                    Name = actor.GetType().Name + "#" + actor.Id,
                    ActorType = actor.GetType().Name,
                    Breed = ResolveFinalActorBreed(actor),
                    LifePoints = actor.LifePoints,
                    MaxLifePoints = actor.MaxLifePoints,
                    Alive = actor.IsAlive(),
                    Summoned = actor.IsSummoned(),
                    Owner = actor == ownerFighter
                })
                .ToArray();
        }

        internal static CombatRuntimeSpellCoverageActor CaptureSpellCoverageActor(
            CompanionActor actor,
            bool allied)
        {
            if (actor == null)
                return null;

            var dominantElement = AdventurerElementResolver.Resolve(
                actor.Stats,
                actor.ForcedElement);
            // Coverage must describe the loadout that is actually fighting. A
            // test-only context has no Fighter, so BreedElementPriorityRegistry
            // falls back to its configured/base ids and reports stale dominant
            // spell ids when CombatRuntime equips the alternate variant side.
            // Use the same live context as the AI so semantic element routing is
            // resolved from actor.CompanionSpell (base or alternate profile).
            var context = AdventurerContext.FromFighter(
                actor,
                actor.Brain as AdventurerBrain);
            var companionSpells = (actor.CompanionSpell ?? new List<Spell>())
                .Where(spell => spell != null)
                .GroupBy(spell => spell.Id)
                .Select(group => group
                    .OrderByDescending(spell => spell.CurrentLevel)
                    .First())
                .OrderBy(spell => spell.Id)
                .ToArray();
            var learnedSemantics = companionSpells
                .Where(spell => spell.CurrentSpellLevel != null)
                .Select(SpellSemanticCache.Get)
                .Where(semantic => semantic != null)
                .ToArray();
            var learnedSpells = companionSpells
                .Select(spell => new CombatRuntimeLearnedSpell
                {
                    SpellId = spell.Id,
                    SpellLevel = spell.CurrentLevel,
                    Name = spell.Name
                })
                .ToList();

            return new CombatRuntimeSpellCoverageActor
            {
                ActorId = actor.Id,
                Allied = allied,
                Breed = actor.Breed.ToString(),
                Element = dominantElement.ToString(),
                Level = actor.Level,
                LearnedSpells = learnedSpells,
                DominantElementSpellIds = ResolveCoverageDominantElementSpellIds(
                    actor.Breed,
                    dominantElement,
                    actor.Level,
                    BreedElementPriorityRegistry.GetDominantElementSpells(context),
                    learnedSemantics).ToList()
            };
        }

        public static IReadOnlyList<int> ResolveCoverageDominantElementSpellIds(
            PlayableBreedEnum breed,
            AdventurerElement dominantElement,
            ushort level,
            IEnumerable<int> configuredDominantSpellIds,
            IEnumerable<SpellSemantic> learnedSemantics)
        {
            var configured = (configuredDominantSpellIds ?? new int[0])
                .Distinct()
                .ToArray();
            if (breed != PlayableBreedEnum.Sadida
                || dominantElement != AdventurerElement.Air)
            {
                return configured;
            }

            var route = SadidaTacticalEvaluator.EvaluateRoute(
                new SadidaElementSnapshot
                {
                    Level = level,
                    RequestedElement = dominantElement,
                    LearnedSpells = (learnedSemantics ?? new SpellSemantic[0])
                        .Where(semantic => semantic != null)
                        .ToArray()
                });
            return SadidaTacticalEvaluator.OrderDominantDamageSpells(
                route,
                configured);
        }

        private static string ResolveFinalActorBreed(FightActor actor)
        {
            var companion = actor as CompanionActor;
            if (companion != null)
                return companion.Master?.BreedId.ToString();

            var character = actor as CharacterFighter;
            return character?.Character?.BreedId.ToString();
        }

        private static int GetTurnProgress(CombatRuntimeOptions options, CombatRuntimeRun run)
        {
            return options != null && options.AdventurerDuel
                ? run.TimelineTurnCount
                : run.AdventurerTurnCount;
        }

        private static void DriveFight(CombatRuntimeOptions options, CombatRuntimeRun run, IFight fight, CombatRuntimeProbeCharacter owner)
        {
            if (options.Manual)
                return;

            var stopwatch = Stopwatch.StartNew();
            var timeoutMs = options.RuntimeTimeoutMs > 0
                ? options.RuntimeTimeoutMs
                : CombatRuntimeScenario.IsEliotropeScenario(options.Scenario)
                  || options.Breed == PlayableBreedEnum.Eliotrope
                    ? Math.Max(10000, options.Turns * 10000)
                    : Math.Max(3000, options.Turns * 3000);
            while (fight.State == FightState.Fighting &&
                   (options.AdventurerDuel ? !run.TurnCapReached : GetTurnProgress(options, run) < options.Turns) &&
                   stopwatch.ElapsedMilliseconds < timeoutMs)
            {
                var ownerFightActor = owner.Fighter;
                if (!run.TurnCapReached && ownerFightActor != null && fight.ReadyChecker != null)
                {
                    fight.ReadyChecker.ToggleReady(ownerFightActor, true);
                    Thread.Sleep(10);
                    continue;
                }

                if (ownerFightActor != null &&
                    fight.FighterPlaying == ownerFightActor &&
                    ownerFightActor.IsFighterTurn())
                {
                    // Execute scripted enemy actions for this turn
                    var nextEnemyTurn = run.OwnerAutoPasses + 1;
                    foreach (var scriptedAction in run.EnemyScriptActions)
                    {
                        if (scriptedAction.EnemyTurn == nextEnemyTurn)
                        {
                            var targetCell = fight.Map.Cells[scriptedAction.TargetCellId];
                            if (targetCell != null)
                            {
                                ownerFightActor.Position.Cell = targetCell;

                                // Disable any portal on the target cell (neutralization)
                                var portal = fight.GetTriggers(targetCell)
                                    .OfType<Portal>()
                                    .FirstOrDefault(p => p.IsActive);
                                if (portal != null)
                                {
                                    portal.IsNeutral = true;
                                    portal.Disable();
                                }
                            }
                        }
                    }

                    run.OwnerAutoPasses++;
                    ContextHandler.HandleGameFightTurnFinishMessage(owner.Client, new GameFightTurnFinishMessage());
                    // The headless owner has no client loop to acknowledge the
                    // ready check on the next tick. Acknowledge it immediately
                    // so every simulated round does not waste one full second.
                    fight.ReadyChecker?.ToggleReady(ownerFightActor, true);
                    WaitForCondition(
                        () => fight.State != FightState.Fighting ||
                              fight.FighterPlaying != ownerFightActor,
                        100);
                    continue;
                }

                Thread.Sleep(10);
            }

        }

        private static void CopyRecorder(CombatRuntimeRun run, CombatRuntimeRecorder recorder)
        {
            run.Actions.AddRange(recorder.Actions);
            run.SerializedMessages = recorder.SerializedMessages;
            run.SerializationErrors = recorder.SerializationErrors;
            run.MessageTypes = recorder.MessageTypes();
            run.SpellCastMessages = run.Actions.Count(entry => entry.Kind == "spell");
            run.MovementMessages = run.Actions.Count(entry => entry.Kind == "move");
            run.MarkCellMessages = run.Actions.Count(entry => entry.Kind == "mark");
            run.PortalActivationMessages = run.Actions.Count(entry => entry.Kind == "markActivation");
            run.LifeLostMessages = run.Actions.Count(entry => entry.Kind == "lifeLost");
        }

        internal static bool ShouldWaitForExecutionCallback(string executionStatus)
        {
            return string.Equals(executionStatus, "started", StringComparison.Ordinal);
        }

        private static void CopyDecisionTrace(CombatRuntimeRun run, CompanionActor adventurerFighter)
        {
            if (run.DecisionTrace.Count > 0)
                return;

            var brain = adventurerFighter?.Brain as AdventurerBrain;
            if (brain?.LastTrace?.Entries == null)
                return;

            run.DecisionTrace.AddRange(brain.LastTrace.Entries);
            run.PolicyEvents.AddRange(brain.LastTrace.MovementPolicyEvents.Select(policyEvent =>
                CombatRuntimePolicyEvent.From(policyEvent)));
            run.AdventurerTurnDurationsMs.AddRange(brain.TurnDurationsMs);
        }

        private static CombatRuntimeLegalAttackOpportunity FindDirectLegalDamageOpportunity(
            CompanionActor adventurer,
            IFight fight)
        {
            if (adventurer?.Spells == null || fight == null)
                return null;

            var dominantElement = AdventurerElementResolver.Resolve(
                adventurer.Stats,
                adventurer.ForcedElement);

            // Use the same target filter and cast-plan rules as the live AI.
            // CanCastSpell alone also considers blocked summons and spells that
            // the fallback executor will reject, which made the harness report
            // attacks that were not really available to the adventurer.
            var brain = adventurer.Brain as AdventurerBrain;
            var context = brain != null
                ? AdventurerContext.FromFighter(adventurer, brain)
                : null;
            var actionRules = context != null
                ? new AdventurerActions(context)
                : null;

            // Reuse the exact fallback-damage selector used by the live AI.
            // It already applies dominant-element, history, contract,
            // Eliotrope/Sram and special-class rules.  Rebuilding that list in
            // the harness caused false opportunities for setup spells and
            // masks that the real executor would reject.
            if (actionRules != null)
            {
                var choice = actionRules.FindBestLegalDirectDamageOpportunity();
                if (choice != null)
                {
                    return new CombatRuntimeLegalAttackOpportunity
                    {
                        SpellId = choice.Spell.Id,
                        TargetId = choice.Target != null ? choice.Target.Id : 0,
                        MovementCost = choice.Plan != null ? choice.Plan.MovementCost : 0
                    };
                }

                return null;
            }

            var enemies = (actionRules != null
                    ? AdventurerActions.GetPreferredEnemyTargets(context)
                    : fight.GetAllFighters())
                .Where(target => target != null
                    && target.IsAlive()
                    && target.Team != adventurer.Team
                    && target.Cell != null)
                .Take(8)
                .ToList();

            foreach (var spell in adventurer.Spells.Values)
            {
                var semantic = spell?.Semantic ?? SpellSemanticCache.Get(spell);
                if (!AdventurerActions.IsDirectOffensiveSpell(spell?.Id ?? 0, semantic))
                    continue;

                if (DominantElementOffensePolicy.IsOffDominantElementDamage(
                        dominantElement,
                        Enumerable.Empty<int>(),
                        spell.Id,
                        semantic))
                {
                    continue;
                }

                foreach (var enemy in enemies)
                {
                    var plan = actionRules?.FindCastPlan(spell.Id, enemy);
                    if (plan == null)
                        continue;

                    var resolvedCell = plan.CastCell ?? enemy.Cell;
                    if (actionRules != null
                        && (!actionRules.WouldDamageHitTarget(
                                spell.Id,
                                enemy,
                                resolvedCell,
                                plan.MoveCell ?? adventurer.Cell)
                            || !actionRules.CanUseFallbackPlan(spell, enemy, plan)))
                    {
                        continue;
                    }

                    if (actionRules != null || adventurer.CanCastSpell(spell, enemy.Cell) == SpellCastResult.OK)
                    {
                        return new CombatRuntimeLegalAttackOpportunity
                        {
                            SpellId = spell.Id,
                            TargetId = enemy.Id,
                            MovementCost = plan.MovementCost
                        };
                    }
                }
            }

            return null;
        }

        private static CombatRuntimeTurn CompleteAdventurerTurn(
            CombatRuntimeRun run,
            CombatRuntimeTurn turn,
            CompanionActor adventurerFighter,
            IFight fight,
            CombatRuntimeRecorder recorder,
            string endReason,
            bool analyzed)
        {
            if (turn == null)
                return null;

            var brain = adventurerFighter?.Brain as AdventurerBrain;
            var trace = brain?.ConsumeCompletedTurnTrace();
            if (turn.AiExecuted == null)
                turn.AiExecuted = trace != null;

            if (trace?.Entries != null)
            {
                turn.Decisions.AddRange(trace.Entries);
                if (analyzed)
                    run.DecisionTrace.AddRange(trace.Entries);
                else
                    run.OpponentDecisionTrace.AddRange(trace.Entries);
            }
            if (trace?.SpellRejections != null)
                turn.SpellRejections.AddRange(trace.SpellRejections);
            if (trace?.MovementPolicyEvents != null)
            {
                turn.PolicyEvents.AddRange(trace.MovementPolicyEvents.Select(policyEvent =>
                    CombatRuntimePolicyEvent.From(policyEvent)));
                if (analyzed)
                    run.PolicyEvents.AddRange(turn.PolicyEvents);
            }

            turn.Actions.AddRange(recorder.Actions.Where(action => action != null
                && action.AdventurerTurn == turn.Turn
                && action.AdventurerActorId == adventurerFighter.Id));
            recorder.EndAdventurerTurn(turn.Turn, adventurerFighter.Id);
            var hadObservedMovement = turn.Actions.Any(action => action != null
                && action.Kind == "move"
                && action.Steps > 0
                && action.ActorId == adventurerFighter.Id);
            turn.End = CombatRuntimeActorState.Capture(adventurerFighter, fight);

            // Re-evaluate the live board after movement. The start-of-turn
            // oracle can legitimately require a move; the second snapshot is
            // what proves that a direct attack became legal at the new cell.
            if (hadObservedMovement)
            {
                var afterMovement = FindDirectLegalDamageOpportunity(adventurerFighter, fight);
                if (afterMovement != null && afterMovement.MovementCost == 0)
                {
                    turn.HasDirectLegalDamageAfterMovement = true;
                    turn.DirectLegalDamageSpellIdAfterMovement = afterMovement.SpellId;
                    turn.DirectLegalDamageTargetIdAfterMovement = afterMovement.TargetId;
                    turn.DirectLegalDamageMovementCostAfterMovement = afterMovement.MovementCost;
                }
            }

            CombatRuntimeRules.AnnotateActionOutcomes(turn, adventurerFighter);

            if (turn.Start != null
                && turn.End != null
                && turn.Start.CellId != turn.End.CellId
                && !turn.Actions.Any(action => action != null && action.Kind == "move"))
            {
                turn.Actions.Add(new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = adventurerFighter.Id,
                    AdventurerActorId = adventurerFighter.Id,
                    AdventurerTurn = turn.Turn,
                    CellId = turn.Start.CellId,
                    EndCellId = turn.End.CellId,
                    Steps = Math.Max(1, (int)new MapPoint((short)turn.Start.CellId).ManhattanDistanceTo(new MapPoint((short)turn.End.CellId))),
                    MpCost = Math.Max(0, turn.Start.Mp - turn.End.Mp),
                    Display = "state-move startCell=" + turn.Start.CellId + " endCell=" + turn.End.CellId
                });
            }

            turn.EndReason = fight != null && (fight.State == FightState.Ended || run.FightEnded)
                ? "fight-ended"
                : endReason;
            if (brain != null && brain.TurnDurationsMs.Count >= turn.Turn)
                turn.DurationMs = brain.TurnDurationsMs[turn.Turn - 1];

            if (analyzed)
                run.AdventurerTurnDurationsMs.Add(turn.DurationMs);
            else
                run.OpponentTurnDurationsMs.Add(turn.DurationMs);
            run.Turns.Add(turn);
            return null;
        }

        private static void CaptureIopTurnProbe(CombatRuntimeRun run, CompanionActor adventurerFighter, int turn)
        {
            if (run == null
                || adventurerFighter == null
                || run.Breed != PlayableBreedEnum.Iop
                || adventurerFighter.Cell == null)
            {
                return;
            }

            var ctx = AdventurerContext.FromFighter(adventurerFighter, adventurerFighter.Brain as AdventurerBrain);
            var enemies = ctx.Enemies?
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .ToList() ?? new List<FightActor>();
            var nearestEnemy = enemies
                .OrderBy(enemy => adventurerFighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point))
                .ThenBy(enemy => enemy.Id)
                .FirstOrDefault();

            var probe = new CombatRuntimeIopTurnProbe
            {
                Turn = turn,
                StartCellId = adventurerFighter.Cell.Id,
                TargetCellId = nearestEnemy?.Cell?.Id ?? -1,
                DistanceToTarget = nearestEnemy != null
                    ? (int)adventurerFighter.Position.Point.ManhattanDistanceTo(nearestEnemy.Position.Point)
                    : -1,
                MinDistanceAfterNormalMove = ComputeMinDistanceAfterNormalMove(adventurerFighter, enemies)
            };

            FillReachableDamageProbe(ctx, probe);
            run.IopTurnProbes.Add(probe);
        }

        private static int ComputeMinDistanceAfterNormalMove(CompanionActor adventurerFighter, IReadOnlyList<FightActor> enemies)
        {
            if (adventurerFighter?.Fight == null || adventurerFighter.Cell == null || enemies == null || enemies.Count == 0)
                return -1;

            var origin = adventurerFighter.Position.Point;
            var best = enemies.Min(enemy => (int)origin.ManhattanDistanceTo(enemy.Position.Point));
            if (adventurerFighter.MP <= 0)
                return best;

            var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(adventurerFighter.Fight, adventurerFighter));
            foreach (var point in pathfinder.FindReachableCells(origin, adventurerFighter.MP)
                .Where(point => point != null)
                .GroupBy(point => point.CellId)
                .Select(group => group.First()))
            {
                var distance = enemies.Min(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point));
                if (distance < best)
                    best = distance;
            }

            return best;
        }

        private static void FillReachableDamageProbe(AdventurerContext ctx, CombatRuntimeIopTurnProbe probe)
        {
            if (ctx?.Fighter == null || probe == null)
                return;

            var actions = new AdventurerActions(ctx);
            var enemies = ctx.Enemies?
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .ToList() ?? new List<FightActor>();
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts == null
                    || facts.SpellId == 142
                    || facts.Semantic == null
                    || facts.Semantic.ApCost > ctx.Fighter.AP
                    || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
                {
                    continue;
                }

                foreach (var enemy in enemies)
                {
                    var plan = actions.FindCastPlan(facts.SpellId, enemy);
                    if (plan == null || actions.WouldHitAlly(facts.SpellId, plan.CastCell))
                        continue;

                    probe.CanDamageAfterNormalMove = true;
                    probe.BestDamageSpellId = facts.SpellId;
                    probe.BestDamageTargetCellId = enemy.Cell.Id;
                    probe.BestDamageMoveCellId = plan.MoveCell?.Id ?? ctx.Fighter.Cell.Id;
                    probe.BestDamageMovementCost = plan.MovementCost;
                    return;
                }
            }
        }

        private static void Cleanup(
            IFight fight,
            Character owner,
            IEnumerable<BotCharacter> alliedAdventurers,
            IEnumerable<BotCharacter> enemyAdventurers,
            CombatRuntimeRun run)
        {
            try
            {
                if (fight != null && fight.State != FightState.Ended)
                {
                    if (owner is CombatRuntimeProbeCharacter && owner.NextMap == null)
                        owner.NextMap = owner.Map;
                    fight.RemoveAllSpectators();
                    FinishRuntimeFight(fight);
                }

                // Complete fight disposal before putting runtime characters
                // back on the map. Restoring them first mutates Map.Clients
                // while RemoveFight is still enumerating the same actors.
                var ownerFighter = fight?.GetAllFighters<CharacterFighter>().FirstOrDefault();
                if (ownerFighter != null)
                    fight.ReadyChecker?.ToggleReady(ownerFighter, true);
                WaitForCondition(
                    () => fight == null || fight.State == FightState.Ended,
                    1000);

                var allied = (alliedAdventurers ?? Enumerable.Empty<BotCharacter>())
                    .Where(adventurer => adventurer != null)
                    .Distinct()
                    .ToList();
                var enemy = (enemyAdventurers ?? Enumerable.Empty<BotCharacter>())
                    .Where(adventurer => adventurer != null)
                    .Distinct()
                    .ToList();
                var runtimeAdventurers = allied
                    .Concat(enemy)
                    .Where(adventurer => adventurer != null)
                    .Distinct()
                    .ToList();
                foreach (var adventurer in runtimeAdventurers)
                {
                    if (adventurer.Companion == null)
                        continue;

                    adventurer.RejoinMap();
                    adventurer.TeleportToOwner(true);
                    if (adventurer.Map != null && !adventurer.Map.IsActor(adventurer))
                        adventurer.Map.Enter(adventurer);
                    adventurer.ReregisterOwnerEvents();
                }

                WaitForCondition(() => owner == null || owner.Map == null || owner.Map.IsActor(owner), 1000);
                foreach (var adventurer in runtimeAdventurers)
                    WaitForCondition(() => adventurer.Companion == null, 1000);

                run.AdventurerRestored = allied.All(adventurer =>
                    adventurer.Companion == null && adventurer.Map != null && adventurer.Map.IsActor(adventurer));
                run.OpponentAdventurerRestored = enemy.All(adventurer =>
                    adventurer.Companion == null && adventurer.Map != null && adventurer.Map.IsActor(adventurer));
                run.OwnerMapRestored = owner == null || (owner.Map != null && owner.Map.IsActor(owner));

                foreach (var adventurer in runtimeAdventurers)
                    if (adventurer.Map != null && adventurer.Map.IsActor(adventurer))
                        adventurer.Map.Leave(adventurer);
                if (owner != null && owner.Map != null && owner.Map.IsActor(owner))
                    owner.Map.Leave(owner);
                foreach (var adventurer in runtimeAdventurers)
                    if (World.Instance.IsConnected(adventurer.Id))
                        World.Instance.Leave(adventurer);
                if (owner != null && World.Instance.IsConnected(owner.Id))
                    World.Instance.Leave(owner);
            }
            catch (Exception ex)
            {
                run.Violations.Add(CombatRuntimeViolation.System("COMBAT_RUNTIME_CLEANUP_FAILED", ex.ToString()));
            }
        }

        private static bool WaitForCondition(Func<bool> predicate, int timeoutMs)
        {
            var stopwatch = Stopwatch.StartNew();
            do
            {
                if (predicate())
                    return true;
                Thread.Sleep(25);
            } while (stopwatch.ElapsedMilliseconds < timeoutMs);

            return predicate();
        }

        private static void FinishRuntimeFight(IFight fight)
        {
            if (fight == null || fight.State == FightState.Ended)
                return;

            fight.EndFight();
            foreach (var fighter in fight.GetAllFighters<CharacterFighter>().ToList())
                fighter.ToggleTurnReady(true);
        }
    }

    public sealed class CombatRuntimeXelorCastAvailability
    {
        public CombatRuntimeXelorCastAvailability(
            bool legalNow,
            bool legalIgnoringHistory,
            int initialCooldown)
        {
            LegalNow = legalNow;
            LegalIgnoringHistory = legalIgnoringHistory;
            InitialCooldown = Math.Max(0, initialCooldown);
        }

        public bool LegalNow { get; }
        public bool LegalIgnoringHistory { get; }
        public int InitialCooldown { get; }

        public static CombatRuntimeXelorCastAvailability FromCastResults(
            SpellCastResult currentResult,
            SpellCastResult resultIgnoringHistory,
            int initialCooldown)
        {
            var legalNow = currentResult == SpellCastResult.OK;
            var blockedOnlyByHistory = currentResult == SpellCastResult.HISTORY_ERROR
                && resultIgnoringHistory == SpellCastResult.OK;
            return new CombatRuntimeXelorCastAvailability(
                legalNow,
                legalNow || blockedOnlyByHistory,
                initialCooldown);
        }
    }

    public static class CombatRuntimeXelorProofRound
    {
        public static int Resolve(
            int currentRound,
            IEnumerable<CombatRuntimeXelorCastAvailability> casts)
        {
            if (currentRound <= 0)
                return -1;

            var required = (casts ?? Enumerable.Empty<CombatRuntimeXelorCastAvailability>())
                .ToArray();
            if (required.Length == 0
                || required.Any(cast => cast == null || !cast.LegalIgnoringHistory))
            {
                return -1;
            }

            var roundsToWait = required
                .Where(cast => !cast.LegalNow)
                .Select(cast => cast.InitialCooldown)
                .DefaultIfEmpty(0)
                .Max();
            return currentRound + roundsToWait;
        }
    }

    public static class CombatRuntimeXelorFutureCastAvailability
    {
        public static CombatRuntimeXelorCastAvailability Resolve(
            SpellCastResult currentResult,
            SpellCastResult futureOccupiedResult,
            SpellCastResult futureOccupiedIgnoringHistoryResult,
            bool compliceWillOccupyAnchor,
            int initialCooldown)
        {
            if (!compliceWillOccupyAnchor
                || currentResult != SpellCastResult.CELL_NOT_FREE)
            {
                return new CombatRuntimeXelorCastAvailability(
                    legalNow: false,
                    legalIgnoringHistory: false,
                    initialCooldown: initialCooldown);
            }

            return CombatRuntimeXelorCastAvailability.FromCastResults(
                futureOccupiedResult,
                futureOccupiedIgnoringHistoryResult,
                initialCooldown);
        }
    }

    public sealed class CombatRuntimeXelorTelefragFixtureSnapshot
    {
        public CombatRuntimeXelorTelefragFixtureSnapshot(
            int xelorCellId,
            int anchorCellId,
            int targetCellId,
            bool anchorFree,
            bool compliceLegal,
            bool teleportationLegal,
            bool consumerLegal,
            bool hasSeededComplice,
            bool hasSeededTelefrag,
            int compliceSpellId,
            int teleportationSpellId,
            int consumerSpellId,
            int availableAp,
            int compliceApCost,
            int teleportationApCost,
            int telefragRewardAp,
            int consumerApCost,
            double sequenceValue,
            double bestSimpleTurnValue,
            int targetWaterResistance = 50,
            int targetFireResistance = -50,
            int proofRound = 1)
        {
            XelorCellId = xelorCellId;
            AnchorCellId = anchorCellId;
            TargetCellId = targetCellId;
            AnchorFree = anchorFree;
            CompliceLegal = compliceLegal;
            TeleportationLegal = teleportationLegal;
            ConsumerLegal = consumerLegal;
            HasSeededComplice = hasSeededComplice;
            HasSeededTelefrag = hasSeededTelefrag;
            CompliceSpellId = compliceSpellId;
            TeleportationSpellId = teleportationSpellId;
            ConsumerSpellId = consumerSpellId;
            AvailableAp = availableAp;
            CompliceApCost = compliceApCost;
            TeleportationApCost = teleportationApCost;
            TelefragRewardAp = telefragRewardAp;
            ConsumerApCost = consumerApCost;
            SequenceValue = sequenceValue;
            BestSimpleTurnValue = bestSimpleTurnValue;
            TargetWaterResistance = targetWaterResistance;
            TargetFireResistance = targetFireResistance;
            ProofRound = proofRound;
        }

        public int XelorCellId { get; }
        public int AnchorCellId { get; }
        public int TargetCellId { get; }
        public bool AnchorFree { get; }
        public bool CompliceLegal { get; }
        public bool TeleportationLegal { get; }
        public bool ConsumerLegal { get; }
        public bool HasSeededComplice { get; }
        public bool HasSeededTelefrag { get; }
        public int CompliceSpellId { get; }
        public int TeleportationSpellId { get; }
        public int ConsumerSpellId { get; }
        public int AvailableAp { get; }
        public int CompliceApCost { get; }
        public int TeleportationApCost { get; }
        public int TelefragRewardAp { get; }
        public int ConsumerApCost { get; }
        public double SequenceValue { get; }
        public double BestSimpleTurnValue { get; }
        public int TargetWaterResistance { get; }
        public int TargetFireResistance { get; }
        public int ProofRound { get; }
    }

    public sealed class CombatRuntimeScenarioValidation
    {
        public CombatRuntimeScenarioValidation(bool isValid, string reason)
        {
            IsValid = isValid;
            Reason = reason;
        }

        public bool IsValid { get; }
        public string Reason { get; }
    }

    internal static class CombatRuntimeScenario
    {
        private const string EliotropePortalNetwork = "eliotrope-portal-network";
        private const string TeamAllyPortal = "team-ally-portal";
        private const string TeamAllyTrap = "team-ally-trap";
        private const string EliotropeBuildNetwork = "eliotrope-build-network";
        private const string EliotropeLongRange = "eliotrope-long-range";
        private const string EliotropeAntiPassTurn = "eliotrope-anti-pass-turn";
        private const string EliotropeFullNetwork = "eliotrope-full-network";
        private const string EliotropePortalPriority = "eliotrope-portal-priority";
        private const string EliotropeMixedDamage = "eliotrope-mixed-damage";
        private const string EliotropeTribulationConvulsion = "eliotrope-tribulation-convulsion";
        private const string EliotropePortalNeutralized = "eliotrope-portal-neutralized";
        private const string EliotropeProjectionBlocked = "eliotrope-projection-blocked";
        private const string OsamodasSummonCycle = "osamodas-summon-cycle";
        private const string OsamodasInformoTransform = "osamodas-informo-transform";
        private const string AdventurerBlockedLos = "adventurer-blocked-los";
        private const string XelorMovement = "xelor-movement";
        private const string XelorTelefragChain = "xelor-telefrag-chain";
        private const string XelorAiguilleProc = "xelor-aiguille-proc";
        private const string Effect3792NoGhost = "effect3792-no-ghost";
        private const string FecaEgideIntercept = "feca-egide-intercept";
        private const string SteamerSoulBreakerIntercept = "steamer-soul-breaker-intercept";
        private const string TriggerSramChakra = "trigger-sram-chakra";
        private const string TriggerEniripsaMalicieux = "trigger-eniripsa-malicieux";
        private const string TriggerEnutrofTourbiere = "trigger-enutrof-tourbiere";
        private const string TriggerRoublardStratageme = "trigger-roublard-stratageme";
        private const string TriggerDisCryotherapie = "trigger-dis-cryotherapie";
        private const string TriggerZobalGrimace = "trigger-zobal-grimace";
        private const string PandawaTeamCarry = "pandawa-team-carry";
        private const string ZobalMaskRotation = "zobal-mask-rotation";
        private const string ForgelanceLancePayoff = "forgelance-lance-payoff";
        private const string RoublardNoBomb = "roublard-no-bomb";
        private const string RoublardAnchor = "roublard-anchor";
        private const string RoublardIncompleteWall = "roublard-incomplete-wall";
        private const string RoublardExploitableWall = "roublard-exploitable-wall";
        private const string RoublardEnemyInWall = "roublard-enemy-in-wall";
        private const string RoublardGroupedEnemies = "roublard-grouped-enemies";
        private const string RoublardPushIntoWall = "roublard-push-into-wall";
        private const string RoublardAimantationIntoWall = "roublard-aimantation-into-wall";
        private const string RoublardRoublabotPushIntoWall = "roublard-roublabot-push-into-wall";
        private const string RoublardRoublabotPullIntoWall = "roublard-roublabot-pull-into-wall";
        private const string RoublardUsefulBombMove = "roublard-useful-bomb-move";
        private const string RoublardEntourloupeDetonate = "roublard-entourloupe-detonate";
        private const string RoublardEntourloupeEscape = "roublard-entourloupe-escape";
        private const string RoublardUselessBombMove = "roublard-useless-bomb-move";
        private const string RoublardLethalDetonation = "roublard-lethal-detonation";
        private const string RoublardNoEffectDetonation = "roublard-no-effect-detonation";
        private const string RoublardThreatenedBomb = "roublard-threatened-bomb";
        private const string RoublardLowResources = "roublard-low-resources";
        private const string RoublardBlockedLos = "roublard-blocked-los";
        private const string RoublardAllyNearWall = "roublard-ally-near-wall";
        private const string RoublardCollision = "roublard-collision";
        private const string RoublardMeleeEnemy = "roublard-melee-enemy";
        private const string RoublardRemainingMp = "roublard-remaining-mp";
        private const string RoublardRemoteWall = "roublard-remote-wall";
        private const int PortalSpellId = 14574;
        private const int PortalTriggeredSpellId = 14573;
        private const int RoublardBotteSpellId = 13434;
        private const int RoublardAimantationSpellId = 13437;
        private const int RoublardDetonateurSpellId = 13432;
        private const int RoublardEntourloupeSpellId = 13439;

        internal static short ResolveRoublardSeedSpellLevel(short learnedSpellLevel)
        {
            return learnedSpellLevel > 0 ? learnedSpellLevel : (short)1;
        }

        internal static bool ShouldApply(CombatRuntimeOptions options)
        {
            return options != null
                && (!options.AdventurerDuel
                    || IsTeamAllyPortal(options.Scenario)
                    || IsTeamAllyTrap(options.Scenario)
                    || IsPandawaTeamCarry(options.Scenario)
                    || IsEliotropeScenario(options.Scenario)
                    || IsRoublardScenario(options.Scenario)
                    || IsAdventurerBlockedLos(options.Scenario)
                    || IsOsamodasScenario(options.Scenario)
                    || IsXelorScenario(options.Scenario)
                    || IsEffect3792NoGhostScenario(options.Scenario)
                    || IsFecaEgideIntercept(options.Scenario)
                    || IsSteamerSoulBreakerIntercept(options.Scenario)
                    || IsTriggerFamilyProof(options.Scenario)
                    || IsZobalScenario(options.Scenario)
                    || IsForgelanceScenario(options.Scenario));
        }

        public static bool IsEliotropeScenario(string scenario)
        {
            return IsEliotropePortalNetwork(scenario)
                || IsTeamAllyPortal(scenario)
                || IsEliotropeBuildNetwork(scenario)
                || IsEliotropeAntiPassTurn(scenario)
                || IsEliotropeFullNetwork(scenario)
                || IsEliotropePortalPriority(scenario)
                || IsEliotropeMixedDamage(scenario)
                || IsEliotropeTribulationConvulsion(scenario)
                || IsEliotropePortalNeutralized(scenario)
                || IsEliotropeProjectionBlocked(scenario);
        }

        public static bool IsAdventurerBlockedLos(string scenario)
        {
            return string.Equals(scenario, AdventurerBlockedLos, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsXelorMovement(string scenario)
        {
            return string.Equals(scenario, XelorMovement, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsXelorTelefragChain(string scenario)
        {
            return string.Equals(scenario, XelorTelefragChain, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsXelorAiguilleProc(string scenario)
        {
            return string.Equals(scenario, XelorAiguilleProc, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsXelorTelefragScenario(string scenario)
        {
            return IsXelorTelefragChain(scenario) || IsXelorAiguilleProc(scenario);
        }

        public static bool IsXelorScenario(string scenario)
        {
            return IsXelorMovement(scenario) || IsXelorTelefragScenario(scenario);
        }

        public static bool IsEffect3792NoGhostScenario(string scenario)
        {
            return string.Equals(scenario, Effect3792NoGhost, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSteamerSoulBreakerIntercept(string scenario)
        {
            return string.Equals(scenario, SteamerSoulBreakerIntercept, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsFecaEgideIntercept(string scenario)
        {
            return string.Equals(scenario, FecaEgideIntercept, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsTriggerFamilyProof(string scenario)
        {
            return string.Equals(scenario, TriggerSramChakra, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, TriggerEniripsaMalicieux, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, TriggerEnutrofTourbiere, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, TriggerRoublardStratageme, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, TriggerDisCryotherapie, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, TriggerZobalGrimace, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsZobalGrimaceTriggerProof(string scenario)
        {
            return string.Equals(scenario, TriggerZobalGrimace, StringComparison.OrdinalIgnoreCase);
        }

        private static PlayableBreedEnum ResolveTriggerProofBreed(string scenario)
        {
            if (string.Equals(scenario, TriggerSramChakra, StringComparison.OrdinalIgnoreCase))
                return PlayableBreedEnum.Sram;
            if (string.Equals(scenario, TriggerEniripsaMalicieux, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, TriggerDisCryotherapie, StringComparison.OrdinalIgnoreCase))
                return PlayableBreedEnum.Eniripsa;
            if (string.Equals(scenario, TriggerEnutrofTourbiere, StringComparison.OrdinalIgnoreCase))
                return PlayableBreedEnum.Enutrof;
            if (string.Equals(scenario, TriggerRoublardStratageme, StringComparison.OrdinalIgnoreCase))
                return PlayableBreedEnum.Roublard;
            return PlayableBreedEnum.Zobal;
        }

        public static bool IsPandawaTeamCarry(string scenario)
        {
            return string.Equals(scenario, PandawaTeamCarry, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsForgelanceScenario(string scenario)
        {
            return string.Equals(scenario, ForgelanceLancePayoff, StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryFindPandawaTeamCarryFixtureCells(
            IEnumerable<short> walkableCellIds,
            short preferredPandawaCell,
            out short pandawaCell,
            out short carriedEnemyCell,
            out short groupedEnemyCell,
            out short throwCell)
        {
            pandawaCell = -1;
            carriedEnemyCell = -1;
            groupedEnemyCell = -1;
            throwCell = -1;
            var walkable = new HashSet<short>(walkableCellIds ?? Enumerable.Empty<short>());
            foreach (var candidateId in walkable
                .OrderBy(id => id == preferredPandawaCell ? 0 : 1)
                .ThenBy(id => id))
            {
                var candidate = new MapPoint(candidateId);
                var adjacent = candidate.GetAdjacentCells()
                    .Where(point => walkable.Contains(point.CellId))
                    .OrderBy(point => point.CellId)
                    .ToArray();
                foreach (var carried in adjacent)
                {
                    foreach (var destination in adjacent.Where(point => point.CellId != carried.CellId))
                    {
                        var groupedX = destination.X + (destination.X - candidate.X);
                        var groupedY = destination.Y + (destination.Y - candidate.Y);
                        if (!MapPoint.IsInMap(groupedX, groupedY))
                            continue;

                        var grouped = new MapPoint(groupedX, groupedY);
                        if (!walkable.Contains(grouped.CellId)
                            || grouped.CellId == carried.CellId)
                        {
                            continue;
                        }

                        pandawaCell = candidate.CellId;
                        carriedEnemyCell = carried.CellId;
                        groupedEnemyCell = grouped.CellId;
                        throwCell = destination.CellId;
                        return true;
                    }
                }
            }

            return false;
        }

        public static CombatRuntimeScenarioValidation ValidateXelorTelefragChainFixture(
            CombatRuntimeXelorTelefragFixtureSnapshot snapshot)
        {
            if (snapshot == null)
                return new CombatRuntimeScenarioValidation(false, "missing fixture snapshot");
            if (snapshot.CompliceSpellId != 13287
                || snapshot.TeleportationSpellId != 13252
                || !XelorTelefragTacticalRules.IsKnownTelefragPayoff(snapshot.ConsumerSpellId))
            {
                return new CombatRuntimeScenarioValidation(false, "fixture must use Complice, Frappe de Xelor and a legal Telefrag payoff");
            }
            if (snapshot.XelorCellId < 0
                || snapshot.AnchorCellId < 0
                || snapshot.TargetCellId < 0
                || snapshot.XelorCellId == snapshot.AnchorCellId
                || snapshot.XelorCellId == snapshot.TargetCellId
                || snapshot.AnchorCellId == snapshot.TargetCellId)
            {
                return new CombatRuntimeScenarioValidation(false, "fixture cells must be distinct");
            }
            if (snapshot.ProofRound <= 0)
                return new CombatRuntimeScenarioValidation(false, "fixture proof round is not reachable");
            var source = new MapPoint((short)snapshot.XelorCellId);
            var target = new MapPoint((short)snapshot.TargetCellId);
            int anchorX;
            int anchorY;
            if (!XelorTelefragTacticalRules.TryGetRequiredAnchor(
                    XelorSymmetricTeleportMode.MoveTargetAroundCaster,
                    source.X,
                    source.Y,
                    target.X,
                    target.Y,
                    out anchorX,
                    out anchorY)
                || new MapPoint(anchorX, anchorY).CellId != snapshot.AnchorCellId)
            {
                return new CombatRuntimeScenarioValidation(false, "anchor is not the exact reflected Frappe destination");
            }
            if (!snapshot.AnchorFree || snapshot.HasSeededComplice || snapshot.HasSeededTelefrag)
                return new CombatRuntimeScenarioValidation(false, "fixture must start with a free anchor and no seeded Telefrag actor or state");
            if (!snapshot.CompliceLegal || !snapshot.TeleportationLegal || !snapshot.ConsumerLegal)
                return new CombatRuntimeScenarioValidation(false, "complete chain is not legal from the seeded cells");

            var decision = XelorTelefragTacticalRules.EvaluateSequence(
                new XelorTelefragSequenceSnapshot(
                    snapshot.AvailableAp,
                    snapshot.CompliceApCost,
                    snapshot.TeleportationApCost,
                    snapshot.TelefragRewardAp,
                    snapshot.ConsumerSpellId,
                    snapshot.ConsumerApCost,
                    snapshot.SequenceValue,
                    snapshot.BestSimpleTurnValue,
                    bestSimpleTurnIsLethal: false,
                    exactGeometry: true,
                    consumerIsLearned: true,
                    consumerIsLegal: snapshot.ConsumerLegal));
            return new CombatRuntimeScenarioValidation(decision.UseSequence, decision.Reason);
        }

        public static bool ApplyXelorTelefragChainFixture(
            CombatRuntimeRun run,
            CombatRuntimeXelorTelefragFixtureSnapshot snapshot)
        {
            if (run == null)
                return false;

            var validation = ValidateXelorTelefragChainFixture(snapshot);
            if (!validation.IsValid)
            {
                run.StopReason = "scenario-setup-failed";
                run.Violations.Add(run.Violation(
                    "XELOR_TELEFRAG_CHAIN_SETUP_FAILED",
                    validation.Reason,
                    new { scenario = run.Scenario }));
                return false;
            }

            run.ScenarioXelorTelefragFixtureValid = true;
            run.ScenarioXelorSourceCellId = snapshot.XelorCellId;
            run.ScenarioXelorAnchorCellId = snapshot.AnchorCellId;
            run.ScenarioXelorTargetCellId = snapshot.TargetCellId;
            run.ScenarioXelorSequenceValue = snapshot.SequenceValue;
            run.ScenarioXelorSimpleTurnValue = snapshot.BestSimpleTurnValue;
            run.ScenarioXelorTargetWaterResistance = snapshot.TargetWaterResistance;
            run.ScenarioXelorTargetFireResistance = snapshot.TargetFireResistance;
            run.ScenarioXelorProofRound = snapshot.ProofRound;
            return true;
        }

        public static CombatRuntimeXelorTelefragFixtureSnapshot SelectXelorTelefragChainFixture(
            IEnumerable<CombatRuntimeXelorTelefragFixtureSnapshot> snapshots)
        {
            return (snapshots ?? Enumerable.Empty<CombatRuntimeXelorTelefragFixtureSnapshot>())
                .Where(snapshot => ValidateXelorTelefragChainFixture(snapshot).IsValid)
                .OrderByDescending(snapshot => snapshot.SequenceValue - snapshot.BestSimpleTurnValue)
                .ThenBy(snapshot => snapshot.XelorCellId)
                .ThenBy(snapshot => snapshot.AnchorCellId)
                .ThenBy(snapshot => snapshot.TargetCellId)
                .FirstOrDefault();
        }

        public static bool IsZobalScenario(string scenario)
        {
            return string.Equals(scenario, ZobalMaskRotation, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsOsamodasScenario(string scenario)
        {
            return string.Equals(scenario, OsamodasSummonCycle, StringComparison.OrdinalIgnoreCase)
                || IsOsamodasInformoTransform(scenario);
        }

        public static bool IsOsamodasInformoTransform(string scenario)
        {
            return string.Equals(scenario, OsamodasInformoTransform, StringComparison.OrdinalIgnoreCase);
        }

        private static int ResolveOsamodasInformoRankState(ElementType element)
        {
            switch (element)
            {
                case ElementType.Air:
                    return 1216;
                case ElementType.Earth:
                    return 1220;
                case ElementType.Water:
                    return 1224;
                default:
                    return 1228;
            }
        }

        public static bool IsRoublardScenario(string scenario)
        {
            return string.Equals(scenario, RoublardNoBomb, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardAnchor, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardIncompleteWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardExploitableWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardEnemyInWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardGroupedEnemies, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardPushIntoWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardAimantationIntoWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardRoublabotPushIntoWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardRoublabotPullIntoWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardUsefulBombMove, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardEntourloupeDetonate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardEntourloupeEscape, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardUselessBombMove, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardLethalDetonation, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardNoEffectDetonation, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardThreatenedBomb, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardLowResources, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardBlockedLos, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardAllyNearWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardCollision, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardMeleeEnemy, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardRemainingMp, StringComparison.OrdinalIgnoreCase)
                || string.Equals(scenario, RoublardRemoteWall, StringComparison.OrdinalIgnoreCase);
        }

        public static string[] GetRoublardScenarios()
        {
            return new[]
            {
                RoublardNoBomb,
                RoublardAnchor,
                RoublardIncompleteWall,
                RoublardExploitableWall,
                RoublardPushIntoWall,
                RoublardAimantationIntoWall,
                RoublardRoublabotPushIntoWall,
                RoublardRoublabotPullIntoWall,
                RoublardEnemyInWall,
                RoublardGroupedEnemies,
                RoublardUsefulBombMove,
                RoublardEntourloupeDetonate,
                RoublardEntourloupeEscape,
                RoublardUselessBombMove,
                RoublardLethalDetonation,
                RoublardNoEffectDetonation,
                RoublardThreatenedBomb,
                RoublardLowResources,
                RoublardBlockedLos,
                RoublardAllyNearWall,
                RoublardCollision,
                RoublardMeleeEnemy,
                RoublardRemainingMp,
                RoublardRemoteWall
            };
        }

        public static bool IsEliotropePortalNetwork(string scenario)
        {
            return string.Equals(scenario, EliotropePortalNetwork, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsTeamAllyPortal(string scenario)
        {
            return string.Equals(scenario, TeamAllyPortal, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsTeamAllyTrap(string scenario)
        {
            return string.Equals(scenario, TeamAllyTrap, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsEliotropeBuildNetwork(string scenario)
        {
            return string.Equals(scenario, EliotropeBuildNetwork, StringComparison.OrdinalIgnoreCase)
                || IsEliotropeLongRange(scenario);
        }

        public static bool IsEliotropeLongRange(string scenario)
        {
            return string.Equals(scenario, EliotropeLongRange, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsEliotropeAntiPassTurn(string scenario)
        {
            return string.Equals(scenario, EliotropeAntiPassTurn, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsEliotropeFullNetwork(string scenario)
        {
            return string.Equals(scenario, EliotropeFullNetwork, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsEliotropePortalPriority(string scenario)
        {
            return string.Equals(scenario, EliotropePortalPriority, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsEliotropeMixedDamage(string scenario)
        {
            return string.Equals(scenario, EliotropeMixedDamage, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsEliotropeTribulationConvulsion(string scenario)
        {
            return string.Equals(scenario, EliotropeTribulationConvulsion, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsEliotropePortalNeutralized(string scenario)
        {
            return string.Equals(scenario, EliotropePortalNeutralized, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsEliotropeProjectionBlocked(string scenario)
        {
            return string.Equals(scenario, EliotropeProjectionBlocked, StringComparison.OrdinalIgnoreCase);
        }

        public static void ApplyTeamScenario(
            CombatRuntimeOptions options,
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor adventurerFighter,
            FightActor enemyFighter)
        {
            run.Scenario = options.Scenario;
            var expectedBreed = IsTeamAllyTrap(options.Scenario)
                ? PlayableBreedEnum.Sram
                : IsPandawaTeamCarry(options.Scenario)
                    ? PlayableBreedEnum.Pandawa
                    : PlayableBreedEnum.Eliotrope;
            if (options.Breed != expectedBreed)
            {
                run.Violations.Add(run.Violation(
                    "COMBAT_RUNTIME_SCENARIO_BREED_MISMATCH",
                    "Scenario " + options.Scenario + " needs breed " + expectedBreed,
                    new { breed = options.Breed.ToString() }));
                return;
            }

            if (IsTeamAllyPortal(options.Scenario))
            {
                if (!TrySeedTeamAllyPortal(fight, adventurerFighter, enemyFighter, run))
                {
                    run.Violations.Add(run.Violation(
                        "TEAM_ALLY_PORTAL_SETUP_FAILED",
                        "Could not find a real portal shot for the non-Eliotrope ally",
                        new { scenario = options.Scenario }));
                }

                return;
            }

            if (IsPandawaTeamCarry(options.Scenario))
            {
                string setupFailure;
                if (!TrySeedPandawaTeamCarry(fight, adventurerFighter, run, out setupFailure))
                {
                    run.Violations.Add(run.Violation(
                        "PANDAWA_TEAM_CARRY_SETUP_FAILED",
                        "Could not place the Pandawa carry and real grouped target cells",
                        new { scenario = options.Scenario, map = options.MapId, reason = setupFailure }));
                }

                return;
            }

            if (!TrySeedTeamAllyTrap(fight, adventurerFighter, enemyFighter, run))
            {
                run.Violations.Add(run.Violation(
                    "TEAM_ALLY_TRAP_SETUP_FAILED",
                    "Could not place a real enemy push into an allied trap",
                    new { scenario = options.Scenario }));
            }
        }

        private static bool TrySeedPandawaTeamCarry(
            IFight fight,
            CompanionActor pandawa,
            CombatRuntimeRun run,
            out string failure)
        {
            failure = null;
            short pandawaCellId;
            short carriedEnemyCellId;
            short groupedEnemyCellId;
            short throwCellId;
            if (fight?.Map?.Cells == null
                || pandawa == null
                || fight.Map.Id != 177475586
                || !TryFindPandawaTeamCarryFixtureCells(
                    fight.Map.Cells
                        .Where(cell => cell != null && cell.Walkable && !cell.NonWalkableDuringFight)
                        .Select(cell => cell.Id),
                    395,
                    out pandawaCellId,
                    out carriedEnemyCellId,
                    out groupedEnemyCellId,
                    out throwCellId))
            {
                failure = "fight, Pandawa, map cells or fixture map is missing";
                return false;
            }

            var enemies = pandawa.OpposedTeam.Fighters
                .Where(actor => actor != null)
                .OrderBy(actor => actor.Id)
                .ToArray();
            if (enemies.Length < 2)
            {
                failure = "opposed team contains " + enemies.Length + " fighter(s)";
                return false;
            }

            var pandawaCell = fight.Map.GetCell(pandawaCellId);
            var carriedEnemyCell = fight.Map.GetCell(carriedEnemyCellId);
            var groupedEnemyCell = fight.Map.GetCell(groupedEnemyCellId);
            var throwCell = fight.Map.GetCell(throwCellId);
            var cells = new[] { pandawaCell, carriedEnemyCell, groupedEnemyCell, throwCell };
            if (cells.Any(cell => cell == null || !cell.Walkable || cell.NonWalkableDuringFight)
                || cells.Select(cell => cell.Id).Distinct().Count() != cells.Length)
            {
                failure = string.Join(
                    ", ",
                    new[]
                    {
                        DescribeFixtureCell("pandawa", pandawaCellId, pandawaCell),
                        DescribeFixtureCell("carried", carriedEnemyCellId, carriedEnemyCell),
                        DescribeFixtureCell("grouped", groupedEnemyCellId, groupedEnemyCell),
                        DescribeFixtureCell("throw", throwCellId, throwCell)
                    });
                return false;
            }

            pandawa.Position.Cell = pandawaCell;
            enemies[0].Position.Cell = carriedEnemyCell;
            enemies[1].Position.Cell = groupedEnemyCell;
            if (enemies.Length > 2)
            {
                var thirdCell = fight.Map.GetCell(423);
                if (thirdCell != null && thirdCell.Walkable && !thirdCell.NonWalkableDuringFight)
                    enemies[2].Position.Cell = thirdCell;
            }

            // Karcham/Chamrak 2.73 require either the carrier state (3) or a legal
            // Pandawa stance.  Seed the normal Sober stance so the dedicated
            // fixture can evaluate carry -> throw on the prepared T1 geometry.
            if (!CombatRuntimeEdgeScenario.ApplyPermanentState(pandawa, 3531))
            {
                failure = "could not apply Pandawa Sober state 3531";
                return false;
            }

            pandawa.Stats[PlayerFields.Initiative].Additional = 25000;
            run.ScenarioSeededEnemyCells.Add(carriedEnemyCell.Id);
            run.ScenarioSeededEnemyCells.Add(groupedEnemyCell.Id);
            run.ScenarioSeededEnemyCells.Add(throwCell.Id);
            return true;
        }

        private static string DescribeFixtureCell(string role, short expectedId, Cell cell)
        {
            return role + "=" + expectedId
                + "[exists=" + (cell != null)
                + ",walkable=" + (cell?.Walkable ?? false)
                + ",fightWalkable=" + (cell != null && !cell.NonWalkableDuringFight)
                + "]";
        }

        public static void Apply(
            CombatRuntimeOptions options,
            CombatRuntimeRun run,
            FightDuel fight,
            FightActor ownerFighter,
            CompanionActor adventurerFighter,
            FightActor enemyFighter)
        {
            run.Scenario = options.Scenario;
            var explicitDuelPlacement = !options.AdventurerDuel
                && (options.CellId != CombatRuntimeCliDefaults.CellId || options.AdventurerCellId >= 0);
            var knownScenario = IsEliotropeScenario(options.Scenario)
                || IsTeamAllyTrap(options.Scenario)
                || IsRoublardScenario(options.Scenario)
                || IsAdventurerBlockedLos(options.Scenario)
                || IsOsamodasScenario(options.Scenario)
                || IsXelorScenario(options.Scenario)
                || IsEffect3792NoGhostScenario(options.Scenario)
                || IsFecaEgideIntercept(options.Scenario)
                || IsSteamerSoulBreakerIntercept(options.Scenario)
                || IsTriggerFamilyProof(options.Scenario)
                || IsZobalScenario(options.Scenario)
                || IsForgelanceScenario(options.Scenario);
            if (!knownScenario && !explicitDuelPlacement)
                return;

            if (knownScenario && !IsAdventurerBlockedLos(options.Scenario))
            {
                var expectedBreed = IsRoublardScenario(options.Scenario)
                    ? PlayableBreedEnum.Roublard
                    : IsTeamAllyTrap(options.Scenario)
                        ? PlayableBreedEnum.Sram
                    : IsOsamodasScenario(options.Scenario)
                        ? PlayableBreedEnum.Osamodas
                        : IsXelorScenario(options.Scenario)
                            ? PlayableBreedEnum.Xelor
                            : IsEffect3792NoGhostScenario(options.Scenario)
                                ? PlayableBreedEnum.Iop
                            : IsFecaEgideIntercept(options.Scenario)
                                ? PlayableBreedEnum.Feca
                            : IsSteamerSoulBreakerIntercept(options.Scenario)
                                ? PlayableBreedEnum.Steamer
                            : IsTriggerFamilyProof(options.Scenario)
                                ? ResolveTriggerProofBreed(options.Scenario)
                            : IsZobalScenario(options.Scenario)
                                ? PlayableBreedEnum.Zobal
                                : IsForgelanceScenario(options.Scenario)
                                    ? PlayableBreedEnum.Forgelance
                                : PlayableBreedEnum.Eliotrope;
                if (options.Breed != expectedBreed)
                {
                    run.Violations.Add(run.Violation(
                        "COMBAT_RUNTIME_SCENARIO_BREED_MISMATCH",
                        "Scenario " + options.Scenario + " needs breed " + expectedBreed,
                        new { breed = options.Breed.ToString() }));
                    return;
                }
            }

            if (fight == null || ownerFighter?.Cell == null || adventurerFighter?.Cell == null)
            {
                run.Violations.Add(run.Violation(
                    "COMBAT_RUNTIME_SCENARIO_SETUP_FAILED",
                    "Scenario could not read fighter cells",
                    new { scenario = options.Scenario }));
                return;
            }

            ApplyDeterministicPlacement(options, fight, ownerFighter, adventurerFighter);

            if (IsFecaEgideIntercept(options.Scenario)
                || IsSteamerSoulBreakerIntercept(options.Scenario)
                || IsTriggerFamilyProof(options.Scenario))
                return;

            if (IsOsamodasScenario(options.Scenario))
            {
                adventurerFighter.Stats[PlayerFields.SummonLimit].Base = 4;
                adventurerFighter.Stats[PlayerFields.SummonLimit].Additional = 0;

                if (IsOsamodasInformoTransform(options.Scenario))
                {
                    // Rank four has no creature branch in 13997; pairing it
                    // with Depleted is the native 2.73 path that creates an
                    // Informo and exercises its Ascendant recovery brain.
                    var rankFourState = ResolveOsamodasInformoRankState(options.Element);
                    var rankApplied = CombatRuntimeEdgeScenario.ApplyPermanentState(
                        adventurerFighter,
                        rankFourState);
                    var depletedApplied = adventurerFighter.HasState(1212)
                        || CombatRuntimeEdgeScenario.ApplyPermanentState(adventurerFighter, 1212);
                    if (!rankApplied || !depletedApplied)
                    {
                        run.Violations.Add(run.Violation(
                            "OSAMODAS_INFORMO_SETUP_FAILED",
                            "Could not seed the Osamodas rank-four plus Depleted recovery state",
                            new
                            {
                                rankFourState,
                                rankApplied,
                                depletedApplied
                            }));
                    }
                }

                return;
            }

            if (!knownScenario)
                return;

            if (IsAdventurerBlockedLos(options.Scenario))
            {
                if (!TryApplyBlockedLineOfSightPlacement(fight, ownerFighter, adventurerFighter))
                {
                    run.Violations.Add(run.Violation(
                        "ADVENTURER_BLOCKED_LOS_SETUP_FAILED",
                        "Could not place the adventurer behind an obstacle with a reachable line-of-sight opening",
                        new { ownerCell = ownerFighter.Cell?.Id ?? -1, adventurerCell = adventurerFighter.Cell?.Id ?? -1 }));
                }

                return;
            }

            if (IsRoublardScenario(options.Scenario))
            {
                ApplyRoublardScenario(options, run, fight, ownerFighter, adventurerFighter);
                return;
            }

            if (IsXelorTelefragScenario(options.Scenario))
            {
                ApplyXelorTelefragChainScenario(
                    options,
                    run,
                    fight,
                    adventurerFighter,
                    enemyFighter,
                    requireAiguille: IsXelorAiguilleProc(options.Scenario));
                return;
            }

            if (IsEffect3792NoGhostScenario(options.Scenario))
                return;

            if (IsXelorMovement(options.Scenario))
                return;

            if (IsEliotropeBuildNetwork(options.Scenario)
                || IsEliotropeAntiPassTurn(options.Scenario)
                || IsEliotropeMixedDamage(options.Scenario))
                return;

            // Forgelance's dedicated fixture proves a Lance setup/payoff. It
            // must not fall through to the generic Eliotrope portal seeding
            // below, which changes the board before Epilogue/Javelot-Foudre
            // can be observed.
            if (IsForgelanceScenario(options.Scenario))
                return;

            var seedCells = SelectSeedPortalCells(fight, ownerFighter, adventurerFighter).ToArray();
            if (seedCells.Length < 2)
            {
                run.Violations.Add(run.Violation(
                    "COMBAT_RUNTIME_SCENARIO_SETUP_FAILED",
                    "Scenario could not find two free portal cells",
                    new
                    {
                        scenario = options.Scenario,
                        ownerCell = ownerFighter.Cell.Id,
                        adventurerCell = adventurerFighter.Cell.Id,
                        found = seedCells.Select(cell => cell.Id).ToArray()
                    }));
                return;
            }

            foreach (var cell in seedCells.Take(2))
            {
                if (AddPortal(fight, adventurerFighter, cell))
                    run.ScenarioSeededPortalCells.Add(cell.Id);
            }

            if (IsEliotropePortalNeutralized(options.Scenario) && run.ScenarioSeededPortalCells.Count > 0)
            {
                run.EnemyScriptActions.Add(new EnemyScriptAction
                {
                    EnemyTurn = 1,
                    TargetCellId = run.ScenarioSeededPortalCells[0]
                });
            }

            if (IsEliotropeProjectionBlocked(options.Scenario) && run.ScenarioSeededPortalCells.Count >= 2)
            {
                var exitCell = fight.Map.Cells[run.ScenarioSeededPortalCells[1]];
                var blockerCell = FindBlockerCell(fight, exitCell, ownerFighter.Cell);
                if (blockerCell != null)
                {
                    run.EnemyScriptActions.Add(new EnemyScriptAction
                    {
                        EnemyTurn = 1,
                        TargetCellId = blockerCell.Id
                    });
                }
            }

            fight.PortalsManager.RefreshClientsPortals();
        }

        public static bool TryCastEffect3792Root(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor caster)
        {
            const int rootSpellId = 13107;
            const int metadataValueSpellId = 21052;

            if (run == null || fight?.Map?.Cells == null || caster?.Cell == null)
                return false;

            run.ScenarioEffect3792ActorId = caster.Id;
            run.ScenarioEffect3792RootSpellId = rootSpellId;
            run.ScenarioEffect3792MetadataValueSpellId = metadataValueSpellId;

            Spell spell;
            if (caster.Spells == null
                || !caster.Spells.TryGetValue(rootSpellId, out spell)
                || spell?.CurrentSpellLevel == null)
            {
                return false;
            }

            var targetCell = fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Id != caster.Cell.Id
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.IsCellFree(cell)
                    && caster.CanCastSpell(spell, cell) == SpellCastResult.OK)
                .OrderBy(cell => cell.Id)
                .FirstOrDefault();
            if (targetCell == null)
                return false;

            run.ScenarioEffect3792TargetCellId = targetCell.Id;
            run.ScenarioEffect3792ApBefore = caster.AP;
            run.ScenarioEffect3792RootCastAttempted = true;
            run.ScenarioEffect3792RootCastSucceeded = caster.CastSpell(spell, targetCell);
            run.ScenarioEffect3792ApAfter = caster.AP;
            return run.ScenarioEffect3792RootCastSucceeded;
        }

        private static void ApplyXelorTelefragChainScenario(
            CombatRuntimeOptions options,
            CombatRuntimeRun run,
            FightDuel fight,
            CompanionActor xelor,
            FightActor target,
            bool requireAiguille = false)
        {
            const int compliceSpellId = 13287;
            const int telefragSetupSpellId = 13252;
            var consumerSpellId = options.Element == ElementType.Air
                ? XelorTelefragTacticalRules.FletrissementSpellId
                : 13261;
            const int aiguilleSpellId = 13244;
            const int telefragState = 244;
            const int alternateTelefragState = 251;
            const int targetWaterResistance = 50;
            const int targetFireResistance = -60;

            if (options == null
                || run == null
                || fight?.Map?.Cells == null
                || xelor?.Cell == null
                || target?.Cell == null)
            {
                AddXelorTelefragSetupFailure(run, "missing fight actors or map");
                return;
            }

            var complice = xelor.GetSpell(compliceSpellId)?.CurrentSpellLevel;
            var telefragSetup = xelor.GetSpell(telefragSetupSpellId)?.CurrentSpellLevel;
            var consumer = xelor.GetSpell(consumerSpellId)?.CurrentSpellLevel;
            var aiguille = requireAiguille
                ? xelor.GetSpell(aiguilleSpellId)?.CurrentSpellLevel
                : null;
            if (complice == null || telefragSetup == null || consumer == null
                || requireAiguille && aiguille == null)
            {
                AddXelorTelefragSetupFailure(
                    run,
                    requireAiguille
                        ? "Xelor has not learned the complete 13244/13287/13252/13261 Aiguille proof chain"
                        : "Xelor has not learned the complete 13287/13252/13261 chain");
                return;
            }

            var originalXelorCell = xelor.Cell;
            var originalTargetCell = target.Cell;
            var resistanceSnapshot = CaptureXelorTargetResistanceContext(target);
            var resistanceRestored = false;
            Action restoreResistance = () =>
            {
                if (resistanceRestored)
                    return;

                RestoreXelorTargetResistanceContext(target, resistanceSnapshot);
                resistanceRestored = true;
            };
            fight.FightEnded += _ => restoreResistance();
            ApplyXelorTargetResistanceProfile(
                target,
                targetWaterResistance,
                targetFireResistance);
            var observedWaterResistance = target.CalculateTotalResistances(
                EffectSchoolEnum.Water,
                true,
                false);
            var observedFireResistance = target.CalculateTotalResistances(
                EffectSchoolEnum.Fire,
                true,
                false);
            var contractBuilder = new AdventurerSpellInventoryBuilder();

            CombatRuntimeXelorTelefragFixtureSnapshot selected = null;
            var geometryCandidates = 0;
            var compliceLegalCandidates = 0;
            var setupLegalCandidates = 0;
            var consumerLegalCandidates = 0;
            var cells = fight.Map.Cells
                .Where(cell => IsAvailableXelorFixtureCell(fight, cell, xelor, target))
                .OrderBy(cell => cell.Id)
                .ToArray();
            foreach (var sourceCell in cells)
            {
                var sourcePoint = new MapPoint(sourceCell);
                foreach (var targetCell in cells)
                {
                    if (sourceCell.Id == targetCell.Id)
                        continue;

                    var targetPoint = new MapPoint(targetCell);
                    if (sourcePoint.ManhattanDistanceTo(targetPoint) > 4)
                        continue;

                    int anchorX;
                    int anchorY;
                    if (!XelorTelefragTacticalRules.TryGetRequiredAnchor(
                            XelorSymmetricTeleportMode.MoveTargetAroundCaster,
                            sourcePoint.X,
                            sourcePoint.Y,
                            targetPoint.X,
                            targetPoint.Y,
                            out anchorX,
                            out anchorY))
                    {
                        continue;
                    }

                    var anchorPoint = new MapPoint(anchorX, anchorY);
                    if (!anchorPoint.IsInMap())
                        continue;
                    var anchorCell = fight.Map.GetCell(anchorPoint.CellId);
                    if (anchorCell == null
                        || anchorCell.Id == sourceCell.Id
                        || anchorCell.Id == targetCell.Id
                        || !anchorCell.Walkable
                        || anchorCell.NonWalkableDuringFight)
                    {
                        continue;
                    }

                    xelor.Position.Cell = sourceCell;
                    target.Position.Cell = targetCell;
                    if (!fight.IsCellFree(anchorCell))
                        continue;

                    var context = AdventurerContext.FromFighter(xelor, null);
                    var actions = new AdventurerActions(context);
                    var compliceResult = actions.GetCastResultOnCellFromCell(
                        compliceSpellId,
                        sourceCell,
                        anchorCell,
                        ignoreHistory: false);
                    var compliceProjectedResult = actions.GetCastResultOnCellFromCell(
                        compliceSpellId,
                        sourceCell,
                        anchorCell,
                        ignoreHistory: true);
                    var setupResult = actions.GetCastResultOnCellFromCell(
                        telefragSetupSpellId,
                        sourceCell,
                        targetCell,
                        ignoreHistory: false);
                    var setupProjectedResult = actions.GetCastResultOnCellFromCell(
                        telefragSetupSpellId,
                        sourceCell,
                        targetCell,
                        ignoreHistory: true);
                    var aiguilleProjectedResult = requireAiguille
                        ? actions.GetCastResultOnCellFromCell(
                            aiguilleSpellId,
                            sourceCell,
                            targetCell,
                            ignoreHistory: true)
                        : SpellCastResult.OK;
                    // After Frappe de Xelor, the target occupies the reflected
                    // Complice cell.  The pre-fight board still sees that cell
                    // as free, so a normal taken-cell cast check rejects the
                    // consumer even though the projected chain is legal.
                    var consumerResult = GetXelorFutureTakenCellCastResult(
                        xelor,
                        xelor.GetSpell(consumerSpellId),
                        sourceCell,
                        anchorCell,
                        ignoreHistory: false);
                    var consumerProjectedResult = GetXelorFutureTakenCellCastResult(
                        xelor,
                        xelor.GetSpell(consumerSpellId),
                        sourceCell,
                        anchorCell,
                        ignoreHistory: true);
                    var consumerLegal = consumerProjectedResult == SpellCastResult.OK;
                    var compliceAvailability = CombatRuntimeXelorCastAvailability.FromCastResults(
                        compliceResult,
                        compliceProjectedResult,
                        (int)complice.InitialCooldown);
                    var setupAvailability = CombatRuntimeXelorCastAvailability.FromCastResults(
                        setupResult,
                        setupProjectedResult,
                        (int)telefragSetup.InitialCooldown);
                    var consumerAvailability = new CombatRuntimeXelorCastAvailability(
                        consumerResult == SpellCastResult.OK,
                        consumerProjectedResult == SpellCastResult.OK,
                        (int)consumer.InitialCooldown);
                    var proofRound = CombatRuntimeXelorProofRound.Resolve(
                        Math.Max(1, (int)(fight.TimeLine?.RoundNumber ?? 1)),
                        new[]
                        {
                            compliceAvailability,
                            setupAvailability,
                            consumerAvailability
                        });
                    geometryCandidates++;
                    var compliceLegal = compliceAvailability.LegalIgnoringHistory;
                    var setupLegal = setupAvailability.LegalIgnoringHistory;
                    if (compliceLegal)
                        compliceLegalCandidates++;
                    if (setupLegal)
                        setupLegalCandidates++;
                    if (consumerLegal)
                        consumerLegalCandidates++;
                    if (!compliceLegal
                        || !setupLegal
                        || !consumerLegal
                        || requireAiguille && aiguilleProjectedResult != SpellCastResult.OK
                        || proofRound <= 0)
                        continue;

                    var consumerFacts = actions.GetKnownSpellFacts()
                        .FirstOrDefault(facts => facts != null && facts.SpellId == consumerSpellId);
                    var setupFacts = actions.GetKnownSpellFacts()
                        .FirstOrDefault(facts => facts != null && facts.SpellId == telefragSetupSpellId);
                    var setupDamage = setupFacts?.Semantic != null
                        ? AdventurerDamageEstimator.Estimate(setupFacts.Semantic, xelor, target)
                        : 0d;
                    var sequenceDamage = consumerFacts?.Semantic != null
                        ? AdventurerDamageEstimator.Estimate(consumerFacts.Semantic, xelor, target)
                        : 0d;
                    var consumerContract = contractBuilder.BuildCurrentLevelContract(
                        xelor.GetSpell(consumerSpellId),
                        PlayableBreedEnum.Xelor);
                    var sequenceControl = AdventurerUtilityPayoffEvaluator.GetEffectiveApRemovalValue(
                        consumerContract,
                        new[] { alternateTelefragState },
                        target);
                    var sequenceValue = AdventurerUtilityPayoffEvaluator.CombineDamageAndUtility(
                        sequenceDamage,
                        sequenceControl);
                    // Scenario setup runs before the fight starts.  Invoking
                    // the whole planner here makes fixture construction depend
                    // on transient pre-fight state and can throw before a real
                    // runtime turn exists.  This scenario proves the concrete
                    // Complice -> Frappe -> Telefrag-consumer chain; the baseline value
                    // is therefore informational only.
                    var completeSimpleTurnValue = 0d;
                    var snapshot = new CombatRuntimeXelorTelefragFixtureSnapshot(
                        sourceCell.Id,
                        anchorCell.Id,
                        targetCell.Id,
                        anchorFree: fight.IsCellFree(anchorCell),
                        compliceLegal: compliceLegal,
                        teleportationLegal: setupLegal,
                        consumerLegal: consumerLegal,
                        hasSeededComplice: xelor.Summons?.Any(summon => summon != null && summon.IsAlive()) == true,
                        hasSeededTelefrag: target.NeedTelefragState
                            || target.HasState(telefragState)
                            || target.HasState(alternateTelefragState),
                        compliceSpellId: compliceSpellId,
                        teleportationSpellId: telefragSetupSpellId,
                        consumerSpellId: consumerSpellId,
                        availableAp: xelor.Stats[PlayerFields.AP].Total,
                        compliceApCost: (int)complice.ApCost,
                        teleportationApCost: (int)telefragSetup.ApCost,
                        telefragRewardAp: 2,
                        consumerApCost: (int)consumer.ApCost,
                        sequenceValue: XelorTelefragTacticalRules.CalculateSequenceValue(setupDamage, sequenceValue),
                        bestSimpleTurnValue: completeSimpleTurnValue,
                        targetWaterResistance: observedWaterResistance,
                        targetFireResistance: observedFireResistance,
                        proofRound: proofRound);
                    selected = SelectXelorTelefragChainFixture(new[] { snapshot });
                    if (selected != null)
                        break;
                }

                if (selected != null)
                    break;
            }

            if (selected == null)
            {
                xelor.Position.Cell = originalXelorCell;
                target.Position.Cell = originalTargetCell;
                restoreResistance();
                AddXelorTelefragSetupFailure(
                    run,
                    "no complete 13287/13252/13261 fixture geometry: candidates=" + geometryCandidates
                        + " compliceLegal=" + compliceLegalCandidates
                        + " frappeLegal=" + setupLegalCandidates
                        + " consumerLegal=" + consumerLegalCandidates);
                return;
            }

            xelor.Position.Cell = fight.Map.GetCell((short)selected.XelorCellId);
            target.Position.Cell = fight.Map.GetCell((short)selected.TargetCellId);
            ApplyXelorTelefragChainFixture(run, selected);
            if (requireAiguille)
            {
                run.ScenarioXelorAiguilleFixtureValid = true;
                run.ScenarioXelorAiguilleActorId = xelor.Id;
                run.ScenarioXelorAiguilleTargetId = target.Id;
                run.ScenarioXelorAiguilleLevel = xelor.GetSpell(aiguilleSpellId).CurrentLevel;
                run.ScenarioXelorAiguilleSpellId = aiguilleSpellId;
                run.ScenarioXelorAiguilleConsumerSpellId = consumerSpellId;
            }
        }

        public static void RunXelorAiguilleProcTurn(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor xelor,
            int adventurerTurn)
        {
            if (run == null || fight == null || xelor == null)
                return;

            if (adventurerTurn == 1 && !run.ScenarioXelorAiguilleCastAttempted)
            {
                run.ScenarioXelorAiguilleCastAttempted = true;
                run.ScenarioXelorAiguilleApBefore = xelor.AP;
                var target = fight.GetOneFighter((int)run.ScenarioXelorAiguilleTargetId);
                var spell = xelor.GetSpell(run.ScenarioXelorAiguilleSpellId);
                var targetCell = target?.Cell;
                run.ScenarioXelorAiguilleCastSucceeded = spell != null
                    && targetCell != null
                    && xelor.CanCastSpell(spell, targetCell) == SpellCastResult.OK
                    && xelor.CastSpell(spell, targetCell);
                run.ScenarioXelorAiguilleApAfter = xelor.AP;
                xelor.PassTurn();
                return;
            }

            if (adventurerTurn == 2 && !run.ScenarioXelorAiguilleFollowUpAttempted)
            {
                run.ScenarioXelorAiguilleFollowUpAttempted = true;
                var target = fight.GetOneFighter((int)run.ScenarioXelorAiguilleTargetId);
                var anchorCell = fight.Map.GetCell((short)run.ScenarioXelorAnchorCellId);
                var complice = xelor.GetSpell(13287);
                var telefragSetup = xelor.GetSpell(13252);
                var consumer = xelor.GetSpell(run.ScenarioXelorAiguilleConsumerSpellId);

                run.ScenarioXelorAiguilleCompliceSucceeded = CastXelorScenarioSpell(
                    xelor,
                    complice,
                    anchorCell);
                run.ScenarioXelorAiguilleFrappeSucceeded = CastXelorScenarioSpell(
                    xelor,
                    telefragSetup,
                    target?.Cell);
                run.ScenarioXelorAiguilleConsumerSucceeded = CastXelorScenarioSpell(
                    xelor,
                    consumer,
                    target?.Cell);

                xelor.PassTurn();
                run.TurnCapReached = true;
                if (fight.State == FightState.Fighting)
                    fight.EndFight();
                return;
            }

            xelor.PassTurn();
        }

        public static void RunSteamerSoulBreakerInterceptTurn(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor steamer,
            int adventurerTurn)
        {
            const int bathyscapheSpellId = 13869;
            const int soulBreakerSpellId = 13849;
            const int injectedDamage = 123;

            if (run == null || fight?.Map?.Cells == null || steamer == null)
                return;

            if (adventurerTurn != 1 || run.ScenarioDamageInterceptAttempted)
            {
                steamer.PassTurn();
                return;
            }

            run.ScenarioDamageInterceptAttempted = true;
            var protectedAlly = steamer.Team.Fighters
                .FirstOrDefault(actor => actor != null
                    && actor != steamer
                    && !actor.IsSummoned()
                    && actor.IsAlive());
            var enemy = steamer.OpposedTeam.Fighters
                .FirstOrDefault(actor => actor != null
                    && !actor.IsSummoned()
                    && actor.IsAlive());
            var bathyscaphe = steamer.GetSpell(bathyscapheSpellId);
            var soulBreaker = steamer.GetSpell(soulBreakerSpellId);
            if (protectedAlly == null || enemy == null || bathyscaphe == null || soulBreaker == null)
            {
                run.Violations.Add(run.Violation(
                    "STEAMER_DAMAGE_INTERCEPT_SETUP_FAILED",
                    "Steamer intercept fixture is missing its ally, enemy, Bathyscaphe or Brise l'Ame spell",
                    new
                    {
                        protectedAlly = protectedAlly?.Id ?? 0,
                        enemy = enemy?.Id ?? 0,
                        hasBathyscaphe = bathyscaphe != null,
                        hasSoulBreaker = soulBreaker != null
                    }));
                steamer.PassTurn();
                return;
            }

            Cell turretCell = null;
            Cell allyCell = null;
            Cell enemyCell = null;
            foreach (var candidate in fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.IsCellFree(cell)
                    && steamer.CanCastSpell(bathyscaphe, cell) == SpellCastResult.OK)
                .OrderBy(cell => new MapPoint(steamer.Cell).ManhattanDistanceTo(cell))
                .ThenBy(cell => cell.Id))
            {
                var adjacentToTurret = new MapPoint(candidate)
                    .GetAdjacentCells()
                    .Select(point => fight.Map.GetCell(point.CellId))
                    .Where(cell => IsAvailableFixtureCell(fight, cell, protectedAlly, steamer, candidate.Id))
                    .ToArray();
                foreach (var possibleAllyCell in adjacentToTurret)
                {
                    var possibleEnemyCell = new MapPoint(possibleAllyCell)
                        .GetAdjacentCells()
                        .Select(point => fight.Map.GetCell(point.CellId))
                        .FirstOrDefault(cell => IsAvailableFixtureCell(
                            fight,
                            cell,
                            enemy,
                            steamer,
                            candidate.Id,
                            possibleAllyCell.Id));
                    if (possibleEnemyCell == null)
                        continue;

                    turretCell = candidate;
                    allyCell = possibleAllyCell;
                    enemyCell = possibleEnemyCell;
                    break;
                }

                if (turretCell != null)
                    break;
            }

            if (turretCell == null || allyCell == null || enemyCell == null)
            {
                run.Violations.Add(run.Violation(
                    "STEAMER_DAMAGE_INTERCEPT_SETUP_FAILED",
                    "Could not find legal Bathyscaphe plus adjacent ally/enemy fixture cells",
                    new { steamerCell = steamer.Cell?.Id ?? -1 }));
                steamer.PassTurn();
                return;
            }

            run.ScenarioDamageInterceptSummonCastSucceeded = steamer.CastSpell(bathyscaphe, turretCell);
            var turret = fight.GetOneFighter(turretCell) as SummonedTurret;
            if (!run.ScenarioDamageInterceptSummonCastSucceeded || turret == null)
            {
                run.Violations.Add(run.Violation(
                    "STEAMER_DAMAGE_INTERCEPT_SUMMON_FAILED",
                    "Bathyscaphe did not create a SummonedTurret on the selected cell",
                    new { turretCell = turretCell.Id }));
                steamer.PassTurn();
                return;
            }

            protectedAlly.Position.Cell = allyCell;
            enemy.Position.Cell = enemyCell;
            run.ScenarioDamageInterceptInterceptorActorId = turret.Id;
            run.ScenarioDamageInterceptProtectedActorId = protectedAlly.Id;
            run.ScenarioDamageInterceptSourceActorId = enemy.Id;
            run.ScenarioDamageInterceptInterceptorCellId = turretCell.Id;
            run.ScenarioDamageInterceptProtectedCellId = allyCell.Id;
            run.ScenarioDamageInterceptSourceCellId = enemyCell.Id;

            run.ScenarioDamageInterceptSpellCastSucceeded =
                steamer.CanCastSpell(soulBreaker, turret.Cell) == SpellCastResult.OK
                && steamer.CastSpell(soulBreaker, turret.Cell);
            var interceptApplied = protectedAlly.GetBuffs(buff =>
                    buff.Spell.Id == soulBreakerSpellId
                    && buff.Effect.EffectId == EffectsEnum.Effect_DamageIntercept)
                .Any();
            run.ScenarioDamageInterceptBuffApplied = interceptApplied;
            if (!run.ScenarioDamageInterceptSpellCastSucceeded || !interceptApplied)
            {
                run.Violations.Add(run.Violation(
                    "STEAMER_DAMAGE_INTERCEPT_CAST_FAILED",
                    "Brise l'Ame did not apply its melee damage-intercept buff to the adjacent ally",
                    new
                    {
                        cast = run.ScenarioDamageInterceptSpellCastSucceeded,
                        interceptApplied,
                        turret = turret.Id,
                        protectedAlly = protectedAlly.Id
                    }));
                steamer.PassTurn();
                return;
            }

            var turretLifeBefore = turret.LifePoints;
            var allyLifeBefore = protectedAlly.LifePoints;
            var steamerLifeBefore = steamer.LifePoints;
            protectedAlly.InflictDamage(new Damage(injectedDamage)
            {
                Source = enemy,
                School = EffectSchoolEnum.Unknown,
                IgnoreDamageBoost = true,
                IgnoreDamageReduction = true
            });
            run.ScenarioDamageInterceptInjectedDamage = injectedDamage;
            run.ScenarioDamageInterceptInterceptorLifeLost = turretLifeBefore - turret.LifePoints;
            run.ScenarioDamageInterceptProtectedLifeLost = allyLifeBefore - protectedAlly.LifePoints;
            run.ScenarioDamageInterceptCasterLifeLost = steamerLifeBefore - steamer.LifePoints;

            if (run.ScenarioDamageInterceptInterceptorLifeLost <= 0
                || run.ScenarioDamageInterceptProtectedLifeLost != 0
                || run.ScenarioDamageInterceptCasterLifeLost != 0)
            {
                run.Violations.Add(run.Violation(
                    "STEAMER_DAMAGE_INTERCEPT_WRONG_RECIPIENT",
                    "Brise l'Ame did not redirect the injected melee hit exclusively to the turret",
                    new
                    {
                        injectedDamage,
                        turretLoss = run.ScenarioDamageInterceptInterceptorLifeLost,
                        protectedLoss = run.ScenarioDamageInterceptProtectedLifeLost,
                        steamerLoss = run.ScenarioDamageInterceptCasterLifeLost
                    }));
            }

            steamer.PassTurn();
            run.TurnCapReached = true;
            if (fight.State == FightState.Fighting)
                fight.EndFight();
        }

        public static void RunFecaEgideInterceptTurn(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor feca,
            int adventurerTurn)
        {
            const int egideSpellId = 13018;
            const int egideAuraSpellId = 29086;
            const int injectedDamage = 123;

            if (run == null || fight?.Map?.Cells == null || feca == null)
                return;

            if (adventurerTurn != 1 || run.ScenarioDamageInterceptAttempted)
            {
                feca.PassTurn();
                return;
            }

            run.ScenarioDamageInterceptAttempted = true;
            var protectedAlly = feca.Team.Fighters
                .FirstOrDefault(actor => actor != null
                    && actor != feca
                    && !actor.IsSummoned()
                    && actor.IsAlive());
            var enemy = feca.OpposedTeam.Fighters
                .FirstOrDefault(actor => actor != null
                    && !actor.IsSummoned()
                    && actor.IsAlive());
            var egide = feca.GetSpell(egideSpellId);
            if (protectedAlly == null || enemy == null || egide == null)
            {
                run.Violations.Add(run.Violation(
                    "FECA_DAMAGE_INTERCEPT_SETUP_FAILED",
                    "Feca intercept fixture is missing its ally, enemy or Egide spell",
                    new
                    {
                        protectedAlly = protectedAlly?.Id ?? 0,
                        enemy = enemy?.Id ?? 0,
                        hasEgide = egide != null
                    }));
                feca.PassTurn();
                return;
            }

            Cell shieldCell = null;
            Cell allyCell = null;
            foreach (var candidate in fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.IsCellFree(cell)
                    && feca.CanCastSpell(egide, cell) == SpellCastResult.OK)
                .OrderBy(cell => new MapPoint(feca.Cell).ManhattanDistanceTo(cell))
                .ThenBy(cell => cell.Id))
            {
                var possibleAllyCell = new MapPoint(candidate)
                    .GetAdjacentCells()
                    .Select(point => fight.Map.GetCell(point.CellId))
                    .FirstOrDefault(cell => IsAvailableFixtureCell(
                        fight,
                        cell,
                        protectedAlly,
                        feca,
                        candidate.Id));
                if (possibleAllyCell == null)
                    continue;

                shieldCell = candidate;
                allyCell = possibleAllyCell;
                break;
            }

            if (shieldCell == null || allyCell == null)
            {
                run.Violations.Add(run.Violation(
                    "FECA_DAMAGE_INTERCEPT_SETUP_FAILED",
                    "Could not find legal Egide plus adjacent ally fixture cells",
                    new { fecaCell = feca.Cell?.Id ?? -1 }));
                feca.PassTurn();
                return;
            }

            protectedAlly.Position.Cell = allyCell;
            run.ScenarioDamageInterceptSummonCastSucceeded = feca.CastSpell(egide, shieldCell);
            var shield = fight.GetOneFighter(shieldCell) as SummonedMonster;
            if (!run.ScenarioDamageInterceptSummonCastSucceeded
                || shield == null
                || shield.SummoningEffect == null
                || shield.SummoningEffect.Spell.Id != egideSpellId)
            {
                run.Violations.Add(run.Violation(
                    "FECA_DAMAGE_INTERCEPT_SUMMON_FAILED",
                    "Egide did not create its expected static shield on the selected cell",
                    new { shieldCell = shieldCell.Id }));
                feca.PassTurn();
                return;
            }

            run.ScenarioDamageInterceptInterceptorActorId = shield.Id;
            run.ScenarioDamageInterceptProtectedActorId = protectedAlly.Id;
            run.ScenarioDamageInterceptSourceActorId = enemy.Id;
            run.ScenarioDamageInterceptInterceptorCellId = shieldCell.Id;
            run.ScenarioDamageInterceptProtectedCellId = allyCell.Id;
            run.ScenarioDamageInterceptSourceCellId = enemy.Cell?.Id ?? -1;
            run.ScenarioDamageInterceptSpellCastSucceeded = true;
            var interceptApplied = protectedAlly.GetBuffs(buff =>
                    buff.Spell.Id == egideAuraSpellId
                    && buff.Effect.EffectId == EffectsEnum.Effect_DamageIntercept)
                .Any();
            run.ScenarioDamageInterceptBuffApplied = interceptApplied;
            if (!interceptApplied)
            {
                run.Violations.Add(run.Violation(
                    "FECA_DAMAGE_INTERCEPT_BUFF_MISSING",
                    "Egide's Sanctuary aura did not apply its damage-intercept buff to the adjacent ally",
                    new
                    {
                        shield = shield.Id,
                        protectedAlly = protectedAlly.Id
                    }));
                feca.PassTurn();
                return;
            }

            var shieldLifeBefore = shield.LifePoints;
            var allyLifeBefore = protectedAlly.LifePoints;
            var fecaLifeBefore = feca.LifePoints;
            protectedAlly.InflictDamage(new Damage(injectedDamage)
            {
                Source = enemy,
                School = EffectSchoolEnum.Unknown,
                IgnoreDamageBoost = true,
                IgnoreDamageReduction = true
            });
            run.ScenarioDamageInterceptInjectedDamage = injectedDamage;
            run.ScenarioDamageInterceptInterceptorLifeLost = shieldLifeBefore - shield.LifePoints;
            run.ScenarioDamageInterceptProtectedLifeLost = allyLifeBefore - protectedAlly.LifePoints;
            run.ScenarioDamageInterceptCasterLifeLost = fecaLifeBefore - feca.LifePoints;

            if (run.ScenarioDamageInterceptInterceptorLifeLost <= 0
                || run.ScenarioDamageInterceptProtectedLifeLost != 0
                || run.ScenarioDamageInterceptCasterLifeLost != 0)
            {
                run.Violations.Add(run.Violation(
                    "FECA_DAMAGE_INTERCEPT_WRONG_RECIPIENT",
                    "Egide did not redirect the injected hit exclusively to the static shield",
                    new
                    {
                        injectedDamage,
                        shieldLoss = run.ScenarioDamageInterceptInterceptorLifeLost,
                        protectedLoss = run.ScenarioDamageInterceptProtectedLifeLost,
                        fecaLoss = run.ScenarioDamageInterceptCasterLifeLost
                    }));
            }

            feca.PassTurn();
            run.TurnCapReached = true;
            if (fight.State == FightState.Fighting)
                fight.EndFight();
        }

        public static void RunTriggerFamilyProofTurn(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor actor,
            int adventurerTurn,
            string scenario)
        {
            if (run == null || fight == null || actor == null)
                return;

            if (adventurerTurn != 1)
            {
                actor.PassTurn();
                return;
            }

            run.ScenarioTriggerProof["scenario"] = scenario;
            run.ScenarioTriggerProof["actorId"] = actor.Id;
            run.ScenarioTriggerProof["attempted"] = true;

            if (string.Equals(scenario, TriggerSramChakra, StringComparison.OrdinalIgnoreCase))
                RunSramChakraTriggerProof(run, fight, actor);
            else if (string.Equals(scenario, TriggerEniripsaMalicieux, StringComparison.OrdinalIgnoreCase))
                RunEniripsaMalicieuxTriggerProof(run, fight, actor);
            else if (string.Equals(scenario, TriggerEnutrofTourbiere, StringComparison.OrdinalIgnoreCase))
                RunEnutrofTourbiereTriggerProof(run, fight, actor);
            else if (string.Equals(scenario, TriggerRoublardStratageme, StringComparison.OrdinalIgnoreCase))
                RunRoublardStratagemeTriggerProof(run, fight, actor);
            else if (string.Equals(scenario, TriggerDisCryotherapie, StringComparison.OrdinalIgnoreCase))
                RunCryotherapieDispelTriggerProof(run, fight, actor);
            else if (string.Equals(scenario, TriggerZobalGrimace, StringComparison.OrdinalIgnoreCase))
                RunZobalGrimaceTriggerProof(run, fight, actor);

            actor.PassTurn();
            run.TurnCapReached = true;
            if (fight.State == FightState.Fighting)
                fight.EndFight();
        }

        private static FightActor GetTriggerProofEnemy(IFight fight, FightActor actor)
        {
            return fight?.GetAllFighters()
                .FirstOrDefault(candidate => candidate != null
                    && candidate != actor
                    && candidate.Team != actor.Team
                    && candidate.IsAlive());
        }

        private static bool CastTriggerProofSpell(FightActor caster, Spell spell, Cell targetCell)
        {
            return caster != null
                && spell != null
                && targetCell != null
                && caster.CastSpell(new SpellCastInformations(caster, spell, targetCell)
                {
                    Force = true,
                    Silent = true,
                    ApFree = true
                });
        }

        private static void AddTriggerProofFailure(
            CombatRuntimeRun run,
            string code,
            string message,
            object details = null)
        {
            run.Violations.Add(run.Violation(code, message, details));
            run.ScenarioTriggerProof["passed"] = false;
        }

        private static void MarkTriggerProofPassed(CombatRuntimeRun run)
        {
            if (!run.ScenarioTriggerProof.ContainsKey("passed"))
                run.ScenarioTriggerProof["passed"] = true;
        }

        private static void RunSramChakraTriggerProof(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor sram)
        {
            const int rootSpellId = 12903;
            const int triggeredSpellId = 24003;
            var target = GetTriggerProofEnemy(fight, sram);
            var spell = sram.GetSpell(rootSpellId);
            if (target?.Cell == null || spell == null)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_SRAM_CHAKRA_SETUP_FAILED",
                    "Concentration de Chakra proof needs spell 12903 and a live enemy",
                    new { hasTarget = target != null, hasSpell = spell != null });
                return;
            }

            sram.DamageTaken = Math.Min(
                Math.Max(100, sram.MaxLifePoints / 4),
                Math.Max(0, sram.MaxLifePoints - 1));
            var lifeBeforeRoot = sram.LifePoints;
            var targetBeforeRoot = target.LifePoints;
            var rootCast = CastTriggerProofSpell(sram, spell, target.Cell);
            var lifeAfterRoot = sram.LifePoints;
            var targetAfterRoot = target.LifePoints;

            // The trigger only needs a real Trap marker on the incoming
            // damage.  Reuse the proven 2.73 Sram spell data here so the
            // fixture does not depend on legacy spell ids that may be absent
            // from the imported catalogue.
            var trapSpell = spell;
            var triggeredTrapSpell = new Spell(triggeredSpellId, (byte)Math.Max(1, (int)spell.CurrentLevel));
            var trapEffect = new EffectDice((short)400, triggeredSpellId, 1, 12128795, new EffectBase());
            var trap = new Trap(
                (short)fight.PopNextTriggerId(),
                sram,
                trapSpell,
                trapEffect,
                triggeredTrapSpell,
                target.Cell,
                SpellShapeEnum.P,
                0,
                0);
            var targetBeforeTrap = target.LifePoints;
            target.InflictDamage(new Damage(1)
            {
                Source = sram,
                Spell = triggeredTrapSpell,
                TargetCell = target.Cell,
                MarkTrigger = trap
            });
            var lifeAfterTrap = sram.LifePoints;
            var targetAfterTrap = target.LifePoints;

            run.ScenarioTriggerProof["rootSpellId"] = rootSpellId;
            run.ScenarioTriggerProof["triggeredSpellId"] = triggeredSpellId;
            run.ScenarioTriggerProof["rootCastSucceeded"] = rootCast;
            run.ScenarioTriggerProof["casterLifeBeforeRoot"] = lifeBeforeRoot;
            run.ScenarioTriggerProof["casterLifeAfterRoot"] = lifeAfterRoot;
            run.ScenarioTriggerProof["casterLifeAfterTrapDamage"] = lifeAfterTrap;
            run.ScenarioTriggerProof["targetLifeBeforeRoot"] = targetBeforeRoot;
            run.ScenarioTriggerProof["targetLifeAfterRoot"] = targetAfterRoot;
            run.ScenarioTriggerProof["targetLifeBeforeTrapDamage"] = targetBeforeTrap;
            run.ScenarioTriggerProof["targetLifeAfterTrapDamage"] = targetAfterTrap;

            if (!rootCast || lifeAfterRoot != lifeBeforeRoot || lifeAfterTrap <= lifeAfterRoot
                || targetBeforeTrap - targetAfterTrap <= 1)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_SRAM_CHAKRA_CONSEQUENCE_FAILED",
                    "12903 must not steal immediately; trap damage must trigger the 24003 steal",
                    new
                    {
                        rootCast,
                        lifeBeforeRoot,
                        lifeAfterRoot,
                        lifeAfterTrap,
                        trapLifeLoss = targetBeforeTrap - targetAfterTrap
                    });
                return;
            }

            MarkTriggerProofPassed(run);
        }

        private static void RunEniripsaMalicieuxTriggerProof(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor eniripsa)
        {
            const int rootSpellId = 25878;
            const int triggeredSpellId = 25895;
            const int powerPerMp = 30;
            const short usedMp = 3;
            var target = GetTriggerProofEnemy(fight, eniripsa);
            var spell = eniripsa.GetSpell(rootSpellId);
            if (target?.Cell == null || spell == null)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_ENI_MALICIEUX_SETUP_FAILED",
                    "Mot Malicieux proof needs spell 25878 and a live enemy",
                    new { hasTarget = target != null, hasSpell = spell != null });
                return;
            }

            var rootCast = CastTriggerProofSpell(eniripsa, spell, target.Cell);
            var stacksBefore = target.GetBuffs(buff => buff.Spell.Id == triggeredSpellId).Count();
            var powerBeforeMpUse = target.Stats[PlayerFields.DamageBonusPercent].Total;
            var useMpSucceeded = target.UseMP(usedMp);
            var stacksAfter = target.GetBuffs(buff => buff.Spell.Id == triggeredSpellId).Count();
            var powerAfterMpUse = target.Stats[PlayerFields.DamageBonusPercent].Total;

            run.ScenarioTriggerProof["rootSpellId"] = rootSpellId;
            run.ScenarioTriggerProof["triggeredSpellId"] = triggeredSpellId;
            run.ScenarioTriggerProof["rootCastSucceeded"] = rootCast;
            run.ScenarioTriggerProof["mpUseSucceeded"] = useMpSucceeded;
            run.ScenarioTriggerProof["mpUsed"] = usedMp;
            run.ScenarioTriggerProof["stacksBeforeMpUse"] = stacksBefore;
            run.ScenarioTriggerProof["stacksAfterMpUse"] = stacksAfter;
            run.ScenarioTriggerProof["powerBeforeMpUse"] = powerBeforeMpUse;
            run.ScenarioTriggerProof["powerAfterMpUse"] = powerAfterMpUse;

            if (!rootCast
                || !useMpSucceeded
                || stacksAfter - stacksBefore != usedMp
                || powerBeforeMpUse - powerAfterMpUse != usedMp * powerPerMp)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_ENI_MALICIEUX_CONSEQUENCE_FAILED",
                    "25878 must apply one 25895 power-loss stack per MP used by the target",
                    new
                    {
                        rootCast,
                        useMpSucceeded,
                        stacksBefore,
                        stacksAfter,
                        powerBeforeMpUse,
                        powerAfterMpUse
                    });
                return;
            }

            MarkTriggerProofPassed(run);
        }

        private static void RunEnutrofTourbiereTriggerProof(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor enutrof)
        {
            const int spellId = 13358;
            const short spentMp = 2;
            var target = GetTriggerProofEnemy(fight, enutrof);
            var spell = enutrof.GetSpell(spellId);
            if (target?.Cell == null || spell == null)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_ENUTROF_TOURBIERE_SETUP_FAILED",
                    "Tourbière proof needs spell 13358 and a live enemy",
                    new { hasTarget = target != null, hasSpell = spell != null });
                return;
            }

            target.DamageTaken = 0;
            var beforeBaseline = target.LifePoints;
            var baselineCast = CastTriggerProofSpell(enutrof, spell, target.Cell);
            var baselineDamage = beforeBaseline - target.LifePoints;

            target.DamageTaken = 0;
            enutrof.LostMP(spentMp, target);
            var counterAfterMpLoss = enutrof.MovementMPUsedThisTurn;
            var beforeMpLossCast = target.LifePoints;
            var mpLossCast = CastTriggerProofSpell(enutrof, spell, target.Cell);
            var mpLossDamage = beforeMpLossCast - target.LifePoints;

            target.DamageTaken = 0;
            enutrof.UseMP(spentMp);
            var counterAfterMovement = enutrof.MovementMPUsedThisTurn;
            var beforeMovementCast = target.LifePoints;
            var movementCast = CastTriggerProofSpell(enutrof, spell, target.Cell);
            var movementDamage = beforeMovementCast - target.LifePoints;

            run.ScenarioTriggerProof["rootSpellId"] = spellId;
            run.ScenarioTriggerProof["baselineCastSucceeded"] = baselineCast;
            run.ScenarioTriggerProof["mpLossCastSucceeded"] = mpLossCast;
            run.ScenarioTriggerProof["movementCastSucceeded"] = movementCast;
            run.ScenarioTriggerProof["movementMpUsedAfterMpLoss"] = counterAfterMpLoss;
            run.ScenarioTriggerProof["movementMpUsedAfterMovement"] = counterAfterMovement;
            run.ScenarioTriggerProof["baselineDamage"] = baselineDamage;
            run.ScenarioTriggerProof["mpLossDamage"] = mpLossDamage;
            run.ScenarioTriggerProof["movementDamage"] = movementDamage;
            run.ScenarioTriggerProof["baseDamageBoostPerMovementMp"] = 5;

            if (!baselineCast
                || !mpLossCast
                || !movementCast
                || counterAfterMpLoss != 0
                || counterAfterMovement != spentMp
                || movementDamage <= baselineDamage
                || movementDamage <= mpLossDamage)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_ENUTROF_TOURBIERE_CONSEQUENCE_FAILED",
                    "13358 must scale from movement MP only; MP loss must not increment MovementMPUsedThisTurn",
                    new
                    {
                        baselineCast,
                        mpLossCast,
                        movementCast,
                        counterAfterMpLoss,
                        counterAfterMovement,
                        baselineDamage,
                        mpLossDamage,
                        movementDamage
                    });
                return;
            }

            MarkTriggerProofPassed(run);
        }

        private static void RunRoublardStratagemeTriggerProof(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor roublard)
        {
            const int spellId = 13476;
            const int fireBombSpellId = 13444;
            var duel = fight as FightDuel;
            var spell = roublard.GetSpell(spellId);
            if (duel == null || spell == null || roublard.Cell == null)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_ROUBLARD_STRATAGEME_SETUP_FAILED",
                    "Stratagème proof needs a duel and spell 13476",
                    new { duel = duel != null, hasSpell = spell != null });
                return;
            }

            var origin = new MapPoint(roublard.Cell);
            var cells = duel.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && duel.GetOneFighter(cell) == null)
                .OrderBy(cell => origin.ManhattanDistanceTo(cell))
                .ThenBy(cell => cell.Id)
                .Take(3)
                .ToArray();
            if (cells.Length < 3
                || !AddRoublardBomb(duel, roublard, fireBombSpellId, cells[0])
                || !AddRoublardBomb(duel, roublard, fireBombSpellId, cells[1]))
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_ROUBLARD_STRATAGEME_BOMB_SETUP_FAILED",
                    "Could not seed two Roublard bombs for failed/successful rollback cases",
                    new { freeCells = cells.Length });
                return;
            }

            var failedBomb = duel.GetAllFighters()
                .OfType<SummonedBomb>()
                .FirstOrDefault(bomb => bomb.Summoner == roublard && bomb.Cell == cells[0]);
            var successfulBomb = duel.GetAllFighters()
                .OfType<SummonedBomb>()
                .FirstOrDefault(bomb => bomb.Summoner == roublard && bomb.Cell == cells[1]);
            if (failedBomb == null || successfulBomb == null)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_ROUBLARD_STRATAGEME_BOMB_LOOKUP_FAILED",
                    "Seeded Stratagème bombs were not present in the fight");
                return;
            }

            var successfulPreviousCellId = successfulBomb.Cell.Id;
            successfulBomb.Position.Cell = cells[2];
            var successfulCurrentCellId = successfulBomb.Cell.Id;

            var failedCast = CastTriggerProofSpell(roublard, spell, failedBomb.Cell);
            var failedShield = failedBomb.Shield();
            var failedCellAfter = failedBomb.Cell.Id;

            var successfulCast = CastTriggerProofSpell(roublard, spell, successfulBomb.Cell);
            var successfulShield = successfulBomb.Shield();
            var successfulCellAfter = successfulBomb.Cell.Id;

            run.ScenarioTriggerProof["rootSpellId"] = spellId;
            run.ScenarioTriggerProof["triggeredSpellId"] = 25580;
            run.ScenarioTriggerProof["failedRollbackCastSucceeded"] = failedCast;
            run.ScenarioTriggerProof["failedRollbackShield"] = failedShield;
            run.ScenarioTriggerProof["failedRollbackCellAfter"] = failedCellAfter;
            run.ScenarioTriggerProof["successfulRollbackCastSucceeded"] = successfulCast;
            run.ScenarioTriggerProof["successfulRollbackShield"] = successfulShield;
            run.ScenarioTriggerProof["successfulRollbackPreviousCell"] = successfulPreviousCellId;
            run.ScenarioTriggerProof["successfulRollbackCurrentCell"] = successfulCurrentCellId;
            run.ScenarioTriggerProof["successfulRollbackCellAfter"] = successfulCellAfter;

            if (!failedCast
                || !successfulCast
                || failedShield != 0
                || successfulShield <= 0
                || successfulCellAfter != successfulPreviousCellId)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_ROUBLARD_STRATAGEME_CONSEQUENCE_FAILED",
                    "13476 must leave no shield when rollback has no previous cell and retain 25580 shield after successful rollback",
                    new
                    {
                        failedCast,
                        successfulCast,
                        failedShield,
                        successfulShield,
                        successfulPreviousCellId,
                        successfulCurrentCellId,
                        successfulCellAfter
                    });
                return;
            }

            MarkTriggerProofPassed(run);
        }

        private static void RunCryotherapieDispelTriggerProof(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor eniripsa)
        {
            const int rootSpellId = 25875;
            const int reactionSpellId = 25894;
            var target = GetTriggerProofEnemy(fight, eniripsa);
            var spell = eniripsa.GetSpell(rootSpellId);
            if (target?.Cell == null || spell == null)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_DIS_CRYOTHERAPIE_SETUP_FAILED",
                    "Cryothérapie proof needs spell 25875 and a live enemy",
                    new { hasTarget = target != null, hasSpell = spell != null });
                return;
            }

            var rootCast = CastTriggerProofSpell(eniripsa, spell, target.Cell);
            var rootBuffsBeforeDispel = target.GetBuffs(buff => buff.Spell.Id == rootSpellId).Count();
            var lifeBeforeDispel = target.LifePoints;
            target.RemoveAndDispellAllBuffs(FightDispellableEnum.DISPELLABLE);
            var lifeAfterDispel = target.LifePoints;
            var rootBuffsAfterDispel = target.GetBuffs(buff => buff.Spell.Id == rootSpellId).Count();

            run.ScenarioTriggerProof["rootSpellId"] = rootSpellId;
            run.ScenarioTriggerProof["triggeredSpellId"] = reactionSpellId;
            run.ScenarioTriggerProof["rootCastSucceeded"] = rootCast;
            run.ScenarioTriggerProof["rootBuffsBeforeDispel"] = rootBuffsBeforeDispel;
            run.ScenarioTriggerProof["rootBuffsAfterDispel"] = rootBuffsAfterDispel;
            run.ScenarioTriggerProof["lifeBeforeDispel"] = lifeBeforeDispel;
            run.ScenarioTriggerProof["lifeAfterDispel"] = lifeAfterDispel;
            run.ScenarioTriggerProof["earlyDispelReactionDamage"] = lifeBeforeDispel - lifeAfterDispel;

            if (!rootCast
                || rootBuffsBeforeDispel == 0
                || lifeAfterDispel >= lifeBeforeDispel)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_DIS_CRYOTHERAPIE_CONSEQUENCE_FAILED",
                    "Removing Cryothérapie early must fire its DIS reaction and damage the enemy through 25894",
                    new
                    {
                        rootCast,
                        rootBuffsBeforeDispel,
                        rootBuffsAfterDispel,
                        lifeBeforeDispel,
                        lifeAfterDispel
                    });
                return;
            }

            MarkTriggerProofPassed(run);
        }

        private static void RunZobalGrimaceTriggerProof(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor zobal)
        {
            const int rootSpellId = 13424;
            const int startingSpellId = 13427;
            const int grimaceMonsterId = 5152;
            var spell = zobal.GetSpell(rootSpellId);
            var targetCell = fight?.Map?.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.GetOneFighter(cell) == null)
                .OrderBy(cell => new MapPoint(zobal.Cell).ManhattanDistanceTo(cell))
                .ThenBy(cell => cell.Id)
                .FirstOrDefault();
            if (spell == null || targetCell == null)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_ZOBAL_GRIMACE_SETUP_FAILED",
                    "Grimace proof needs spell 13424 and a free summon cell",
                    new { hasSpell = spell != null, hasCell = targetCell != null });
                return;
            }

            var rootCast = CastTriggerProofSpell(zobal, spell, targetCell);
            var grimace = fight.GetAllFighters()
                .OfType<SummonedMonster>()
                .FirstOrDefault(summon => summon.Summoner == zobal
                    && summon.Monster != null
                    && summon.Monster.MonsterId == grimaceMonsterId);
            if (!rootCast || grimace == null)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_ZOBAL_GRIMACE_SUMMON_FAILED",
                    "Casting 13424 did not create the 5152 Grimace summon",
                    new { rootCast, hasSummon = grimace != null });
                return;
            }

            var startingSpellBuffs = grimace.GetBuffs(buff => buff.Spell.Id == startingSpellId).Count();
            var grimaceShieldBefore = grimace.Shield();
            var zobalShieldBefore = zobal.Shield();
            grimace.TriggerBuffs(grimace, BuffTriggerType.OnTackle);
            var grimaceShieldAfter = grimace.Shield();
            var zobalShieldAfter = zobal.Shield();

            run.ScenarioTriggerProof["rootSpellId"] = rootSpellId;
            run.ScenarioTriggerProof["startingSpellId"] = startingSpellId;
            run.ScenarioTriggerProof["rootCastSucceeded"] = rootCast;
            run.ScenarioTriggerProof["grimaceActorId"] = grimace.Id;
            run.ScenarioTriggerProof["startingSpellBuffCount"] = startingSpellBuffs;
            run.ScenarioTriggerProof["grimaceShieldBeforeTackle"] = grimaceShieldBefore;
            run.ScenarioTriggerProof["grimaceShieldAfterTackle"] = grimaceShieldAfter;
            run.ScenarioTriggerProof["zobalShieldBeforeTackle"] = zobalShieldBefore;
            run.ScenarioTriggerProof["zobalShieldAfterTackle"] = zobalShieldAfter;

            if (startingSpellBuffs == 0
                || grimaceShieldAfter <= grimaceShieldBefore)
            {
                AddTriggerProofFailure(
                    run,
                    "TRIGGER_ZOBAL_GRIMACE_CONSEQUENCE_FAILED",
                    "Grimace starting spell 13427 must react to OnTackle by shielding the summon",
                    new
                    {
                        startingSpellBuffs,
                        grimaceShieldBefore,
                        grimaceShieldAfter,
                        zobalShieldBefore,
                        zobalShieldAfter
                    });
                return;
            }

            MarkTriggerProofPassed(run);
        }

        private static bool IsAvailableFixtureCell(
            IFight fight,
            Cell cell,
            FightActor actorAllowedOnCell,
            FightActor steamer,
            params int[] excludedCellIds)
        {
            if (fight == null
                || cell == null
                || !cell.Walkable
                || cell.NonWalkableDuringFight
                || cell == steamer?.Cell
                || (excludedCellIds != null && excludedCellIds.Contains(cell.Id)))
            {
                return false;
            }

            var occupant = fight.GetOneFighter(cell);
            return occupant == null || occupant == actorAllowedOnCell;
        }

        private static bool CastXelorScenarioSpell(
            CompanionActor xelor,
            Spell spell,
            Cell targetCell)
        {
            return xelor != null
                && spell != null
                && targetCell != null
                && xelor.CanCastSpell(spell, targetCell) == SpellCastResult.OK
                && xelor.CastSpell(spell, targetCell);
        }

        private static SpellCastResult GetXelorFutureTakenCellCastResult(
            CompanionActor caster,
            Spell spell,
            Cell sourceCell,
            Cell targetCell,
            bool ignoreHistory)
        {
            if (caster == null || spell == null || sourceCell == null || targetCell == null)
                return SpellCastResult.CANNOT_PLAY;

            var bypassed = new List<SpellCastResult>
            {
                SpellCastResult.CANNOT_PLAY,
                SpellCastResult.CELL_NOT_FREE,
                SpellCastResult.UNWALKABLE_CELL
            };
            if (ignoreHistory)
                bypassed.Add(SpellCastResult.HISTORY_ERROR);

            return caster.CanCastSpell(new SpellCastInformations(caster, spell, targetCell)
            {
                CastCell = sourceCell,
                BypassedConditions = bypassed.ToArray(),
                Silent = true
            });
        }

        private static double CalculateXelorCompleteSimpleTurnValue(
            AdventurerContext context,
            AdventurerActions actions,
            AdventurerTurnPlan simplePlan,
            CompanionActor xelor,
            FightActor target,
            AdventurerSpellInventoryBuilder contractBuilder)
        {
            if (context == null
                || actions == null
                || simplePlan == null
                || xelor == null
                || target == null
                || contractBuilder == null)
            {
                return 0d;
            }

            var noProjectedStates = new int[0];
            var plannedValue = simplePlan.Actions.Sum(action =>
            {
                if (action == null)
                    return 0d;

                var spell = action.Spell ?? xelor.GetSpell(action.SpellId);
                var contract = contractBuilder.BuildCurrentLevelContract(
                    spell,
                    PlayableBreedEnum.Xelor);
                var control = AdventurerUtilityPayoffEvaluator.GetEffectiveApRemovalValue(
                    contract,
                    noProjectedStates,
                    action.Target ?? target);
                return AdventurerUtilityPayoffEvaluator.CombineDamageAndUtility(
                    action.EstimatedDamage,
                    control);
            });
            var remainingAp = Math.Max(0, xelor.AP - simplePlan.PlannedApCost);
            if (remainingAp <= 0)
                return plannedValue;

            var plannedCasts = simplePlan.Actions
                .Where(action => action != null && action.SpellId > 0)
                .GroupBy(action => action.SpellId)
                .ToDictionary(group => group.Key, group => group.Count());
            var projectedSourceCell = simplePlan.MoveCell ?? xelor.Cell;
            var residualActions = new List<XelorResidualActionValue>();
            foreach (var facts in actions.GetKnownSpellFacts()
                .Where(facts => facts?.Spell?.CurrentSpellLevel != null
                    && facts.Semantic != null
                    && facts.Semantic.Damages.Any(damage => damage != null && damage.AverageValue > 0)))
            {
                var level = facts.Spell.CurrentSpellLevel;
                var apCost = (int)level.ApCost;
                if (apCost <= 0
                    || apCost > remainingAp
                    || !actions.CanCastOnCellFromCell(facts.SpellId, projectedSourceCell, target.Cell))
                {
                    continue;
                }

                int alreadyPlanned;
                plannedCasts.TryGetValue(facts.SpellId, out alreadyPlanned);
                var maxByTurn = level.MaxCastPerTurn > 0
                    ? (int)level.MaxCastPerTurn
                    : remainingAp / apCost + alreadyPlanned;
                var maxByTarget = level.MaxCastPerTarget > 0
                    ? (int)level.MaxCastPerTarget
                    : maxByTurn;
                var remainingCasts = Math.Max(
                    0,
                    Math.Min(maxByTurn, maxByTarget) - alreadyPlanned);
                if (remainingCasts <= 0)
                    continue;

                var damageValue = AdventurerDamageEstimator.Estimate(
                    facts.Semantic,
                    xelor,
                    target);
                var contract = contractBuilder.BuildCurrentLevelContract(
                    facts.Spell,
                    PlayableBreedEnum.Xelor);
                var controlValue = AdventurerUtilityPayoffEvaluator.GetEffectiveApRemovalValue(
                    contract,
                    noProjectedStates,
                    target);
                residualActions.Add(new XelorResidualActionValue(
                    facts.SpellId,
                    apCost,
                    AdventurerUtilityPayoffEvaluator.CombineDamageAndUtility(
                        damageValue,
                        controlValue),
                    remainingCasts));
            }

            return XelorTelefragTacticalRules.CalculateCompleteTurnValue(
                plannedValue,
                remainingAp,
                residualActions);
        }

        private static bool IsAvailableXelorFixtureCell(
            IFight fight,
            Cell cell,
            FightActor xelor,
            FightActor target)
        {
            if (fight == null
                || cell == null
                || !cell.Walkable
                || cell.NonWalkableDuringFight)
            {
                return false;
            }

            var occupant = fight.GetOneFighter(cell);
            return occupant == null || occupant == xelor || occupant == target;
        }

        private static int[] CaptureXelorTargetResistanceContext(FightActor target)
        {
            return new[]
            {
                target.Stats[PlayerFields.WaterResistPercent].Context,
                target.Stats[PlayerFields.FireResistPercent].Context,
                target.Stats[PlayerFields.PvpWaterResistPercent].Context,
                target.Stats[PlayerFields.PvpFireResistPercent].Context
            };
        }

        private static void ApplyXelorTargetResistanceProfile(
            FightActor target,
            int waterResistance,
            int fireResistance)
        {
            SetScenarioStatTotal(target.Stats[PlayerFields.PvpWaterResistPercent], 0);
            SetScenarioStatTotal(target.Stats[PlayerFields.PvpFireResistPercent], 0);
            SetScenarioStatTotal(target.Stats[PlayerFields.WaterResistPercent], waterResistance);
            SetScenarioStatTotal(target.Stats[PlayerFields.FireResistPercent], fireResistance);
        }

        private static void RestoreXelorTargetResistanceContext(
            FightActor target,
            IReadOnlyList<int> values)
        {
            if (target == null || values == null || values.Count < 4)
                return;

            target.Stats[PlayerFields.WaterResistPercent].Context = values[0];
            target.Stats[PlayerFields.FireResistPercent].Context = values[1];
            target.Stats[PlayerFields.PvpWaterResistPercent].Context = values[2];
            target.Stats[PlayerFields.PvpFireResistPercent].Context = values[3];
        }

        private static void SetScenarioStatTotal(StatsData stat, int requestedTotal)
        {
            if (stat != null)
                stat.Context += requestedTotal - stat.Total;
        }

        private static void AddXelorTelefragSetupFailure(CombatRuntimeRun run, string reason)
        {
            if (run == null)
                return;

            run.StopReason = "scenario-setup-failed";
            run.Violations.Add(run.Violation(
                "XELOR_TELEFRAG_CHAIN_SETUP_FAILED",
                reason,
                new { scenario = run.Scenario }));
        }

        private static void ApplyRoublardScenario(
            CombatRuntimeOptions options,
            CombatRuntimeRun run,
            FightDuel fight,
            FightActor ownerFighter,
            CompanionActor adventurerFighter)
        {
            if (options.TargetHp <= 0 && ownerFighter?.Stats != null)
            {
                var targetHp = string.Equals(options.Scenario, RoublardLethalDetonation, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(options.Scenario, RoublardEntourloupeDetonate, StringComparison.OrdinalIgnoreCase)
                    ? string.Equals(options.Scenario, RoublardEntourloupeDetonate, StringComparison.OrdinalIgnoreCase)
                        ? 80
                        : 300
                    : 5000;
                // ownerFighter is the opponent in a runtime duel (the Roublard
                // anchor is adventurerFighter). Lowering the owner's life used
                // to leave the real enemy at its level-200 pool, so the lethal
                // scenario never cleared EvaluateDetonation's lethal gate.
                var enemies = ownerFighter.OpposedTeam?.Fighters
                    .Where(fighter => fighter != null && !fighter.IsSummoned())
                    .Concat(ownerFighter.IsSummoned() ? Enumerable.Empty<FightActor>() : new[] { ownerFighter })
                    .Distinct()
                    .ToArray() ?? new[] { ownerFighter };
                foreach (var enemy in enemies)
                {
                    if (enemy.Stats == null)
                        continue;

                    enemy.Stats.Health.Base = targetHp;
                    enemy.Stats[PlayerFields.Vitality].Base = 0;
                    enemy.Stats[PlayerFields.Vitality].Equiped = 0;
                    enemy.Stats.Health.DamageTaken = 0;
                }
                if (string.Equals(options.Scenario, RoublardLethalDetonation, StringComparison.OrdinalIgnoreCase))
                {
                    // StatsInitiative weighs the initiative by the current
                    // life ratio, so the low lethal pool would otherwise hand
                    // the opening turn to the opponent and end the fight
                    // before the seeded detonation can resolve.
                    adventurerFighter.Stats[PlayerFields.Initiative].Additional = 120000;
                }
            }

            if (string.Equals(options.Scenario, RoublardNoBomb, StringComparison.OrdinalIgnoreCase))
                return;

            if (string.Equals(options.Scenario, RoublardLowResources, StringComparison.OrdinalIgnoreCase))
            {
                adventurerFighter.Stats[PlayerFields.AP].Base = 2;
                adventurerFighter.Stats[PlayerFields.MP].Base = 1;
                return;
            }

            if (string.Equals(options.Scenario, RoublardEntourloupeDetonate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardEntourloupeEscape, StringComparison.OrdinalIgnoreCase))
            {
                if (!TrySeedRoublardEntourloupeSwap(options, run, fight, ownerFighter, adventurerFighter))
                {
                    run.Violations.Add(run.Violation(
                        "COMBAT_RUNTIME_SCENARIO_SETUP_FAILED",
                        "Roublard Entourloupe scenario could not place a safe bomb swap",
                        new { scenario = options.Scenario }));
                }

                return;
            }

            var bombSpellId = ResolveRoublardBombSpell(options.Element);
            var center = ownerFighter.Cell;
            var seedWall = string.Equals(options.Scenario, RoublardExploitableWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardPushIntoWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardAimantationIntoWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardRoublabotPushIntoWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardRoublabotPullIntoWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardUsefulBombMove, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardUselessBombMove, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardNoEffectDetonation, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardAllyNearWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardCollision, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardRemoteWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardLethalDetonation, StringComparison.OrdinalIgnoreCase);
            seedWall = seedWall
                || string.Equals(options.Scenario, RoublardGroupedEnemies, StringComparison.OrdinalIgnoreCase);

            if (seedWall)
                center = FindNearbyFreeCenter(fight, ownerFighter.Cell, adventurerFighter.Cell) ?? ownerFighter.Cell;

            if (string.Equals(options.Scenario, RoublardNoEffectDetonation, StringComparison.OrdinalIgnoreCase))
                center = FindFarWallCenter(fight, ownerFighter.Cell, adventurerFighter.Cell) ?? center;
            if (string.Equals(options.Scenario, RoublardRemoteWall, StringComparison.OrdinalIgnoreCase))
                center = FindFarWallCenter(fight, ownerFighter.Cell, adventurerFighter.Cell) ?? center;

            var pair = string.Equals(options.Scenario, RoublardRoublabotPullIntoWall, StringComparison.OrdinalIgnoreCase)
                ? FindRoublabotPullBombPair(
                    fight,
                    center,
                    ownerFighter.Cell,
                    adventurerFighter.Cell)
                : FindAlignedBombPair(
                    fight,
                    center,
                    ownerFighter.Cell,
                    adventurerFighter.Cell);
            if (pair.Length == 0)
            {
                run.Violations.Add(run.Violation(
                    "COMBAT_RUNTIME_SCENARIO_SETUP_FAILED",
                    "Roublard scenario could not find aligned bomb cells",
                    new { scenario = options.Scenario, center = center?.Id ?? -1 }));
                return;
            }

            var needsTwoBombs = seedWall
                || string.Equals(options.Scenario, RoublardEnemyInWall, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardLethalDetonation, StringComparison.OrdinalIgnoreCase);
            if (string.Equals(options.Scenario, RoublardUsefulBombMove, StringComparison.OrdinalIgnoreCase))
            {
                adventurerFighter.Position.Cell = pair[1];
                var misplacedCell = FindMisplacedBombCell(fight, pair[0], pair[1], ownerFighter.Cell);
                if (AddRoublardBomb(fight, adventurerFighter, bombSpellId, pair[0]))
                    run.ScenarioSeededBombCells.Add(pair[0].Id);
                if (misplacedCell != null && AddRoublardBomb(fight, adventurerFighter, bombSpellId, misplacedCell))
                    run.ScenarioSeededBombCells.Add(misplacedCell.Id);

                var wallEnemyCell = new MapPoint(pair[0])
                    .GetCellsOnLineBetween(new MapPoint(pair[1]))
                    .Where(point => point != null
                        && point.CellId >= 0
                        && point.CellId < fight.Map.Cells.Length)
                    .Select(point => fight.Map.Cells[point.CellId])
                    .FirstOrDefault(cell => cell != null
                        && cell.Walkable
                        && !cell.NonWalkableDuringFight
                        && fight.GetOneFighter(cell) == null);
                if (wallEnemyCell != null)
                    ownerFighter.Position.Cell = wallEnemyCell;

                // This fixture proves the inverse action itself: exchange the
                // misplaced bomb onto the Roublard's prepared wall endpoint.
                adventurerFighter.CompanionSpell.RemoveAll(spell => spell != null && spell.Id != 2803);
            }
            else
            {
                var bombCells = needsTwoBombs ? pair.Take(2) : pair.Take(1);
                foreach (var cell in bombCells)
                {
                    if (AddRoublardBomb(fight, adventurerFighter, bombSpellId, cell))
                        run.ScenarioSeededBombCells.Add(cell.Id);
                }
            }

            if (string.Equals(options.Scenario, RoublardRemoteWall, StringComparison.OrdinalIgnoreCase)
                && !TryPositionRoublardForProgressiveWallControl(fight, adventurerFighter))
            {
                run.Violations.Add(run.Violation(
                    "COMBAT_RUNTIME_SCENARIO_SETUP_FAILED",
                    "Roublard remote-wall scenario could not find a legal progressive bomb-control cast",
                    new { seededBombs = run.ScenarioSeededBombCells.ToArray() }));
                return;
            }

            if (string.Equals(options.Scenario, RoublardPushIntoWall, StringComparison.OrdinalIgnoreCase)
                && !TryPositionRoublardWallEntry(fight, ownerFighter, adventurerFighter, pair.Take(2).ToArray()))
            {
                run.Violations.Add(run.Violation(
                    "COMBAT_RUNTIME_SCENARIO_SETUP_FAILED",
                    "Roublard push-into-wall scenario could not place an enemy behind the wall entry",
                    new { center = center?.Id ?? -1 }));
                return;
            }

            if (string.Equals(options.Scenario, RoublardAimantationIntoWall, StringComparison.OrdinalIgnoreCase))
            {
                if (!TryPositionRoublardAimantationWallEntry(fight, ownerFighter, adventurerFighter, pair.Take(2).ToArray()))
                {
                    run.Violations.Add(run.Violation(
                        "COMBAT_RUNTIME_SCENARIO_SETUP_FAILED",
                        "Roublard Aimantation scenario could not place an enemy beyond a wall next to a bomb",
                        new { center = center?.Id ?? -1 }));
                    return;
                }

                adventurerFighter.CompanionSpell.RemoveAll(spell => spell != null && spell.Id == RoublardBotteSpellId);
            }

            if (string.Equals(options.Scenario, RoublardRoublabotPushIntoWall, StringComparison.OrdinalIgnoreCase))
            {
                if (!TryPositionRoublabotWallEntry(fight, ownerFighter, adventurerFighter, pair.Take(2).ToArray()))
                {
                    run.Violations.Add(run.Violation(
                        "COMBAT_RUNTIME_SCENARIO_SETUP_FAILED",
                        "Roublabot scenario could not place the bot behind an enemy at a wall entry",
                        new { center = center?.Id ?? -1 }));
                    return;
                }

                // This scenario proves the bot route, not the direct Botte/Aimantation route.
                adventurerFighter.CompanionSpell.RemoveAll(spell => spell != null
                    && (spell.Id == RoublardBotteSpellId || spell.Id == RoublardAimantationSpellId));
                adventurerFighter.Stats[PlayerFields.SummonLimit].Base = 3;
                adventurerFighter.Stats[PlayerFields.SummonLimit].Additional = 0;
            }

            if (string.Equals(options.Scenario, RoublardRoublabotPullIntoWall, StringComparison.OrdinalIgnoreCase))
            {
                if (!TryPositionRoublabotPullWallEntry(
                        fight,
                        ownerFighter,
                        adventurerFighter,
                        pair.Take(2).ToArray(),
                        out var placementDiagnostics))
                {
                    run.Violations.Add(run.Violation(
                        "COMBAT_RUNTIME_SCENARIO_SETUP_FAILED",
                        "Roublabot pull scenario could not place the bot farther behind an enemy at a wall entry",
                        new
                        {
                            center = center?.Id ?? -1,
                            diagnostics = placementDiagnostics
                        }));
                    return;
                }
                if (ownerFighter.Cell != null)
                    run.ScenarioSeededEnemyCells.Add(ownerFighter.Cell.Id);

                // The Roublard stands on the direct Poussette cell. It leaves
                // the farther, one-cell summon position for Aspirateur only.
                adventurerFighter.CompanionSpell.RemoveAll(spell => spell != null
                    && (spell.Id == RoublardBotteSpellId || spell.Id == RoublardAimantationSpellId));
                adventurerFighter.Stats[PlayerFields.SummonLimit].Base = 3;
                adventurerFighter.Stats[PlayerFields.SummonLimit].Additional = 0;
                // The pull proof depends on the seeded enemy staying beside
                // the wall until the Roublard summons its bot. Give the
                // tested actor the opening turn instead of letting the duel
                // opponent walk away from the prepared geometry first.
                adventurerFighter.Stats[PlayerFields.Initiative].Additional = 120000;
                ownerFighter.Stats[PlayerFields.AP].Base = 0;
                ownerFighter.Stats[PlayerFields.AP].Additional = 0;
                ownerFighter.Stats[PlayerFields.MP].Base = 0;
                ownerFighter.Stats[PlayerFields.MP].Additional = 0;
            }

            if (string.Equals(options.Scenario, RoublardLethalDetonation, StringComparison.OrdinalIgnoreCase)
                && pair.Length >= 2)
            {
                var lethalCell = FindExplosionCellOutsideWall(fight, pair[0], pair[1], adventurerFighter.Cell);
                if (lethalCell != null)
                    ownerFighter.Position.Cell = lethalCell;

                var detonatorCell = FindSafeDetonatorCell(fight, adventurerFighter, pair.Take(2).ToArray());
                if (detonatorCell != null)
                    adventurerFighter.Position.Cell = detonatorCell;
            }

            if (string.Equals(options.Scenario, RoublardGroupedEnemies, StringComparison.OrdinalIgnoreCase)
                && pair.Length >= 2
                && center != null)
            {
                ownerFighter.Position.Cell = center;
                var secondEnemyCell = new MapPoint(pair[0])
                    .GetCellsOnLineBetween(new MapPoint(pair[1]))
                    .Where(point => point.CellId != center.Id
                        && point.CellId >= 0
                        && point.CellId < fight.Map.Cells.Length)
                    .Select(point => fight.Map.Cells[point.CellId])
                    .FirstOrDefault(cell => cell != null
                        && cell.Walkable
                        && !cell.NonWalkableDuringFight
                        && fight.GetOneFighter(cell) == null);
                if (secondEnemyCell != null && AddRuntimeEnemy(fight, ownerFighter, secondEnemyCell))
                    run.ScenarioSeededEnemyCells.Add(secondEnemyCell.Id);
            }

            if (string.Equals(options.Scenario, RoublardThreatenedBomb, StringComparison.OrdinalIgnoreCase)
                || string.Equals(options.Scenario, RoublardMeleeEnemy, StringComparison.OrdinalIgnoreCase))
            {
                var bombCell = run.ScenarioSeededBombCells.Count > 0
                    ? fight.Map.Cells[run.ScenarioSeededBombCells[0]]
                    : null;
                var adjacent = bombCell == null ? null : FindFreeAdjacentCell(fight, bombCell, adventurerFighter.Cell);
                if (adjacent != null)
                    ownerFighter.Position.Cell = adjacent;
            }

            if (string.Equals(options.Scenario, RoublardThreatenedBomb, StringComparison.OrdinalIgnoreCase)
                && run.ScenarioSeededBombCells.Count > 0)
            {
                var threatenedBomb = adventurerFighter.Bombs.FirstOrDefault(bomb => bomb?.Cell?.Id == run.ScenarioSeededBombCells[0]);
                if (threatenedBomb != null)
                    threatenedBomb.Stats.Health.DamageTaken = threatenedBomb.MaxLifePoints * 70 / 100;
            }

            if (string.Equals(options.Scenario, RoublardAllyNearWall, StringComparison.OrdinalIgnoreCase)
                && center != null)
            {
                var adjacent = FindFreeAdjacentCell(fight, center, ownerFighter.Cell);
                if (adjacent != null)
                    adventurerFighter.Position.Cell = adjacent;
            }
        }

        internal static int ResolveRoublardBombSpell(ElementType element)
        {
            switch (element)
            {
                case ElementType.Air:
                    return 13435;
                case ElementType.Water:
                    return 13436;
                case ElementType.Earth:
                    return 13491;
                case ElementType.Fire:
                default:
                    return 13444;
            }
        }

        private static bool AddRoublardBomb(FightDuel fight, CompanionActor adventurer, int spellId, Cell cell)
        {
            if (fight == null || adventurer == null || cell == null || fight.GetOneFighter(cell) != null)
                return false;

            var learnedSpellLevel = adventurer.GetSpell(spellId)?.CurrentLevel ?? 0;
            var spell = new Spell(
                spellId,
                ResolveRoublardSeedSpellLevel(learnedSpellLevel));
            var summonEffect = spell.CurrentSpellLevel?.Effects
                .OfType<EffectDice>()
                .FirstOrDefault(effect => effect.EffectId == EffectsEnum.Effect_SummonsBomb);
            if (summonEffect == null)
                return false;

            var bombTemplate = SpellManager.Instance.GetSpellBombTemplate(summonEffect.DiceNum);
            var monsterTemplate = MonsterManager.Instance.GetMonsterGrade(summonEffect.DiceNum, summonEffect.DiceFace);
            if (bombTemplate == null || monsterTemplate == null || !SummonedBomb.CanInitialize(bombTemplate))
                return false;

            var bomb = new SummonedBomb(
                fight.GetNextContextualId(),
                adventurer.Team,
                bombTemplate,
                monsterTemplate,
                adventurer,
                cell);
            adventurer.AddBomb(bomb);
            adventurer.Team.AddFighter(bomb);
            return true;
        }

        private static bool AddRuntimeEnemy(FightDuel fight, FightActor owner, Cell cell)
        {
            if (fight == null || owner == null || cell == null || fight.GetOneFighter(cell) != null)
                return false;

            var monster = MonsterManager.Instance.GetMonsterGrade((int)MonsterIdEnum.BOUFTOU, 1);
            if (monster == null)
                return false;

            var summon = new SummonedMonster(
                fight.GetNextContextualId(),
                owner.Team,
                owner,
                monster,
                cell);
            owner.AddSummon(summon);
            owner.Team.AddFighter(summon);
            return true;
        }

        private static Cell[] FindAlignedBombPair(
            FightDuel fight,
            Cell center,
            Cell ownerCell,
            Cell adventurerCell,
            int minimumDistance = 1)
        {
            if (fight?.Map?.Cells == null || center == null)
                return new Cell[0];

            var directions = new[]
            {
                new[] { DirectionsEnum.DIRECTION_NORTH_EAST, DirectionsEnum.DIRECTION_SOUTH_WEST },
                new[] { DirectionsEnum.DIRECTION_SOUTH_EAST, DirectionsEnum.DIRECTION_NORTH_WEST },
                new[] { DirectionsEnum.DIRECTION_EAST, DirectionsEnum.DIRECTION_WEST },
                new[] { DirectionsEnum.DIRECTION_SOUTH, DirectionsEnum.DIRECTION_NORTH }
            };
            var centerPoint = new MapPoint(center);
            for (var distance = Math.Max(1, minimumDistance); distance <= SummonedBomb.WallMaxSize; distance++)
            {
                foreach (var pair in directions)
                {
                    var first = centerPoint.GetCellInDirection(pair[0], distance);
                    var second = centerPoint.GetCellInDirection(pair[1], distance);
                    if (!IsFreeSeedCell(fight, first, ownerCell, adventurerCell)
                        || !IsFreeSeedCell(fight, second, ownerCell, adventurerCell)
                        || first.ManhattanDistanceTo(second) <= SummonedBomb.WallMinSize
                        || first.ManhattanDistanceTo(second) > SummonedBomb.WallMaxSize + 1)
                    {
                        continue;
                    }

                    return new[] { fight.Map.Cells[first.CellId], fight.Map.Cells[second.CellId] };
                }
            }

            return new Cell[0];
        }

        private static Cell[] FindRoublabotPullBombPair(
            FightDuel fight,
            Cell preferredCenter,
            Cell ownerCell,
            Cell adventurerCell)
        {
            if (fight?.Map?.Cells == null)
                return new Cell[0];

            var directions = new[]
            {
                new[] { DirectionsEnum.DIRECTION_NORTH_EAST, DirectionsEnum.DIRECTION_SOUTH_WEST },
                new[] { DirectionsEnum.DIRECTION_SOUTH_EAST, DirectionsEnum.DIRECTION_NORTH_WEST },
                new[] { DirectionsEnum.DIRECTION_EAST, DirectionsEnum.DIRECTION_WEST },
                new[] { DirectionsEnum.DIRECTION_SOUTH, DirectionsEnum.DIRECTION_NORTH }
            };
            var centers = fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && cell.Id != ownerCell?.Id
                    && cell.Id != adventurerCell?.Id
                    && fight.GetOneFighter(cell) == null)
                .OrderBy(cell => preferredCenter == null
                    ? 0
                    : new MapPoint(preferredCenter).ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id);

            foreach (var center in centers)
            {
                var centerPoint = new MapPoint(center);
                for (var distance = 1; distance <= SummonedBomb.WallMaxSize; distance++)
                {
                    foreach (var directionPair in directions)
                    {
                        var first = centerPoint.GetCellInDirection(directionPair[0], distance);
                        var second = centerPoint.GetCellInDirection(directionPair[1], distance);
                        if (!IsFreeSeedCell(fight, first, ownerCell, adventurerCell)
                            || !IsFreeSeedCell(fight, second, ownerCell, adventurerCell)
                            || first.ManhattanDistanceTo(second) <= SummonedBomb.WallMinSize
                            || first.ManhattanDistanceTo(second) > SummonedBomb.WallMaxSize + 1)
                        {
                            continue;
                        }

                        var candidate = new[] { fight.Map.Cells[first.CellId], fight.Map.Cells[second.CellId] };
                        string diagnostics;
                        if (TryPositionRoublabotPullWallEntry(
                                fight,
                                ownerCell == null ? null : fight.GetOneFighter(ownerCell),
                                adventurerCell == null ? null : fight.GetOneFighter(adventurerCell) as CompanionActor,
                                candidate,
                                out diagnostics,
                                false))
                        {
                            return candidate;
                        }
                    }
                }
            }

            return new Cell[0];
        }

        private static bool IsFreeSeedCell(FightDuel fight, MapPoint point, Cell ownerCell, Cell adventurerCell)
        {
            if (point == null || point.CellId < 0 || point.CellId >= fight.Map.Cells.Length)
                return false;

            var cell = fight.Map.Cells[point.CellId];
            return cell != null
                && cell.Walkable
                && !cell.NonWalkableDuringFight
                && cell.Id != ownerCell?.Id
                && cell.Id != adventurerCell?.Id
                && fight.GetOneFighter(cell) == null;
        }

        private static Cell FindNearbyFreeCenter(FightDuel fight, Cell origin, Cell excluded)
        {
            if (fight?.Map?.Cells == null || origin == null)
                return null;

            var originPoint = new MapPoint(origin);
            return fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && cell.Id != excluded?.Id
                    && fight.GetOneFighter(cell) == null)
                .OrderBy(cell => originPoint.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .FirstOrDefault(cell => FindAlignedBombPair(fight, cell, origin, excluded).Length >= 2);
        }

        private static Cell FindFarWallCenter(FightDuel fight, Cell origin, Cell excluded)
        {
            if (fight?.Map?.Cells == null || origin == null)
                return null;

            var point = new MapPoint(origin);
            return fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && cell.Id != excluded?.Id
                    && fight.GetOneFighter(cell) == null)
                .OrderByDescending(cell => point.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .FirstOrDefault(cell => FindAlignedBombPair(fight, cell, origin, excluded).Length >= 2);
        }

        private static bool TryPositionRoublardForProgressiveWallControl(
            FightDuel fight,
            CompanionActor adventurerFighter)
        {
            if (fight?.Map?.Cells == null
                || adventurerFighter?.Cell == null
                || adventurerFighter.GetSpell(RoublardBotteSpellId) == null
                    && adventurerFighter.GetSpell(RoublardAimantationSpellId) == null
                || adventurerFighter.Bombs == null
                || adventurerFighter.Bombs.Count < 2)
            {
                return false;
            }

            var originalCell = adventurerFighter.Cell;
            var bombPoints = adventurerFighter.Bombs
                .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null)
                .Select(bomb => bomb.Position.Point)
                .ToArray();
            foreach (var cell in fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && (cell.Id == originalCell.Id || fight.GetOneFighter(cell) == null))
                .OrderBy(cell => bombPoints.Min(point => point.ManhattanDistanceTo(new MapPoint(cell))))
                .ThenBy(cell => cell.Id))
            {
                adventurerFighter.Position.Cell = cell;
                var ctx = AdventurerContext.FromFighter(adventurerFighter, null);
                var actions = new AdventurerActions(ctx);
                foreach (var spellId in new[] { RoublardBotteSpellId, RoublardAimantationSpellId })
                {
                    if (adventurerFighter.GetSpell(spellId) == null)
                        continue;

                    var progressiveCast = RoublardWallControlGeometry
                        .SelectEnemyEntryCells(ctx, spellId)
                        .FirstOrDefault(castCell =>
                        {
                            var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(ctx, null);
                            var plan = RoublardWallControlGeometry.FindEnemyEntry(
                                ctx,
                                spellId,
                                castCell,
                                snapshot);
                            return plan != null
                                && (plan.Reason == "wall_approaches_enemy"
                                    || plan.Reason == "network_approaches_enemy")
                                && actions.CanCastOnCellFromCurrentCell(spellId, castCell);
                        });
                    if (progressiveCast != null)
                        return true;
                }
            }

            adventurerFighter.Position.Cell = originalCell;
            return false;
        }

        private static Cell FindMisplacedBombCell(FightDuel fight, Cell anchor, Cell desired, Cell excluded)
        {
            if (fight?.Map?.Cells == null || anchor == null || desired == null)
                return null;

            var anchorPoint = new MapPoint(anchor);
            var desiredPoint = new MapPoint(desired);
            return fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && cell.Id != anchor.Id
                    && cell.Id != desired.Id
                    && cell.Id != excluded?.Id
                    && fight.GetOneFighter(cell) == null)
                .Where(cell => desiredPoint.ManhattanDistanceTo(new MapPoint(cell)) >= 1
                    && desiredPoint.ManhattanDistanceTo(new MapPoint(cell)) <= 4)
                .Where(cell => anchorPoint.ManhattanDistanceTo(new MapPoint(cell)) > SummonedBomb.ExplosionZone)
                .Where(cell => !anchorPoint.IsOnSameLine(new MapPoint(cell)))
                .Where(cell =>
                {
                    // Keep one free cell in the push direction. A seeded bomb
                    // that is boxed in makes Botte/Aimantation look like a
                    // no-effect cast even though the spell is legal.
                    var point = new MapPoint(cell);
                    var direction = desiredPoint.OrientationTo(point, false);
                    var next = point.GetNearestCellInDirection(direction);
                    return next != null
                        && next.CellId >= 0
                        && next.CellId < fight.Map.Cells.Length
                        && fight.Map.Cells[next.CellId] != null
                        && fight.Map.Cells[next.CellId].Walkable
                        && !fight.Map.Cells[next.CellId].NonWalkableDuringFight
                        && fight.GetOneFighter(fight.Map.Cells[next.CellId]) == null;
                })
                .OrderBy(cell => desiredPoint.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .FirstOrDefault();
        }

        private static Cell FindExplosionCellOutsideWall(FightDuel fight, Cell firstBomb, Cell secondBomb, Cell excluded)
        {
            if (fight?.Map?.Cells == null || firstBomb == null || secondBomb == null)
                return null;

            var wallIds = new System.Collections.Generic.HashSet<short>(
                new MapPoint(firstBomb)
                    .GetCellsOnLineBetween(new MapPoint(secondBomb))
                    .Select(point => point.CellId));
            wallIds.Add(firstBomb.Id);
            wallIds.Add(secondBomb.Id);

            return new MapPoint(firstBomb).GetAdjacentCells()
                .Where(point => point != null
                    && point.CellId >= 0
                    && point.CellId < fight.Map.Cells.Length
                    && !wallIds.Contains(point.CellId))
                .Select(point => fight.Map.Cells[point.CellId])
                .FirstOrDefault(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && cell.Id != excluded?.Id
                    && fight.GetOneFighter(cell) == null);
        }

        private static Cell FindSafeDetonatorCell(
            FightDuel fight,
            CompanionActor adventurer,
            Cell[] bombCells)
        {
            if (fight?.Map?.Cells == null || adventurer == null || bombCells == null || bombCells.Length == 0)
                return null;

            var level = new Spell(13432, 3).CurrentSpellLevel;
            if (level == null)
                return null;

            var target = bombCells[0];
            var minRange = Math.Max(0, level.MinRange);
            var maxRange = Math.Max(minRange, level.Range);
            var wallIds = new HashSet<short>();
            if (bombCells.Length >= 2)
            {
                foreach (var point in new MapPoint(bombCells[0]).GetCellsOnLineBetween(new MapPoint(bombCells[1])))
                    if (point != null)
                        wallIds.Add(point.CellId);
            }

            return fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && !wallIds.Contains(cell.Id))
                .Where(cell =>
                {
                    var occupant = fight.GetOneFighter(cell);
                    return occupant == null || occupant == adventurer;
                })
                .Where(cell => bombCells.All(bomb =>
                    new MapPoint(cell).ManhattanDistanceTo(new MapPoint(bomb)) > SummonedBomb.ExplosionZone))
                .Where(cell =>
                {
                    var distance = new MapPoint(cell).ManhattanDistanceTo(new MapPoint(target));
                    return distance >= minRange && distance <= maxRange;
                })
                .Where(cell => !level.CastTestLos
                    || fight.CanBeSeen(cell, target, false, adventurer))
                .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(new MapPoint(target)))
                .ThenBy(cell => cell.Id)
                .FirstOrDefault();
        }

        private static Cell FindFreeAdjacentCell(FightDuel fight, Cell origin, Cell excluded)
        {
            if (fight?.Map?.Cells == null || origin == null)
                return null;

            return new MapPoint(origin).GetAdjacentCells()
                .Where(point => point != null && point.CellId >= 0 && point.CellId < fight.Map.Cells.Length)
                .Select(point => fight.Map.Cells[point.CellId])
                .FirstOrDefault(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                && cell.Id != excluded?.Id
                && fight.GetOneFighter(cell) == null);
        }

        private static bool TrySeedRoublardEntourloupeSwap(
            CombatRuntimeOptions options,
            CombatRuntimeRun run,
            FightDuel fight,
            FightActor owner,
            CompanionActor adventurer)
        {
            if (fight?.Map?.Cells == null || owner?.Cell == null || adventurer == null)
                return false;

            var meleeCell = FindFreeAdjacentCell(fight, owner.Cell, adventurer.Cell);
            if (meleeCell == null)
                return false;

            adventurer.Position.Cell = meleeCell;
            var casterPoint = new MapPoint(meleeCell);
            var enemyPoint = new MapPoint(owner.Cell);
            var bombCell = fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && cell.Id != meleeCell.Id
                    && cell.Id != owner.Cell.Id
                    && fight.GetOneFighter(cell) == null)
                .Select(cell => new { Cell = cell, Point = new MapPoint(cell) })
                .Where(entry =>
                {
                    var toCaster = (int)entry.Point.ManhattanDistanceTo(casterPoint);
                    var toEnemy = (int)entry.Point.ManhattanDistanceTo(enemyPoint);
                    return toCaster >= 3
                        && toCaster <= 6
                        && toEnemy > SummonedBomb.ExplosionZone;
                })
                .Where(entry => fight.CanBeSeen(entry.Cell, meleeCell, false, adventurer)
                    && fight.CanBeSeen(meleeCell, entry.Cell, false, adventurer))
                .OrderByDescending(entry => (int)entry.Point.ManhattanDistanceTo(enemyPoint))
                .ThenBy(entry => entry.Cell.Id)
                .Select(entry => entry.Cell)
                .FirstOrDefault();
            if (bombCell == null)
                return false;

            var bombSpellId = ResolveRoublardBombSpell(options.Element);
            if (!AddRoublardBomb(fight, adventurer, bombSpellId, bombCell))
                return false;

            run.ScenarioSeededBombCells.Add(bombCell.Id);
            var keepDetonateur = string.Equals(
                options.Scenario,
                RoublardEntourloupeDetonate,
                StringComparison.OrdinalIgnoreCase);
            adventurer.CompanionSpell.RemoveAll(spell => spell != null
                && spell.Id != RoublardEntourloupeSpellId
                && (!keepDetonateur || spell.Id != RoublardDetonateurSpellId));
            return adventurer.GetSpell(RoublardEntourloupeSpellId) != null
                && (!keepDetonateur || adventurer.GetSpell(RoublardDetonateurSpellId) != null);
        }

        private static bool TryPositionRoublardWallEntry(
            FightDuel fight,
            FightActor owner,
            CompanionActor adventurer,
            Cell[] bombCells)
        {
            if (fight?.Map?.Cells == null || owner == null || adventurer == null || bombCells == null || bombCells.Length < 2)
                return false;

            var firstBomb = new MapPoint(bombCells[0]);
            var secondBomb = new MapPoint(bombCells[1]);
            foreach (var wallPoint in firstBomb.GetCellsOnLineBetween(secondBomb)
                .Where(point => point != null && point.CellId != firstBomb.CellId && point.CellId != secondBomb.CellId))
            {
                foreach (var enemyPoint in wallPoint.GetAdjacentCells())
                {
                    if (enemyPoint == null || enemyPoint.CellId < 0 || enemyPoint.CellId >= fight.Map.Cells.Length)
                        continue;

                    var centerPoint = enemyPoint.GetNearestCellInDirection(wallPoint.OrientationTo(enemyPoint, false));
                    if (centerPoint == null || centerPoint.CellId < 0 || centerPoint.CellId >= fight.Map.Cells.Length)
                        {
                        continue;
                        }

                    var enemyCell = fight.Map.Cells[enemyPoint.CellId];
                    var centerCell = fight.Map.Cells[centerPoint.CellId];
                    if (enemyCell == null || centerCell == null
                        || !enemyCell.Walkable || enemyCell.NonWalkableDuringFight
                        || !centerCell.Walkable || centerCell.NonWalkableDuringFight
                        || fight.GetOneFighter(enemyCell) != null
                        || fight.GetOneFighter(centerCell) != null)
                    {
                        continue;
                    }

                    // Botte is cast on this centre cell. The enemy is one cell
                    // away and is pushed directly into the bomb wall.
                    adventurer.Position.Cell = centerCell;
                    owner.Position.Cell = enemyCell;
                    return true;
                }
            }

            return false;
        }

        private static bool TryPositionRoublardAimantationWallEntry(
            FightDuel fight,
            FightActor owner,
            CompanionActor adventurer,
            Cell[] bombCells)
        {
            if (fight?.Map?.Cells == null || owner == null || adventurer == null || bombCells == null || bombCells.Length < 2)
                return false;

            var originalOwnerCell = owner.Cell;
            var originalAdventurerCell = adventurer.Cell;
            var bombIds = new HashSet<short>(bombCells.Select(cell => cell.Id));
            var centerCells = fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && !bombIds.Contains(cell.Id))
                .Where(cell => bombCells.Any(bomb =>
                {
                    var distance = new MapPoint(cell).ManhattanDistanceTo(new MapPoint(bomb));
                    return distance >= 1 && distance <= 5;
                }))
                .OrderBy(cell => cell.Id)
                .ToArray();
            var enemyCells = fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && !bombIds.Contains(cell.Id))
                .Where(cell => bombCells.Any(bomb => new MapPoint(cell).ManhattanDistanceTo(new MapPoint(bomb)) <= 7))
                .OrderBy(cell => cell.Id)
                .ToArray();

            foreach (var centerCell in centerCells)
            {
                foreach (var enemyCell in enemyCells.Where(cell => cell.Id != centerCell.Id))
                {
                    adventurer.Position.Cell = centerCell;
                    owner.Position.Cell = enemyCell;

                    var context = AdventurerContext.FromFighter(adventurer, null);
                    var snapshot = RoublardBombNetworkSnapshot.Snapshot.Create(context, owner);
                    var plan = RoublardWallControlGeometry.FindEnemyEntry(
                        context,
                        RoublardAimantationSpellId,
                        centerCell,
                        snapshot);
                    if (plan != null && plan.MovesBombs)
                        return true;
                }
            }

            adventurer.Position.Cell = originalAdventurerCell;
            owner.Position.Cell = originalOwnerCell;
            return false;
        }

        private static bool TryPositionRoublabotWallEntry(
            FightDuel fight,
            FightActor owner,
            CompanionActor adventurer,
            Cell[] bombCells)
        {
            if (fight?.Map?.Cells == null || owner == null || adventurer == null || bombCells == null || bombCells.Length < 2)
                return false;

            var firstBomb = new MapPoint(bombCells[0]);
            var secondBomb = new MapPoint(bombCells[1]);
            foreach (var wallPoint in firstBomb.GetCellsOnLineBetween(secondBomb)
                .Where(point => point != null && point.CellId != firstBomb.CellId && point.CellId != secondBomb.CellId))
            {
                foreach (var enemyPoint in wallPoint.GetAdjacentCells())
                {
                    var botPoint = enemyPoint?.GetNearestCellInDirection(wallPoint.OrientationTo(enemyPoint, false));
                    if (botPoint == null || botPoint.CellId < 0 || botPoint.CellId >= fight.Map.Cells.Length)
                        continue;

                    var enemyCell = fight.Map.Cells[enemyPoint.CellId];
                    var botCell = fight.Map.Cells[botPoint.CellId];
                    if (enemyCell == null || botCell == null
                        || !enemyCell.Walkable || enemyCell.NonWalkableDuringFight
                        || !botCell.Walkable || botCell.NonWalkableDuringFight
                        || fight.GetOneFighter(enemyCell) != null
                        || fight.GetOneFighter(botCell) != null)
                    {
                        continue;
                    }

                    var adventurerCell = botPoint.GetAdjacentCells()
                        .Where(point => point != null && point.CellId >= 0 && point.CellId < fight.Map.Cells.Length)
                        .Where(point => point.CellId != wallPoint.CellId && point.CellId != enemyPoint.CellId)
                        .Select(point => fight.Map.Cells[point.CellId])
                        .FirstOrDefault(cell => cell != null
                            && cell.Walkable
                            && !cell.NonWalkableDuringFight
                            && fight.GetOneFighter(cell) == null);
                    if (adventurerCell == null)
                        continue;

                    // Roublabot is summoned on botCell, directly behind the enemy.
                    adventurer.Position.Cell = adventurerCell;
                    owner.Position.Cell = enemyCell;
                    return true;
                }
            }

            return false;
        }

        private static bool TryPositionRoublabotPullWallEntry(
            FightDuel fight,
            FightActor owner,
            CompanionActor adventurer,
            Cell[] bombCells,
            out string diagnostics,
            bool applyPlacement = true)
        {
            diagnostics = null;
            if (fight?.Map?.Cells == null || owner == null || adventurer == null || bombCells == null || bombCells.Length < 2)
                return false;

            var firstBomb = new MapPoint(bombCells[0]);
            var secondBomb = new MapPoint(bombCells[1]);
            var bombIds = new HashSet<short>(bombCells.Select(cell => cell.Id));
            foreach (var wallPoint in firstBomb.GetCellsOnLineBetween(secondBomb)
                .Where(point => point != null && point.CellId != firstBomb.CellId && point.CellId != secondBomb.CellId))
            {
                foreach (var enemyPoint in wallPoint.GetAdjacentCells())
                {
                    var directBotPoint = enemyPoint?.GetNearestCellInDirection(wallPoint.OrientationTo(enemyPoint, false));
                    if (directBotPoint == null || directBotPoint.CellId < 0 || directBotPoint.CellId >= fight.Map.Cells.Length)
                        continue;
                    if (bombIds.Contains(enemyPoint.CellId) || bombIds.Contains(directBotPoint.CellId))
                        continue;

                    var enemyCell = fight.Map.Cells[enemyPoint.CellId];
                    var directBotCell = fight.Map.Cells[directBotPoint.CellId];
                    if (enemyCell == null || directBotCell == null
                        || !enemyCell.Walkable || enemyCell.NonWalkableDuringFight
                        || !directBotCell.Walkable || directBotCell.NonWalkableDuringFight
                        || fight.GetOneFighter(enemyCell) != null
                            && fight.GetOneFighter(enemyCell) != owner
                        || fight.GetOneFighter(directBotCell) != null
                            && fight.GetOneFighter(directBotCell) != owner)
                    {
                        continue;
                    }

                    var pullDirection = wallPoint.OrientationTo(enemyPoint, false);
                    var pullPoint = directBotPoint.GetNearestCellInDirection(pullDirection);
                    if (pullPoint == null || pullPoint.CellId < 0 || pullPoint.CellId >= fight.Map.Cells.Length)
                        continue;
                    if (bombIds.Contains(pullPoint.CellId))
                        continue;

                    var pullCell = fight.Map.Cells[pullPoint.CellId];
                    if (pullCell == null || !pullCell.Walkable || pullCell.NonWalkableDuringFight
                        || fight.GetOneFighter(pullCell) != null
                            && fight.GetOneFighter(pullCell) != owner)
                    {
                        continue;
                    }

                    var adventurerCell = pullPoint.GetAdjacentCells()
                        .Where(point => point != null && point.CellId >= 0 && point.CellId < fight.Map.Cells.Length)
                        .Where(point => point.CellId != enemyPoint.CellId
                            && point.CellId != wallPoint.CellId
                            && point.CellId != directBotPoint.CellId
                            && !bombIds.Contains(point.CellId))
                        .Select(point => fight.Map.Cells[point.CellId])
                        .OrderBy(cell => cell.Id)
                        .FirstOrDefault(cell => cell != null
                            && cell.Walkable
                            && !cell.NonWalkableDuringFight
                            && CanCastRoublabotFromCell(adventurer, cell, pullCell)
                            && (fight.GetOneFighter(cell) == null
                                || fight.GetOneFighter(cell) == owner));
                    if (adventurerCell == null)
                        continue;
                    diagnostics = $"success;wall={wallPoint.CellId};enemy={enemyPoint.CellId};direct={directBotPoint.CellId};pull={pullPoint.CellId};caster={adventurerCell.Id}";

                    // Roublabot has range one. Put the caster beside the
                    // farther pull cell and outside the attraction ray. The
                    // direct push cell stays legal but is out of summon range.
                    if (applyPlacement)
                    {
                        adventurer.Position.Cell = adventurerCell;
                        owner.Position.Cell = enemyCell;
                    }
                    return true;
                }
            }

            diagnostics = "no legal pull geometry";
            return false;
        }

        private static bool CanCastRoublabotFromCell(
            CompanionActor adventurer,
            Cell sourceCell,
            Cell targetCell)
        {
            if (adventurer == null || sourceCell == null || targetCell == null)
                return false;

            var originalCell = adventurer.Cell;
            try
            {
                adventurer.Position.Cell = sourceCell;
                return new AdventurerActions(AdventurerContext.FromFighter(adventurer, null))
                    .GetCastResultOnCellFromCell(
                        13429,
                        sourceCell,
                        targetCell,
                        ignoreHistory: true) == SpellCastResult.OK;
            }
            finally
            {
                adventurer.Position.Cell = originalCell;
            }
        }

        private static IEnumerable<Cell> SelectSeedPortalCells(FightDuel fight, FightActor ownerFighter, CompanionActor adventurerFighter)
        {
            var adventurerPoint = new MapPoint(adventurerFighter.Cell);
            var ownerPoint = new MapPoint(ownerFighter.Cell);

            var entry = fight.Map.Cells
                .Where(cell => IsFreePortalCell(fight, cell))
                .Where(cell => adventurerPoint.ManhattanDistanceTo(cell) >= 1 && adventurerPoint.ManhattanDistanceTo(cell) <= 4)
                .Where(cell => fight.CanBeSeen(adventurerPoint, new MapPoint(cell), false, adventurerFighter))
                .OrderBy(cell => Math.Abs((int)adventurerPoint.ManhattanDistanceTo(cell) - 3))
                .ThenByDescending(cell => ownerPoint.ManhattanDistanceTo(cell))
                .ThenBy(cell => cell.Id)
                .FirstOrDefault();

            if (entry == null)
                yield break;

            yield return entry;

            var entryPoint = new MapPoint(entry);
            var exit = fight.Map.Cells
                .Where(cell => IsFreePortalCell(fight, cell))
                .Where(cell => cell.Id != entry.Id)
                .OrderBy(cell => Math.Abs((int)ownerPoint.ManhattanDistanceTo(cell) - 3))
                .ThenByDescending(cell => entryPoint.ManhattanDistanceTo(cell))
                .ThenBy(cell => cell.Id)
                .FirstOrDefault();

            if (exit != null)
                yield return exit;
        }

        private static bool TrySeedTeamAllyPortal(
            IFight fight,
            CompanionActor eliotrope,
            FightActor enemy,
            CombatRuntimeRun run)
        {
            if (fight?.Map?.Cells == null || eliotrope == null || enemy?.Cell == null)
                return false;

            var ally = fight.GetAllFighters()
                .OfType<CompanionActor>()
                .FirstOrDefault(actor => actor != eliotrope
                    && actor.Team == eliotrope.Team
                    && actor.Cell != null);
            if (ally == null)
                return false;

            var context = AdventurerContext.FromFighter(ally, null);
            var actions = new AdventurerActions(context);
            var damageSpells = actions.GetKnownSpellFacts()
                .Where(facts => facts?.Semantic != null
                    && AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
                .OrderBy(facts => facts.Semantic.ApCost)
                .ThenByDescending(facts => facts.Semantic.TotalAverageDamage)
                .ToList();
            var freeCells = fight.Map.Cells
                .Where(cell => IsFreePortalCell(fight, cell))
                .ToList();

            foreach (var facts in damageSpells)
            {
                var entries = freeCells
                    .Where(cell => actions.CanCastOnCellFromCurrentCell(facts.SpellId, cell))
                    .OrderBy(cell => ally.Position.Point.ManhattanDistanceTo(new MapPoint(cell)))
                    .Take(48)
                    .ToList();
                foreach (var entry in entries)
                {
                    foreach (var exit in freeCells
                        .Where(cell => cell.Id != entry.Id)
                        .OrderBy(cell => enemy.Position.Point.ManhattanDistanceTo(new MapPoint(cell)))
                        .Take(96))
                    {
                        var portalCells = new[] { entry, exit };
                        var projection = fight.PortalsManager.PreviewPortalProjection(
                            ally,
                            ally.Cell,
                            entry,
                            entry,
                            portalCells);
                        if (!projection.IsCastedInPortal
                            || projection.IsBlockedExit
                            || projection.TargetedCell == null
                            || projection.CastCell == null
                            || !actions.WouldDamageHitTarget(
                                facts.SpellId,
                                enemy,
                                projection.TargetedCell,
                                projection.CastCell)
                            || actions.WouldHitAlly(
                                facts.SpellId,
                                projection.TargetedCell,
                                projection.CastCell))
                        {
                            continue;
                        }

                        if (!AddPortal(fight, eliotrope, entry) || !AddPortal(fight, eliotrope, exit))
                            return false;

                        run.ScenarioSeededPortalCells.Add(entry.Id);
                        run.ScenarioSeededPortalCells.Add(exit.Id);
                        ally.Stats[PlayerFields.Initiative].Additional = 25000;
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TrySeedTeamAllyTrap(
            IFight fight,
            CompanionActor sram,
            FightActor enemy,
            CombatRuntimeRun run)
        {
            if (fight?.Map?.Cells == null || sram == null || enemy == null)
                return false;

            var pusher = fight.GetAllFighters()
                .OfType<CompanionActor>()
                .FirstOrDefault(actor => actor != sram && actor.Team == sram.Team);
            if (pusher == null)
                return false;

            var context = AdventurerContext.FromFighter(pusher, null);
            var actions = new AdventurerActions(context);
            var pushSpells = actions.GetKnownSpellFacts()
                .Where(facts => facts?.Semantic != null
                    && (facts.Semantic.HasCapability(SpellCapability.Pushes)
                        || facts.Semantic.HasCapability(SpellCapability.Repels)))
                .OrderBy(facts => facts.Semantic.ApCost)
                .ToList();

            foreach (var sourceCell in fight.Map.Cells.Where(cell => IsFreePortalCell(fight, cell)))
            {
                var sourcePoint = new MapPoint(sourceCell);
                foreach (var targetPoint in sourcePoint.GetAdjacentCells(true))
                {
                    var direction = sourcePoint.OrientationTo(targetPoint);
                    var hazardPoint = targetPoint.GetCellInDirection(direction, 1);
                    if (hazardPoint == null
                        || targetPoint.CellId < 0 || targetPoint.CellId >= fight.Map.Cells.Length
                        || hazardPoint.CellId < 0 || hazardPoint.CellId >= fight.Map.Cells.Length)
                        continue;

                    var targetCell = fight.Map.Cells[targetPoint.CellId];
                    var hazardCell = fight.Map.Cells[hazardPoint.CellId];
                    if (targetCell == null || hazardCell == null
                        || !targetCell.Walkable || targetCell.NonWalkableDuringFight
                        || !hazardCell.Walkable || hazardCell.NonWalkableDuringFight)
                        continue;
                    if (fight.GetOneFighter(sourceCell) != null && pusher.Cell?.Id != sourceCell.Id
                        || fight.GetOneFighter(targetCell) != null && enemy.Cell?.Id != targetCell.Id
                        || fight.GetOneFighter(hazardCell) != null)
                        continue;

                    pusher.Position.Cell = sourceCell;
                    enemy.Position.Cell = targetCell;
                    var push = pushSpells.FirstOrDefault(facts =>
                        actions.CanCastOnCellFromCurrentCell(facts.SpellId, targetCell));
                    if (push == null)
                        continue;

                    var trapSpell = new Spell(65, 1);
                    var triggeredSpell = new Spell(2007, 1);
                    var effect = new EffectDice((short)400, 2007, 1, 12128795, new EffectBase());
                    var trap = new Trap(
                        (short)fight.PopNextTriggerId(),
                        sram,
                        trapSpell,
                        effect,
                        triggeredSpell,
                        hazardCell,
                        SpellShapeEnum.P,
                        0,
                        0);
                    fight.AddTriger(trap);
                    run.ScenarioSeededEnemyCells.Add(hazardCell.Id);
                    pusher.Stats[PlayerFields.Initiative].Additional = 25000;
                    return true;
                }
            }

            return false;
        }

        private static void ApplyDeterministicPlacement(
            CombatRuntimeOptions options,
            FightDuel fight,
            FightActor ownerFighter,
            CompanionActor adventurerFighter)
        {
            if (CombatRuntimeScenario.IsXelorMovement(options.Scenario)
                && options.MapId == 190579715)
            {
                var xelorAdventurerCell = GetWalkableCell(fight, 479);
                var xelorTargetCell = GetWalkableCell(fight, 260);
                if (xelorAdventurerCell != null
                    && xelorTargetCell != null
                    && xelorAdventurerCell.Id != xelorTargetCell.Id)
                {
                    ownerFighter.Position.Cell = xelorTargetCell;
                    adventurerFighter.Position.Cell = xelorAdventurerCell;
                    return;
                }
            }

            if (CombatRuntimeScenario.IsEliotropeLongRange(options.Scenario)
                && options.MapId == 190579715)
            {
                var longRangeAdventurerCell = GetWalkableCell(fight, 479);
                var longRangeTargetCell = GetWalkableCell(fight, 260);
                if (longRangeAdventurerCell != null
                    && longRangeTargetCell != null
                    && longRangeAdventurerCell.Id != longRangeTargetCell.Id)
                {
                    ownerFighter.Position.Cell = longRangeTargetCell;
                    adventurerFighter.Position.Cell = longRangeAdventurerCell;
                    return;
                }
            }

            var ownerCell = GetWalkableCell(fight, options.CellId) ?? ownerFighter.Cell;
            var adventurerCell = GetWalkableCell(
                fight,
                options.AdventurerCellId >= 0
                    ? options.AdventurerCellId
                    : options.MapId == 190579715 ? 318 : 184);
            if (adventurerCell == null || adventurerCell.Id == ownerCell.Id)
            {
                var ownerPoint = new MapPoint(ownerCell);
                adventurerCell = fight.Map.Cells
                    .Where(cell => cell != null
                        && cell.Id != ownerCell.Id
                        && cell.Walkable
                        && !cell.NonWalkableDuringFight)
                    .OrderBy(cell => Math.Abs((int)ownerPoint.ManhattanDistanceTo(cell) - 10))
                    .ThenBy(cell => cell.Id)
                    .FirstOrDefault() ?? adventurerFighter.Cell;
            }

            ownerFighter.Position.Cell = ownerCell;
            adventurerFighter.Position.Cell = adventurerCell;
        }

        internal static bool TryApplyBlockedLineOfSightPlacement(
            IFight fight,
            FightActor targetFighter,
            CompanionActor adventurerFighter)
        {
            if (fight?.Map?.Cells == null
                || targetFighter?.Cell == null
                || adventurerFighter?.Cell == null)
            {
                return false;
            }

            var targetCell = targetFighter.Cell;
            var characterTarget = targetFighter as CharacterFighter;
            if (characterTarget != null && !ApplyImmobileTargetState(characterTarget))
                return false;

            var targetPoint = new MapPoint(targetCell);
            if (adventurerFighter.Breed == PlayableBreedEnum.Ouginak
                && fight.Map.Id == 190579715
                && targetCell.Id == 384)
            {
                var fixedStart = GetWalkableCell(fight, 227);
                var fixedOpening = targetPoint.GetAdjacentCells()
                    .Where(point => point != null
                        && point.CellId >= 0
                        && point.CellId < fight.Map.Cells.Length)
                    .Select(point => fight.Map.Cells[point.CellId])
                    .FirstOrDefault(cell => cell != null
                        && cell.Walkable
                        && !cell.NonWalkableDuringFight
                        && fight.GetOneFighter(cell) == null);
                if (fixedStart != null
                    && fixedOpening != null
                    && !fight.CanBeSeen(fixedStart, targetCell, false, adventurerFighter))
                {
                    var fixedPathfinder = new Pathfinder(new AIFightCellsInformationProvider(fight, adventurerFighter));
                    var fixedPath = fixedPathfinder.FindPath(fixedStart.Id, fixedOpening.Id, false);
                    if (fixedPath != null && !fixedPath.IsEmpty() && fixedPath.MPCost > adventurerFighter.MP)
                    {
                        targetFighter.Position.Cell = targetCell;
                        adventurerFighter.Position.Cell = fixedStart;
                        return true;
                    }
                }
            }

            var walkable = fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Id != targetCell.Id
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && (cell.Id == adventurerFighter.Cell.Id || fight.IsCellFree(cell)))
                .ToList();
            var openingCells = walkable
                .Where(cell => HasDirectAttackAt(fight, adventurerFighter, cell, targetCell)
                    || (adventurerFighter.Breed == PlayableBreedEnum.Ouginak
                        && (fight.CanBeSeen(cell, targetCell, false, adventurerFighter)
                            || new MapPoint(cell).ManhattanDistanceTo(targetPoint) <= 1)))
                .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(targetPoint))
                .ThenBy(cell => cell.Id)
                .Take(96)
                .ToList();
            if (openingCells.Count == 0)
                return false;

            var pathfinder = new Pathfinder(new AIFightCellsInformationProvider(fight, adventurerFighter));
            var startCandidates = walkable
                .Where(cell => !HasDirectAttackAt(fight, adventurerFighter, cell, targetCell))
                .Where(cell => !fight.CanBeSeen(cell, targetCell, false, adventurerFighter))
                .OrderBy(cell => adventurerFighter.Breed == PlayableBreedEnum.Ouginak
                    ? -new MapPoint(cell).ManhattanDistanceTo(targetPoint)
                    : new MapPoint(cell).ManhattanDistanceTo(targetPoint))
                .ThenBy(cell => cell.Id)
                .Take(96)
                .ToList();

            foreach (var startCell in startCandidates)
            {
                foreach (var openingCell in openingCells)
                {
                    var path = pathfinder.FindPath(startCell.Id, openingCell.Id, false);
                    if (path == null || path.IsEmpty() || path.MPCost <= adventurerFighter.MP)
                        continue;

                    targetFighter.Position.Cell = targetCell;
                    adventurerFighter.Position.Cell = startCell;
                    return true;
                }
            }

            return false;
        }

        private static bool ApplyImmobileTargetState(CharacterFighter target)
        {
            if (target == null)
                return false;

            var spell = new Spell(141, 3);
            var states = new[]
            {
                SpellStatesEnum.ENRACINE_6,
                SpellStatesEnum.PESANTEUR_7
            };

            foreach (var stateId in states)
            {
                var state = SpellManager.Instance.GetSpellState((uint)stateId);
                if (state == null)
                    return false;

                var effect = new AddState(
                    new EffectDice((short)EffectsEnum.Effect_AddState, (short)state.Id, 0, 0, new EffectBase()),
                    target,
                    null,
                    target.Cell,
                    false);
                var buff = new StateBuff(
                    target.PopNextBuffId(),
                    target,
                    target,
                    effect,
                    spell,
                    FightDispellableEnum.DISPELLABLE_BY_DEATH,
                    state)
                {
                    Duration = -1000
                };

                if (!target.AddBuff(buff, true))
                    return false;
            }

            return true;
        }

        private static bool HasDirectAttackAt(
            IFight fight,
            CompanionActor adventurerFighter,
            Cell fromCell,
            Cell targetCell)
        {
            if (fight == null || adventurerFighter == null || fromCell == null || targetCell == null)
                return false;

            var fromPoint = new MapPoint(fromCell);
            var targetPoint = new MapPoint(targetCell);
            foreach (var spell in adventurerFighter.Spells.Values.Where(spell => spell != null))
            {
                var semantic = SpellSemanticCache.Get(spell);
                if (semantic == null
                    || !semantic.TargetsEnemies
                    || (!semantic.IsAttack && !semantic.IsControl && !semantic.IsDebuff))
                {
                    continue;
                }

                var distance = fromPoint.ManhattanDistanceTo(targetPoint);
                if (distance < semantic.MinRange || distance > Math.Max(1, semantic.Range))
                    continue;
                if (semantic.CastInLine && !fromPoint.IsOnSameLine(targetPoint))
                    continue;
                if (semantic.CastInDiagonal && !fromPoint.IsOnSameDiagonal(targetPoint))
                    continue;
                if (semantic.NeedsLos && !fight.CanBeSeen(fromCell, targetCell, false, adventurerFighter))
                    continue;

                return true;
            }

            return false;
        }

        private static Cell GetWalkableCell(IFight fight, int cellId)
        {
            if (fight?.Map?.Cells == null || cellId < 0 || cellId >= fight.Map.Cells.Length)
                return null;

            var cell = fight.Map.Cells[cellId];
            return cell != null && cell.Walkable && !cell.NonWalkableDuringFight ? cell : null;
        }

        private static bool IsFreePortalCell(IFight fight, Cell cell)
        {
            return fight != null
                   && cell != null
                   && cell.Walkable
                   && !cell.NonWalkableDuringFight
                   && fight.GetOneFighter(cell) == null
                   && !fight.GetTriggers(cell).OfType<Portal>().Any();
        }

        private static Cell FindBlockerCell(FightDuel fight, Cell portalExit, Cell ownerCell)
        {
            if (fight?.Map?.Cells == null || portalExit == null || ownerCell == null)
                return null;

            var exitPoint = new MapPoint(portalExit);

            return fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && cell.Id != portalExit.Id
                    && cell.Id != ownerCell.Id
                    && fight.GetOneFighter(cell) == null)
                .OrderBy(cell => exitPoint.ManhattanDistanceTo(cell))
                .FirstOrDefault();
        }

        private static bool AddPortal(IFight fight, FightActor caster, Cell cell)
        {
            if (fight == null || caster == null || cell == null)
                return false;

            var castedSpell = new Spell(PortalSpellId, 1);
            var portalSpell = new Spell(PortalTriggeredSpellId, 1);
            var effect = new EffectDice((short)1181, 0, PortalTriggeredSpellId, 1, new EffectBase());
            var color = caster.Team == fight.ChallengersTeam ? Color.Red : Color.Blue;
            var portal = new Portal(
                (short)fight.PopNextTriggerId(),
                caster,
                castedSpell,
                cell,
                effect,
                SpellShapeEnum.P,
                0,
                0,
                color,
                portalSpell);

            fight.AddTriger(portal);
            return true;
        }
    }

    public sealed class CombatRuntimeRecorder
    {
        private readonly List<CombatRuntimeAction> m_actions = new List<CombatRuntimeAction>();
        private readonly List<string> m_messageTypes = new List<string>();
        private readonly Dictionary<double, int> m_currentAdventurerTurns = new Dictionary<double, int>();
        private readonly Dictionary<double, CombatRuntimeResourceState> m_currentResources = new Dictionary<double, CombatRuntimeResourceState>();
        private readonly object m_sync = new object();

        public IFight Fight { get; set; }

        public IReadOnlyList<CombatRuntimeAction> Actions
        {
            get
            {
                lock (m_sync)
                    return m_actions.ToList();
            }
        }
        public int SerializedMessages { get; private set; }
        public int SerializationErrors { get; private set; }

        public void Record(Message message, int serializedBytes, double serializationMs, string serializationError)
        {
            if (message == null)
                return;

            var action = CombatRuntimeAction.FromMessage(message);
            AttachSpellLegalitySnapshot(action);
            lock (m_sync)
            {
                SerializedMessages++;
                m_messageTypes.Add(message.GetType().Name);
                if (serializationError != null)
                    SerializationErrors++;

                if (action != null)
                {
                    int adventurerTurn;
                    if (TryGetAdventurerTurn(action, out adventurerTurn))
                    {
                        action.AdventurerTurn = adventurerTurn;
                        action.AdventurerActorId = action.ActorId;
                    }
                    AttachResourceSnapshot(action);
                    action.SerializedBytes = serializedBytes;
                    action.SerializationMs = serializationMs;
                    action.SerializationError = serializationError;
                    m_actions.Add(action);
                }
            }
        }

        public void RecordTurnStart(
            double actorId,
            int cellId,
            int adventurerTurn,
            bool isAdventurer,
            int ap = -1,
            int mp = -1)
        {
            lock (m_sync)
            {
                if (isAdventurer)
                {
                    m_currentAdventurerTurns[actorId] = adventurerTurn;
                    m_currentResources[actorId] = new CombatRuntimeResourceState
                    {
                        Ap = ap,
                        Mp = mp,
                        CellId = cellId
                    };
                }

                m_actions.Add(new CombatRuntimeAction
                {
                    Kind = "turnStart",
                    ActorId = actorId,
                    CellId = cellId,
                    AdventurerTurn = adventurerTurn,
                    AdventurerActorId = isAdventurer ? actorId : 0,
                    ApBefore = ap,
                    ApAfter = ap,
                    MpBefore = mp,
                    MpAfter = mp,
                    HasApSnapshot = ap >= 0,
                    HasMpSnapshot = mp >= 0,
                    Display = "turnStart actor=" + actorId + " cell=" + cellId + " adventurerTurn=" + adventurerTurn
                });
            }
        }

        public void EndAdventurerTurn(int adventurerTurn, double adventurerActorId)
        {
            lock (m_sync)
            {
                int currentTurn;
                if (!m_currentAdventurerTurns.TryGetValue(adventurerActorId, out currentTurn)
                    || currentTurn != adventurerTurn)
                    return;

                m_currentAdventurerTurns.Remove(adventurerActorId);
                m_currentResources.Remove(adventurerActorId);
            }
        }

        private void AttachResourceSnapshot(CombatRuntimeAction action)
        {
            if (action == null || action.ActorId == 0)
                return;

            CombatRuntimeResourceState state;
            if (!m_currentResources.TryGetValue(action.ActorId, out state))
                return;

            if (action.Kind == "points")
            {
                if (action.ActionId == (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_USE)
                {
                    action.ApBefore = state.Ap;
                    state.Ap = state.Ap < 0 ? state.Ap : state.Ap + action.Delta;
                    action.ApAfter = state.Ap;
                    action.HasApSnapshot = action.ApBefore >= 0;
                }
                else if (action.ActionId == (int)ActionsEnum.ACTION_CHARACTER_MOVEMENT_POINTS_USE)
                {
                    action.MpBefore = state.Mp;
                    state.Mp = state.Mp < 0 ? state.Mp : state.Mp + action.Delta;
                    action.MpAfter = state.Mp;
                    action.HasMpSnapshot = action.MpBefore >= 0;
                }

                return;
            }

            if (action.Kind == "move" && state.CellId >= 0)
            {
                // GameMapMovementMessage carries the destination path, not
                // the origin. The turn-start snapshot is the source of truth
                // for the origin cell used by the runtime oracle.
                action.CellId = state.CellId;
                if (action.EndCellId >= 0)
                    state.CellId = action.EndCellId;
            }

            if (action.Kind == "spell" && action.ApCost > 0 && state.Ap >= 0)
            {
                action.ApAfter = state.Ap;
                action.ApBefore = state.Ap + action.ApCost;
                action.HasApSnapshot = true;
            }

            if (action.Kind == "move" && action.MpCost > 0 && state.Mp >= 0)
            {
                action.MpAfter = state.Mp;
                action.MpBefore = state.Mp + action.MpCost;
                action.HasMpSnapshot = true;
            }
        }

        private void AttachSpellLegalitySnapshot(CombatRuntimeAction action)
        {
            if (action == null || action.Kind != "spell" || Fight == null || action.CellId < 0)
                return;

            var actor = Fight.GetOneFighter((int)action.ActorId);
            if (actor?.Cell == null || action.CellId >= Fight.Map.Cells.Length)
                return;

            var targetCell = Fight.Map.Cells[action.CellId];
            if (targetCell == null)
                return;

            var spell = actor.GetSpell(action.SpellId);
            var spellLevel = spell?.CurrentSpellLevel;
            if (spell == null || spellLevel == null)
                return;

            var sourcePoint = new MapPoint(actor.Cell);
            var targetPoint = new MapPoint(targetCell);
            var minRange = Math.Max(0, (int)spellLevel.MinRange + spell.MinRangeBoost);
            var maxRange = (int)spellLevel.Range + spell.AdditionalRange;
            var actorRange = actor.Stats[PlayerFields.Range].Total;
            if (spellLevel.RangeCanBeBoosted || spell.RangeableEnable)
            {
                maxRange += actorRange;
                if (maxRange < minRange)
                    maxRange = minRange;
                maxRange = Math.Min(maxRange, 63);
            }

            action.SourceCellId = actor.Cell.Id;
            action.TargetCellId = targetCell.Id;
            action.Distance = (int)sourcePoint.ManhattanDistanceTo(targetPoint);
            action.ActorRange = actorRange;
            action.SpellMinRange = (int)spellLevel.MinRange;
            action.SpellBaseRange = (int)spellLevel.Range;
            action.RangeCanBeBoosted = spellLevel.RangeCanBeBoosted;
            action.SpellAdditionalRange = spell.AdditionalRange;
            action.SpellMinRangeBoost = spell.MinRangeBoost;
            action.SpellRangeableEnable = spell.RangeableEnable;
            action.EffectiveMinRange = minRange;
            action.EffectiveMaxRange = maxRange;
            action.CastInLine = spellLevel.CastInLine && !spell.LineCastDisable;
            action.CastInDiagonal = spellLevel.CastInDiagonal;
            action.CastTestLos = spellLevel.CastTestLos;
            action.SpellObstaclesDisable = spell.SpellObstaclesDisable;
            action.InCastZone = actor.IsInCastZone(spellLevel, sourcePoint, targetPoint, spell);
            action.HasLineOfSight = spell.SpellObstaclesDisable || !spellLevel.CastTestLos || Fight.CanBeSeen(sourcePoint, targetPoint);
        }

        private sealed class CombatRuntimeResourceState
        {
            public int Ap { get; set; } = -1;
            public int Mp { get; set; } = -1;
            public int CellId { get; set; } = -1;
        }

        private bool TryGetAdventurerTurn(CombatRuntimeAction action, out int adventurerTurn)
        {
            adventurerTurn = 0;
            if (action == null || action.ActorId == 0 && action.TargetId == 0)
                return false;

            if (m_currentAdventurerTurns.TryGetValue(action.ActorId, out adventurerTurn))
                return true;

            return action.Kind == "move"
                && m_currentAdventurerTurns.TryGetValue(action.TargetId, out adventurerTurn);
        }

        public object[] MessageTypes()
        {
            List<string> messageTypes;
            lock (m_sync)
                messageTypes = m_messageTypes.ToList();

            return messageTypes
                .GroupBy(entry => entry)
                .Select(group => new { type = group.Key, count = group.Count() })
                .OrderBy(entry => entry.type)
                .Cast<object>()
                .ToArray();
        }
    }

    public sealed class CombatRuntimeAction
    {
        public string Kind { get; set; }
        public string MessageType { get; set; }
        public int ActionId { get; set; }
        public double ActorId { get; set; }
        public double TargetId { get; set; }
        public int SpellId { get; set; }
        public int SpellLevel { get; set; }
        public int ApCost { get; set; }
        public int MpCost { get; set; }
        public int ApBefore { get; set; } = -1;
        public int ApAfter { get; set; } = -1;
        public int MpBefore { get; set; } = -1;
        public int MpAfter { get; set; } = -1;
        public bool HasApSnapshot { get; set; }
        public bool HasMpSnapshot { get; set; }
        public int ApDelta => HasApSnapshot ? ApAfter - ApBefore : 0;
        public int MpDelta => HasMpSnapshot ? MpAfter - MpBefore : 0;
        public string Outcome { get; set; }
        public string OutcomeReason { get; set; }
        public bool HasObservedUsefulEffect { get; set; }
        public bool ExpectedEffect { get; set; }
        public bool ConsumesTelefrag { get; set; }
        public int CellId { get; set; }
        public int SourceCellId { get; set; } = -1;
        public int TargetCellId { get; set; } = -1;
        public int Distance { get; set; } = -1;
        public int ActorRange { get; set; }
        public int SpellMinRange { get; set; }
        public int SpellBaseRange { get; set; }
        public bool RangeCanBeBoosted { get; set; }
        public int SpellAdditionalRange { get; set; }
        public int SpellMinRangeBoost { get; set; }
        public bool SpellRangeableEnable { get; set; }
        public int EffectiveMinRange { get; set; }
        public int EffectiveMaxRange { get; set; }
        public bool CastInLine { get; set; }
        public bool CastInDiagonal { get; set; }
        public bool CastTestLos { get; set; }
        public bool SpellObstaclesDisable { get; set; }
        public bool? InCastZone { get; set; }
        public bool? HasLineOfSight { get; set; }
        public int EndCellId { get; set; }
        public int[] PathCells { get; set; }
        public int Steps { get; set; }
        public int MarkId { get; set; }
        public int Loss { get; set; }
        public int PermanentDamages { get; set; }
        public int Delta { get; set; }
        public uint EffectUid { get; set; }
        public int EffectTypeId { get; set; }
        public int EffectDuration { get; set; }
        public int EffectDispelable { get; set; }
        public uint EffectParentBoostUid { get; set; }
        public int StateId { get; set; } = -1;
        public int ElementId { get; set; }
        public int AdventurerTurn { get; set; }
        public double AdventurerActorId { get; set; }
        public bool Active { get; set; }
        public short[] PortalIds { get; set; }
        public int[] SummonCellIds { get; set; }
        public double[] SummonActorIds { get; set; }
        public int[] SummonMonsterIds { get; set; }
        public string Display { get; set; }
        public int SerializedBytes { get; set; }
        public double SerializationMs { get; set; }
        public string SerializationError { get; set; }

        public static CombatRuntimeAction FromMessage(Message message)
        {
            var spellCast = message as GameActionFightSpellCastMessage;
            if (spellCast != null)
            {
                return new CombatRuntimeAction
                {
                    Kind = "spell",
                    ActionId = spellCast.ActionId,
                    ActorId = spellCast.SourceId,
                    TargetId = spellCast.TargetId,
                    SpellId = spellCast.SpellId,
                    SpellLevel = spellCast.SpellLevel,
                    ApCost = GetSpellApCost(spellCast.SpellId, spellCast.SpellLevel),
                    CellId = spellCast.DestinationCellId,
                    PortalIds = spellCast.PortalsIds ?? new short[0],
                    Display = "spell source=" + spellCast.SourceId +
                              " spellId=" + spellCast.SpellId +
                              " level=" + spellCast.SpellLevel +
                              " cell=" + spellCast.DestinationCellId +
                              " target=" + spellCast.TargetId +
                              " portals=" + FormatPortals(spellCast.PortalsIds)
                };
            }

            var buff = message as GameActionFightDispellableEffectMessage;
            if (buff?.Effect != null)
            {
                var stateEffect = buff.Effect as Stump.DofusProtocol.Types.FightTemporaryBoostStateEffect;
                return new CombatRuntimeAction
                {
                    Kind = "buff",
                    ActionId = buff.ActionId,
                    ActorId = buff.SourceId,
                    TargetId = buff.Effect.TargetId,
                    SpellId = buff.Effect.SpellId,
                    Loss = (int)buff.Effect.EffectId,
                    EffectUid = buff.Effect.Uid,
                    EffectTypeId = buff.Effect.TypeId,
                    EffectDuration = buff.Effect.TurnDuration,
                    EffectDispelable = buff.Effect.Dispelable,
                    EffectParentBoostUid = buff.Effect.ParentBoostUid,
                    StateId = stateEffect == null ? -1 : stateEffect.StateId,
                    Display = "buff source=" + buff.SourceId +
                              " spellId=" + buff.Effect.SpellId +
                              " target=" + buff.Effect.TargetId +
                              " effectId=" + buff.Effect.EffectId +
                              " duration=" + buff.Effect.TurnDuration
                };
            }

            var gain = message as GameActionFightLifePointsGainMessage;
            if (gain != null)
            {
                return new CombatRuntimeAction
                {
                    Kind = "heal",
                    ActionId = gain.ActionId,
                    ActorId = gain.SourceId,
                    TargetId = gain.TargetId,
                    Loss = unchecked((int)gain.Delta),
                    Delta = unchecked((int)gain.Delta),
                    Display = "heal source=" + gain.SourceId +
                              " target=" + gain.TargetId +
                              " delta=" + unchecked((int)gain.Delta)
                };
            }

            var lifeAndShield = message as GameActionFightLifeAndShieldPointsLostMessage;
            if (lifeAndShield != null)
            {
                return new CombatRuntimeAction
                {
                    Kind = "shield",
                    ActionId = lifeAndShield.ActionId,
                    ActorId = lifeAndShield.SourceId,
                    TargetId = lifeAndShield.TargetId,
                    Loss = unchecked((int)lifeAndShield.Loss),
                    PermanentDamages = unchecked((int)lifeAndShield.PermanentDamages),
                    Delta = lifeAndShield.ShieldLoss,
                    ElementId = lifeAndShield.ElementId,
                    Display = "shield source=" + lifeAndShield.SourceId +
                              " target=" + lifeAndShield.TargetId +
                              " loss=" + unchecked((int)lifeAndShield.Loss) +
                              " shield=" + lifeAndShield.ShieldLoss
                };
            }

            var summon = message as GameActionFightSummonMessage;
            if (summon != null)
            {
                var summonCellIds = (summon.Summons ?? new Stump.DofusProtocol.Types.GameFightFighterInformations[0])
                    .Where(entry => entry != null && entry.Disposition != null)
                    .Select(entry => (int)entry.Disposition.CellId)
                    .ToArray();
                var summonActorIds = (summon.Summons ?? new Stump.DofusProtocol.Types.GameFightFighterInformations[0])
                    .Where(entry => entry != null)
                    .Select(entry => entry.ContextualId)
                    .ToArray();
                // Expose the summoned monster identity so an oracle can assert
                // what was actually created (the Lance is monster 7139)
                // without depending on the advisor's spell lists.
                var summonMonsterIds = (summon.Summons ?? new Stump.DofusProtocol.Types.GameFightFighterInformations[0])
                    .Select(entry => (int)((entry as Stump.DofusProtocol.Types.GameFightMonsterInformations)?.CreatureGenericId ?? 0))
                    .ToArray();
                return new CombatRuntimeAction
                {
                    Kind = "summon",
                    ActionId = summon.ActionId,
                    ActorId = summon.SourceId,
                    Delta = summon.Summons == null ? 0 : summon.Summons.Length,
                    SummonCellIds = summonCellIds,
                    SummonActorIds = summonActorIds,
                    SummonMonsterIds = summonMonsterIds,
                    Display = "summon source=" + summon.SourceId +
                              " count=" + (summon.Summons == null ? 0 : summon.Summons.Length) +
                              " cells=" + string.Join(",", summonCellIds) +
                              " monsters=" + string.Join(",", summonMonsterIds)
                };
            }

            var trigger = message as GameActionFightTriggerEffectMessage;
            if (trigger != null)
            {
                return new CombatRuntimeAction
                {
                    Kind = "trigger",
                    ActionId = trigger.ActionId,
                    ActorId = trigger.SourceId,
                    TargetId = trigger.TargetId,
                    EffectUid = unchecked((uint)Math.Max(0, trigger.BoostUID)),
                    Display = "trigger source=" + trigger.SourceId +
                              " target=" + trigger.TargetId +
                              " boostUid=" + trigger.BoostUID
                };
            }

            var dispelledEffect = message as GameActionFightDispellEffectMessage;
            if (dispelledEffect != null)
            {
                return new CombatRuntimeAction
                {
                    Kind = "buffRemoved",
                    ActionId = dispelledEffect.ActionId,
                    ActorId = dispelledEffect.SourceId,
                    TargetId = dispelledEffect.TargetId,
                    EffectUid = unchecked((uint)dispelledEffect.BoostUID),
                    Display = "buffRemoved source=" + dispelledEffect.SourceId +
                              " target=" + dispelledEffect.TargetId +
                              " boostUid=" + dispelledEffect.BoostUID
                };
            }

            var exchange = message as GameActionFightExchangePositionsMessage;
            if (exchange != null)
            {
                return new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = exchange.TargetId,
                    TargetId = exchange.SourceId,
                    // The server swaps the actors first and serializes their
                    // resulting cells: CasterCellId is the target's former
                    // cell, while TargetCellId is the target's destination.
                    CellId = exchange.CasterCellId,
                    EndCellId = exchange.TargetCellId,
                    Steps = 1,
                    MpCost = 1,
                    Display = "exchange source=" + exchange.SourceId +
                              " target=" + exchange.TargetId +
                              " casterCell=" + exchange.CasterCellId +
                              " targetCell=" + exchange.TargetCellId
                };
            }

            var slide = message as GameActionFightSlideMessage;
            if (slide != null)
            {
                return new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = slide.TargetId,
                    TargetId = slide.SourceId,
                    CellId = slide.StartCellId,
                    EndCellId = slide.EndCellId,
                    Steps = Math.Max(0, (int)new MapPoint(slide.StartCellId).ManhattanDistanceTo(new MapPoint(slide.EndCellId))),
                    MpCost = Math.Max(0, (int)new MapPoint(slide.StartCellId).ManhattanDistanceTo(new MapPoint(slide.EndCellId))),
                    Display = "slide source=" + slide.SourceId +
                              " target=" + slide.TargetId +
                              " startCell=" + slide.StartCellId +
                              " endCell=" + slide.EndCellId
                };
            }

            var movement = message as GameMapMovementMessage;
            if (movement != null)
            {
                var endCell = movement.KeyMovements != null && movement.KeyMovements.Length > 0
                    ? movement.KeyMovements[movement.KeyMovements.Length - 1] & 4095
                    : -1;
                return new CombatRuntimeAction
                {
                    Kind = "move",
                    ActorId = movement.ActorId,
                    EndCellId = endCell,
                    PathCells = movement.KeyMovements == null
                        ? new int[0]
                        : movement.KeyMovements.Select(cell => cell & 4095).ToArray(),
                    Steps = movement.KeyMovements?.Length ?? 0,
                    MpCost = movement.KeyMovements?.Length ?? 0,
                    Display = "move actor=" + movement.ActorId +
                              " endCell=" + endCell +
                              " steps=" + (movement.KeyMovements?.Length ?? 0)
                };
            }

            var mark = message as GameActionFightMarkCellsMessage;
            if (mark != null)
            {
                var cells = mark.Mark?.Cells == null
                    ? "none"
                    : string.Join(",", mark.Mark.Cells.Select(cell => cell.CellId));
                return new CombatRuntimeAction
                {
                    Kind = "mark",
                    ActorId = mark.SourceId,
                    SpellId = mark.Mark?.MarkSpellId ?? 0,
                    SpellLevel = mark.Mark?.MarkSpellLevel ?? 0,
                    MarkId = mark.Mark?.MarkId ?? 0,
                    CellId = mark.Mark?.MarkimpactCell ?? 0,
                    Active = mark.Mark?.Active ?? false,
                    Display = "mark source=" + mark.SourceId +
                              " spellId=" + (mark.Mark?.MarkSpellId ?? 0) +
                              " markId=" + (mark.Mark?.MarkId ?? 0) +
                              " impactCell=" + (mark.Mark?.MarkimpactCell ?? 0) +
                              " cells=" + cells +
                              " active=" + (mark.Mark?.Active ?? false)
                };
            }

            var activation = message as GameActionFightActivateGlyphTrapMessage;
            if (activation != null)
            {
                return new CombatRuntimeAction
                {
                    Kind = "markActivation",
                    ActorId = activation.SourceId,
                    MarkId = activation.MarkId,
                    Active = activation.Active,
                    Display = "markActivation source=" + activation.SourceId +
                              " markId=" + activation.MarkId +
                              " active=" + activation.Active
                };
            }

            var unmark = message as GameActionFightUnmarkCellsMessage;
            if (unmark != null)
            {
                return new CombatRuntimeAction
                {
                    Kind = "unmark",
                    ActorId = unmark.SourceId,
                    MarkId = unmark.MarkId,
                    Display = "unmark source=" + unmark.SourceId +
                              " markId=" + unmark.MarkId
                };
            }

            var lifeLost = message as GameActionFightLifePointsLostMessage;
            if (lifeLost != null)
            {
                var normalizedLoss = unchecked((int)lifeLost.Loss);
                var normalizedPermanentDamages = unchecked((int)lifeLost.PermanentDamages);
                return new CombatRuntimeAction
                {
                    Kind = "lifeLost",
                    ActionId = lifeLost.ActionId,
                    ActorId = lifeLost.SourceId,
                    TargetId = lifeLost.TargetId,
                    Loss = normalizedLoss,
                    PermanentDamages = normalizedPermanentDamages,
                    ElementId = lifeLost.ElementId,
                    Display = "lifeLost source=" + lifeLost.SourceId +
                              " target=" + lifeLost.TargetId +
                              " loss=" + normalizedLoss +
                              " permanent=" + normalizedPermanentDamages +
                              " element=" + lifeLost.ElementId
                };
            }

            var points = message as GameActionFightPointsVariationMessage;
            if (points != null)
            {
                return new CombatRuntimeAction
                {
                    Kind = "points",
                    ActionId = points.ActionId,
                    ActorId = points.SourceId,
                    TargetId = points.TargetId,
                    Delta = points.Delta,
                    Display = "points source=" + points.SourceId +
                              " target=" + points.TargetId +
                              " delta=" + points.Delta
                };
            }

            return new CombatRuntimeAction
            {
                Kind = "message",
                MessageType = message.GetType().Name,
                Display = "message type=" + message.GetType().Name
            };
        }

        private static int GetSpellApCost(int spellId, int spellLevel)
        {
            try
            {
                var level = SpellManager.Instance.GetSpellLevel(spellId, spellLevel);
                return level == null ? 0 : (int)level.ApCost;
            }
            catch
            {
                return 0;
            }
        }

        private static string FormatPortals(short[] portals)
        {
            return portals == null || portals.Length == 0 ? "none" : string.Join(",", portals);
        }
    }

    public static class CombatRuntimeRules
    {
        private const int RoublardBotteSpellId = 13434;
        private const int RoublardAimantationSpellId = 13437;
        private const int RoublardDetonateurSpellId = 13432;
        private const int RoublardEntourloupeSpellId = 13439;

        internal static void PromoteStallsToViolations(CombatRuntimeRun run)
        {
            if (run == null)
                return;

            foreach (var stall in run.StallReports.Where(stall => stall != null))
            {
                var code = "STALL_" + stall.Code;
                if (run.Violations.Any(violation => violation != null
                    && violation.Code == code
                    && Equals(violation.Evidence, stall)))
                {
                    continue;
                }

                var actorTurn = run.Turns
                    .Where(turn => turn != null && turn.ActorId == stall.ActorId)
                    .OrderBy(turn => turn.TimelineTurn)
                    .FirstOrDefault(turn => turn.TimelineTurn >= stall.StartTimelineTurn
                        && turn.TimelineTurn <= stall.EndTimelineTurn)
                    ?? run.Turns.FirstOrDefault(turn => turn != null && turn.ActorId == stall.ActorId);
                run.Violations.Add(ActorViolation(run, actorTurn, code, stall.Message, stall));
            }
        }

        public static IEnumerable<CombatRuntimeStall> FindStalls(CombatRuntimeRun run)
        {
            if (run == null)
                yield break;

            var completedTurns = run.Turns
                .Where(turn => turn != null
                    && !(run.TurnCapReached
                        && run.RequestedTurns > 0
                        && turn.TimelineTurn > run.RequestedTurns)
                    && !(string.Equals(turn.EndReason, "fight-ended", StringComparison.OrdinalIgnoreCase)
                        && !HasMeaningfulAction(turn)))
                .ToList();

            foreach (var turn in completedTurns.Where(turn => !IsOpponentTurn(turn) && !HasMeaningfulAction(turn)))
            {
                // A fighter that was already dead when the timeline callback
                // was serialized is not an idle Brain.  Multi-adventurer
                // fixtures can still expose that dead slot before the fight
                // removes it from the next timeline; requiring an action here
                // would turn a normal death into STALL_NO_ACTION_TURN.
                if (turn.Start != null
                    && turn.Start.MaxLifePoints > 0
                    && turn.Start.LifePoints <= 0
                    && !turn.Start.Alive)
                {
                    continue;
                }

                // A zero-AP fighter can legitimately have no spell action in
                // the serialized callback. This occurs when an earlier
                // effect has exhausted its AP before its timeline slot; it
                // is not evidence that the Brain idled. Keep the direct
                // opportunity oracle strict for turns that still have AP.
                if (turn.Start != null
                    && turn.End != null
                    && turn.Start.Ap <= 0
                    && turn.End.Ap <= 0)
                {
                    continue;
                }

                if (run.FightEnded
                    && string.Equals(turn.EndReason, "turn-ended", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (turn.AiExecuted == false)
                {
                    var executionStatus = turn.ExecutionStatus ?? "inconnu";
                    var exception = executionStatus.StartsWith("ai_exception:", StringComparison.OrdinalIgnoreCase);
                    yield return new CombatRuntimeStall
                    {
                        Code = exception ? "AI_EXCEPTION" : "AI_NOT_EXECUTED",
                        ActorId = turn.ActorId,
                        ActorName = turn.ActorName,
                        ActorRole = turn.ActorRole,
                        StartTimelineTurn = turn.TimelineTurn,
                        EndTimelineTurn = turn.TimelineTurn,
                        Message = "Le tour s'est termine sans execution normale du Brain adventurer. statut="
                            + executionStatus
                    };
                    continue;
                }

                if (turn.AiExecuted == null && (turn.Decisions == null || turn.Decisions.Count == 0))
                {
                    yield return new CombatRuntimeStall
                    {
                        Code = "AI_TURN_NOT_OBSERVED",
                        ActorId = turn.ActorId,
                        ActorName = turn.ActorName,
                        ActorRole = turn.ActorRole,
                        StartTimelineTurn = turn.TimelineTurn,
                        EndTimelineTurn = turn.TimelineTurn,
                        Message = "Le tour n'a ni trace du Brain ni action capturee; la capture du tour est incomplete."
                    };
                    continue;
                }

                // A Sram that deliberately keeps invisibility can finish a
                // turn without a visible action.  That is a stealth decision,
                // not an idle Brain; the gameplay-decision gate already knows
                // the same marker through IsMechanicOnlyTurn.
                if (IsMechanicOnlyTurn(turn))
                    continue;

                // A placement controller can deliberately hold when there is
                // no legal attack and every safe cell is blocked.  The trace
                // must say both things before we accept the empty turn; a
                // generic "no safe cell" marker alone remains a stall so the
                // gameplay gate still catches a planner that gives up early.
                if (IsExplicitlyBlockedNoActionTurn(turn))
                    continue;

                // The planner may also prove that every remaining spell is
                // illegal (cooldown, state or geometry) while the actor has no
                // MP left. This is a resolved no-op, not an unobserved Brain;
                // direct-opportunity checks still fail a legal missed hit.
                if (IsPlannerProvedNoLegalActionTurn(turn))
                    continue;

                if (IsTransientPlacementBlock(turn, completedTurns))
                    continue;

                yield return new CombatRuntimeStall
                {
                    Code = "NO_ACTION_TURN",
                    ActorId = turn.ActorId,
                    ActorName = turn.ActorName,
                    ActorRole = turn.ActorRole,
                    StartTimelineTurn = turn.TimelineTurn,
                    EndTimelineTurn = turn.TimelineTurn,
                    Message = "Le adventurer a termine ce tour sans sort, mouvement ou action de preparation visible."
                };
            }

            const int progressWindow = 10;
            if (completedTurns.Count >= progressWindow)
            {
                for (var index = 0; index <= completedTurns.Count - progressWindow; index++)
                {
                    var window = completedTurns.Skip(index).Take(progressWindow).ToList();
                    if (window.Any(HasDamage) || window.Any(HasMovement))
                        continue;

                    yield return new CombatRuntimeStall
                    {
                        Code = "NO_COMBAT_PROGRESS_WINDOW",
                        ActorRole = "combat",
                        StartTimelineTurn = window.First().TimelineTurn,
                        EndTimelineTurn = window.Last().TimelineTurn,
                        Message = "Aucune perte de vie et aucun mouvement pendant 10 tours de combat."
                    };
                    break;
                }
            }

            foreach (var actorTurns in completedTurns
                .Where(turn => !IsOpponentTurn(turn))
                .GroupBy(turn => turn.ActorId)
                .Select(group => group.OrderBy(turn => turn.TimelineTurn).ToList()))
            {
                // A melee actor chasing a kiting ranged actor moves every turn
                // without casting and keeps full AP: the duel still progresses
                // (the ranged actor fires during the same window). A stall is
                // only real when NOBODY dealt damage inside the window.
                var actorDamageReceivedByOpponent = new Func<CombatRuntimeTurn, bool>(turn => run.Turns
                    .Where(other => other != null
                        && other.ActorId != turn.ActorId
                        && other.TimelineTurn >= turn.TimelineTurn - 1
                        && other.TimelineTurn <= turn.TimelineTurn + 1)
                    .Any(other => other.Actions != null && other.Actions.Any(action =>
                        HasLifeLoss(action)
                        && action.ActorId == turn.ActorId)));

                for (var index = 0; index <= actorTurns.Count - 3; index++)
                {
                    var window = actorTurns.Skip(index).Take(3).ToList();
                    if (window.Any(turn => turn.Start == null || turn.End == null)
                        || window.Any(turn => HasSpellAction(turn) || HasDamage(turn))
                        || window.Any(turn => !HasMovement(turn))
                        || window.All(turn => HasDeclaredRouteProgress(turn)
                            || HasVerifiedSafetyMovementProgress(turn))
                        || window.Any(turn => turn.End.Ap < turn.Start.Ap)
                        || window.Any(actorDamageReceivedByOpponent))
                    {
                        continue;
                    }

                    yield return new CombatRuntimeStall
                    {
                        Code = "REPEATED_MOVEMENT_ONLY_WITH_FULL_AP",
                        ActorId = window[0].ActorId,
                        ActorName = window[0].ActorName,
                        ActorRole = window[0].ActorRole,
                        StartTimelineTurn = window.First().TimelineTurn,
                        EndTimelineTurn = window.Last().TimelineTurn,
                        Message = "Le adventurer se deplace pendant 3 tours sans lancer de sort et conserve tous ses PA."
                    };
                    break;
                }

                for (var index = 0; index <= actorTurns.Count - 3; index++)
                {
                    var window = actorTurns.Skip(index).Take(3).ToList();
                    if (window.Any(HasMeaningfulAction)
                        || window.Any(turn => turn.Start == null || turn.End == null)
                        || !SameState(window[0].End, window[1].End)
                        || !SameState(window[1].End, window[2].End))
                    {
                        continue;
                    }

                    yield return new CombatRuntimeStall
                    {
                        Code = "REPEATED_NO_ACTION_STATE",
                        ActorId = window[0].ActorId,
                        ActorName = window[0].ActorName,
                        ActorRole = window[0].ActorRole,
                        StartTimelineTurn = window.First().TimelineTurn,
                        EndTimelineTurn = window.Last().TimelineTurn,
                        Message = "Le meme etat de combat est conserve pendant 3 tours sans action visible."
                    };
                    break;
                }

                for (var index = 0; index <= actorTurns.Count - 4; index++)
                {
                    var window = actorTurns.Skip(index).Take(4).ToList();
                    var cells = window.Select(turn => turn.End?.CellId ?? -1).ToArray();
                    if (cells[0] <= 0
                        || cells[0] == cells[1]
                        || cells[0] != cells[2]
                        || cells[1] != cells[3]
                        || window.Any(HasDamage))
                    {
                        continue;
                    }

                    yield return new CombatRuntimeStall
                    {
                        Code = "MOVEMENT_LOOP",
                        ActorId = window[0].ActorId,
                        ActorName = window[0].ActorName,
                        ActorRole = window[0].ActorRole,
                        StartTimelineTurn = window.First().TimelineTurn,
                        EndTimelineTurn = window.Last().TimelineTurn,
                        Message = "Le adventurer repete le meme aller-retour de cases sans infliger de perte de vie."
                    };
                    break;
                }
            }
        }

        private static bool SameState(CombatRuntimeActorState left, CombatRuntimeActorState right)
        {
            return left != null
                && right != null
                && left.CellId == right.CellId
                && left.Ap == right.Ap
                && left.Mp == right.Mp
                && left.LifePoints == right.LifePoints
                && left.MaxLifePoints == right.MaxLifePoints;
        }

        private static bool IsOpponentTurn(CombatRuntimeTurn turn)
        {
            return turn != null
                && string.Equals(turn.ActorRole, "opponent", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasMeaningfulAction(CombatRuntimeTurn turn)
        {
            if (turn == null)
                return false;

            if (turn.Actions != null && turn.Actions.Any(action =>
                action != null && (action.Kind == "spell"
                    || action.Kind == "move"
                    || action.Kind == "buff"
                    || action.Kind == "heal"
                    || action.Kind == "shield"
                    || action.Kind == "summon"
                    || action.Kind == "trigger"
                    || action.Kind == "mark"
                    || action.Kind == "markActivation"
                    || action.Kind == "unmark"
                    || HasLifeLoss(action))))
            {
                return true;
            }

            return turn.Decisions != null && turn.Decisions.Any(HasTraceActionEvidence);
        }

        /// <summary>
        /// Enriches spell casts with what the runtime actually observed after
        /// the cast. A spell message alone is not proof that the spell did
        /// anything useful: a blocked target, an invalid route or an effect
        /// handler can consume PA without producing an outcome.
        /// </summary>
        public static void AnnotateActionOutcomes(CombatRuntimeTurn turn, CompanionActor actor)
        {
            if (turn == null || turn.Actions == null)
                return;

            var actorId = actor != null ? actor.Id : turn.ActorId;

            var actions = turn.Actions.Where(action => action != null).ToList();
            for (var index = 0; index < actions.Count; index++)
            {
                var spellAction = actions[index];
                if (!string.Equals(spellAction.Kind, "spell", StringComparison.OrdinalIgnoreCase)
                    || spellAction.ActorId != actorId)
                {
                    continue;
                }

                Spell spell = null;
                var fromSpellbook = false;
                if (actor?.Spells != null
                    && actor.Spells.TryGetValue(spellAction.SpellId, out spell)
                    && spell != null)
                {
                    fromSpellbook = true;
                }
                else
                {
                    spell = ResolveSpellForOutcomeAnnotation(actor, spellAction);
                }

                SpellSemantic semantic = null;
                try
                {
                    semantic = spell == null ? null : SpellSemanticCache.Get(spell);
                }
                catch
                {
                    // The spell contract/journal owns unknown-effect reporting.
                    // The runtime harness must remain able to serialize the turn.
                }

                spellAction.ConsumesTelefrag = semantic?.HasCapability(
                    SpellCapability.ConsumesTelefrag) == true;

                var observed = false;
                var nextSpellIndex = actions.Count;
                for (var next = index + 1; next < actions.Count; next++)
                {
                    if (IsUsefulObservedOutcome(actions[next], actorId, spellAction.SpellId))
                    {
                        observed = true;
                        break;
                    }

                    // Subspell bursts (Hupper 5835, Sadida 5697) emit several
                    // identical casts then share trailing effects. Nested
                    // payload casts (Sadida 5695 -> 10732) must also stay in
                    // the parent attribution window.
                    if (string.Equals(actions[next].Kind, "spell", StringComparison.OrdinalIgnoreCase)
                        && actions[next].ActorId == actorId
                        && !IsOutcomeContinuationSpell(spellAction, actions[next], semantic))
                    {
                        nextSpellIndex = next;
                        break;
                    }
                }

                // Some delayed handlers emit the useful effect just after the
                // next cast, while keeping the original action id. Attribute
                // that exact message to the first cast before declaring it
                // ineffective.
                if (!observed && nextSpellIndex < actions.Count)
                {
                    for (var delayed = nextSpellIndex + 1; delayed < actions.Count; delayed++)
                    {
                        var delayedAction = actions[delayed];
                        if (delayedAction.ActionId == spellAction.ActionId
                            && IsUsefulObservedOutcome(delayedAction, actorId, spellAction.SpellId))
                        {
                            observed = true;
                            break;
                        }

                        if (string.Equals(delayedAction.Kind, "spell", StringComparison.OrdinalIgnoreCase)
                            && delayedAction.ActorId == actorId
                            && !IsOutcomeContinuationSpell(spellAction, delayedAction, semantic))
                        {
                            break;
                        }
                    }
                }

                spellAction.HasObservedUsefulEffect = observed;
                spellAction.ExpectedEffect = semantic != null
                    && (semantic.IsAttack
                        || semantic.IsHeal
                        || semantic.IsBuff
                        || semantic.IsDebuff
                        || semantic.IsControl
                        || semantic.IsMovement
                        || semantic.IsSummon
                        || semantic.Specials.Any()
                        || semantic.SubSpells.Any());

                if (observed)
                {
                    spellAction.Outcome = "useful";
                    spellAction.OutcomeReason = "runtime_effect_observed";
                }
                else if (!spellAction.ExpectedEffect)
                {
                    spellAction.Outcome = "unknown";
                    spellAction.OutcomeReason = "spell_semantic_unavailable";
                }
                else if (!fromSpellbook)
                {
                    // Payload/subspells outside the learned book often chain
                    // through Effect_CastSpell or TriggerBuff. When the harness
                    // cannot attribute the trailing effect, keep a soft label
                    // instead of escalating a false CAST_NO_EFFECT violation.
                    spellAction.Outcome = "unknown";
                    spellAction.OutcomeReason = "subspell_unattributed";
                }
                else if (semantic != null
                    && (semantic.Damages.Any(effect => effect != null && effect.Delay > 0)
                        || semantic.SubSpells.Any(subSpell => subSpell?.Spell != null
                            && (subSpell.Spell.Damages.Any(effect => effect != null && effect.Delay > 0)
                                || subSpell.Spell.SubSpells.Any()))))
                {
                    spellAction.Outcome = "pending";
                    spellAction.OutcomeReason = "delayed_effect_pending";
                }
                else
                {
                    spellAction.Outcome = "CAST_NO_EFFECT";
                    spellAction.OutcomeReason = "no_observed_effect";
                }

                // Keep the local variable explicit so a future implementation
                // can attach effects to the exact cast window without changing
                // the turn schema again.
                _ = nextSpellIndex;
            }
        }

        internal static bool IsOutcomeContinuationSpell(
            CombatRuntimeAction parentSpell,
            CombatRuntimeAction nextSpell,
            SpellSemantic semantic)
        {
            if (parentSpell == null || nextSpell == null)
                return false;

            if (nextSpell.SpellId == parentSpell.SpellId)
                return true;

            if (semantic == null)
                return false;

            if (semantic.SubSpells != null
                && semantic.SubSpells.Any(sub =>
                    sub != null && sub.SubSpellId == nextSpell.SpellId))
            {
                return true;
            }

            // Trap / TriggerBuff payloads record the follow-up spell on Specials
            // (Sacrieur Hécatombe 10013 -> 9943) instead of SubSpells.
            return semantic.Specials != null
                && semantic.Specials.Any(special =>
                    special != null
                    && special.TriggerSpellId > 0
                    && special.TriggerSpellId == nextSpell.SpellId);
        }

        internal static Spell ResolveSpellForOutcomeAnnotation(
            CompanionActor actor,
            CombatRuntimeAction spellAction)
        {
            if (spellAction == null || spellAction.SpellId <= 0)
                return null;

            Spell spell = null;
            if (actor?.Spells != null)
                actor.Spells.TryGetValue(spellAction.SpellId, out spell);

            if (spell != null)
                return spell;

            // Subspells (Hupper combination, Sadida aggressive bramble payload,
            // Ecaflip Perception heal) are cast at runtime but are not always
            // present in the companion spellbook used for semantic lookup.
            try
            {
                var template = SpellManager.Instance.GetSpellTemplate(spellAction.SpellId);
                if (template == null)
                    return null;

                var level = spellAction.SpellLevel > 0
                    ? (short)spellAction.SpellLevel
                    : (short)1;
                return new Spell(spellAction.SpellId, level);
            }
            catch
            {
                return null;
            }
        }

        internal static bool IsUsefulObservedOutcome(
            CombatRuntimeAction action,
            double actorId,
            int spellId)
        {
            if (action == null)
                return false;

            var sameActor = action.ActorId == actorId;
            var sameSpell = action.SpellId == spellId;
            if (string.Equals(action.Kind, "lifeLost", StringComparison.OrdinalIgnoreCase))
            {
                if (action.Loss == 0)
                    return false;

                // Damage dealt to another fighter.
                if (action.TargetId != actorId)
                    return true;

                // Self-heal is often recorded as a negative lifeLost on self
                // (Ecaflip Perception subspell 10092).
                return action.Loss < 0;
            }

            if (string.Equals(action.Kind, "heal", StringComparison.OrdinalIgnoreCase))
                return sameActor && action.Delta != 0;

            if (string.Equals(action.Kind, "shield", StringComparison.OrdinalIgnoreCase))
                return sameActor && (action.Delta != 0 || action.Loss != 0);

            if (string.Equals(action.Kind, "buff", StringComparison.OrdinalIgnoreCase))
                return sameActor || sameSpell;

            if (string.Equals(action.Kind, "summon", StringComparison.OrdinalIgnoreCase))
                return sameActor && action.Delta > 0;

            if (string.Equals(action.Kind, "mark", StringComparison.OrdinalIgnoreCase)
                || string.Equals(action.Kind, "markActivation", StringComparison.OrdinalIgnoreCase)
                || string.Equals(action.Kind, "unmark", StringComparison.OrdinalIgnoreCase)
                || string.Equals(action.Kind, "trigger", StringComparison.OrdinalIgnoreCase))
            {
                return sameActor || sameSpell;
            }

            if (string.Equals(action.Kind, "points", StringComparison.OrdinalIgnoreCase))
                return (sameActor || sameSpell) && action.Delta != 0;

            if (string.Equals(action.Kind, "move", StringComparison.OrdinalIgnoreCase))
                return sameActor && action.Steps > 0;

            return false;
        }

        private static bool IsTransientPlacementBlock(
            CombatRuntimeTurn turn,
            IReadOnlyCollection<CombatRuntimeTurn> completedTurns)
        {
            if (turn?.Decisions == null || completedTurns == null)
                return false;

            var reportsNoReachableCell = turn.Decisions.Any(decision =>
                decision != null
                && decision.IndexOf("no_non_flee_safe_cell", StringComparison.OrdinalIgnoreCase) >= 0)
                && turn.Decisions.Any(decision =>
                    decision != null
                    && decision.IndexOf("safe fallback skipped", StringComparison.OrdinalIgnoreCase) >= 0);
            if (!reportsNoReachableCell)
                return false;

            var firstActorTurn = completedTurns
                .Where(candidate => candidate != null && candidate.ActorId == turn.ActorId)
                .OrderBy(candidate => candidate.TimelineTurn)
                .FirstOrDefault();
            if (firstActorTurn == null || firstActorTurn.TimelineTurn != turn.TimelineTurn)
                return false;

            return completedTurns.Any(candidate => candidate != null
                && candidate.ActorId == turn.ActorId
                && candidate.TimelineTurn > turn.TimelineTurn
                && HasMeaningfulAction(candidate));
        }

        private static bool HasTraceActionEvidence(string entry)
        {
            if (string.IsNullOrWhiteSpace(entry))
                return false;

            return entry.Contains(": cast ")
                || entry.Contains("EndTurn: moved")
                || entry.Contains("pre_attack_position cell=")
                || entry.Contains("portal setup spell#")
                || entry.Contains("bomb wall")
                || entry.Contains("summon_");
        }

        private static bool HasDamage(CombatRuntimeTurn turn)
        {
            return turn != null && turn.Actions != null && turn.Actions.Any(action =>
                HasLifeLoss(action));
        }

        private static bool HasLifeLoss(CombatRuntimeAction action)
        {
            // The protocol carries this value as an unsigned integer while
            // the server writes a signed short. Depending on the path, the
            // recorder therefore sees either sign; non-zero is the reliable
            // proof that life actually changed.
            return action != null
                && action.Kind == "lifeLost"
                && action.Loss != 0;
        }

        private static bool HasMovement(CombatRuntimeTurn turn)
        {
            // A runtime-refused whole-turn move is not movement: the actor
            // never left its cell (steps are counted only on executed paths),
            // but the executor still records the "move" intent. Counting it
            // hid real deadlocks behind a fake progress signal.
            return turn != null && turn.Actions != null && turn.Actions.Any(action =>
                action != null && action.Kind == "move" && action.Steps > 0);
        }

        private static bool HasSpellAction(CombatRuntimeTurn turn)
        {
            return turn != null && turn.Actions != null && turn.Actions.Any(action =>
                action != null && (action.Kind == "spell"
                    || action.Kind == "buff"
                    || action.Kind == "heal"
                    || action.Kind == "shield"
                    || action.Kind == "summon"
                    || action.Kind == "trigger"
                    || action.Kind == "mark"
                    || action.Kind == "markActivation"));
        }

        private static bool HasDeclaredRouteProgress(CombatRuntimeTurn turn)
        {
            return turn?.Decisions != null && turn.Decisions.Any(decision =>
                decision != null && (decision.IndexOf("route progress", StringComparison.OrdinalIgnoreCase) >= 0
                    || decision.IndexOf("target_progress", StringComparison.OrdinalIgnoreCase) >= 0
                    // Eliotrope portal rebuilding is deliberate route work,
                    // even when no spell can be bound to the move yet.  Keep
                    // it visible to the gameplay oracle instead of calling a
                    // valid portal setup turn an idle full-AP turn.
                    || decision.IndexOf("eliotrope_rebuild_position", StringComparison.OrdinalIgnoreCase) >= 0
                    || decision.IndexOf("portal rebuild_move_fast", StringComparison.OrdinalIgnoreCase) >= 0
                    || decision.IndexOf("portal reposition_fast", StringComparison.OrdinalIgnoreCase) >= 0
                    || decision.IndexOf("portal lane policy mechanic route", StringComparison.OrdinalIgnoreCase) >= 0
                    || decision.IndexOf("portal route_progress", StringComparison.OrdinalIgnoreCase) >= 0
                    // The Eliotrope escape advisor can move toward an owned
                    // portal without binding a spell to the movement. This
                    // is deliberate route work, not a generic empty turn.
                    || decision.IndexOf("escape toward portal", StringComparison.OrdinalIgnoreCase) >= 0
                    || decision.IndexOf("eliotrope_emergency_move", StringComparison.OrdinalIgnoreCase) >= 0
                    || decision.IndexOf("pre_attack_position cell=", StringComparison.OrdinalIgnoreCase) >= 0
                        && decision.IndexOf("attack_preparation", StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private static bool HasVerifiedSafetyMovementProgress(CombatRuntimeTurn turn)
        {
            if (turn?.End == null
                || turn.HasDirectLegalDamageAtStart
                || turn.HasDirectLegalDamageAfterMovement
                || turn.Actions == null
                || turn.Decisions == null)
            {
                return false;
            }

            var movedToFinalCell = turn.Actions.Any(action => action != null
                && action.Kind == "move"
                && action.Steps > 0
                && action.EndCellId == turn.End.CellId
                && (action.ActorId == turn.ActorId
                    || action.AdventurerActorId == turn.ActorId));
            if (!movedToFinalCell)
                return false;

            var finalCellMarker = "EndTurn: moved cell=" + turn.End.CellId + " reason=";
            var approvedReasons = new[]
            {
                "progress_reengage",
                "safe_non_flee",
                "safe_range",
                // Ouginak's prey-lock movement may deliberately spend MP
                // to reduce incoming damage while it keeps all AP for the
                // next legal prey hit. This is verified safety progress, not
                // an idle full-AP turn.
                "reduce_incoming_damage"
            };

            return turn.Decisions.Any(decision => decision != null
                && approvedReasons.Any(reason => decision.IndexOf(
                    finalCellMarker + reason,
                    StringComparison.OrdinalIgnoreCase) >= 0));
        }

        public static IEnumerable<CombatRuntimeViolation> FindViolations(CombatRuntimeRun run)
        {
            if (run == null)
                yield break;

            foreach (var violation in FindGameplayDecisionViolations(run))
                yield return violation;

            foreach (var violation in FindSharedViolations(run))
                yield return violation;

            foreach (var violation in FindTeamSynergyScenarioViolations(run))
                yield return violation;

            foreach (var violation in FindDuplicateSummonCellViolations(run))
                yield return violation;

            foreach (var violation in FindUnfinishedReengagementViolations(run))
                yield return violation;

            foreach (var violation in FindExtremeScenarioViolations(run))
                yield return violation;

            foreach (var violation in FindCraViolations(run))
                yield return violation;

            if (CombatRuntimeScenario.IsAdventurerBlockedLos(run.Scenario))
            {
                foreach (var violation in FindBlockedLineOfSightViolations(run))
                    yield return violation;
            }

            if (run.Breed == PlayableBreedEnum.Iop)
            {
                foreach (var violation in FindIopViolations(run))
                    yield return violation;
            }

            if (CombatRuntimeScenario.IsEffect3792NoGhostScenario(run.Scenario))
            {
                foreach (var violation in FindEffect3792Violations(run))
                    yield return violation;
            }

            if (run.Breed == PlayableBreedEnum.Sram)
            {
                foreach (var violation in FindSramViolations(run))
                    yield return violation;
            }

            if (run.Breed == PlayableBreedEnum.Xelor)
            {
                foreach (var violation in FindXelorViolations(run))
                    yield return violation;
            }

            if (CombatRuntimeScenario.IsXelorAiguilleProc(run.Scenario))
            {
                foreach (var violation in FindXelorAiguilleProcViolations(run))
                    yield return violation;
            }

            if (CombatRuntimeScenario.IsPandawaTeamCarry(run.Scenario))
            {
                foreach (var violation in FindPandawaTeamCarryViolations(run))
                    yield return violation;
            }

            if (run.Breed == PlayableBreedEnum.Eliotrope)
            {
                foreach (var violation in FindEliotropeViolations(run))
                    yield return violation;
            }

            if (run.Breed == PlayableBreedEnum.Roublard)
            {
                foreach (var violation in FindRoublardViolations(run))
                    yield return violation;
            }

            if (run.Breed == PlayableBreedEnum.Zobal)
            {
                foreach (var violation in FindZobalViolations(run))
                    yield return violation;
            }

            if (run.Breed == PlayableBreedEnum.Ecaflip)
            {
                foreach (var violation in FindEcaflipViolations(run))
                    yield return violation;
            }

            if (CombatRuntimeScenario.IsOsamodasScenario(run.Scenario))
            {
                foreach (var violation in FindOsamodasViolations(run))
                    yield return violation;
            }

            if (run.Breed == PlayableBreedEnum.Forgelance)
            {
                foreach (var violation in FindForgelanceViolations(run))
                    yield return violation;
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindForgelanceViolations(
            CombatRuntimeRun run)
        {
            if (!CombatRuntimeScenario.IsForgelanceScenario(run.Scenario))
                yield break;

            var actions = (run.Actions ?? new List<CombatRuntimeAction>())
                .Where(action => action != null && action.ActorId == -1)
                .ToList();
            // Establish the Lance by the entity that actually appeared, not by
            // a spell allowlist: the Lance is monster 7139, whatever legal
            // establisher summoned it (Epilogue, Oriflamme, Lance à Incendie,
            // Maelstrom, Javeline de Myr, Lance-Cyclone, Lance du Lac,
            // Javelot-Foudre, Épieu Sismique, Lance-Pierre). Asserting on the
            // entity keeps the oracle independent from the advisor's lists.
            var dominantElement = AdventurerElementResolver.FromElementType(run.Element);
            var lanceSummonIndex = actions.FindIndex(action =>
                action.Kind == "summon"
                && action.SummonCellIds != null
                && action.SummonCellIds.Any(cellId => cellId >= 0)
                && IsForgelanceLanceSummon(action));
            if (lanceSummonIndex < 0)
            {
                yield return run.Violation(
                    "FORGELANCE_LANCE_NOT_ESTABLISHED",
                    "Forgelance never created the Lance entity (monster 7139) in the dedicated Lance scenario",
                    new
                    {
                        element = run.Element.ToString(),
                        expectedMonsterId = ForgelanceMechanicAdvisor.LanceMonsterId,
                        summons = actions
                            .Where(action => action.Kind == "summon")
                            .SelectMany(action => action.SummonMonsterIds ?? new int[0])
                            .ToArray()
                    });
                yield break;
            }

            var summon = actions[lanceSummonIndex];

            // Payoff is asserted on the observed board, not on the advisor's
            // spell lists: once the Lance exists, a living enemy must lose
            // life on a companion turn. That proves the loop cashed out
            // without letting the oracle read the implementation it verifies.
            var payoffIndex = actions.FindIndex(
                lanceSummonIndex + 1,
                action => action.Kind == "lifeLost"
                    && action.ActorId == -1
                    && action.TargetId < 0
                    && action.Loss > 0);
            if (payoffIndex < 0)
            {
                yield return run.Violation(
                    "FORGELANCE_LANCE_PAYOFF_NOT_PLAYED",
                    "Forgelance established its Lance but no enemy lost life on a companion turn afterwards",
                    new
                    {
                        element = run.Element.ToString(),
                        lanceTurn = summon.AdventurerTurn,
                        casts = actions
                            .Where(action => action.Kind == "spell")
                            .Select(action => action.SpellId)
                            .ToArray()
                    });
                yield break;
            }

            // Secondary, implementation-aware check: when the companion plays
            // a remote Lance-centered payoff (the *E3361/*E3589 contract), that
            // cast must land on the observed Lance. The payoff spell is looked
            // up only to decide whether this extra assertion applies.
            var payoffSpellIds = ForgelanceMechanicAdvisor.GetLancePayoffs(dominantElement).ToArray();
            var payoff = actions
                .Skip(lanceSummonIndex + 1)
                .Take(payoffIndex - lanceSummonIndex)
                .FirstOrDefault(action => action.Kind == "spell"
                    && payoffSpellIds.Contains(action.SpellId));
            if (payoff == null)
                yield break;

            // Only the remote Lance-centered payoffs can be asserted to land
            // on the observed Lance: they resolve their damage around the
            // owned Lance while the caster is Disarmed. The base-profile loop
            // spells (Estoc Brûlant, Volée d'Airain, Effondrement, Jormun)
            // damage around the caster or the targeted cell and are already
            // proven by the payoff check above.
            if (ForgelanceMechanicAdvisor.IsRemoteLanceCenteredPayoff(dominantElement, payoff.SpellId))
            {
                var lanceCells = new HashSet<int>(summon.SummonCellIds.Where(cellId => cellId >= 0));
                var lanceActorIds = new HashSet<double>(summon.SummonActorIds ?? new double[0]);
                if (!lanceActorIds.Contains(payoff.TargetId) && !lanceCells.Contains(payoff.CellId))
                {
                    yield return run.Violation(
                        "FORGELANCE_REMOTE_PAYOFF_NOT_CENTERED_ON_LANCE",
                        "The dominant-element remote payoff was not cast on the observed Lance cell",
                        new
                        {
                            element = run.Element.ToString(),
                            payoffSpellId = payoff.SpellId,
                            payoffCell = payoff.CellId,
                            payoffTarget = payoff.TargetId,
                            lanceCells = lanceCells.ToArray(),
                            lanceActorIds = lanceActorIds.ToArray()
                        });
                }
            }
        }

        /// <summary>
        /// True when a summon action created the Forgelance Lance entity.
        /// Prefer the reported monster identity; fall back to the advisor's
        /// domain constant when the capture did not carry the generic id.
        /// </summary>
        private static bool IsForgelanceLanceSummon(CombatRuntimeAction action)
        {
            if (action == null || action.Kind != "summon")
                return false;

            var monsterIds = action.SummonMonsterIds;
            if (monsterIds == null || monsterIds.Length == 0)
                return false;

            return monsterIds.Contains(ForgelanceMechanicAdvisor.LanceMonsterId);
        }

        private static IEnumerable<CombatRuntimeViolation> FindEcaflipViolations(CombatRuntimeRun run)
        {
            foreach (var turn in (run.Turns ?? new List<CombatRuntimeTurn>())
                .Where(turn => turn != null
                    && turn.ActorId < 0
                    && string.Equals(ResolveActorBreed(run, turn), "Ecaflip", StringComparison.OrdinalIgnoreCase)))
            {
                foreach (var action in (turn.Actions ?? new List<CombatRuntimeAction>())
                    .Where(action => action != null
                        && string.Equals(action.Kind, "spell", StringComparison.OrdinalIgnoreCase)
                        && action.SpellId == 113
                        && action.ActorId == turn.ActorId))
                {
                    if (action.TargetId == action.ActorId)
                        continue;

                    yield return ActorViolation(
                        run,
                        turn,
                        "ECAFLIP_PERCEPTION_TARGET_NOT_SELF",
                        "Perception was cast on another actor; its area and state setup must be centered from the Ecaflip.",
                        new
                        {
                            spellId = action.SpellId,
                            actorId = action.ActorId,
                            targetId = action.TargetId,
                            cellId = action.CellId
                        });
                }
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindCraViolations(
            CombatRuntimeRun run)
        {
            foreach (var turn in (run.Turns ?? new List<CombatRuntimeTurn>())
                .Where(turn => turn != null
                    && turn.Analyzed
                    && turn.AiExecuted == true
                    && string.Equals(
                        ResolveActorBreed(run, turn),
                        "Cra",
                        StringComparison.OrdinalIgnoreCase)))
            {
                var endDistance = DistanceToNearestTarget(turn.End);
                if (turn.End == null
                    || turn.End.Mp <= 0
                    || endDistance < 0
                    || endDistance > 2)
                {
                    continue;
                }

                // The Cra movement policy can prove that it attempted to
                // leave contact but that every legal escape cell was unsafe
                // or unavailable.  Keeping the generic close-contact check
                // in that case turns an explicit runtime safety result into
                // a false positive.
                if (HasVerifiedCraContactEscapeUnavailable(turn))
                    continue;

                yield return ActorViolation(
                    run,
                    turn,
                    "CRA_ENDED_IN_CLOSE_CONTACT",
                    "Cra ended close to a living enemy with movement points still available.",
                    new
                    {
                        startCell = turn.Start?.CellId ?? -1,
                        endCell = turn.End.CellId,
                        endDistance,
                        endMp = turn.End.Mp,
                        moved = HasMovement(turn),
                        decisions = turn.Decisions?.ToArray() ?? new string[0]
                    });
            }
        }

        private static bool HasVerifiedCraContactEscapeUnavailable(CombatRuntimeTurn turn)
        {
            var noSafeEscape = CountDecisionMarker(turn, "no_non_flee_safe_cell") > 0;
            var contactEscapeUnavailable = CountDecisionMarker(
                turn,
                "required contact escape unavailable at planner close") > 0;
            if (!noSafeEscape || !contactEscapeUnavailable)
                return false;

            var forceLeaveAttempted = CountDecisionMarker(turn, "force_leave_enemy_contact") > 0
                && CountDecisionMarker(turn, "no_escape_from_enemy_contact") > 0;
            var emergencyRepositionAttempted = CountDecisionMarker(turn, "emergency_reposition") > 0;
            var tackleRiskPreventedFlee = CountDecisionMarker(turn, "path risks tackle") > 0;
            return forceLeaveAttempted
                || emergencyRepositionAttempted
                || tackleRiskPreventedFlee;
        }

        private static IEnumerable<CombatRuntimeViolation> FindGameplayDecisionViolations(
            CombatRuntimeRun run)
        {
            var actorTurns = (run.Turns ?? new List<CombatRuntimeTurn>())
                .Where(turn => turn != null
                    && turn.ActorId < 0
                    && turn.Decisions != null)
                .OrderBy(turn => turn.TimelineTurn)
                .ToList();
            var historyReportedActors = new HashSet<double>();
            var fallbackReportedActors = new HashSet<double>();
            var missedAttackReportedActors = new HashSet<double>();
            var repeatedNoAttackReportedActors = new HashSet<double>();

            foreach (var turn in actorTurns)
            {
                var moduleConflicts = CountDecisionMarker(turn, "module_conflict");
                if (moduleConflicts > 0)
                {
                    yield return ActorViolation(
                        run,
                        turn,
                        "MODULE_INTENT_CONFLICT",
                        "Two mechanic modules proposed incompatible actions; the common planner refused to guess.",
                        new { moduleConflicts, decisions = turn.Decisions.ToArray() });
                }

                var historyErrors = CountDecisionMarker(turn, "history_error");
                var attackUnavailable = CountDecisionMarker(turn, "attack unavailable");
                var hasDamage = HasActorDamage(turn);
                var hasSpell = HasActorSpellAction(turn);
                var hasDirectSpell = HasActorDirectSpellAction(turn);
                var mechanicOnlyTurn = IsMechanicOnlyTurn(turn);

                var plannerTimeouts = CountDecisionMarker(turn, "planner_timeout");
                // A deadline marker is a performance signal, not automatically
                // a gameplay failure.  The planner may hit its budget after it
                // already cast a useful spell, moved toward a target, or
                // changed a board state.  Only a timeout that leaves the turn
                // without any useful progress is a production violation.  A
                // missed legal attack is still reported by the dedicated rules
                // below, so this does not hide a wasted damage opportunity.
                if (plannerTimeouts > 0 && !HasActorUsefulProgress(turn))
                {
                    yield return ActorViolation(
                        run,
                        turn,
                        "PLANNER_TIMEOUT",
                        "The common planner exhausted its time budget and had to use its deadline path.",
                        new
                        {
                            plannerTimeouts,
                            decisions = turn.Decisions.ToArray()
                        });
                }

                var stalePlanExecutions = CountDecisionMarker(turn, "stale_plan_executed");
                if (stalePlanExecutions > 0)
                {
                    yield return ActorViolation(
                        run,
                        turn,
                        "STALE_PLAN_EXECUTED",
                        "A plan built from an old fighter state was executed instead of being rebuilt.",
                        new
                        {
                            stalePlanExecutions,
                            decisions = turn.Decisions.ToArray()
                        });
                }

                var castNoEffectActions = (turn.Actions ?? new List<CombatRuntimeAction>())
                    .Where(action => action != null
                        && action.Kind == "spell"
                        && string.Equals(action.Outcome, "CAST_NO_EFFECT", StringComparison.OrdinalIgnoreCase)
                        && (action.ActorId == turn.ActorId
                            || action.AdventurerActorId == turn.ActorId))
                    .ToArray();
                if (castNoEffectActions.Length > 0)
                {
                    yield return ActorViolation(
                        run,
                        turn,
                        "CAST_NO_EFFECT",
                        "A spell spent action points but the runtime observed no useful effect in its attribution window.",
                        new
                        {
                            spells = castNoEffectActions.Select(action => action.SpellId).ToArray(),
                            actions = castNoEffectActions
                        });
                }

                if (turn.HasDirectLegalDamageAtStart
                    && turn.DirectLegalDamageMovementCost == 0
                    && !string.Equals(turn.ActorBreed, "Eliotrope", StringComparison.OrdinalIgnoreCase)
                    && turn.Decisions != null
                    && turn.Decisions.Count > 0
                    && !hasDamage
                    && !hasDirectSpell
                    && !mechanicOnlyTurn
                    && !HasStructuredSetupPayoffTurn(turn)
                    && !HasEmergencyPriorityAction(turn)
                    && turn.End != null
                    && turn.End.Alive
                    && !string.Equals(turn.EndReason, "fight-ended", StringComparison.OrdinalIgnoreCase)
                    && turn.End.Ap > 0
                    && missedAttackReportedActors.Add(turn.ActorId))
                {
                    yield return ActorViolation(
                        run,
                        turn,
                        "MISSED_DIRECT_ATTACK_OPPORTUNITY",
                        "A direct damage spell was legal at turn start, but the adventurer ended the turn without using it; movement alone does not consume the opportunity.",
                        new
                        {
                            spellId = turn.DirectLegalDamageSpellId,
                            targetId = turn.DirectLegalDamageTargetId,
                            startAp = turn.Start?.Ap ?? 0,
                            endAp = turn.End.Ap,
                            decisions = turn.Decisions.ToArray()
                        });
                }

                if (turn.HasDirectLegalDamageAfterMovement
                    && !string.Equals(turn.ActorBreed, "Eliotrope", StringComparison.OrdinalIgnoreCase)
                    && turn.Decisions != null
                    && turn.Decisions.Count > 0
                    && !hasDamage
                    && !hasDirectSpell
                    && !mechanicOnlyTurn
                    && !HasEmergencyPriorityAction(turn)
                    && turn.End != null
                    && turn.End.Alive
                    && !string.Equals(turn.EndReason, "fight-ended", StringComparison.OrdinalIgnoreCase)
                    && turn.End.Ap > 0
                    && missedAttackReportedActors.Add(turn.ActorId))
                {
                    yield return ActorViolation(
                        run,
                        turn,
                        "MISSED_DIRECT_ATTACK_AFTER_MOVEMENT",
                        "A direct damage spell became legal after movement, but the adventurer ended the turn without using it.",
                        new
                        {
                            spellId = turn.DirectLegalDamageSpellIdAfterMovement,
                            targetId = turn.DirectLegalDamageTargetIdAfterMovement,
                            movementCost = turn.DirectLegalDamageMovementCostAfterMovement,
                            startAp = turn.Start?.Ap ?? 0,
                            endAp = turn.End.Ap,
                            decisions = turn.Decisions.ToArray()
                        });
                }

                if ((historyErrors >= 2
                        && !hasDamage
                        && !hasDirectSpell
                        && !hasSpell)
                    || (historyErrors > 0
                        && attackUnavailable > 0
                        && !hasDamage
                        && !hasDirectSpell
                        && !hasSpell))
                {
                    if (historyReportedActors.Add(turn.ActorId))
                    {
                        yield return ActorViolation(
                            run,
                            turn,
                            "AI_HISTORY_ERROR_DEADLOCK",
                            "Adventurer repeated a failed history-dependent action and never reached an attack in the turn.",
                            new
                            {
                                historyErrors,
                                attackUnavailable,
                                hasDamage,
                                hasSpell,
                                decisions = turn.Decisions.ToArray()
                            });
                    }
                }

                var fallbackIndex = FindFallbackRefusalIndex(turn);
                var replanIndex = FindDecisionIndex(
                    turn,
                    "replan stopped because runtime state did not progress");
                if (fallbackIndex >= 0
                    && replanIndex > fallbackIndex
                    && !HasCastDecisionAfter(turn, fallbackIndex)
                    && !hasDamage
                    && !hasSpell
                    && !HasGameplayStateProgress(turn)
                    && !mechanicOnlyTurn
                    && fallbackReportedActors.Add(turn.ActorId))
                {
                    yield return ActorViolation(
                        run,
                        turn,
                        "AI_REPLAN_AFTER_RUNTIME_REFUSAL",
                        "The planner refused its fallback spell and stopped the turn without a later cast or damage.",
                        new
                        {
                            fallbackIndex,
                            replanIndex,
                            hasDamage,
                            decisions = turn.Decisions.ToArray()
                        });
                }
            }

            foreach (var actorGroup in actorTurns.GroupBy(turn => turn.ActorId))
            {
                var orderedTurns = actorGroup
                    .OrderBy(turn => turn.TimelineTurn)
                    .ToList();
                for (var index = 1; index < orderedTurns.Count; index++)
                {
                    var previous = orderedTurns[index - 1];
                    var current = orderedTurns[index];
                    if (!IsRepeatedNoAttackProgressTurn(previous)
                        || !IsRepeatedNoAttackProgressTurn(current)
                        || !repeatedNoAttackReportedActors.Add(current.ActorId))
                    {
                        continue;
                    }

                    yield return ActorViolation(
                        run,
                        current,
                        "REPEATED_NO_ATTACK_PROGRESS",
                        "The same adventurer ended two consecutive turns with action points left, without a spell, damage or a declared attack route.",
                        new
                        {
                            actorTurns = new[] { previous.TimelineTurn, current.TimelineTurn },
                            startAp = new[] { previous.Start?.Ap ?? 0, current.Start?.Ap ?? 0 },
                            endAp = new[] { previous.End?.Ap ?? 0, current.End?.Ap ?? 0 },
                            decisions = previous.Decisions
                                .Concat(current.Decisions ?? new List<string>())
                                .ToArray()
                        });
                }

                var blockedReplans = actorGroup
                    .Where(IsReplanWithoutGameplayProgress)
                    .OrderBy(turn => turn.TimelineTurn)
                    .ToList();
                if (blockedReplans.Count >= 2)
                {
                    var last = blockedReplans[blockedReplans.Count - 1];
                    yield return ActorViolation(
                        run,
                        last,
                        "AI_REPLAN_NO_PROGRESS",
                        "The same adventurer stopped multiple replans without a spell, damage or state progress.",
                        new
                        {
                            actorTurns = blockedReplans
                                .Select(turn => turn.TimelineTurn)
                                .ToArray(),
                            decisions = blockedReplans
                                .SelectMany(turn => turn.Decisions ?? new List<string>())
                                .ToArray()
                        });
                }
            }

            foreach (var actorGroup in actorTurns
                .Where(turn => string.Equals(
                    ResolveActorBreed(run, turn),
                    "Roublard",
                    StringComparison.OrdinalIgnoreCase))
                .GroupBy(turn => turn.ActorId))
            {
                var turns = actorGroup.OrderBy(turn => turn.TimelineTurn).ToList();
                for (var index = 2; index < turns.Count; index++)
                {
                    var window = turns.Skip(index - 2).Take(3).ToList();
                    if (window.Count != 3
                        || !window.All(IsRoublardBombNetworkBlock)
                        || window.Any(turn => HasRoublardDetonation(turn)
                            || HasActorDamage(turn)))
                    {
                        continue;
                    }

                    yield return ActorViolation(
                        run,
                        window[window.Count - 1],
                        "ROUBLARD_BOMB_NETWORK_DEADLOCK",
                        "Roublard rejected bomb placement and detonation for three turns without progressing its bomb network.",
                        new
                        {
                            actorTurns = window.Select(turn => turn.TimelineTurn).ToArray(),
                            blockedReasons = window
                                .SelectMany(turn => turn.Decisions ?? new List<string>())
                                .Where(decision => decision.IndexOf("bomb limit reached", StringComparison.OrdinalIgnoreCase) >= 0
                                    || decision.IndexOf("bomb switch risks activating owned bomb network", StringComparison.OrdinalIgnoreCase) >= 0)
                                .ToArray()
                        });
                    break;
                }
            }
        }

        private static CombatRuntimeViolation ActorViolation(
            CombatRuntimeRun run,
            CombatRuntimeTurn turn,
            string code,
            string message,
            object evidence)
        {
            var violation = run.Violation(code, message, evidence);
            if (turn != null)
            {
                violation.ActorId = turn.ActorId;
                violation.ActorName = turn.ActorName;
                violation.ActorRole = turn.ActorRole;
                violation.ActorBreed = ResolveActorBreed(run, turn);
                violation.ActorElement = turn.ActorElement;
                violation.TimelineTurn = turn.TimelineTurn;
            }

            return violation;
        }

        private static string ResolveActorBreed(CombatRuntimeRun run, CombatRuntimeTurn turn)
        {
            if (!string.IsNullOrWhiteSpace(turn?.ActorBreed))
                return turn.ActorBreed;

            return turn != null && turn.ActorId == -1
                ? run.Breed.ToString()
                : null;
        }

        private static int CountDecisionMarker(CombatRuntimeTurn turn, string marker)
        {
            return (turn?.Decisions ?? new List<string>())
                .Count(decision => !string.IsNullOrWhiteSpace(decision)
                    && decision.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static int FindDecisionIndex(CombatRuntimeTurn turn, string marker)
        {
            if (turn?.Decisions == null)
                return -1;

            for (var index = 0; index < turn.Decisions.Count; index++)
            {
                if (!string.IsNullOrWhiteSpace(turn.Decisions[index])
                    && turn.Decisions[index].IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return index;
                }
            }

            return -1;
        }

        private static int FindFallbackRefusalIndex(CombatRuntimeTurn turn)
        {
            if (turn?.Decisions == null)
                return -1;

            for (var index = 0; index < turn.Decisions.Count; index++)
            {
                var decision = turn.Decisions[index];
                if (!string.IsNullOrWhiteSpace(decision)
                    && decision.IndexOf("fallback spell#", StringComparison.OrdinalIgnoreCase) >= 0
                    && decision.IndexOf("refused", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return index;
                }
            }

            return -1;
        }

        private static bool HasCastDecisionAfter(CombatRuntimeTurn turn, int decisionIndex)
        {
            if (turn?.Decisions == null)
                return false;

            return turn.Decisions
                .Skip(decisionIndex + 1)
                .Any(IsCastDecision);
        }

        private static bool IsCastDecision(string decision)
        {
            if (string.IsNullOrWhiteSpace(decision))
                return false;

            return decision.IndexOf(": cast ", StringComparison.OrdinalIgnoreCase) >= 0
                || decision.StartsWith("cast ", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasActorDamage(CombatRuntimeTurn turn)
        {
            if (turn?.Actions == null)
                return false;

            return turn.Actions.Any(action => action != null
                && HasLifeLoss(action)
                && action.TargetId != turn.ActorId
                && (action.ActorId == turn.ActorId
                    || action.AdventurerActorId == turn.ActorId));
        }

        private static bool HasActorSpellAction(CombatRuntimeTurn turn)
        {
            if (turn?.Actions == null)
                return false;

            return turn.Actions.Any(action => action != null
                && (action.Kind == "spell"
                    || action.Kind == "buff"
                    || action.Kind == "heal"
                    || action.Kind == "shield"
                    || action.Kind == "summon"
                    || action.Kind == "trigger"
                    || action.Kind == "mark"
                    || action.Kind == "markActivation")
                && (action.ActorId == turn.ActorId
                    || action.AdventurerActorId == turn.ActorId));
        }

        private static bool HasActorUsefulProgress(CombatRuntimeTurn turn)
        {
            if (turn?.Actions == null)
                return false;

            return turn.Actions.Any(action => action != null
                && (action.ActorId == turn.ActorId
                    || action.AdventurerActorId == turn.ActorId)
                && !string.Equals(action.Outcome, "CAST_NO_EFFECT", StringComparison.OrdinalIgnoreCase)
                && (action.Kind == "spell"
                    || (action.Kind == "move" && action.Steps > 0)
                    || (action.Kind == "lifeLost"
                        && action.TargetId != turn.ActorId
                        && action.Loss != 0)
                    || (action.Kind == "heal" && action.Delta != 0)
                    || (action.Kind == "shield"
                        && (action.Delta != 0 || action.Loss != 0))
                    || (action.Kind == "summon" && action.Delta > 0)
                    || (action.Kind == "points" && action.Delta != 0)
                    || action.Kind == "buff"
                    || action.Kind == "trigger"
                    || action.Kind == "mark"
                    || action.Kind == "markActivation"
                    || action.Kind == "unmark"));
        }

        private static bool HasGameplayStateProgress(CombatRuntimeTurn turn)
        {
            if (turn?.Actions == null)
                return false;

            // A cast can legitimately be followed by a rejected fallback when
            // it changed the board state (poison, shield, trap, glyph, etc.).
            // The runtime has made progress in that case, even if this turn
            // did not produce immediate life loss.
            return turn.Actions.Any(action => action != null
                && (action.ActorId == turn.ActorId
                    || action.AdventurerActorId == turn.ActorId)
                && (action.Kind == "buff"
                    || action.Kind == "mark"
                    || action.Kind == "markActivation"
                    || action.Kind == "unmark"));
        }

        private static bool HasActorDirectSpellAction(CombatRuntimeTurn turn)
        {
            if (turn?.Actions == null)
                return false;

            var legalSpellIds = new HashSet<int>();
            if (turn.DirectLegalDamageSpellId > 0)
                legalSpellIds.Add(turn.DirectLegalDamageSpellId);
            if (turn.HasDirectLegalDamageAfterMovement
                && turn.DirectLegalDamageSpellIdAfterMovement > 0)
            {
                legalSpellIds.Add(turn.DirectLegalDamageSpellIdAfterMovement);
            }

            if (legalSpellIds.Count == 0)
                return false;

            // A damage spell can legitimately apply its damage later (poison,
            // trigger, state). The cast itself proves that the opportunity was
            // used, even when no lifeLost message arrived in this turn.
            if (turn.Actions.Any(action => action != null
                && action.Kind == "spell"
                && legalSpellIds.Contains(action.SpellId)
                && (action.ActorId == turn.ActorId
                    || action.AdventurerActorId == turn.ActorId)))
            {
                return true;
            }

            // The oracle records the best legal spell, while the live fallback
            // is free to pick another legal spell from the same dominant
            // family.  Ouginak can therefore cast Cubitus when the oracle
            // selected Tibia, for example.  The decision marker proves that
            // the alternate spell was used as the direct attack, so it must
            // not be reported as a missed opportunity.
            var directDecision = (turn.Decisions ?? new List<string>())
                .Any(decision => decision != null
                    && (decision.IndexOf("dominant element damage", StringComparison.OrdinalIgnoreCase) >= 0
                        || decision.IndexOf("dominant_damage", StringComparison.OrdinalIgnoreCase) >= 0
                        || decision.IndexOf("direct damage", StringComparison.OrdinalIgnoreCase) >= 0
                        || decision.IndexOf("direct_damage", StringComparison.OrdinalIgnoreCase) >= 0
                        || decision.IndexOf("fallback_damage", StringComparison.OrdinalIgnoreCase) >= 0
                        || decision.IndexOf("damage before", StringComparison.OrdinalIgnoreCase) >= 0
                        || decision.IndexOf("damage after", StringComparison.OrdinalIgnoreCase) >= 0));
            return directDecision && turn.Actions.Any(action => action != null
                && action.Kind == "spell"
                && (action.ActorId == turn.ActorId
                    || action.AdventurerActorId == turn.ActorId));
        }

        private static bool HasEmergencyPriorityAction(CombatRuntimeTurn turn)
        {
            if (turn == null || turn.Actions == null || turn.Decisions == null)
                return false;

            var emergencyReason = turn.Decisions.Any(decision => decision != null
                && (decision.IndexOf("emergency", StringComparison.OrdinalIgnoreCase) >= 0
                    || decision.IndexOf("survival", StringComparison.OrdinalIgnoreCase) >= 0
                    || decision.IndexOf("flee_after_attack", StringComparison.OrdinalIgnoreCase) >= 0
                    || decision.IndexOf("emergency_reposition", StringComparison.OrdinalIgnoreCase) >= 0));
            if (!emergencyReason)
                return false;

            return turn.Actions.Any(action => action != null
                && (action.ActorId == turn.ActorId
                    || action.AdventurerActorId == turn.ActorId)
                && ((action.Kind == "heal" && action.Delta != 0)
                    || (action.Kind == "lifeLost"
                        && action.TargetId == turn.ActorId
                        && action.Loss < 0)
                    || (action.Kind == "shield" && (action.Delta != 0 || action.Loss != 0))
                    || (action.Kind == "move" && action.Steps > 0)));
        }

        private static bool HasStructuredSetupPayoffTurn(CombatRuntimeTurn turn)
        {
            if (turn == null || turn.Decisions == null || turn.Actions == null)
                return false;

            var decisions = turn.Decisions.Where(decision => decision != null).ToArray();
            var actions = turn.Actions.Where(action => action != null).ToArray();

            // The direct attack oracle observes the board at turn start. Some
            // classes intentionally spend that AP window on a setup that has a
            // measured immediate tactical payoff. The AI trace is the proof:
            // a proposal alone must not suppress the gate.
            var hasMeasuredPayoff = decisions.Any(decision =>
                decision.IndexOf("payoff", StringComparison.OrdinalIgnoreCase) >= 0
                || decision.IndexOf("advantage=", StringComparison.OrdinalIgnoreCase) >= 0);

            if (!hasMeasuredPayoff)
                return false;

            if (string.Equals(turn.ActorBreed, "Steamer", StringComparison.OrdinalIgnoreCase))
            {
                return actions.Any(action => action.Kind == "summon"
                    && (action.ActorId == turn.ActorId || action.AdventurerActorId == turn.ActorId));
            }

            if (string.Equals(turn.ActorBreed, "Forgelance", StringComparison.OrdinalIgnoreCase))
            {
                return actions.Any(action => action.Kind == "spell"
                    && (action.ActorId == turn.ActorId || action.AdventurerActorId == turn.ActorId)
                    && (action.SpellId == 23731 || action.SpellId == 23736 || action.SpellId == 23738 || action.SpellId == 23801));
            }

            return decisions.Any(decision =>
                decision.IndexOf("setup", StringComparison.OrdinalIgnoreCase) >= 0
                && decisions.Any(next => next.IndexOf("payoff", StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private static bool IsMechanicOnlyTurn(CombatRuntimeTurn turn)
        {
            if (turn == null || turn.Decisions == null)
                return false;

            var decisions = turn.Decisions
                .Where(decision => decision != null)
                .ToArray();
            if (string.Equals(turn.ActorBreed, "Eliotrope", StringComparison.OrdinalIgnoreCase))
            {
                // No safe portal projection is a valid Eliotrope decision: a
                // direct non-lethal cast would break the portal mechanic.
                return decisions.Any(decision => decision.IndexOf(
                    "portal_attack_unavailable",
                    StringComparison.OrdinalIgnoreCase) >= 0);
            }

            if (string.Equals(turn.ActorBreed, "Sram", StringComparison.OrdinalIgnoreCase))
            {
                // Keeping invisibility while laying traps is intentional. A
                // direct hit would reveal the Sram and is not an opportunity
                // that the tactical policy is required to take.
                return decisions.Any(decision => decision.IndexOf(
                    "keeps invisibility",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                    || decisions.Any(decision => decision.IndexOf(
                        "locked_invisible",
                        StringComparison.OrdinalIgnoreCase) >= 0)
                    || decisions.Any(decision => decision.IndexOf(
                        "phase=EXPLOIT",
                        StringComparison.OrdinalIgnoreCase) >= 0);
            }

            if (string.Equals(turn.ActorBreed, "Roublard", StringComparison.OrdinalIgnoreCase))
            {
                // Roublabot starts with one turn of cooldown. Preserving an
                // already useful wall for that single turn is intentional.
                var heldForRoublabot = decisions.Any(decision => decision.IndexOf(
                    "Roublabot wall setup held during initial summon cooldown",
                    StringComparison.OrdinalIgnoreCase) >= 0);
                var verifiedWallPreparation = decisions.Any(decision => decision.IndexOf(
                        "prepare verified bomb wall control next turn",
                        StringComparison.OrdinalIgnoreCase) >= 0)
                    && decisions.Any(decision => decision.IndexOf(
                        "verified wall-control position reached",
                        StringComparison.OrdinalIgnoreCase) >= 0)
                    && HasMovement(turn);
                return heldForRoublabot || verifiedWallPreparation;
            }

            if (string.Equals(turn.ActorBreed, "Eniripsa", StringComparison.OrdinalIgnoreCase))
            {
                // Stimulating a healthy playable ally is a real support action,
                // not an ignored attack. It is especially important on Fire
                // Eniripsa, where the same spell can also damage an enemy.
                return decisions.Any(decision => decision.IndexOf(
                    "reason=stimulate",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                    && turn.Actions != null
                    && turn.Actions.Any(action => action != null
                        && action.Kind == "spell"
                        && action.SpellId == 126
                        && (action.ActorId == turn.ActorId
                            || action.AdventurerActorId == turn.ActorId));
            }

            if (string.Equals(turn.ActorBreed, "Steamer", StringComparison.OrdinalIgnoreCase))
            {
                // The Steamer evaluator only selects Gardienne after measuring
                // a real healing gain that beats the best simple attack. Accept
                // that setup only when the runtime also proves the cast and the
                // summoned turret; a proposal trace alone is not enough.
                var verifiedGuardianDecision = decisions.Any(decision =>
                    decision.IndexOf("mechanic=SummonGuardian", StringComparison.OrdinalIgnoreCase) >= 0
                    && decision.IndexOf("advantage=", StringComparison.OrdinalIgnoreCase) >= 0
                    && decision.IndexOf(
                        "guardian has the best concrete healing payoff",
                        StringComparison.OrdinalIgnoreCase) >= 0);
                var actorActions = turn.Actions ?? new List<CombatRuntimeAction>();
                var castGuardian = actorActions.Any(action => action != null
                    && action.Kind == "spell"
                    && action.SpellId == 3213
                    && (action.ActorId == turn.ActorId
                        || action.AdventurerActorId == turn.ActorId));
                var summonedTurret = actorActions.Any(action => action != null
                    && action.Kind == "summon"
                    && action.Delta > 0
                    && (action.ActorId == turn.ActorId
                        || action.AdventurerActorId == turn.ActorId));
                return verifiedGuardianDecision && castGuardian && summonedTurret;
            }

            return false;
        }

        private static bool IsExplicitlyBlockedNoActionTurn(CombatRuntimeTurn turn)
        {
            if (turn?.Decisions == null || turn.Decisions.Count == 0)
                return false;

            var decisions = turn.Decisions
                .Where(decision => decision != null)
                .ToArray();
            var noAttack = decisions.Any(decision => decision.IndexOf(
                "no attack available",
                StringComparison.OrdinalIgnoreCase) >= 0)
                || decisions.Any(decision => decision.IndexOf(
                    "no dominant attack",
                    StringComparison.OrdinalIgnoreCase) >= 0);
            var blocked = decisions.Any(decision => decision.IndexOf(
                "hold_position no_safe_move",
                StringComparison.OrdinalIgnoreCase) >= 0)
                || decisions.Any(decision => decision.IndexOf(
                    "no_non_flee_safe_cell",
                    StringComparison.OrdinalIgnoreCase) >= 0
                    && decisions.Any(other => other.IndexOf(
                        "safe fallback skipped",
                        StringComparison.OrdinalIgnoreCase) >= 0));

            // A class controller can prove the same blocked state without
            // emitting the generic "no attack available" marker.  Keep the
            // turn out of the idle gate only when its planner also recorded
            // that no actionable plan existed and the fallback was skipped.
            var plannerBlocked = decisions.Any(decision => decision.IndexOf(
                    "no actionable plan:",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                && decisions.Any(decision => decision.IndexOf(
                    "safe fallback skipped",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                && decisions.Any(decision => decision.IndexOf(
                    "hold_position no_safe_move",
                    StringComparison.OrdinalIgnoreCase) >= 0);

            return (noAttack && blocked) || plannerBlocked;
        }

        private static bool IsPlannerProvedNoLegalActionTurn(CombatRuntimeTurn turn)
        {
            if (turn?.Decisions == null || turn.Decisions.Count == 0
                || turn.HasDirectLegalDamageAtStart)
            {
                return false;
            }

            var decisions = turn.Decisions
                .Where(decision => decision != null)
                .ToArray();
            var noPlan = decisions.Any(decision => decision.IndexOf(
                       "no actionable plan:",
                       StringComparison.OrdinalIgnoreCase) >= 0)
                && decisions.Any(decision => decision.IndexOf(
                       "replan stopped because runtime state did not progress",
                       StringComparison.OrdinalIgnoreCase) >= 0);
            var rejectedByMechanic = decisions.Any(decision => decision.IndexOf(
                       "fallback spell#",
                       StringComparison.OrdinalIgnoreCase) >= 0
                    && decision.IndexOf(
                       "special rule rejected",
                       StringComparison.OrdinalIgnoreCase) >= 0);
            var heldByTackleSafety = decisions.Any(decision => decision.IndexOf(
                "tackle risk with AP remaining",
                StringComparison.OrdinalIgnoreCase) >= 0);

            var heldBySafetyGeometry = decisions.Any(decision =>
                decision.IndexOf("reason=blocker", StringComparison.OrdinalIgnoreCase) >= 0
                || decision.IndexOf("safe fallback", StringComparison.OrdinalIgnoreCase) >= 0
                || decision.IndexOf("safe_range accepted", StringComparison.OrdinalIgnoreCase) >= 0
                || decision.IndexOf("controlled progress despite tackle risk", StringComparison.OrdinalIgnoreCase) >= 0);

            var blockedByMovement = decisions.Any(decision => decision.IndexOf(
                    "hold_position no_safe_move",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                && decisions.Any(decision => decision.IndexOf(
                    "safe fallback skipped",
                    StringComparison.OrdinalIgnoreCase) >= 0);

            return noPlan
                && (rejectedByMechanic
                    || heldByTackleSafety
                    || heldBySafetyGeometry
                    || blockedByMovement);
        }

        private static bool HasRoublardDetonation(CombatRuntimeTurn turn)
        {
            return turn?.Actions != null && turn.Actions.Any(action => action != null
                && action.Kind == "spell"
                && (action.SpellId == RoublardDetonateurSpellId
                    || action.SpellId == 2778)
                && (action.ActorId == turn.ActorId
                    || action.AdventurerActorId == turn.ActorId));
        }

        private static bool IsReplanWithoutGameplayProgress(CombatRuntimeTurn turn)
        {
            if (FindDecisionIndex(
                    turn,
                    "replan stopped because runtime state did not progress") < 0
                || HasActorDamage(turn)
                || HasActorSpellAction(turn))
            {
                return false;
            }

            // A replan can be intentionally closed when the planner proved
            // that every legal cast was rejected and movement has no safe
            // destination. That is a blocked tactical state, not a gameplay
            // deadlock; direct opportunities are checked by their own gate.
            if (IsPlannerProvedNoLegalActionTurn(turn))
                return false;

            // A route move is real progress even when the turn still has AP:
            // ranged/mechanic classes can need another turn to reach a legal
            // angle. Only a replan with no action and no declared route step is
            // a deadlock worth failing the gameplay gate.
            if (HasMovement(turn)
                && (HasDeclaredRouteProgress(turn)
                    || HasVerifiedSafetyMovementProgress(turn)))
                return false;

            // A refused move onto a portal lane is the chase deadlock in its
            // purest form: the plan knew the lane (through-portal damage was
            // proposed), the runtime refused the walk, and the turn kept every
            // AP. The trigger word is the damage plan that needed that move.
            if ((turn.Decisions ?? new List<string>()).Any(decision => decision != null
                && decision.IndexOf("advisor: damage through portal", StringComparison.OrdinalIgnoreCase) >= 0)
                && (turn.Decisions ?? new List<string>()).Any(decision => decision != null
                    && decision.IndexOf("planned movement was refused", StringComparison.OrdinalIgnoreCase) >= 0))
                return false;

            var stateUnchanged = turn.Start != null
                && turn.End != null
                && turn.Start.CellId == turn.End.CellId
                && turn.Start.Ap == turn.End.Ap
                && turn.Start.Mp == turn.End.Mp;
            return stateUnchanged || (turn.End != null && turn.End.Ap > 0);
        }

        private static bool IsRepeatedNoAttackProgressTurn(CombatRuntimeTurn turn)
        {
            if (turn == null
                || turn.End == null
                || turn.End.Ap < 3
                || turn.HasDirectLegalDamageAtStart
                || HasActorDamage(turn)
                || HasActorSpellAction(turn)
                || IsMechanicOnlyTurn(turn)
                || IsExplicitlyBlockedNoActionTurn(turn)
                || IsPlannerProvedNoLegalActionTurn(turn)
                || HasDeclaredRouteProgress(turn))
            {
                return false;
            }

            // A real safety retreat is meaningful progress even when it did
            // not attack. Do not turn tackle/LOS/survival choices into false
            // positives; the gate targets turns that simply burn AP.
            var safetyProgress = HasVerifiedSafetyMovementProgress(turn)
                || (turn.Decisions ?? new List<string>())
                .Any(decision => decision != null
                    && (decision.IndexOf("emergency_reposition", StringComparison.OrdinalIgnoreCase) >= 0
                        || decision.IndexOf("flee_after_attack", StringComparison.OrdinalIgnoreCase) >= 0
                        || decision.IndexOf("tackle risk", StringComparison.OrdinalIgnoreCase) >= 0));
            if (safetyProgress)
                return false;

            var noPlan = CountDecisionMarker(turn, "no actionable plan") > 0
                || CountDecisionMarker(turn, "no attack available") > 0;
            var noProgress = CountDecisionMarker(turn, "replan stopped because runtime state did not progress") > 0
                || CountDecisionMarker(turn, "unused_ap_accepted") > 0;
            return noPlan && noProgress;
        }

        private static bool IsRoublardBombNetworkBlock(CombatRuntimeTurn turn)
        {
            return CountDecisionMarker(turn, "bomb limit reached") > 0
                || CountDecisionMarker(turn, "bomb switch risks activating owned bomb network") > 0;
        }

        private static IEnumerable<CombatRuntimeViolation> FindExtremeScenarioViolations(
            CombatRuntimeRun run)
        {
            if (CombatRuntimeEdgeScenario.IsGravity(run.Scenario)
                && !run.ScenarioGravityApplied)
            {
                yield return run.Violation(
                    "EDGE_GRAVITY_SETUP_FAILED",
                    "The gravity state was not present on the analyzed adventurer.",
                    new { run.ScenarioGravityApplied });
            }

            if (CombatRuntimeEdgeScenario.IsSelfInvisible(run.Scenario)
                && !run.ScenarioSelfInvisibleApplied)
            {
                yield return run.Violation(
                    "EDGE_INVISIBILITY_SETUP_FAILED",
                    "The analyzed adventurer did not start invisible.",
                    new { run.ScenarioSelfInvisibleApplied });
            }

            if (CombatRuntimeEdgeScenario.IsCarried(run.Scenario)
                && !run.ScenarioCarriedApplied)
            {
                yield return run.Violation(
                    "EDGE_CARRIED_SETUP_FAILED",
                    "The analyzed adventurer did not start the fight carried.",
                    new { run.ScenarioCarriedApplied, run.ScenarioCarrierActorId });
            }

            if (CombatRuntimeEdgeScenario.IsHeavyDebuff(run.Scenario)
                && (run.ScenarioDebuffedAp != 6
                    || run.ScenarioDebuffedMp != 2
                    || run.ScenarioDebuffedRange != -6))
            {
                yield return run.Violation(
                    "EDGE_HEAVY_DEBUFF_SETUP_FAILED",
                    "The requested AP, MP and range debuffs were not applied.",
                    new
                    {
                        ap = run.ScenarioDebuffedAp,
                        mp = run.ScenarioDebuffedMp,
                        range = run.ScenarioDebuffedRange
                    });
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindUnfinishedReengagementViolations(
            CombatRuntimeRun run)
        {
            var policy = AdventurerBreedPolicyRegistry.Instance.Resolve(run.Breed)?.MovementPolicy;
            if (policy == null)
                yield break;

            foreach (var turn in run.Turns.Where(turn => turn != null
                && turn.ActorId == -1
                && turn.Start != null
                && turn.End != null
                && turn.Start.Mp > turn.End.Mp
                && turn.End.Mp > 0))
            {
                var decisionTrace = string.Join("\n", turn.Decisions ?? new List<string>());
                var reengageIndex = decisionTrace.LastIndexOf(
                    "reason=reengage",
                    StringComparison.OrdinalIgnoreCase);
                // A route can leave one MP after a safe approach and still
                // spend AP on a real setup/action during the same turn.  That
                // is progress, not an unexplained idle reengagement.  The
                // old check read the first distance line and flagged these
                // valid turns even when the follow-up cast was visible.
                if (reengageIndex >= 0
                    && decisionTrace.IndexOf(
                        " cast ",
                        reengageIndex,
                        StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                if (!IsUnfinishedReengagement(
                        decisionTrace,
                        turn.End.Mp,
                        ReadPreferredMaxDistance(
                            decisionTrace,
                            policy.PreferredMaxDistance)))
                {
                    continue;
                }

                yield return run.Violation(
                    "ADVENTURER_REENGAGE_WITH_UNUSED_MP",
                    "Adventurer stopped an approach outside its preferred range while movement points remained.",
                    new
                    {
                        turn = turn.TimelineTurn,
                        remainingMp = turn.End.Mp,
                        preferredMaxDistance = policy.PreferredMaxDistance,
                        decision = decisionTrace
                    });
            }
        }

        private static int ReadPreferredMaxDistance(string decision, int fallback)
        {
            const string prefix = "preferred_max_distance=";
            if (string.IsNullOrWhiteSpace(decision))
                return fallback;

            var start = decision.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
                return fallback;

            start += prefix.Length;
            var end = start;
            while (end < decision.Length && char.IsDigit(decision[end]))
                end++;

            int parsed;
            return end > start && int.TryParse(decision.Substring(start, end - start), out parsed)
                ? parsed
                : fallback;
        }

        internal static bool IsUnfinishedReengagement(
            string decision,
            int remainingMp,
            int preferredMaxDistance)
        {
            const string distancePrefix = "nearest_enemy_distance=";
            if (string.IsNullOrWhiteSpace(decision)
                || remainingMp <= 0
                || preferredMaxDistance < 0
                || decision.IndexOf("reengage_partial_best", StringComparison.OrdinalIgnoreCase) >= 0
                || decision.IndexOf("reason=reengage", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }

            var distanceIndex = decision.IndexOf(distancePrefix, StringComparison.OrdinalIgnoreCase);
            if (distanceIndex < 0)
                return false;

            distanceIndex += distancePrefix.Length;
            var endIndex = distanceIndex;
            while (endIndex < decision.Length && char.IsDigit(decision[endIndex]))
                endIndex++;

            int distance;
            return endIndex > distanceIndex
                && int.TryParse(decision.Substring(distanceIndex, endIndex - distanceIndex), out distance)
                && distance > preferredMaxDistance;
        }

        private static IEnumerable<CombatRuntimeViolation> FindOsamodasViolations(
            CombatRuntimeRun run)
        {
            if (CombatRuntimeScenario.IsOsamodasInformoTransform(run.Scenario))
            {
                foreach (var violation in FindOsamodasInformoTransformViolations(run))
                    yield return violation;
            }

            var summonSpellIds = new[] { 13998, 14006, 14007, 14008, 14009, 14010 };
            var actions = run.Actions ?? new List<CombatRuntimeAction>();
            var summonCasts = actions
                .Where(action => action != null
                    && action.Kind == "spell"
                    && action.ActorId == -1
                    && summonSpellIds.Contains(action.SpellId))
                .ToList();

            if (summonCasts.Count == 0)
            {
                yield return run.Violation(
                    "OSAMODAS_SUMMON_NOT_CAST",
                    "Osamodas did not cast a current 2.73 summon spell in the dedicated summon-cycle scenario",
                    new { expected = summonSpellIds });
                yield break;
            }

            var firstSummonIndex = actions.IndexOf(summonCasts[0]);
            var summonMessages = actions
                .Skip(Math.Max(0, firstSummonIndex + 1))
                .Where(action => action != null
                    && action.Kind == "summon"
                    && action.ActorId == -1
                    && action.Delta > 0)
                .ToList();

            if (summonMessages.Count == 0)
            {
                yield return run.Violation(
                    "OSAMODAS_SUMMON_ENTITY_NOT_OBSERVED",
                    "Osamodas cast a current summon spell but no summon entity was observed",
                    new
                    {
                        spellId = summonCasts[0].SpellId,
                        turn = summonCasts[0].AdventurerTurn,
                        cellId = summonCasts[0].CellId
                    });
                yield break;
            }

            var usefulFollowUp = actions
                .Skip(Math.Max(0, firstSummonIndex + 1))
                .Any(action => IsAdventurerDamage(action)
                    || (action != null
                        && action.ActorId == -1
                        && ((action.Kind == "spell"
                                && !summonSpellIds.Contains(action.SpellId)
                                && action.HasObservedUsefulEffect)
                            || action.Kind == "heal"
                            || action.Kind == "buff"
                            || action.Kind == "shield")));
            if (!usefulFollowUp)
            {
                yield return run.Violation(
                    "OSAMODAS_SUMMON_WITHOUT_USEFUL_FOLLOWUP",
                    "Osamodas established a summon but did not follow it with useful damage or support",
                    new
                    {
                        summonSpellId = summonCasts[0].SpellId,
                        casts = actions
                            .Where(action => action != null && action.Kind == "spell" && action.ActorId == -1)
                            .Select(action => action.SpellId)
                            .ToArray()
                    });
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindOsamodasInformoTransformViolations(
            CombatRuntimeRun run)
        {
            var actions = (run.Actions ?? new List<CombatRuntimeAction>())
                .Where(action => action != null)
                .ToList();
            var informoSummon = actions.FirstOrDefault(action => action.Kind == "summon"
                && action.ActorId == -1
                && action.Delta > 0
                && (action.SummonMonsterIds ?? new int[0]).Contains(5813));
            if (informoSummon == null)
            {
                yield return run.Violation(
                    "OSAMODAS_INFORMO_NOT_OBSERVED",
                    "The recovery fixture did not produce the Informo placeholder",
                    new { expectedMonsterId = 5813 });
                yield break;
            }

            var informoActorIds = new HashSet<double>();
            var monsterIds = informoSummon.SummonMonsterIds ?? new int[0];
            var actorIds = informoSummon.SummonActorIds ?? new double[0];
            for (var index = 0; index < monsterIds.Length && index < actorIds.Length; index++)
            {
                if (monsterIds[index] == 5813)
                    informoActorIds.Add(actorIds[index]);
            }

            var ascendantSpellIds = new[] { 14159, 14160, 14161, 14162 };
            var ascendant = actions.FirstOrDefault(action => action.Kind == "spell"
                && informoActorIds.Contains(action.ActorId)
                && ascendantSpellIds.Contains(action.SpellId));
            if (ascendant == null)
            {
                yield return run.Violation(
                    "OSAMODAS_INFORMO_ASCENDANT_NOT_CAST",
                    "Informo was summoned but did not play its family Ascendant spell",
                    new
                    {
                        informoActorIds = informoActorIds.ToArray(),
                        expectedSpellIds = ascendantSpellIds
                    });
                yield break;
            }

            var ascendantIndex = actions.IndexOf(ascendant);
            var ascendantResolution = actions
                .Skip(ascendantIndex + 1)
                .FirstOrDefault(action => action.Kind == "spell"
                    && action.SpellId == 14235
                    && (informoActorIds.Contains(action.ActorId)
                        || informoActorIds.Contains(action.TargetId)));
            if (ascendantResolution == null)
            {
                yield return run.Violation(
                    "OSAMODAS_INFORMO_ASCENDANT_NOT_RESOLVED",
                    "Informo played the family Ascendant but did not execute its transformation spell",
                    new
                    {
                        informoActorIds = informoActorIds.ToArray(),
                        ascendantSpellId = ascendant.SpellId
                    });
                yield break;
            }

            var resolutionIndex = actions.IndexOf(ascendantResolution);
            var realSummon = actions
                .Skip(resolutionIndex + 1)
                .FirstOrDefault(action => action.Kind == "summon"
                    && action.ActorId == -1
                    && action.Delta > 0
                    && (action.SummonMonsterIds ?? new int[0])
                        .Any(monsterId => monsterId >= 5789 && monsterId <= 5800));
            if (realSummon == null)
            {
                yield return run.Violation(
                    "OSAMODAS_INFORMO_TRANSFORM_NOT_REINVOKED",
                    "Informo executed Ascendant but no real family summon followed",
                    new
                    {
                        ascendantSpellId = ascendant.SpellId,
                        resolutionSpellId = ascendantResolution.SpellId,
                        expectedMonsterIds = Enumerable.Range(5789, 12).ToArray()
                    });
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindDuplicateSummonCellViolations(
            CombatRuntimeRun run)
        {
            var actions = run.Actions ?? new List<CombatRuntimeAction>();
            var duplicateCells = actions
                .Select((action, actionIndex) => new { action, actionIndex })
                .Where(entry => entry.action != null
                    && entry.action.Kind == "summon"
                    && entry.action.ActorId < 0
                    && entry.action.AdventurerTurn > 0
                    && entry.action.SummonCellIds != null)
                .SelectMany(entry => entry.action.SummonCellIds
                    .Select((cellId, index) => new
                    {
                        entry.action.ActorId,
                        entry.action.AdventurerTurn,
                        CellId = cellId,
                        EventKey = entry.action.ActionId + ":" + index,
                        entry.action.Display,
                        ActionIndex = entry.actionIndex,
                        SummonActorId = entry.action.SummonActorIds != null
                            && index < entry.action.SummonActorIds.Length
                            ? entry.action.SummonActorIds[index]
                            : 0d
                    })
                    .Where(summonEntry => summonEntry.CellId >= 0))
                .GroupBy(entry => new { entry.ActorId, entry.AdventurerTurn, entry.CellId })
                .Where(group => group.Select(entry => entry.EventKey).Distinct().Count() > 1)
                .ToList();

            foreach (var group in duplicateCells)
            {
                var summonEvents = group
                    .GroupBy(entry => entry.EventKey)
                    .Select(entries => entries.First())
                    .OrderBy(entry => entry.ActionIndex)
                    .ToList();
                var conflictingEventKeys = new HashSet<string>();
                for (var index = 0; index < summonEvents.Count; index++)
                {
                    var current = summonEvents[index];
                    var previous = summonEvents
                        .Take(index)
                        .FirstOrDefault(entry => !SummonActorVacatedCellBeforeReuse(
                            actions,
                            entry.ActionIndex,
                            entry.SummonActorId,
                            group.Key.CellId,
                            current.ActionIndex));
                    if (previous == null)
                        continue;

                    conflictingEventKeys.Add(previous.EventKey);
                    conflictingEventKeys.Add(current.EventKey);
                }

                if (conflictingEventKeys.Count == 0)
                    continue;

                var isForgelanceLanceRecallLifecycle = run.Breed == PlayableBreedEnum.Forgelance
                    && group.Key.ActorId == -1
                    && group.Count() == 2
                    && actions.Any(action => action != null
                        && action.ActorId == -1
                        && action.AdventurerTurn == group.Key.AdventurerTurn
                        && action.Kind == "spell"
                        && action.SpellId == 23319)
                    && actions.Any(action => action != null
                        && action.ActorId == -1
                        && action.AdventurerTurn == group.Key.AdventurerTurn
                        && action.Kind == "spell"
                        && (action.SpellId == 23392 || action.SpellId == 23432));
                if (isForgelanceLanceRecallLifecycle)
                    continue;

                yield return run.Violation(
                    "SUMMON_DUPLICATE_CELL",
                    "The same adventurer summon cell was used more than once in one turn",
                    new
                    {
                        actorId = group.Key.ActorId,
                        turn = group.Key.AdventurerTurn,
                        cellId = group.Key.CellId,
                        occurrences = conflictingEventKeys.Count,
                        messages = group
                            .GroupBy(entry => entry.EventKey)
                            .Where(entries => conflictingEventKeys.Contains(entries.Key))
                            .Select(entries => entries.First().Display)
                            .ToArray()
                    });
            }
        }

        private static bool SummonActorVacatedCellBeforeReuse(
            IList<CombatRuntimeAction> actions,
            int summonActionIndex,
            double summonActorId,
            int summonCellId,
            int nextSummonActionIndex)
        {
            if (actions == null
                || summonActorId == 0d
                || summonActionIndex < 0
                || nextSummonActionIndex <= summonActionIndex)
            {
                return false;
            }

            var currentCellId = summonCellId;
            for (var index = summonActionIndex + 1; index < nextSummonActionIndex; index++)
            {
                var action = actions[index];
                if (action == null
                    || action.Kind != "move"
                    || action.ActorId != summonActorId
                    || action.Steps <= 0
                    || action.EndCellId < 0)
                {
                    continue;
                }

                currentCellId = action.EndCellId;
            }

            return currentCellId != summonCellId;
        }

        private static IEnumerable<CombatRuntimeViolation> FindZobalViolations(
            CombatRuntimeRun run)
        {
            if (CombatRuntimeScenario.IsZobalGrimaceTriggerProof(run.Scenario))
                yield break;

            var adventurerSpells = run.Actions
                .Where(action => action != null
                    && action.Kind == "spell"
                    && action.ActorId == -1)
                .ToList();
            var damage = run.Actions.Where(IsAdventurerDamage).ToList();
            var masks = new[] { 13386, 13409, 13387, 13406, 13388, 13414 };

            if (damage.Count == 0)
            {
                yield return run.Violation(
                    "ZOBAL_NO_DAMAGE",
                    "Zobal finished the runtime proof without dealing damage",
                    new { spells = adventurerSpells.Select(action => action.SpellId).ToArray() });
            }

            var maskCasts = adventurerSpells.Where(action => masks.Contains(action.SpellId)).ToList();
            if (damage.Count == 0
                && maskCasts.Select(action => action.SpellId).Distinct().Count() > 1
                && !HasZobalSupportProgress(run, masks))
            {
                yield return run.Violation(
                    "ZOBAL_MASK_CHURN_WITHOUT_ATTACK",
                    "Zobal changed masks repeatedly without a legal dominant attack",
                    new { masks = maskCasts.Select(action => action.SpellId).ToArray() });
            }

            var turns = run.Actions
                .Where(action => action != null
                    && action.Kind == "turnStart"
                    && action.ActorId == -1
                    && action.AdventurerTurn > 0)
                .Select(action => action.AdventurerTurn)
                .Distinct()
                .ToArray();
            var lastTurn = turns.DefaultIfEmpty(0).Max();
            var idleTurns = turns
                .Where(turn => turn < lastTurn
                    && !run.Actions.Any(action => action != null
                        && action.ActorId == -1
                        && action.AdventurerTurn == turn
                        && (action.Kind == "spell"
                            || action.Kind == "move"
                            || action.Kind == "lifeLost")))
                .ToArray();
            if (idleTurns.Length > 0)
            {
                yield return run.Violation(
                    "ZOBAL_IDLE_TURN",
                    "Zobal had a non-final turn without a useful action",
                    new { idleTurns });
            }
        }

        private static bool HasZobalSupportProgress(
            CombatRuntimeRun run,
            IReadOnlyCollection<int> maskSpellIds)
        {
            if (run?.Actions == null)
                return false;

            foreach (var action in run.Actions)
            {
                if (action == null || action.ActorId != -1)
                    continue;

                if (action.Kind == "spell"
                    && !maskSpellIds.Contains(action.SpellId)
                    && action.HasObservedUsefulEffect)
                {
                    return true;
                }

                if (action.Kind == "summon"
                    && action.SummonCellIds != null
                    && action.SummonCellIds.Any(cellId => cellId >= 0))
                {
                    return true;
                }

                if (action.Kind == "buff"
                    && !maskSpellIds.Contains(action.SpellId)
                    && (action.Loss > 0 || action.EffectUid > 0))
                {
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<CombatRuntimeViolation> FindSramViolations(
            CombatRuntimeRun run)
        {
            var trapCasts = run.Actions
                .Where(action => action != null
                    && action.Kind == "mark"
                    && action.ActorId == -1)
                .ToArray();
            var selfDamage = run.Actions
                .Select((action, index) => new { action, index })
                .Where(entry => entry.action != null
                    && entry.action.Kind == "lifeLost"
                    && entry.action.ActorId == -1
                    && entry.action.TargetId == -1
                    && entry.action.Loss > 0
                    && run.Actions
                        .Take(entry.index)
                        .Reverse()
                        .Take(20)
                        .Any(previous => previous != null
                            && previous.Kind == "message"
                            && string.Equals(
                                previous.MessageType,
                                "GameActionFightTriggerGlyphTrapMessage",
                                StringComparison.OrdinalIgnoreCase))
                    && run.Actions
                        .Take(entry.index)
                        .Reverse()
                        .Take(12)
                        .Any(previous => previous != null
                            && previous.Kind == "spell"
                            && previous.ActorId == -1
                            && previous.SpellId == 9846))
                .Select(entry => entry.action)
                .ToArray();

            if (trapCasts.Length > 0 && selfDamage.Length > 0)
            {
                yield return run.Violation(
                    "SRAM_SELF_DAMAGE_FROM_OWN_TRAP",
                    "Sram lost life after placing an own trap",
                    new
                    {
                        trapCount = trapCasts.Length,
                        losses = selfDamage.Select(action => action.Loss).ToArray()
                    });
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindXelorViolations(
            CombatRuntimeRun run)
        {
            var sharedPolicyActorIds = run.PolicyEvents
                .Where(policyEvent => policyEvent != null && policyEvent.SharedMovementPolicy)
                .Select(policyEvent => policyEvent.ActorId)
                .ToArray();
            var hasSharedPolicyMove = run.Actions.Any(action =>
                IsAdventurerMove(action)
                && sharedPolicyActorIds.Contains(action.ActorId));
            if (CombatRuntimeScenario.IsXelorMovement(run.Scenario)
                && !hasSharedPolicyMove)
            {
                yield return run.Violation(
                    "XELOR_SHARED_MOVEMENT_POLICY_NOT_USED",
                    "Xelor moved without a structured shared-movement-policy event",
                    new
                    {
                        policyEvents = run.PolicyEvents.ToArray(),
                        moves = run.Actions.Where(IsAdventurerMove).ToArray()
                    });
            }

            if (CombatRuntimeScenario.IsXelorMovement(run.Scenario)
                && !run.Actions.Any(IsAdventurerMove))
            {
                yield return run.Violation(
                    "XELOR_OUT_OF_RANGE_NO_MOVEMENT",
                    "Xelor did not use the shared movement policy from an out-of-range position",
                    new { finalCell = run.FinalAdventurerCellId });
            }

            var forbiddenSetupSpells = new[] { 89, 9896 };
            var forbidden = run.Actions
                .Where(action => action != null
                    && action.Kind == "spell"
                    && action.ActorId == -1
                    && forbiddenSetupSpells.Contains(action.SpellId))
                .ToArray();
            if (forbidden.Length > 0)
            {
                yield return run.Violation(
                    "XELOR_TELEFRAG_SETUP_AUTOMATION",
                    "Xelor used an unsafe automatic displacement spell",
                    new { spells = forbidden.Select(action => action.SpellId).ToArray() });
            }

            var actions = run.Actions.ToList();
            var incompleteTelefragAttempts = actions
                .Select((action, index) => new { action, index })
                .Where(entry => IsXelorTelefragSetup(entry.action)
                    && !HasTerminalXelorTelefragOutcome(run, actions, entry.index)
                    && !IsXelorTurnBoundarySetup(run, entry.action)
                    && !IsDeferredXelorAnchorPreparation(run, actions, entry.index)
                    && !HasEarlierCompleteXelorTelefragChainThisTurn(actions, entry.index)
                    && !HasCompleteXelorTelefragChain(actions, entry.index))
                .ToArray();
            if (incompleteTelefragAttempts.Length > 0)
            {
                yield return run.Violation(
                    "XELOR_INCOMPLETE_TELEFRAG_ATTEMPT",
                    "Xelor started a structured Telefrag setup without completing the displacement, AP reward and payoff",
                    new
                    {
                        attempts = incompleteTelefragAttempts.Select(entry => new
                        {
                            entry.index,
                            entry.action.SpellId,
                            entry.action.AdventurerTurn
                        }).ToArray()
                    });
            }

            var fixtureChains = actions
                .Select((action, index) => new { action, index })
                .Where(entry => entry.action != null
                    && entry.action.Kind == "spell"
                    && entry.action.ActorId == -1
                    && entry.action.SpellId == 13287
                    && !HasTerminalXelorTelefragOutcome(run, actions, entry.index)
                    && HasCompleteXelorTelefragChain(actions, entry.index, 0, 13252))
                .ToArray();
            var xelorFixtureScenario = CombatRuntimeScenario.IsXelorTelefragChain(run.Scenario)
                && run.ScenarioXelorTelefragFixtureValid;
            var proofRound = Math.Max(1, run.ScenarioXelorProofRound);
            var prematureFixtureChains = fixtureChains
                .Where(entry => entry.action.AdventurerTurn < proofRound)
                .ToArray();
            if (xelorFixtureScenario && prematureFixtureChains.Length > 0)
            {
                yield return run.Violation(
                    "XELOR_TELEFRAG_CHAIN_BEFORE_PROOF_ROUND",
                    "The Xelor Telefrag chain was reported before every real spell was available",
                    new
                    {
                        proofRound,
                        observedTurns = prematureFixtureChains
                            .Select(entry => entry.action.AdventurerTurn)
                            .Distinct()
                            .OrderBy(turn => turn)
                            .ToArray()
                    });
            }

            var hasFixtureChain = fixtureChains
                .Any(entry => entry.action.AdventurerTurn >= proofRound);
            if (xelorFixtureScenario
                && run.ScenarioXelorTelefragFixtureValid
                && !hasFixtureChain
                && prematureFixtureChains.Length == 0)
            {
                yield return run.Violation(
                    "XELOR_TELEFRAG_CHAIN_NOT_COMPLETED",
                    "The validated Xelor fixture did not produce Complice, Frappe, AP reward and a recorded Telefrag payoff in one turn",
                    new
                    {
                        sourceCell = run.ScenarioXelorSourceCellId,
                        anchorCell = run.ScenarioXelorAnchorCellId,
                        targetCell = run.ScenarioXelorTargetCellId,
                        sequenceValue = run.ScenarioXelorSequenceValue,
                        simpleTurnValue = run.ScenarioXelorSimpleTurnValue,
                        proofRound
                    });
            }

            if (!run.Actions.Any(IsAdventurerDamage))
            {
                yield return run.Violation(
                    "XELOR_NO_DAMAGE",
                    "Xelor did not deal any damage during the runtime proof",
                    new { level = run.Level, element = run.Element.ToString() });
            }

            var turnStarts = run.Actions
                .Where(action => action != null
                    && action.Kind == "turnStart"
                    && action.ActorId == -1
                    && action.AdventurerTurn > 0)
                .Select(action => action.AdventurerTurn)
                .Distinct()
                .ToArray();
            var lastTurn = turnStarts.DefaultIfEmpty(0).Max();
            var idleTurns = turnStarts
                .Where(turn => turn < lastTurn
                    && !run.Actions.Any(action => action != null
                        && action.ActorId == -1
                        && action.AdventurerTurn == turn
                        && (action.Kind == "move"
                            || action.Kind == "spell"
                            || action.Kind == "lifeLost")))
                .ToArray();
            if (idleTurns.Length > 0)
            {
                yield return run.Violation(
                    "XELOR_IDLE_TURN_WITHOUT_ACTION",
                    "Xelor passed a non-final turn without damage, control, movement or defensive action",
                    new { idleTurns });
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindPandawaTeamCarryViolations(
            CombatRuntimeRun run)
        {
            var actions = (run?.Actions ?? new List<CombatRuntimeAction>())
                .Where(action => action != null)
                .ToList();
            var foundCompleteSequence = false;
            var foundMultiTargetGain = false;

            for (var carryIndex = 0; carryIndex < actions.Count; carryIndex++)
            {
                var carry = actions[carryIndex];
                if (!IsCurrentPandawaCarrySpell(carry) || carry.TargetId == 0d)
                    continue;

                var throwIndex = actions.FindIndex(
                    carryIndex + 1,
                    action => IsSamePandawaTurn(carry, action)
                        && IsPandawaSpell(action, carry.SpellId)
                        && action.TargetId == 0d);
                if (throwIndex < 0)
                    continue;

                var followUpIndex = actions.FindIndex(
                    throwIndex + 1,
                    action => IsSamePandawaTurn(carry, action)
                        && IsPandawaSpell(action, 12797));
                if (followUpIndex < 0)
                    continue;

                foundCompleteSequence = true;
                var damagedTargets = new HashSet<double>();
                var learnedRootSpells = new HashSet<int>(
                    (run.SpellCoverageActors ?? new List<CombatRuntimeSpellCoverageActor>())
                        .Where(actor => actor != null && actor.ActorId == carry.ActorId)
                        .SelectMany(actor => actor.LearnedSpells ?? new List<CombatRuntimeLearnedSpell>())
                        .Where(spell => spell != null)
                        .Select(spell => spell.SpellId));
                for (var index = followUpIndex + 1; index < actions.Count; index++)
                {
                    var action = actions[index];
                    // Recorder-level messages emitted by the cast itself are
                    // intentionally unattributed (actor/turn = 0).  They must
                    // not terminate attribution of Pandatak's payload.  Stop
                    // only when another adventurer turn is explicitly tagged.
                    if (action.AdventurerTurn > 0
                        && action.AdventurerTurn != carry.AdventurerTurn)
                        break;
                    if (string.Equals(action.Kind, "spell", StringComparison.OrdinalIgnoreCase)
                        && action.ActorId == carry.ActorId)
                    {
                        // Pandatak executes technical payload subspells before
                        // the actual life-loss messages.  They are not a new AI
                        // decision/cast root, so only stop when the next learned
                        // Pandawa spell begins.  This keeps the oracle strict on
                        // the real 12810 -> 12810 -> 12797 sequence while
                        // attributing its triggered payload correctly.
                        if (learnedRootSpells.Contains(action.SpellId))
                            break;

                        continue;
                    }
                    if (string.Equals(action.Kind, "lifeLost", StringComparison.OrdinalIgnoreCase)
                        && action.ActorId == carry.ActorId
                        && action.AdventurerTurn == carry.AdventurerTurn
                        && action.TargetId != carry.ActorId
                        && action.TargetId != 0d
                        && action.Loss > 0)
                    {
                        damagedTargets.Add(action.TargetId);
                    }
                }

                if (damagedTargets.Count >= 2)
                {
                    foundMultiTargetGain = true;
                    break;
                }
            }

            if (!foundCompleteSequence)
            {
                yield return run.Violation(
                    "PANDAWA_TEAM_CARRY_NOT_COMPLETED",
                    "Pandawa team-carry scenario did not prove carry, throw and Pandatak in the same turn.",
                    new { sequence = "12787/12810 actor -> same spell cell -> 12797" });
            }
            else if (!foundMultiTargetGain)
            {
                yield return run.Violation(
                    "PANDAWA_TEAM_CARRY_NO_MULTI_TARGET_GAIN",
                    "Pandawa completed the carry sequence but Pandatak did not damage two enemies.",
                    new { requiredTargets = 2 });
            }
        }

        private static bool IsCurrentPandawaCarrySpell(CombatRuntimeAction action)
        {
            return IsPandawaSpell(action, 12787) || IsPandawaSpell(action, 12810);
        }

        private static bool IsPandawaSpell(CombatRuntimeAction action, int spellId)
        {
            return action != null
                && string.Equals(action.Kind, "spell", StringComparison.OrdinalIgnoreCase)
                && action.SpellId == spellId;
        }

        private static bool IsSamePandawaTurn(
            CombatRuntimeAction first,
            CombatRuntimeAction second)
        {
            return first != null
                && second != null
                && first.ActorId == second.ActorId
                && first.AdventurerTurn == second.AdventurerTurn;
        }

        private static bool IsXelorTelefragSetup(CombatRuntimeAction action)
        {
            return action != null
                && action.Kind == "spell"
                && action.ActorId == -1
                && (action.SpellId == 13287 || action.SpellId == 13258);
        }

        private static bool HasTerminalXelorTelefragOutcome(
            CombatRuntimeRun run,
            IReadOnlyList<CombatRuntimeAction> actions,
            int setupIndex)
        {
            if (run == null
                || actions == null
                || setupIndex < 0
                || setupIndex >= actions.Count)
            {
                return false;
            }

            var setup = actions[setupIndex];
            if (setup == null || setup.AdventurerTurn <= 0)
                return false;

            var targetedEnemies = new HashSet<double>();
            var deaths = new List<CombatRuntimeAction>();
            for (var index = setupIndex + 1; index < actions.Count; index++)
            {
                var action = actions[index];
                if (action == null || action.AdventurerTurn != setup.AdventurerTurn)
                    continue;

                if (action.Kind == "spell"
                    && action.ActorId == setup.ActorId
                    && action.TargetId < 0)
                {
                    targetedEnemies.Add(action.TargetId);
                }

                if (action.Kind == "lifeLost"
                    && action.ActorId == setup.ActorId
                    && action.TargetId < 0
                    && action.Loss > 0)
                {
                    deaths.Add(action);
                }
            }

            // A Telefrag setup that finishes by killing its only remaining
            // target is terminal: there is no living target on which a
            // Telefrag consumer could execute.  The old oracle required a
            // synthetic consumer after the lethal result and reported valid
            // Xelor turns as incomplete.
            return deaths.Any(death =>
                (targetedEnemies.Count == 0 || targetedEnemies.Contains(death.TargetId))
                && IsFinalEnemyDead(run, death.TargetId));
        }

        private static bool IsXelorTurnBoundarySetup(
            CombatRuntimeRun run,
            CombatRuntimeAction setup)
        {
            if (run == null
                || setup == null
                || !run.TurnCapReached
                || !string.Equals(run.StopReason, "turn-cap", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // A bounded runtime campaign can end immediately after the last
            // observed Xelor turn. A Cadran/Complice cast there is a valid
            // next-turn preparation, but no consumer turn exists inside this
            // campaign to complete the chain. Keep the incomplete-chain
            // oracle strict for every earlier Xelor turn.
            var lastObservedXelorTurn = (run.Turns ?? new List<CombatRuntimeTurn>())
                .Where(turn => turn != null
                    && turn.Analyzed
                    && turn.ActorId == setup.ActorId)
                .Select(turn => turn.Turn)
                .DefaultIfEmpty(0)
                .Max();
            return lastObservedXelorTurn > 0
                && setup.AdventurerTurn >= lastObservedXelorTurn;
        }

        private static bool IsDeferredXelorAnchorPreparation(
            CombatRuntimeRun run,
            IReadOnlyList<CombatRuntimeAction> actions,
            int setupIndex)
        {
            if (run == null
                || actions == null
                || setupIndex < 0
                || setupIndex >= actions.Count)
            {
                return false;
            }

            var setup = actions[setupIndex];
            if (setup == null
                || (setup.SpellId != 13258
                    && setup.SpellId != XelorTelefragTacticalRules.CompliceSpellId)
                || setup.ActorId != -1
                || setup.AdventurerTurn <= 0)
            {
                return false;
            }

            // Cadran and Complice are the two persistent telefrag anchors: the
            // Cadran is placed so the next Xelor turn pivots around it, and the
            // Complice clone IS the pivot (the advisor reuses FindOwnedComplice
            // and plans pivot ?? ownedComplice, and the oracle already accepts
            // the Complice+Frappe+consumer chain). Summoning one of them without
            // a same-turn generator is a deliberate next-turn preparation, not a
            // failed same-turn attempt; a same-turn generator stays strict.
            var generatorSpellIds = new HashSet<int>(
                XelorTelefragTacticalRules.GetGeneratorCatalog()
                    .Select(generator => generator.SpellId));
            var sameTurnGeneratorFollows = actions
                .Skip(setupIndex + 1)
                .Any(action => action != null
                    && action.ActorId == setup.ActorId
                    && action.AdventurerTurn == setup.AdventurerTurn
                    && action.Kind == "spell"
                    && generatorSpellIds.Contains(action.SpellId));
            if (sameTurnGeneratorFollows)
                return false;

            return (run.Turns ?? new List<CombatRuntimeTurn>())
                .Any(turn => turn != null
                    && turn.ActorId == setup.ActorId
                    && turn.Analyzed
                    && turn.Turn > setup.AdventurerTurn);
        }

        private static bool IsFinalEnemyDead(CombatRuntimeRun run, double actorId)
        {
            var finalActor = run.FinalEnemyActors
                .FirstOrDefault(actor => actor != null && actor.ActorId == actorId);
            if (finalActor != null)
                return !finalActor.Alive;

            var finalTarget = run.Turns
                .Where(turn => turn != null && turn.End != null)
                .OrderBy(turn => turn.TimelineTurn)
                .SelectMany(turn => turn.End.Targets ?? new List<CombatRuntimeTargetState>())
                .Where(target => target != null && target.Id == actorId)
                .LastOrDefault();
            return finalTarget != null && !finalTarget.Alive;
        }

        private static bool HasCompleteXelorTelefragChain(
            IReadOnlyList<CombatRuntimeAction> actions,
            int setupIndex,
            int expectedConsumerSpellId = 0,
            int expectedTelefragSetupSpellId = 0)
        {
            if (actions == null || setupIndex < 0 || setupIndex >= actions.Count)
                return false;

            var setup = actions[setupIndex];
            var xelorActorId = setup.ActorId;
            var telefragSetupIndex = setup.SpellId == 13258
                || setup.SpellId == 13252
                || expectedTelefragSetupSpellId <= 0 && setup.SpellId == 13299
                ? setupIndex
                : FindNextXelorAction(
                    actions,
                    setupIndex + 1,
                    setup.AdventurerTurn,
                    action => action.Kind == "spell"
                        && action.ActorId == xelorActorId
                        && (expectedTelefragSetupSpellId > 0
                            ? action.SpellId == expectedTelefragSetupSpellId
                            : action.SpellId == 13258
                                || action.SpellId == 13252
                                || action.SpellId == 13299));
            if (telefragSetupIndex < 0
                || expectedTelefragSetupSpellId > 0
                    && actions[telefragSetupIndex].SpellId != expectedTelefragSetupSpellId)
                return false;

            var rewardIndex = FindNextXelorAction(
                actions,
                telefragSetupIndex + 1,
                setup.AdventurerTurn,
                action => action.Kind == "points"
                    && action.ActionId == (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN
                    && action.Delta >= 2
                    && action.TargetId == xelorActorId);
            if (rewardIndex < 0)
                return false;

            return FindNextXelorAction(
                actions,
                rewardIndex + 1,
                setup.AdventurerTurn,
                action => IsRecordedXelorTelefragPayoff(
                    action,
                    xelorActorId,
                    expectedConsumerSpellId)) >= 0;
        }

        private static bool IsRecordedXelorTelefragPayoff(
            CombatRuntimeAction action,
            double xelorActorId,
            int expectedConsumerSpellId)
        {
            if (action == null
                || action.Kind != "spell"
                || action.ActorId != xelorActorId
                || expectedConsumerSpellId > 0
                    && action.SpellId != expectedConsumerSpellId)
            {
                return false;
            }

            return XelorTelefragTacticalRules.IsRecordedTelefragPayoff(
                action.SpellId,
                action.ConsumesTelefrag);
        }

        private static bool HasEarlierCompleteXelorTelefragChainThisTurn(
            IReadOnlyList<CombatRuntimeAction> actions,
            int setupIndex)
        {
            if (actions == null || setupIndex <= 0 || setupIndex >= actions.Count)
                return false;

            var currentSetup = actions[setupIndex];
            if (currentSetup == null || currentSetup.AdventurerTurn <= 0)
                return false;

            for (var earlierSetupIndex = 0; earlierSetupIndex < setupIndex; earlierSetupIndex++)
            {
                var earlierSetup = actions[earlierSetupIndex];
                if (!IsXelorTelefragSetup(earlierSetup)
                    || earlierSetup.ActorId != currentSetup.ActorId
                    || earlierSetup.AdventurerTurn != currentSetup.AdventurerTurn)
                {
                    continue;
                }

                var telefragSetupIndex = earlierSetup.SpellId == 13258
                    ? earlierSetupIndex
                    : FindNextXelorAction(
                        actions,
                        earlierSetupIndex + 1,
                        earlierSetup.AdventurerTurn,
                        action => action.Kind == "spell"
                            && action.ActorId == earlierSetup.ActorId
                            && (action.SpellId == 13258
                                || action.SpellId == 13252
                                || action.SpellId == 13299));
                if (telefragSetupIndex < 0 || telefragSetupIndex >= setupIndex)
                    continue;

                var rewardIndex = FindNextXelorAction(
                    actions,
                    telefragSetupIndex + 1,
                    earlierSetup.AdventurerTurn,
                    action => action.Kind == "points"
                        && action.ActionId == (int)ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_WIN
                        && action.Delta >= 2
                        && action.TargetId == earlierSetup.ActorId);
                if (rewardIndex < 0 || rewardIndex >= setupIndex)
                    continue;

                var consumerIndex = FindNextXelorAction(
                    actions,
                    rewardIndex + 1,
                    earlierSetup.AdventurerTurn,
                    action => IsRecordedXelorTelefragPayoff(
                        action,
                        earlierSetup.ActorId,
                        expectedConsumerSpellId: 0));
                if (consumerIndex >= 0 && consumerIndex < setupIndex)
                    return true;
            }

            return false;
        }

        private static int FindNextXelorAction(
            IReadOnlyList<CombatRuntimeAction> actions,
            int startIndex,
            int adventurerTurn,
            Func<CombatRuntimeAction, bool> matches)
        {
            for (var index = Math.Max(0, startIndex); index < actions.Count; index++)
            {
                var action = actions[index];
                if (action != null
                    && action.AdventurerTurn == adventurerTurn
                    && matches(action))
                {
                    return index;
                }
            }

            return -1;
        }

        private static IEnumerable<CombatRuntimeViolation> FindBlockedLineOfSightViolations(
            CombatRuntimeRun run)
        {
            // This rule only applies when the fixture really managed to place
            // the actor behind a blocked line.  PVM runs used to carry the
            // scenario name without applying the duel-only fixture, which
            // produced false detour failures on ordinary adjacent fights.
            if (run == null || !run.ScenarioLineOfSightBlocked)
                yield break;

            var adventurerMoves = Math.Max(
                run.Actions.Count(IsAdventurerMove),
                run.Turns.Count(turn => turn?.Start != null
                    && turn.End != null
                    && turn.Start.CellId >= 0
                    && turn.End.CellId >= 0
                    && turn.Start.CellId != turn.End.CellId));
            var adventurerDamage = run.Actions.Any(IsAdventurerDamage)
                || HasSummonerDamage(run);
            var sramTrapSetup = HasSramTrapSetup(run);
            var eliotropePortalSetup = run.Breed == PlayableBreedEnum.Eliotrope
                && run.Actions.Any(action => action != null
                    && action.Kind == "spell"
                    && action.ActorId == -1
                    && IsEliotropePortalSpell(action.SpellId));
            var routeSetup = sramTrapSetup
                || eliotropePortalSetup
                || HasRoublardBombNetworkSetup(run)
                || HasSustainedRouteProgress(run);
            var idleTurns = run.Actions
                .Where(action => action != null && action.Kind == "turnStart" && action.ActorId == -1)
                .Select(action => action.AdventurerTurn)
                .Where(turn => turn > 0)
                .Where(turn => !run.Actions.Any(action => action != null
                    && action.AdventurerTurn == turn
                    && action.ActorId == -1
                    && (action.Kind == "move" || action.Kind == "spell" || action.Kind == "lifeLost")))
                .ToArray();

            if (adventurerMoves == 0 && !eliotropePortalSetup)
            {
                yield return run.Violation(
                    "ADVENTURER_BLOCKED_LOS_NO_DETOUR",
                    "Adventurer did not move around the blocked line of sight",
                    new { adventurerMoves, adventurerDamage, idleTurns });
            }

            if (!adventurerDamage && !routeSetup)
            {
                yield return run.Violation(
                    "ADVENTURER_BLOCKED_LOS_NO_PAYOFF",
                    "Adventurer never reached a legal attack after the line-of-sight detour",
                    new { adventurerMoves, adventurerDamage, idleTurns });
            }

            if (idleTurns.Length >= 2 && !routeSetup)
            {
                yield return run.Violation(
                    "ADVENTURER_BLOCKED_LOS_IDLE_TURNS",
                    "Adventurer passed repeated turns while a blocked line-of-sight route was active",
                    new { adventurerMoves, adventurerDamage, idleTurns });
            }
        }

        internal static bool HasRoublardBombNetworkSetup(CombatRuntimeRun run)
        {
            if (run?.Breed != PlayableBreedEnum.Roublard
                || run.FinalOwnedBombCells == null
                || run.FinalOwnedBombCells.Count < 2
                || run.MarkCellMessages <= 0)
            {
                return false;
            }

            var bombSpellIds = new[]
            {
                2796,
                2797,
                2808,
                13435,
                13436,
                13444,
                13491
            };
            return run.Actions.Count(action => action != null
                && action.Kind == "spell"
                && action.ActorId == -1
                && bombSpellIds.Contains(action.SpellId)) >= 2;
        }

        internal static bool HasSustainedRouteProgress(CombatRuntimeRun run)
        {
            var turns = run?.Turns?
                .Where(turn => turn != null
                    && turn.Analyzed
                    && turn.Start != null
                    && turn.End != null)
                .OrderBy(turn => turn.TimelineTurn)
                .ToArray() ?? new CombatRuntimeTurn[0];
            if (turns.Length < 2)
                return false;

            var progressTurns = turns.Count(turn => turn.Decisions != null
                && turn.Decisions.Any(decision => decision != null
                    && (decision.IndexOf("target_progress", StringComparison.OrdinalIgnoreCase) >= 0
                        || decision.IndexOf("route progress", StringComparison.OrdinalIgnoreCase) >= 0
                        || decision.IndexOf("progress_reengage", StringComparison.OrdinalIgnoreCase) >= 0)));
            var movementTurns = turns.Count(turn => turn.Actions != null
                && turn.Actions.Any(action => action != null
                    && action.Kind == "move"
                    && action.Steps > 0));
            var initialDistance = DistanceToNearestTarget(turns[0].Start);
            var finalDistance = DistanceToNearestTarget(turns[turns.Length - 1].End);
            return IsSustainedRouteProgress(
                initialDistance,
                finalDistance,
                progressTurns,
                movementTurns);
        }

        internal static bool IsSustainedRouteProgress(
            int initialDistance,
            int finalDistance,
            int progressTurns,
            int movementTurns)
        {
            return initialDistance >= 0
                && finalDistance >= 0
                && finalDistance < initialDistance
                && progressTurns >= 2
                && movementTurns >= 2;
        }

        private static int DistanceToNearestTarget(CombatRuntimeActorState state)
        {
            if (state == null || state.CellId < 0 || state.Targets == null)
                return -1;

            var origin = new MapPoint((short)state.CellId);
            return state.Targets
                .Where(target => target != null && target.Alive && target.CellId >= 0)
                .Select(target => (int)origin.ManhattanDistanceTo(
                    new MapPoint((short)target.CellId)))
                .DefaultIfEmpty(-1)
                .Min();
        }

        private static IEnumerable<CombatRuntimeViolation> FindRoublardEmptyWallViolations(CombatRuntimeRun run)
        {
            var turns = (run?.Turns ?? new List<CombatRuntimeTurn>())
                .Where(turn => turn != null
                    && turn.Analyzed
                    && turn.ActorId == -1
                    && turn.End != null)
                .OrderBy(turn => turn.TimelineTurn)
                .ThenBy(turn => turn.Turn)
                .ToList();
            foreach (var turn in turns)
            {
                var startWalls = turn.Start?.WallCellIds ?? new List<int>();
                var endWalls = turn.End.WallCellIds ?? new List<int>();
                if (startWalls.Count > 0 || endWalls.Count == 0)
                    continue;

                var bombCells = (turn.End.BombCellIds ?? new List<int>())
                    .Select(cellId => (short)cellId);
                var enemyCells = (turn.End.Targets ?? new List<CombatRuntimeTargetState>())
                    .Where(target => target != null && target.Alive && target.CellId >= 0)
                    .Select(target => (short)target.CellId)
                    .ToArray();
                // A turn that removes the last living enemy cannot be judged on
                // "wall with no enemy on it": there is no enemy left to route
                // through the wall. Ending the fight and completing the network
                // in the same turn is legitimate, and checking it produced a
                // reproducible false failure on Roublard/Water in the
                // adventurer-blocked-los stress fixture.
                if (enemyCells.Length == 0)
                    continue;
                var protectedCells = turn.End.CellId >= 0
                    ? new[] { (short)turn.End.CellId }
                    : new short[0];
                var canDisplace = turn.Start != null && turn.Start.Ap >= 5;
                var payoff = RoublardTacticalEvaluator.EvaluateWallCreation(
                    endWalls.Select(cellId => (short)cellId),
                    bombCells,
                    enemyCells,
                    protectedCells,
                    canDisplace);
                if (payoff.Accepted)
                    continue;

                yield return run.Violation(
                    "ROUBLARD_EMPTY_WALL",
                    "Roublard created a bomb wall with no enemy on it, no push/pull this turn, and no 3 MP bottleneck",
                    new
                    {
                        turn = turn.Turn,
                        timelineTurn = turn.TimelineTurn,
                        wallCells = endWalls.ToArray(),
                        bombCells = (turn.End.BombCellIds ?? new List<int>()).ToArray(),
                        enemyCells = enemyCells.ToArray(),
                        reason = payoff.Reason
                    });
                yield break;
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindRoublardViolations(CombatRuntimeRun run)
        {
            var playerSpells = run.Actions
                .Where(action => action != null && action.Kind == "spell" && action.ActorId == -1)
                .ToList();
            var forbidden = new[] { 2763, 2812 };
            var forbiddenCast = playerSpells.FirstOrDefault(action => forbidden.Contains(action.SpellId));
            if (forbiddenCast != null)
            {
                yield return run.Violation(
                    "ROUBLARD_UNPROVEN_UTILITY_CAST",
                    "Roublard cast an utility spell without an accepted runtime payoff",
                    new { spellId = forbiddenCast.SpellId, action = forbiddenCast.Display });
            }

            foreach (var emptyWall in FindRoublardEmptyWallViolations(run))
                yield return emptyWall;

            var detonations = playerSpells.Where(action => action.SpellId == 2778 || action.SpellId == 13432).ToList();
            if (string.Equals(run.Scenario, "roublard-no-effect-detonation", StringComparison.OrdinalIgnoreCase)
                && detonations.Count > 0)
            {
                yield return run.Violation(
                    "ROUBLARD_DETONATION_WITHOUT_EFFECT",
                    "Roublard used Detonateur while no enemy was in the wall or explosion zone",
                    new { casts = detonations.Select(action => action.Display).ToArray() });
            }

            if (string.Equals(run.Scenario, "roublard-lethal-detonation", StringComparison.OrdinalIgnoreCase)
                && detonations.Count == 0)
            {
                yield return run.Violation(
                    "ROUBLARD_IGNORED_LETHAL_DETONATION",
                    "Roublard did not use Detonateur in the lethal seeded wall",
                    new
                    {
                        seededBombs = run.ScenarioSeededBombCells.ToArray(),
                        finalBombs = run.FinalOwnedBombCells.ToArray(),
                        enemyLife = run.FinalEnemyLife
                    });
            }

            if (string.Equals(run.Scenario, "roublard-grouped-enemies", StringComparison.OrdinalIgnoreCase)
                && run.ScenarioSeededEnemyCells.Count > 0
                && detonations.Count == 0)
            {
                yield return run.Violation(
                    "ROUBLARD_IGNORED_MULTI_TARGET_DETONATION",
                    "Roublard did not detonate a wall containing multiple enemies",
                    new
                    {
                        seededBombs = run.ScenarioSeededBombCells.ToArray(),
                        seededEnemies = run.ScenarioSeededEnemyCells.ToArray()
                    });
            }

            var prematureDetonations = detonations
                .Where(action => !IsObservedSafeRoublardDetonation(run, action))
                .ToList();
            if ((string.Equals(run.Scenario, "roublard-anchor", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(run.Scenario, "roublard-incomplete-wall", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(run.Scenario, "roublard-exploitable-wall", StringComparison.OrdinalIgnoreCase))
                && prematureDetonations.Count > 0)
            {
                yield return run.Violation(
                    "ROUBLARD_PREMATURE_DETONATION",
                    "Roublard destroyed a bomb setup that still had wall payoff",
                    new { casts = prematureDetonations.Select(action => action.Display).ToArray() });
            }

            // Botte and Aimantation have a moved target that the recorder can
            // verify directly. Entourloupe swaps the Roublard with a bomb, so
            // its visible result needs its own geometry check instead.
            var usefulMovementSpells = new[]
            {
                2795,
                2801,
                RoublardBotteSpellId,
                RoublardAimantationSpellId
            };
            var movementCasts = playerSpells.Where(action => usefulMovementSpells.Contains(action.SpellId)).ToList();
            var observedBombMoves = new List<CombatRuntimeAction>();
            var observedPlacementMoves = new List<CombatRuntimeAction>();
            var observedRoublabotMoves = run.Actions.Where(action => action != null
                && action.Kind == "move"
                && action.Steps > 0
                && action.EndCellId >= 0
                && action.EndCellId != action.CellId
                && (action.ActorId > 0
                    // Push/pull effects are recorded as a slide on the
                    // affected enemy, with the Roublabot as TargetId rather
                    // than as the moving ActorId.
                    || action.AdventurerTurn == 0 && action.TargetId < -1)).ToList();
            foreach (var movementCast in movementCasts)
            {
                var castIndex = run.Actions.IndexOf(movementCast);
                var observedMove = run.Actions
                    .Skip(castIndex + 1)
                    .FirstOrDefault(action => action != null
                        && action.AdventurerTurn == movementCast.AdventurerTurn
                        && action.Kind == "move"
                        && action.Steps > 0
                        && action.EndCellId >= 0
                        && action.EndCellId != action.CellId
                        && IsPlacementMoveActorCompatible(
                            movementCast.SpellId,
                            movementCast.TargetId,
                            action.ActorId));
                if (observedMove == null)
                {
                    if (!DidTargetMoveBetweenTurnStates(
                        run,
                        movementCast.AdventurerTurn,
                        movementCast.TargetId))
                    {
                        yield return run.Violation(
                            "ROUBLARD_PLACEMENT_CAST_NO_EFFECT",
                            "Roublard used a placement spell without a real movement of its target",
                            new { cast = movementCast.Display });
                    }

                    continue;
                }

                if (observedMove.ActorId < 0 && observedMove.ActorId != -1)
                {
                    observedPlacementMoves.Add(observedMove);
                    observedBombMoves.Add(observedMove);
                }
                else
                {
                    observedPlacementMoves.Add(observedMove);
                }
            }
            if (string.Equals(run.Scenario, "roublard-push-into-wall", StringComparison.OrdinalIgnoreCase)
                && !DidRoublardMoveEnemyIntoSeededWall(run, observedPlacementMoves))
            {
                yield return run.Violation(
                    "ROUBLARD_MISSED_WALL_ENTRY",
                    "Roublard did not move an enemy into the seeded bomb wall",
                    new { seededBombs = run.ScenarioSeededBombCells.ToArray() });
            }
            if (string.Equals(run.Scenario, "roublard-aimantation-into-wall", StringComparison.OrdinalIgnoreCase))
            {
                if (!playerSpells.Any(action =>
                        action.SpellId == RoublardAimantationSpellId
                        || action.SpellId == 2801))
                {
                    yield return run.Violation(
                        "ROUBLARD_MISSED_AIMANTATION_WALL_ENTRY",
                        "Roublard did not use Aimantation for the seeded wall entry",
                        new { seededBombs = run.ScenarioSeededBombCells.ToArray() });
                }

                if (!DidRoublardMoveEnemyIntoSeededWall(run, observedPlacementMoves)
                    && !DidRoublardCreateFinalBombWallThroughEnemy(run)
                    && !DidRoublardAimantationTriggerWallDamage(run))
                {
                    yield return run.Violation(
                        "ROUBLARD_AIMANTATION_MISSED_WALL_ENTRY",
                        "Aimantation did not move the enemy into the bomb wall or move the wall onto the enemy",
                        new { seededBombs = run.ScenarioSeededBombCells.ToArray() });
                }
            }
            if (string.Equals(run.Scenario, "roublard-roublabot-push-into-wall", StringComparison.OrdinalIgnoreCase))
            {
                if (!playerSpells.Any(action => action.SpellId == 13429))
                {
                    yield return run.Violation(
                        "ROUBLARD_MISSED_ROUBLABOT_SUMMON",
                        "Roublard did not summon Roublabot for the seeded wall entry",
                        new { seededBombs = run.ScenarioSeededBombCells.ToArray() });
                }

                if (!DidRoublardMoveEnemyIntoSeededWall(run, observedRoublabotMoves))
                {
                    yield return run.Violation(
                        "ROUBLARD_ROUBLABOT_MISSED_WALL_ENTRY",
                        "Roublabot did not push the enemy into the seeded bomb wall",
                        new { seededBombs = run.ScenarioSeededBombCells.ToArray() });
                }

                if (!run.Actions.Any(action => action != null
                    && action.ActorId < -1
                    && (action.SpellId == 13451 || action.SpellId == 13452)))
                {
                    yield return run.Violation(
                        "ROUBLARD_ROUBLABOT_MISSED_CONTROL",
                        "Roublabot did not use Poussette or Aspirateur for the seeded wall entry",
                        new { seededBombs = run.ScenarioSeededBombCells.ToArray() });
                }
            }
            if (string.Equals(run.Scenario, "roublard-roublabot-pull-into-wall", StringComparison.OrdinalIgnoreCase))
            {
                if (!playerSpells.Any(action => action.SpellId == 13429))
                    yield return run.Violation("ROUBLARD_MISSED_ROUBLABOT_PULL_SUMMON", "Roublard did not summon Roublabot for the seeded pull entry", new { seededBombs = run.ScenarioSeededBombCells.ToArray() });
                if (!run.Actions.Any(action => action != null && action.ActorId < -1 && action.SpellId == 13452))
                    yield return run.Violation("ROUBLARD_ROUBLABOT_MISSED_ASPIRATEUR", "Roublabot did not use Aspirateur for the seeded wall entry", new { seededBombs = run.ScenarioSeededBombCells.ToArray() });
                if (!DidRoublardMoveEnemyIntoSeededWall(run, observedRoublabotMoves))
                    yield return run.Violation("ROUBLARD_ROUBLABOT_PULL_MISSED_WALL_ENTRY", "Aspirateur did not move the enemy into the seeded bomb wall", new { seededBombs = run.ScenarioSeededBombCells.ToArray() });
            }

            if (string.Equals(run.Scenario, "roublard-useless-bomb-move", StringComparison.OrdinalIgnoreCase)
                && movementCasts.Count > 0)
            {
                yield return run.Violation(
                    "ROUBLARD_USELESS_BOMB_MOVE",
                    "Roublard moved a bomb without improving the seeded wall",
                    new { casts = movementCasts.Select(action => action.Display).ToArray() });
            }

            var usefulBombMove = observedBombMoves.FirstOrDefault(move =>
                run.ScenarioSeededBombCells.Contains(move.EndCellId)
                && !run.ScenarioSeededBombCells.Contains(move.CellId));
            if (string.Equals(run.Scenario, "roublard-useful-bomb-move", StringComparison.OrdinalIgnoreCase)
                && usefulBombMove == null
                && !DidRoublardCreateFinalBombWallThroughEnemy(run))
            {
                yield return run.Violation(
                    "ROUBLARD_MISSED_USEFUL_BOMB_MOVE",
                    "Roublard did not move a bomb into the seeded wall",
                    new
                    {
                        seededBombs = run.ScenarioSeededBombCells.ToArray(),
                        observedBombMoves = observedBombMoves.Select(move => new
                        {
                            move.ActorId,
                            move.CellId,
                            move.EndCellId
                        }).ToArray()
                    });
            }

            if (string.Equals(run.Scenario, "roublard-entourloupe-detonate", StringComparison.OrdinalIgnoreCase))
            {
                if (!playerSpells.Any(action =>
                        action.SpellId == RoublardEntourloupeSpellId
                        || action.SpellId == 2803))
                {
                    yield return run.Violation(
                        "ROUBLARD_MISSED_ENTOURLOUPE_DETONATION_SWAP",
                        "Roublard did not swap with its bomb before detonating into melee",
                        new { seededBombs = run.ScenarioSeededBombCells.ToArray() });
                }

                if (!playerSpells.Any(action =>
                        action.SpellId == RoublardDetonateurSpellId
                        || action.SpellId == 2778))
                {
                    yield return run.Violation(
                        "ROUBLARD_ENTOURLOUPE_SKIPPED_DETONATION",
                        "Roublard swapped a bomb into melee but did not detonate",
                        new
                        {
                            seededBombs = run.ScenarioSeededBombCells.ToArray(),
                            casts = playerSpells.Select(action => action.Display).ToArray()
                        });
                }
            }

            if (string.Equals(run.Scenario, "roublard-entourloupe-escape", StringComparison.OrdinalIgnoreCase)
                && !playerSpells.Any(action =>
                    action.SpellId == RoublardEntourloupeSpellId
                    || action.SpellId == 2803))
            {
                yield return run.Violation(
                    "ROUBLARD_MISSED_ENTOURLOUPE_ESCAPE",
                    "Roublard did not swap with a safe bomb to leave melee",
                    new { seededBombs = run.ScenarioSeededBombCells.ToArray() });
            }

            if (string.Equals(run.Scenario, "roublard-remote-wall", StringComparison.OrdinalIgnoreCase))
            {
                var progressiveCast = movementCasts.FirstOrDefault(action =>
                    action.SpellId == 2795
                    || action.SpellId == 2801
                    || action.SpellId == RoublardBotteSpellId
                    || action.SpellId == RoublardAimantationSpellId);
                if (progressiveCast == null
                    || observedBombMoves.Count == 0
                    || !run.DecisionTrace.Any(entry => entry != null
                        && (entry.Contains("wall_approaches_enemy")
                            || entry.Contains("network_approaches_enemy"))))
                {
                    yield return run.Violation(
                        "ROUBLARD_REMOTE_WALL_NOT_APPROACHED",
                        "Roublard did not move its remote wall closer to the enemy",
                        new
                        {
                            seededBombs = run.ScenarioSeededBombCells.ToArray(),
                            casts = movementCasts.Select(action => action.Display).ToArray(),
                            bombMoves = observedBombMoves.Select(action => action.Display).ToArray()
                        });
                }
            }

            var classSpellIds = new[]
            {
                430, 2763, 2778, 2794, 2795, 2796, 2797, 2801, 2802, 2803, 2804,
                2805, 2806, 2807, 2808, 2809, 2810, 2812, 2813, 2815, 10041
            };
            var invalidSources = run.Actions
                .Where(action => action != null
                    && action.Kind == "spell"
                    && classSpellIds.Contains(action.SpellId)
                    && action.ActorId != -1)
                .ToList();
            if (invalidSources.Count > 0)
            {
                yield return run.Violation(
                    "ROUBLARD_PLAYER_SPELL_SOURCE_INVALID",
                    "A Roublard player spell did not use adventurer SourceId -1",
                    new { spells = invalidSources.Select(action => action.Display).ToArray() });
            }

            var firstPlayerSpellIndex = run.Actions.FindIndex(action => action != null
                && action.Kind == "spell"
                && action.ActorId == -1);
            var initialEnemyIds = new HashSet<double>(run.Turns
                .Where(turn => turn != null && turn.Analyzed && turn.Start?.Targets != null)
                .SelectMany(turn => turn.Start.Targets)
                .Where(target => target != null)
                .Select(target => target.Id));
            var analyzedActorIds = new HashSet<double>(run.Turns
                .Where(turn => turn != null && turn.Analyzed && turn.ActorId != 0)
                .Select(turn => turn.ActorId));
            var selfDamage = (firstPlayerSpellIndex >= 0
                    ? run.Actions.Skip(firstPlayerSpellIndex + 1)
                    : Enumerable.Empty<CombatRuntimeAction>())
                .Where(action => action != null
                    && action.Kind == "lifeLost"
                    && action.TargetId == -1
                    && action.ActorId < -1
                    && !initialEnemyIds.Contains(action.ActorId)
                    && !analyzedActorIds.Contains(action.ActorId)
                    && action.Loss > 0)
                .ToList();
            if (selfDamage.Count > 0)
            {
                yield return run.Violation(
                    "ROUBLARD_BOMB_SELF_OR_ALLY_BLAST_RISK",
                    "Roublard took damage from its own bomb plan",
                    new { damage = selfDamage.Select(action => action.Display).ToArray() });
            }

            if (string.Equals(run.Scenario, "roublard-remaining-mp", StringComparison.OrdinalIgnoreCase)
                && run.FinalAdventurerMp > 0
                && !run.DecisionTrace.Any(entry => entry != null
                    && (entry.IndexOf("safe=true", StringComparison.OrdinalIgnoreCase) >= 0
                        || entry.IndexOf("final_cell_safety", StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                yield return run.Violation(
                    "ROUBLARD_UNJUSTIFIED_REMAINING_MP",
                    "Roublard ended with MP without a safety reason in the trace",
                    new
                    {
                        remainingMp = run.FinalAdventurerMp,
                        finalCell = run.FinalAdventurerCellId,
                        trace = run.DecisionTrace.ToArray()
                    });
            }
        }

        public static bool IsObservedSafeRoublardDetonation(
            CombatRuntimeRun run,
            CombatRuntimeAction detonation)
        {
            if (run == null
                || detonation == null
                || detonation.Kind != "spell"
                || detonation.SpellId != RoublardDetonateurSpellId
                    && detonation.SpellId != 2778
                || detonation.AdventurerTurn <= 0)
            {
                return false;
            }

            var turn = run.Turns.FirstOrDefault(entry => entry != null
                && entry.Turn == detonation.AdventurerTurn
                && entry.ActorId == detonation.ActorId);
            if (turn?.Start?.Targets == null || turn.End?.Targets == null)
                return false;

            var detonationIndex = run.Actions.IndexOf(detonation);
            if (detonationIndex < 0)
                return false;

            var sequenceEnd = run.Actions.Count;
            for (var index = detonationIndex + 1; index < run.Actions.Count; index++)
            {
                var action = run.Actions[index];
                if (action == null)
                    continue;

                if (action.Kind == "turnStart"
                    || action.Kind == "spell" && action.ActorId == detonation.ActorId)
                {
                    sequenceEnd = index;
                    break;
                }
            }

            var explosionSpellIds = new[] { 2822, 2830, 2845, 10067 };
            var explosionSources = run.Actions
                .Skip(detonationIndex + 1)
                .Take(sequenceEnd - detonationIndex - 1)
                .Where(action => action != null
                    && action.Kind == "spell"
                    && explosionSpellIds.Contains(action.SpellId))
                .Select(action => action.ActorId)
                .Distinct()
                .ToArray();
            if (explosionSources.Length == 0
                && IsRoublardStaleBombSlotCleanup(turn, detonation))
            {
                return true;
            }

            if (explosionSources.Length == 0)
                return false;

            var enemyIds = new HashSet<double>(turn.Start.Targets
                .Where(target => target != null && target.Alive)
                .Select(target => target.Id));
            var explosionLosses = run.Actions
                .Skip(detonationIndex + 1)
                .Take(sequenceEnd - detonationIndex - 1)
                .Where(action => action != null
                    && action.Kind == "lifeLost"
                    && explosionSources.Contains(action.ActorId)
                    && action.Loss > 0)
                .ToArray();
            if (explosionLosses.Any(action => !enemyIds.Contains(action.TargetId)
                && !explosionSources.Contains(action.TargetId)))
            {
                return false;
            }

            foreach (var target in turn.Start.Targets.Where(target => target != null && target.Alive))
            {
                var damageBeforeDetonation = run.Actions
                    .Take(detonationIndex)
                    .Where(action => action != null
                        && action.Kind == "lifeLost"
                        && action.AdventurerTurn == detonation.AdventurerTurn
                        && action.TargetId == target.Id
                        && action.Loss > 0)
                    .Sum(action => action.Loss);
                var remainingLife = Math.Max(0, target.LifePoints - damageBeforeDetonation);
                var explosionDamage = explosionLosses
                    .Where(action => action.TargetId == target.Id)
                    .Sum(action => action.Loss);
                var endTarget = turn.End.Targets.FirstOrDefault(entry => entry != null && entry.Id == target.Id);
                var serverObservedDeath = endTarget != null
                    && (!endTarget.Alive || endTarget.LifePoints <= 0);
                if (remainingLife > 0
                    && explosionDamage >= remainingLife
                    && serverObservedDeath)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsRoublardStaleBombSlotCleanup(
            CombatRuntimeTurn turn,
            CombatRuntimeAction detonation)
        {
            if (turn?.Start == null
                || turn.End == null
                || detonation == null
                || detonation.CellId < 0
                || turn.Start.WallCellIds == null
                || turn.End.WallCellIds == null
                || turn.End.WallCellIds.Count == 0
                || turn.Start.BombCellIds == null
                || turn.End.BombCellIds == null
                || !turn.Start.BombCellIds.Contains(detonation.CellId)
                || turn.End.BombCellIds.Contains(detonation.CellId))
            {
                return false;
            }

            var wallCells = new HashSet<short>(
                turn.Start.WallCellIds.Select(cellId => (short)cellId));
            var bombCells = turn.Start.BombCellIds
                .Distinct()
                .Select(cellId => (short)cellId)
                .ToArray();
            var target = new MapPoint((short)detonation.CellId);

            // A stale bomb may be removed to free the three-bomb slot while a
            // different pair continues to hold the live wall. Only accept
            // that cleanup when the detonated bomb is not one endpoint of the
            // wall recorded at the start of the turn.
            foreach (var otherCellId in bombCells)
            {
                if (otherCellId == target.CellId)
                    continue;

                var other = new MapPoint(otherCellId);
                if (!target.IsOnSameLine(other))
                    continue;

                var pairWallCells = target.GetCellsOnLineBetween(other)
                    .Where(cell => cell != null)
                    .Select(cell => cell.CellId)
                    .ToArray();
                if (pairWallCells.Length > 0
                    && pairWallCells.All(wallCells.Contains))
                {
                    return false;
                }
            }

            return true;
        }

        internal static bool IsPlacementMoveActorCompatible(
            int spellId,
            double castTargetId,
            double movedActorId)
        {
            // Both spells move every valid actor in their cross. The clicked
            // actor can stay blocked while another bomb or enemy really moves.
            return spellId == 2795
                || spellId == 2801
                || spellId == RoublardBotteSpellId
                || spellId == RoublardAimantationSpellId
                || castTargetId == 0
                || movedActorId == castTargetId;
        }

        private static IEnumerable<CombatRuntimeViolation> FindTeamSynergyScenarioViolations(CombatRuntimeRun run)
        {
            if (!CombatRuntimeScenario.IsTeamAllyTrap(run?.Scenario))
                yield break;

            var hazardCells = new HashSet<int>(run.ScenarioSeededEnemyCells);
            var nonSramIds = new HashSet<double>(run.Turns
                .Where(turn => turn != null
                    && turn.Analyzed
                    && !string.Equals(turn.ActorBreed, PlayableBreedEnum.Sram.ToString(), StringComparison.OrdinalIgnoreCase))
                .Select(turn => turn.ActorId));
            var pushedIntoTrap = run.Actions.Any(action => action != null
                && action.Kind == "move"
                && (action.Display ?? string.Empty).StartsWith("slide ", StringComparison.OrdinalIgnoreCase)
                && nonSramIds.Contains(action.TargetId)
                && hazardCells.Contains(action.EndCellId));
            var trapTriggered = run.Actions.Any(action => action != null
                && action.Kind == "message"
                && string.Equals(action.MessageType, "GameActionFightTriggerGlyphTrapMessage", StringComparison.OrdinalIgnoreCase));
            if (!pushedIntoTrap || !trapTriggered)
            {
                yield return run.Violation(
                    "TEAM_ALLY_DID_NOT_PUSH_INTO_TRAP",
                    "The non-Sram ally did not push the enemy into the seeded allied trap",
                    new { hazards = hazardCells.ToArray(), pushedIntoTrap, trapTriggered });
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindSharedViolations(CombatRuntimeRun run)
        {
            var actions = run.Actions.ToList();
            var adventurerMoves = actions
                .Select((entry, index) => new { Action = entry, Index = index })
                .Where(entry => IsAdventurerMove(entry.Action))
                .ToList();
            for (var i = 2; i < adventurerMoves.Count; i++)
            {
                if (adventurerMoves[i].Action.EndCellId == adventurerMoves[i - 2].Action.EndCellId
                    && adventurerMoves[i].Action.EndCellId != adventurerMoves[i - 1].Action.EndCellId
                    // Two moves inside the same adventurer turn are often a
                    // valid placement sequence (for example Pandawa moves
                    // onto a casting cell, then flees after the cast). Only
                    // call it a loop when the third move happens in a later
                    // turn and the actor really repeated the position.
                    && adventurerMoves[i - 2].Action.AdventurerTurn
                        != adventurerMoves[i - 1].Action.AdventurerTurn
                    && adventurerMoves[i].Action.AdventurerTurn
                        != adventurerMoves[i - 1].Action.AdventurerTurn
                    && !HasAdventurerProgressAroundMoveLoop(actions, adventurerMoves[i - 2].Index, adventurerMoves[i].Index))
                {
                    yield return run.Violation("MOVEMENT_LOOP",
                        "Adventurer alternated movement cells " + adventurerMoves[i - 2].Action.EndCellId + " -> " + adventurerMoves[i - 1].Action.EndCellId + " -> " + adventurerMoves[i].Action.EndCellId + " without progress",
                        new { cells = adventurerMoves.Skip(Math.Max(0, i - 2)).Take(3).Select(entry => entry.Action.EndCellId).ToArray() });
                }
            }

            var analyzedActorTurns = (run.Turns ?? new List<CombatRuntimeTurn>())
                .Where(turn => turn != null && turn.Analyzed && turn.ActorId < 0)
                .GroupBy(turn => turn.ActorId)
                .ToList();
            if (analyzedActorTurns.Count > 0)
            {
                foreach (var actorGroup in analyzedActorTurns)
                {
                    var actorTurns = actorGroup
                        .OrderBy(turn => turn.TimelineTurn)
                        .ThenBy(turn => turn.Turn)
                        .ToList();
                    if (actorTurns.Count < 3
                        || actorTurns.Any(HasActorSpellAction)
                        || actorTurns.Any(HasActorDamage)
                        || HasUsefulApproach(actorTurns)
                        // A controller may spend several turns on a verified
                        // route/safety move before its next legal hit.  The
                        // movement-only stall oracle already treats these
                        // markers as progress; keep the actor-level no-progress
                        // check consistent with that decision evidence.
                        || actorTurns.All(turn => HasDeclaredRouteProgress(turn)
                            || HasVerifiedSafetyMovementProgress(turn)))
                    {
                        continue;
                    }

                    var actorMoves = actorTurns.Sum(turn => (turn.Actions ?? new List<CombatRuntimeAction>())
                        .Count(action => action != null
                            && action.Kind == "move"
                            && (action.ActorId == turn.ActorId
                                || action.AdventurerActorId == turn.ActorId)));
                    yield return ActorViolation(
                        run,
                        actorTurns[actorTurns.Count - 1],
                        "COMBAT_RUNTIME_NO_PROGRESS",
                        "Adventurer played " + actorTurns.Count + " analyzed turns without spell or recorded damage",
                        new { turns = actorTurns.Count, moves = actorMoves });
                }
            }
            else
            {
                var adventurerSpells = actions.Count(action => action != null
                    && action.Kind == "spell"
                    && action.ActorId == -1);
                var adventurerDamage = actions.Any(IsAdventurerDamage);
                if (run.AdventurerTurnCount >= 3
                    && adventurerSpells == 0
                    && !adventurerDamage
                    && !HasUsefulApproach(actions))
                {
                    yield return run.Violation("COMBAT_RUNTIME_NO_PROGRESS",
                        "Adventurer played " + run.AdventurerTurnCount + " turns without spell or recorded damage",
                        new { turns = run.AdventurerTurnCount, moves = adventurerMoves.Count });
                }
            }
        }

        private static bool HasUsefulApproach(IReadOnlyList<CombatRuntimeTurn> turns)
        {
            if (turns == null || turns.Count < 2)
                return false;

            var first = turns.FirstOrDefault(turn => turn?.Start != null);
            var last = turns.LastOrDefault(turn => turn?.End != null);
            if (first == null || last == null)
                return false;

            var moved = turns.Any(turn => turn.Actions != null
                && turn.Actions.Any(action => action != null
                    && action.Kind == "move"
                    && action.Steps > 0
                    && (action.ActorId == turn.ActorId
                        || action.AdventurerActorId == turn.ActorId)));
            if (!moved)
                return false;

            var firstDistance = DistanceToNearestTarget(first.Start);
            var lastDistance = DistanceToNearestTarget(last.End);
            return firstDistance >= 0
                && lastDistance >= 0
                && firstDistance - lastDistance >= 4;
        }

        private static bool HasUsefulApproach(IReadOnlyList<CombatRuntimeAction> actions)
        {
            if (actions == null)
                return false;

            var adventurerStarts = actions
                .Where(action => action != null && action.Kind == "turnStart" && action.ActorId == -1)
                .Select(action => action.CellId)
                .Where(cellId => cellId >= 0)
                .ToList();
            if (adventurerStarts.Count < 2)
                return false;

            var targetCell = actions
                .Where(action => action != null
                    && action.Kind == "turnStart"
                    && action.ActorId < -1)
                .Select(action => action.CellId)
                .LastOrDefault(cellId => cellId >= 0);
            if (targetCell < 0)
                return false;

            var firstDistance = new MapPoint((short)adventurerStarts.First()).ManhattanDistanceTo(new MapPoint((short)targetCell));
            var lastDistance = new MapPoint((short)adventurerStarts.Last()).ManhattanDistanceTo(new MapPoint((short)targetCell));
            return firstDistance - lastDistance >= 4;
        }

        private static bool HasAdventurerProgressBetween(IReadOnlyList<CombatRuntimeAction> actions, int startIndex, int endIndex)
        {
            if (actions == null)
                return false;

            for (var index = Math.Max(0, startIndex + 1); index < Math.Min(actions.Count, endIndex); index++)
            {
                var action = actions[index];
                if (IsAdventurerDamage(action))
                    return true;

                if (IsAdventurerMechanicalProgress(action))
                    return true;

                if (action != null
                    && action.Kind == "spell"
                    && action.ActorId == -1
                    && (IsEliotropePortalSpell(action.SpellId)
                        || (action.PortalIds != null && action.PortalIds.Length > 0)))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsAdventurerMechanicalProgress(CombatRuntimeAction action)
        {
            if (action == null || action.ActorId != -1)
                return false;

            // A real summon changes the board even when it deals no damage in
            // the same turn. A runtime buff/control effect with a concrete
            // value is progress too, so a debuffed support turn is not
            // mistaken for a movement loop.
            if (action.Kind == "summon")
                return action.SummonCellIds != null
                    && action.SummonCellIds.Any(cellId => cellId >= 0);

            if (action.Kind == "buff" || action.Kind == "control")
                return action.EffectUid > 0
                    || action.Loss != 0
                    || action.Delta != 0;

            return false;
        }

        private static bool HasAdventurerProgressAroundMoveLoop(IReadOnlyList<CombatRuntimeAction> actions, int startIndex, int endIndex)
        {
            if (HasAdventurerProgressBetween(actions, startIndex, endIndex))
                return true;

            if (actions == null)
                return false;

            for (var index = Math.Max(0, endIndex + 1); index < actions.Count; index++)
            {
                var action = actions[index];
                if (action == null)
                    continue;

                if (IsAdventurerMove(action)
                    || (action.Kind == "turnStart" && action.ActorId == -1))
                {
                    return false;
                }

                if (IsAdventurerDamage(action))
                    return true;

                if (IsAdventurerMechanicalProgress(action))
                    return true;

                if (action.Kind == "spell"
                    && action.ActorId == -1
                    // Placing or replacing a portal is itself progress.  The
                    // old check ignored portal placement unless an attack was
                    // already routed through it, so a valid portal rebuild
                    // between two cells was reported as a movement loop.
                    && (IsEliotropePortalSpell(action.SpellId)
                        || (action.PortalIds != null && action.PortalIds.Length > 0)))
                {
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<CombatRuntimeViolation> FindIopViolations(CombatRuntimeRun run)
        {
            var actions = run.Actions.ToList();
            for (var i = 0; i < actions.Count; i++)
            {
                var action = actions[i];
                if (!IsIopBoost(run, action))
                    continue;

                if (HasFastDamagePayoff(run, actions, i))
                    continue;

                yield return run.Violation("IOP_BOOST_TOO_EARLY",
                    "Iop used boost spell " + action.SpellId + " without fast damage payoff",
                    new { spellId = action.SpellId, actionIndex = i, element = run.Element.ToString() });
            }

            var adventurerMoves = actions.Count(IsAdventurerMove);
            var adventurerDamage = actions.Any(IsAdventurerDamage);
            var reachableDamageProbes = run.IopTurnProbes
                .Where(probe => probe != null
                    && probe.CanDamageAfterNormalMove
                    && HasAdventurerActionAfterTurnStart(actions, probe.Turn))
                .ToList();
            if (!adventurerDamage && adventurerMoves >= 2)
            {
                if (reachableDamageProbes.Count > 0)
                {
                    yield return run.Violation("IOP_MOVEMENT_ONLY_WINDOW",
                        "Iop moved " + adventurerMoves + " times without recorded damage while damage was reachable",
                        new
                        {
                            moves = adventurerMoves,
                            element = run.Element.ToString(),
                            reachableDamageTurns = reachableDamageProbes.Select(probe => probe.Turn).ToArray(),
                            probes = run.IopTurnProbes.ToArray()
                        });
                }
            }
            else if (!adventurerDamage && run.AdventurerTurnCount >= 3)
            {
                if (reachableDamageProbes.Count > 0)
                {
                    yield return run.Violation("IOP_NO_DAMAGE_WINDOW",
                        "Iop played " + run.AdventurerTurnCount + " turns without recorded damage while damage was reachable",
                        new
                        {
                            turns = run.AdventurerTurnCount,
                            element = run.Element.ToString(),
                            reachableDamageTurns = reachableDamageProbes.Select(probe => probe.Turn).ToArray(),
                            probes = run.IopTurnProbes.ToArray()
                        });
                }
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindEffect3792Violations(CombatRuntimeRun run)
        {
            if (run == null || !CombatRuntimeScenario.IsEffect3792NoGhostScenario(run.Scenario))
                yield break;

            var actorId = run.ScenarioEffect3792ActorId;
            var rootSpellId = run.ScenarioEffect3792RootSpellId;
            var metadataValueSpellId = run.ScenarioEffect3792MetadataValueSpellId;
            var actions = run.Actions ?? new List<CombatRuntimeAction>();

            var rootCasts = actions
                .Where(action => action != null
                    && action.Kind == "spell"
                    && action.ActorId == actorId
                    && action.SpellId == rootSpellId)
                .ToArray();
            if (!run.ScenarioEffect3792RootCastAttempted
                || !run.ScenarioEffect3792RootCastSucceeded
                || rootCasts.Length == 0)
            {
                yield return run.Violation(
                    "EFFECT_3792_ROOT_CAST_NOT_PROVEN",
                    "The dedicated 3792 runtime fixture did not execute its ordinary root spell",
                    new
                    {
                        actorId,
                        rootSpellId,
                        run.ScenarioEffect3792TargetCellId,
                        run.ScenarioEffect3792RootCastAttempted,
                        run.ScenarioEffect3792RootCastSucceeded
                    });
                yield break;
            }

            var spentAp = run.ScenarioEffect3792ApBefore - run.ScenarioEffect3792ApAfter;
            if (spentAp != 4)
            {
                yield return run.Violation(
                    "EFFECT_3792_ROOT_AP_NOT_DEBITED",
                    "The ordinary 3792-bearing root spell did not debit its live 2.73 AP cost",
                    new
                    {
                        rootSpellId,
                        run.ScenarioEffect3792ApBefore,
                        run.ScenarioEffect3792ApAfter,
                        spentAp
                    });
            }

            var ghostCasts = actions
                .Where(action => action != null
                    && action.Kind == "spell"
                    && action.ActorId == actorId
                    && action.SpellId == metadataValueSpellId)
                .ToArray();
            if (ghostCasts.Length > 0)
            {
                yield return run.Violation(
                    "EFFECT_3792_GHOST_CAST",
                    "Technical effect 3792 incorrectly executed its Value as a spell",
                    new
                    {
                        rootSpellId,
                        metadataValueSpellId,
                        ghostCount = ghostCasts.Length
                    });
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindXelorAiguilleProcViolations(
            CombatRuntimeRun run)
        {
            var actions = run?.Actions ?? new List<CombatRuntimeAction>();
            var actorId = run?.ScenarioXelorAiguilleActorId ?? 0;
            var targetId = run?.ScenarioXelorAiguilleTargetId ?? 0;
            var aiguilleSpellId = run?.ScenarioXelorAiguilleSpellId ?? 13244;
            var consumerSpellId = run?.ScenarioXelorAiguilleConsumerSpellId ?? 13261;

            if (run == null || !run.ScenarioXelorAiguilleFixtureValid)
            {
                yield return run?.Violation(
                    "XELOR_AIGUILLE_FIXTURE_NOT_READY",
                    "The dedicated Aiguille fixture was not validated before the fight",
                    new { fixtureValid = run?.ScenarioXelorAiguilleFixtureValid })
                    ?? CombatRuntimeViolation.System(
                        "XELOR_AIGUILLE_FIXTURE_NOT_READY",
                        "The dedicated Aiguille fixture was not validated before the fight");
                yield break;
            }

            if (!run.ScenarioXelorAiguilleCastAttempted
                || !run.ScenarioXelorAiguilleCastSucceeded)
            {
                yield return run.Violation(
                    "XELOR_AIGUILLE_ROOT_CAST_FAILED",
                    "Aiguille was not executed through the normal spell cast path",
                    new
                    {
                        run.ScenarioXelorAiguilleCastAttempted,
                        run.ScenarioXelorAiguilleCastSucceeded,
                        run.ScenarioXelorAiguilleApBefore,
                        run.ScenarioXelorAiguilleApAfter
                    });
                yield break;
            }

            var rootCasts = actions
                .Where(action => action != null
                    && action.Kind == "spell"
                    && action.ActorId == actorId
                    && action.SpellId == aiguilleSpellId)
                .ToList();
            if (rootCasts.Count != 1)
            {
                yield return run.Violation(
                    "XELOR_AIGUILLE_ROOT_CAST_COUNT",
                    "The Aiguille proof did not observe exactly one root Aiguille cast",
                    new { aiguilleSpellId, count = rootCasts.Count });
            }

            if (run.ScenarioXelorAiguilleApBefore - run.ScenarioXelorAiguilleApAfter != 3)
            {
                yield return run.Violation(
                    "XELOR_AIGUILLE_ROOT_AP_NOT_DEBITED",
                    "Aiguille did not debit its live 3 AP cost",
                    new
                    {
                        run.ScenarioXelorAiguilleApBefore,
                        run.ScenarioXelorAiguilleApAfter
                    });
            }

            var rootIndex = rootCasts.Count == 0 ? -1 : actions.IndexOf(rootCasts[0]);
            var stateAiguille = actions
                .Select((action, index) => new { action, index })
                .Where(entry => entry.action != null
                    && entry.action.Kind == "buff"
                    && entry.action.ActorId == actorId
                    && entry.action.TargetId == targetId
                    && entry.action.SpellId == aiguilleSpellId
                    && entry.action.StateId == 3618)
                .FirstOrDefault();
            if (stateAiguille == null || rootIndex < 0 || stateAiguille.index < rootIndex)
            {
                yield return run.Violation(
                    "XELOR_AIGUILLE_STATE_NOT_ARMED",
                    "Aiguille did not apply state 3618 to its target after the root cast",
                    new { aiguilleSpellId, targetId, stateId = 3618 });
            }

            var armedTrigger = actions
                .Select((action, index) => new { action, index })
                .Where(entry => entry.action != null
                    && entry.action.Kind == "spell"
                    && entry.action.ActorId == actorId
                    && entry.action.TargetId == targetId
                    && entry.action.SpellId == 18989)
                .FirstOrDefault();
            if (armedTrigger == null
                || stateAiguille == null
                || armedTrigger.index < stateAiguille.index)
            {
                yield return run.Violation(
                    "XELOR_AIGUILLE_TRIGGER_NOT_ARMED",
                    "Aiguille did not arm hidden trigger 18989 after applying state 3618",
                    new { aiguilleSpellId, targetId, triggerSpellId = 18989 });
            }

            var telefragState = actions
                .Select((action, index) => new { action, index })
                .Where(entry => entry.action != null
                    && entry.action.Kind == "buff"
                    && entry.action.ActorId == actorId
                    && entry.action.TargetId == targetId
                    && entry.action.StateId == 251)
                .FirstOrDefault();
            if (telefragState == null
                || armedTrigger == null
                || telefragState.index < armedTrigger.index)
            {
                yield return run.Violation(
                    "XELOR_AIGUILLE_TELEFRAG_STATE_NOT_CREATED",
                    "The proof did not create Telefrag state 251 on Aiguille's armed target",
                    new { targetId, stateId = 251 });
            }

            var consumer = actions
                .Select((action, index) => new { action, index })
                .Where(entry => entry.action != null
                    && entry.action.Kind == "spell"
                    && entry.action.ActorId == actorId
                    && entry.action.TargetId == targetId
                    && entry.action.SpellId == consumerSpellId
                    && entry.action.ConsumesTelefrag)
                .FirstOrDefault();
            if (consumer == null
                || telefragState == null
                || consumer.index < telefragState.index)
            {
                yield return run.Violation(
                    "XELOR_AIGUILLE_TRUE_CONSUMER_NOT_OBSERVED",
                    "Aiguille's Telefrag state was not consumed by the recorded true consumer",
                    new { consumerSpellId, targetId });
            }

            var procCasts = actions
                .Select((action, index) => new { action, index })
                .Where(entry => entry.action != null
                    && entry.action.Kind == "spell"
                    && entry.action.ActorId == actorId
                    && entry.action.TargetId == targetId
                    && entry.action.SpellId == 19766
                    && entry.action.SpellLevel >= 1
                    && entry.action.SpellLevel <= 3)
                .ToList();
            if (procCasts.Count != 1
                || consumer == null
                || procCasts.Any(entry => entry.index < consumer.index))
            {
                yield return run.Violation(
                    "XELOR_AIGUILLE_PROC_NOT_TRIGGERED_ON_CONSUMPTION",
                    "Removing Telefrag from the Aiguille target did not produce exactly one delayed 19766 proc",
                    new
                    {
                        procCount = procCasts.Count,
                        consumerSpellId,
                        targetId,
                        procLevels = procCasts.Select(entry => entry.action.SpellLevel).ToArray()
                    });
            }
        }

        private static IEnumerable<CombatRuntimeViolation> FindEliotropeViolations(CombatRuntimeRun run)
        {
            var analyzedTurns = (run.Turns ?? new List<CombatRuntimeTurn>())
                .Where(turn => turn != null && turn.Analyzed && turn.ActorId < 0)
                .OrderBy(turn => turn.TimelineTurn)
                .ToArray();
            var slowTurns = run.AdventurerTurnDurationsMs
                .Select((duration, index) => new { AdventurerTurn = index + 1, DurationMs = duration })
                // The first headless turn includes one-time JIT and cache warmup.
                // The gameplay requirement applies after startup.
                .Skip(1)
                .Where(turn => turn.DurationMs > 300)
                // A long turn that already cast, moved, healed, shielded, or
                // summoned is a performance warning, not a wasted gameplay
                // turn.  The direct-action and stall rules below still catch
                // a missed attack or a real no-progress timeout.
                .Where(slowTurn => !HasActorUsefulProgress(
                    analyzedTurns.ElementAtOrDefault(slowTurn.AdventurerTurn - 1)))
                .ToArray();
            foreach (var slowTurn in slowTurns)
            {
                yield return run.Violation(
                    "ELIOTROPE_TURN_OVER_300MS",
                    "Eliotrope turn " + slowTurn.AdventurerTurn + " took " + slowTurn.DurationMs + " ms",
                    new { slowTurn.AdventurerTurn, slowTurn.DurationMs, limitMs = 300 });
            }

            var portalCellsByMark = new Dictionary<int, int>();
            var portalCellHistoryByMark = new Dictionary<int, int>();
            var inGameActivePortalMarks = new HashSet<int>();
            var castedPortalOnPortal = false;
            var maxActivePortals = 0;
            var portalMoveWithoutExitByTurn = new Dictionary<int, int>();

            foreach (var action in run.Actions)
            {
                if (action.Kind == "spell"
                    && action.ActorId == -1
                    && IsEliotropePortalSpell(action.SpellId)
                    && ((action.PortalIds != null && action.PortalIds.Length > 0)
                        || portalCellsByMark.Values.Contains(action.CellId)))
                {
                    castedPortalOnPortal = true;
                }

                if (action.Kind == "mark" && action.ActorId == -1 && IsEliotropePortalSpell(action.SpellId))
                {
                    portalCellsByMark[action.MarkId] = action.CellId;
                    portalCellHistoryByMark[action.MarkId] = action.CellId;
                    if (action.Active)
                        inGameActivePortalMarks.Add(action.MarkId);
                    maxActivePortals = Math.Max(maxActivePortals, portalCellsByMark.Count);
                }

                if (action.Kind == "unmark" && action.ActorId == -1)
                {
                    portalCellsByMark.Remove(action.MarkId);
                    inGameActivePortalMarks.Remove(action.MarkId);
                }

                if (action.Kind == "markActivation" && action.ActorId == -1)
                {
                    if (action.Active && portalCellsByMark.ContainsKey(action.MarkId))
                        inGameActivePortalMarks.Add(action.MarkId);
                    else
                        inGameActivePortalMarks.Remove(action.MarkId);
                }

                // Portal traversal can flush a recorder movement after the
                // companion turn has already been closed (AdventurerTurn=0).
                // It is not an AI movement decision and must not become an
                // escape-oracle violation for the preceding turn.
                if (IsAdventurerMove(action)
                    && action.AdventurerTurn > 0
                    && inGameActivePortalMarks.Any(markId => portalCellsByMark.ContainsKey(markId) && portalCellsByMark[markId] == action.EndCellId))
                {
                    portalMoveWithoutExitByTurn[action.AdventurerTurn] = action.EndCellId;
                }
                else if (IsAdventurerMove(action) && action.AdventurerTurn > 0)
                {
                    portalMoveWithoutExitByTurn.Remove(action.AdventurerTurn);
                }
            }

            foreach (var portalMove in portalMoveWithoutExitByTurn)
            {
                var finalTurnState = run.Turns.FirstOrDefault(turn => turn != null
                    && turn.Analyzed
                    && turn.Turn == portalMove.Key)?.End;
                if (finalTurnState != null && finalTurnState.CellId != portalMove.Value)
                    continue;

                yield return run.Violation("ELIOTROPE_USED_PORTAL_WITHOUT_ESCAPE",
                    "Eliotrope ended movement on own active portal cell " + portalMove.Value,
                    new { turn = portalMove.Key, cell = portalMove.Value });
            }

            var portalCasts = run.Actions.Count(entry => entry.Kind == "spell" && entry.ActorId == -1 && IsEliotropePortalSpell(entry.SpellId));
            var damage = run.Actions.Any(IsAdventurerDamage);

            if (CombatRuntimeScenario.IsTeamAllyPortal(run.Scenario))
            {
                if (run.ScenarioSeededPortalCells.Count < 2)
                {
                    yield return run.Violation(
                        "TEAM_ALLY_PORTAL_NOT_SEEDED",
                        "Team portal scenario did not seed two usable portals",
                        new { seeded = run.ScenarioSeededPortalCells.ToArray() });
                }

                var nonEliotropeIds = new HashSet<double>(run.Turns
                    .Where(turn => turn != null
                        && turn.Analyzed
                        && !string.Equals(turn.ActorBreed, PlayableBreedEnum.Eliotrope.ToString(), StringComparison.OrdinalIgnoreCase))
                    .Select(turn => turn.ActorId));
                var alliedPortalCast = run.Actions.FirstOrDefault(action => action != null
                    && action.Kind == "spell"
                    && nonEliotropeIds.Contains(action.ActorId)
                    && action.PortalIds != null
                    && action.PortalIds.Length >= 2);
                if (alliedPortalCast == null)
                {
                    yield return run.Violation(
                        "TEAM_ALLY_DID_NOT_ATTACK_THROUGH_PORTAL",
                        "The non-Eliotrope ally never completed a server-observed portal cast",
                        new { allies = nonEliotropeIds.ToArray() });
                }
            }

            foreach (var directAttack in run.Actions.Where(action => action != null
                && action.Kind == "spell"
                && action.ActorId == -1
                // A delayed/triggered spell can be serialized after the
                // companion turn has already been closed. It has no AI
                // decision attached to it, so it is not proof of a direct
                // attack chosen by the Eliotrope planner.
                && action.AdventurerTurn > 0
                && action.TargetId != 0
                && !IsEliotropePortalSpell(action.SpellId)
                && !EliotropePortalController.IsPortalRoutingExempt(action.SpellId)
                && (action.PortalIds == null || action.PortalIds.Length == 0)
                && IsObservedEnemyDamageCast(run, action)
                // A triggered spell can be serialized after the planner turn
                // has closed. A turn explicitly closed by the runtime without
                // planner decisions is not proof that the Eliotrope chose a
                // direct attack.
                && !run.Turns.Any(turn => turn != null
                    && turn.Turn == action.AdventurerTurn
                    && string.Equals(turn.EndReason, "turn-ended", StringComparison.OrdinalIgnoreCase)
                    && (turn.Decisions == null || turn.Decisions.Count == 0))))
            {
                // The Eliotrope AI is allowed one direct cast when it is a
                // declared lethal finisher (reason=direct_lethal_only): the
                // checker must not flag the designed last-resort path.
                if (run.Turns.Any(turn => turn.Turn == directAttack.AdventurerTurn
                    && turn.Decisions != null
                    && turn.Decisions.Any(decision => decision != null
                        && (decision.Contains("direct_lethal=true spell#" + directAttack.SpellId)
                            || decision.IndexOf("direct_non_lethal_fallback", StringComparison.OrdinalIgnoreCase) >= 0
                            || decision.IndexOf("recovery=direct_damage", StringComparison.OrdinalIgnoreCase) >= 0))))
                    continue;

                yield return run.Violation(
                    "ELIOTROPE_DIRECT_ATTACK_WITHOUT_PORTAL",
                    "Eliotrope cast offensive spell " + directAttack.SpellId + " directly on target " + directAttack.TargetId,
                    new
                    {
                        directAttack.AdventurerTurn,
                        directAttack.SpellId,
                        directAttack.TargetId,
                        directAttack.CellId
                    });
            }

            var overLimitPortalTurns = run.Actions
                .Where(action => action != null
                    && action.Kind == "spell"
                    && action.ActorId == -1
                    && IsEliotropePortalSpell(action.SpellId)
                    && action.AdventurerTurn > 0)
                .GroupBy(action => action.AdventurerTurn)
                .Where(group => group.Count() > FightPortalsManager.PortalsLimitPerTeam)
                .ToList();
            foreach (var turn in overLimitPortalTurns)
            {
                yield return run.Violation("ELIOTROPE_PORTAL_CAST_LIMIT",
                    "Eliotrope cast " + turn.Count() + " portal spells on adventurer turn " + turn.Key
                    + " (maximum is " + FightPortalsManager.PortalsLimitPerTeam + ")",
                    new
                    {
                        adventurerTurn = turn.Key,
                        portalCasts = turn.Count(),
                        spellIds = turn.Select(action => action.SpellId).ToArray()
                    });
            }

            foreach (var turn in run.Actions
                .Where(action => action != null && action.ActorId == -1 && action.AdventurerTurn > 0)
                .GroupBy(action => action.AdventurerTurn))
            {
                var neutralIndex = turn
                    .Select((action, index) => new { action, index })
                    .Where(entry => entry.action.Kind == "spell"
                        && EliotropePortalController.IsNeutralSpell(entry.action.SpellId))
                    .Select(entry => entry.index)
                    .DefaultIfEmpty(-1)
                    .Max();
                if (neutralIndex < 0)
                    continue;

                var actionsAfterNeutral = turn
                    .Skip(neutralIndex + 1)
                    .Where(IsEliotropePlannerAction)
                    .ToList();
                if (actionsAfterNeutral.Count > 0)
                {
                    yield return run.Violation("ELIOTROPE_NEUTRAL_NOT_LAST",
                        "Eliotrope performed an action after Neutral on adventurer turn " + turn.Key,
                        new
                        {
                            adventurerTurn = turn.Key,
                            actionsAfterNeutral = actionsAfterNeutral.Select(action => action.Display).ToArray()
                        });
                }
            }

            var eliotropeTurnCount = CountPrimaryEliotropeTurns(run);
            if (portalCasts >= 1 && !damage && eliotropeTurnCount >= 6)
            {
                yield return run.Violation("ELIOTROPE_PORTAL_SETUP_WITHOUT_DAMAGE_WINDOW",
                    "Eliotrope placed " + portalCasts + " portals without recorded damage",
                    new { portalCasts, eliotropeTurnCount });
            }

            if (CombatRuntimeScenario.IsEliotropePortalNetwork(run.Scenario))
            {
                if (run.ScenarioSeededPortalCells.Count < 2)
                {
                    yield return run.Violation("ELIOTROPE_PORTAL_SCENARIO_NOT_READY",
                        "Eliotrope portal network scenario did not seed two portals",
                        new { seeded = run.ScenarioSeededPortalCells.ToArray() });
                }

                if (!castedPortalOnPortal && !damage)
                {
                    yield return run.Violation("ELIOTROPE_NO_PORTAL_ON_PORTAL",
                        "Eliotrope did not cast Portal on an active portal cell",
                        new
                        {
                            seeded = run.ScenarioSeededPortalCells.ToArray(),
                            portalCasts
                        });
                }

                // Two portals already make the network usable. This scenario
                // asks for one useful extension, not an unconditional fourth
                // portal that would spend AP without range/projection gain.
                if (maxActivePortals < 3 && !damage)
                {
                    yield return run.Violation("ELIOTROPE_PORTAL_NETWORK_TOO_SMALL",
                        "Eliotrope portal network only reached " + maxActivePortals + " active portals",
                        new
                        {
                            maxActivePortals,
                            expected = 3,
                            seeded = run.ScenarioSeededPortalCells.ToArray()
                        });
                }

                if (!damage)
                {
                    yield return run.Violation("ELIOTROPE_PORTAL_NETWORK_NO_PAYOFF",
                        "Eliotrope portal network scenario produced no recorded damage",
                        new { portalCasts, maxActivePortals });
                }
            }

            if (CombatRuntimeScenario.IsEliotropeBuildNetwork(run.Scenario))
            {
                if (run.ScenarioSeededPortalCells.Count > 0)
                {
                    yield return run.Violation("ELIOTROPE_BUILD_NETWORK_WAS_SEEDED",
                        "Eliotrope build-network scenario must start without seeded portals",
                        new { seeded = run.ScenarioSeededPortalCells.ToArray() });
                }

                if (portalCasts < 2)
                {
                    yield return run.Violation("ELIOTROPE_BUILD_NETWORK_TOO_FEW_PORTAL_CASTS",
                        "Eliotrope only cast " + portalCasts + " portals from an empty network",
                        new { portalCasts });
                }

                if (!castedPortalOnPortal && !damage)
                {
                    yield return run.Violation("ELIOTROPE_BUILD_NETWORK_NO_PORTAL_ON_PORTAL",
                        "Eliotrope neither attacked through its two-portal network nor rebuilt through an active portal",
                        new { portalCasts, maxActivePortals });
                }

                var unsafeExtension = FindEliotropeUnsafeNetworkExtension(run);
                if (unsafeExtension != null)
                    yield return unsafeExtension;

                if (maxActivePortals < 3 && !damage)
                {
                    yield return run.Violation("ELIOTROPE_BUILD_NETWORK_TOO_SMALL",
                        "Eliotrope build-network scenario only reached " + maxActivePortals + " active portals without finding a routed attack",
                        new { maxActivePortals, expected = 3, portalCasts });
                }

                if (!damage)
                {
                    yield return run.Violation("ELIOTROPE_BUILD_NETWORK_NO_PAYOFF",
                        "Eliotrope build-network scenario produced no recorded damage",
                        new { portalCasts, maxActivePortals });
                }

                if (CombatRuntimeScenario.IsEliotropeLongRange(run.Scenario))
                {
                    var damageTurns = new HashSet<int>(run.Actions
                        .Where(IsAdventurerDamage)
                        .Select(action => action.AdventurerTurn));
                    var firstDamageTurn = run.Actions
                        .Where(action => action != null
                            && action.Kind == "spell"
                            && action.ActorId == -1
                            && action.PortalIds != null
                            && action.PortalIds.Length >= 2
                            && damageTurns.Contains(action.AdventurerTurn))
                        .Select(action => action.AdventurerTurn)
                        .Where(turn => turn > 0)
                        .DefaultIfEmpty(int.MaxValue)
                        .Min();
                    if (firstDamageTurn > 5)
                    {
                        yield return run.Violation(
                            "ELIOTROPE_LONG_RANGE_DAMAGE_TOO_LATE",
                            "Eliotrope did not deal portal damage by adventurer turn 5",
                            new { firstDamageTurn, expectedByTurn = 5, portalCasts, maxActivePortals });
                    }
                }

                var turnsByIdle = BuildEliotropeTurnSummary(run);
                var idleTurns = turnsByIdle
                    .Where(turn => turn.AdventurerTurn > 0 && !turn.HadSpell && !turn.HadMark && !turn.HadDamage)
                    .ToList();
                var productiveTurns = turnsByIdle.Count - idleTurns.Count;

                if (idleTurns.Count >= 2 && portalCasts < 2)
                {
                    yield return run.Violation("ELIOTROPE_BUILD_NETWORK_IDLE_TURNS",
                        "Eliotrope passed " + idleTurns.Count + " idle turns without spell, mark, or damage (out of " + turnsByIdle.Count + " adventurer turns)",
                        new
                        {
                            idleTurns = idleTurns.Select(turn => turn.AdventurerTurn).ToArray(),
                            totalTurns = turnsByIdle.Count,
                            productiveTurns,
                            portalCasts,
                            maxActivePortals,
                            damage
                        });
                }

                var firstPortalTurn = turnsByIdle
                    .Where(turn => turn.AdventurerTurn > 0 && turn.HadPortalSetup)
                    .Select(turn => turn.AdventurerTurn)
                    .DefaultIfEmpty(-1)
                    .First();
                if (run.AdventurerTurnCount >= 3 && firstPortalTurn > 2 && portalCasts < 2)
                {
                    yield return run.Violation("ELIOTROPE_BUILD_NETWORK_FIRST_PORTAL_LATE",
                        "Eliotrope did not place first portal until turn " + firstPortalTurn + " (expected within first 2 turns)",
                        new
                        {
                            firstPortalTurn,
                            totalTurns = turnsByIdle.Count,
                            portalCasts,
                            maxActivePortals
                        });
                }

                if (portalCasts == 0 && run.AdventurerTurnCount >= 3)
                {
                    yield return run.Violation("ELIOTROPE_BUILD_NETWORK_NO_PORTAL_ATTEMPTS",
                        "Eliotrope never attempted to cast a portal spell across " + run.AdventurerTurnCount + " turns from an empty network",
                        new
                        {
                            turns = run.AdventurerTurnCount,
                            idleTurns = idleTurns.Select(turn => turn.AdventurerTurn).ToArray(),
                            totalActions = run.Actions.Count
                        });
                }
            }

            if (CombatRuntimeScenario.IsEliotropeAntiPassTurn(run.Scenario))
            {
                var antiPassTurns = BuildEliotropeTurnSummary(run);
                var antiPassIdle = antiPassTurns
                    .Where(turn => turn.AdventurerTurn > 0 && !turn.HadSpell && !turn.HadMark && !turn.HadDamage)
                    .ToList();

                if (antiPassIdle.Count >= 1)
                {
                    yield return run.Violation("ELIOTROPE_ANTI_PASS_IDLE_TURNS",
                        "Eliotrope had " + antiPassIdle.Count + " idle turn(s) in anti-pass-turn scenario (must always act)",
                        new
                        {
                            idleTurns = antiPassIdle.Select(turn => turn.AdventurerTurn).ToArray(),
                            totalTurns = antiPassTurns.Count,
                            portalCasts,
                            damage
                        });
                }

                if (antiPassTurns.Count(turn => turn.AdventurerTurn > 0 && turn.HadSpell) < run.AdventurerTurnCount / 2 && run.AdventurerTurnCount >= 3)
                {
                    yield return run.Violation("ELIOTROPE_ANTI_PASS_LOW_ACTIVITY",
                        "Eliotrope cast spells in fewer than half its turns (" + antiPassTurns.Count(turn => turn.HadSpell) + "/" + run.AdventurerTurnCount + ")",
                        new
                        {
                            turnsWithSpells = antiPassTurns.Count(turn => turn.HadSpell),
                            totalTurns = run.AdventurerTurnCount,
                            idleTurns = antiPassIdle.Select(turn => turn.AdventurerTurn).ToArray()
                        });
                }
            }

            if (CombatRuntimeScenario.IsEliotropeFullNetwork(run.Scenario))
            {
                if (run.ScenarioSeededPortalCells.Count < 2)
                {
                    yield return run.Violation("ELIOTROPE_FULL_NETWORK_NOT_SEEDED",
                        "Eliotrope full-network scenario did not seed two starter portals",
                        new { seeded = run.ScenarioSeededPortalCells.ToArray() });
                }

                if (maxActivePortals < FightPortalsManager.PortalsLimitPerTeam && !damage)
                {
                    yield return run.Violation("ELIOTROPE_FULL_NETWORK_TOO_SMALL",
                        "Eliotrope full-network only reached " + maxActivePortals + " portals (expected " + FightPortalsManager.PortalsLimitPerTeam + ")",
                        new
                        {
                            maxActivePortals,
                            expected = FightPortalsManager.PortalsLimitPerTeam,
                            portalCasts,
                            damage
                        });
                }

                if (!castedPortalOnPortal && !damage)
                {
                    yield return run.Violation("ELIOTROPE_FULL_NETWORK_NO_PORTAL_ON_PORTAL",
                        "Eliotrope full-network did not extend by casting Portal on an active portal cell",
                        new { portalCasts, maxActivePortals });
                }

                if (!damage)
                {
                    yield return run.Violation("ELIOTROPE_FULL_NETWORK_NO_PAYOFF",
                        "Eliotrope full-network produced no recorded damage from the portal network",
                        new { portalCasts, maxActivePortals });
                }
            }

            if (CombatRuntimeScenario.IsEliotropePortalPriority(run.Scenario))
            {
                var portalRoutedDamage = run.Actions.Count(action =>
                    action != null
                    && action.Kind == "spell"
                    && action.ActorId == -1
                    && action.PortalIds != null
                    && action.PortalIds.Length > 0);
                var directSpellCasts = run.Actions.Count(action =>
                    action != null
                    && action.Kind == "spell"
                    && action.ActorId == -1
                    && (action.PortalIds == null || action.PortalIds.Length == 0));
                var totalOffensiveCasts = portalRoutedDamage + directSpellCasts;

                if (totalOffensiveCasts >= 3 && portalRoutedDamage == 0)
                {
                    yield return run.Violation("ELIOTROPE_PORTAL_PRIORITY_NO_ROUTED_DAMAGE",
                        "Eliotrope cast " + totalOffensiveCasts + " spells but none were portal-routed despite having " + maxActivePortals + " active portals",
                        new
                        {
                            totalOffensiveCasts,
                            portalRoutedDamage,
                            directSpellCasts,
                            maxActivePortals,
                            portalCasts
                        });
                }

                if (totalOffensiveCasts >= 4 && portalRoutedDamage < totalOffensiveCasts * 0.3)
                {
                    yield return run.Violation("ELIOTROPE_PORTAL_PRIORITY_LOW_ROUTED_RATIO",
                        "Only " + portalRoutedDamage + "/" + totalOffensiveCasts + " casts were portal-routed (below 30% threshold)",
                        new
                        {
                            portalRoutedDamage,
                            totalOffensiveCasts,
                            ratio = totalOffensiveCasts > 0 ? (double)portalRoutedDamage / totalOffensiveCasts : 0,
                            maxActivePortals
                        });
                }
            }

            if (CombatRuntimeScenario.IsEliotropeMixedDamage(run.Scenario))
            {
                if (portalCasts < 2)
                {
                    yield return run.Violation("ELIOTROPE_MIXED_TOO_FEW_PORTAL_CASTS",
                        "Eliotrope mixed-damage only cast " + portalCasts + " portal(s), expected alternating setup and damage",
                        new { portalCasts });
                }

                if (!damage)
                {
                    yield return run.Violation("ELIOTROPE_MIXED_NO_DAMAGE",
                        "Eliotrope mixed-damage produced no recorded damage",
                        new { portalCasts, maxActivePortals });
                }

                var mixedTurns = BuildEliotropeTurnSummary(run);
                var turnsWithPortal = mixedTurns.Count(turn => turn.AdventurerTurn > 0 && turn.HadPortalSetup);
                var turnsWithDamage = mixedTurns.Count(turn => turn.AdventurerTurn > 0 && turn.HadDamage);
                var turnsWithSpell = mixedTurns.Count(turn => turn.AdventurerTurn > 0 && turn.HadSpell);

                if (turnsWithPortal >= 1 && turnsWithDamage == 0 && turnsWithSpell >= 3)
                {
                    yield return run.Violation("ELIOTROPE_MIXED_PORTAL_WITHOUT_DAMAGE",
                        "Eliotrope placed portals on " + turnsWithPortal + " turns but dealt no damage across " + turnsWithSpell + " spell turns",
                        new
                        {
                            turnsWithPortal,
                            turnsWithDamage,
                            turnsWithSpell,
                            portalCasts
                        });
                }
            }

            if (CombatRuntimeScenario.IsEliotropeTribulationConvulsion(run.Scenario))
            {
                var tribConvCasts = run.Actions.Count(action =>
                    action != null
                    && action.Kind == "spell"
                    && action.ActorId == -1
                    && (action.SpellId == 9374 || action.SpellId == 9376));

                if (tribConvCasts == 0)
                {
                    yield return run.Violation("ELIOTROPE_TRIBULATION_CONVULSION_NOT_USED",
                        "Eliotrope never cast Tribulation (9374) or Convulsion (9376) despite having " + run.ScenarioSeededPortalCells.Count + " seeded portals and " + maxActivePortals + " active portals",
                        new { maxActivePortals, portalCasts, damage, seeded = run.ScenarioSeededPortalCells.ToArray() });
                }

                if (tribConvCasts == 0 && portalCasts >= 2 && !damage)
                {
                    yield return run.Violation("ELIOTROPE_TRIBULATION_CONVULSION_NO_DAMAGE",
                        "Eliotrope placed " + portalCasts + " portals but never used Tribulation/Convulsion for damage payoff",
                        new { portalCasts, maxActivePortals, tribConvCasts });
                }
            }

            if (CombatRuntimeScenario.IsEliotropePortalNeutralized(run.Scenario))
            {
                // Detect portal neutralization: markActivation with Active=false affecting a seeded portal cell
                var neutralizationAdventurerTurn = -1;
                var neutralizedCellIds = new HashSet<int>();
                var neutralizedMarkIds = new HashSet<int>();
                var neutralizationActionIndexes = new Dictionary<int, int>();

                foreach (var action in run.Actions)
                {
                    if (action.Kind == "markActivation"
                        && !action.Active
                        && portalCellHistoryByMark.TryGetValue(action.MarkId, out var cellId)
                        && run.ScenarioSeededPortalCells.Contains(cellId))
                    {
                        neutralizationAdventurerTurn = action.AdventurerTurn;
                        neutralizedCellIds.Add(cellId);
                        neutralizedMarkIds.Add(action.MarkId);
                        neutralizationActionIndexes[action.MarkId] = run.Actions.IndexOf(action);

                        // Enemy-triggered deactivation may have AdventurerTurn == 0;
                        // find the most recent adventurer turnStart instead.
                        if (neutralizationAdventurerTurn == 0)
                        {
                            var actionIndex = run.Actions.IndexOf(action);
                            for (var j = actionIndex - 1; j >= 0; j--)
                            {
                                if (run.Actions[j].Kind == "turnStart" && run.Actions[j].ActorId == -1)
                                {
                                    neutralizationAdventurerTurn = run.Actions[j].AdventurerTurn;
                                    break;
                                }
                            }
                        }
                    }
                }

                if (neutralizedCellIds.Count == 0)
                {
                    yield return run.Violation("ELIOTROPE_PORTAL_NEUTRALIZED_NOT_DETECTED",
                        "No portal neutralization was detected in the portal-neutralized scenario",
                        new { seeded = run.ScenarioSeededPortalCells.ToArray() });
                }
                else
                {
                    // Rule: AI must cast a portal spell within 2 turns after neutralization
                    var replacedWithinWindow = run.Actions.Any(a =>
                        a.Kind == "spell"
                        && a.ActorId == -1
                        && IsEliotropePortalSpell(a.SpellId)
                        && a.AdventurerTurn > neutralizationAdventurerTurn
                        && a.AdventurerTurn <= neutralizationAdventurerTurn + 2);
                    var reactivatedByServer = run.Actions
                        .Select((action, index) => new { action, index })
                        .Any(entry => entry.action.Kind == "markActivation"
                            && entry.action.Active
                            && neutralizedMarkIds.Contains(entry.action.MarkId)
                            && neutralizationActionIndexes.TryGetValue(entry.action.MarkId, out var neutralizedAt)
                            && entry.index > neutralizedAt);
                    // Some headless runs omit the activation packet. A later
                    // projected cast that names the same mark is still direct
                    // runtime evidence that the server restored and reused it.
                    var reusedAfterNeutralization = run.Actions
                        .Select((action, index) => new { action, index })
                        .Any(entry => entry.action.Kind == "spell"
                            && entry.action.ActorId == -1
                            && entry.action.PortalIds != null
                            && entry.action.PortalIds.Any(portalId => neutralizedMarkIds.Contains(portalId))
                            && neutralizedMarkIds.Any(markId =>
                                neutralizationActionIndexes.TryGetValue(markId, out var neutralizedAt)
                                && entry.index > neutralizedAt));

                    if (!replacedWithinWindow
                        && !reactivatedByServer
                        && !reusedAfterNeutralization)
                    {
                        yield return run.Violation("ELIOTROPE_PORTAL_NEUTRALIZED_REPLACED",
                            "Eliotrope did not replace the neutralized portal within 2 turns (neutralized on turn " + neutralizationAdventurerTurn + ")",
                            new
                            {
                                neutralizationAdventurerTurn,
                                neutralizedCellIds = neutralizedCellIds.ToArray(),
                                portalCasts,
                                maxActivePortals
                            });

                        // Rule: if no replacement, AI must deal damage as adaptation
                        var dealtDamageAfter = run.Actions.Any(a =>
                            IsAdventurerDamage(a)
                            && a.AdventurerTurn > neutralizationAdventurerTurn);

                        if (!dealtDamageAfter)
                        {
                            yield return run.Violation("ELIOTROPE_PORTAL_NEUTRALIZED_ADAPTED",
                                "Eliotrope neither replaced the neutralized portal nor dealt damage after neutralization (turn " + neutralizationAdventurerTurn + ")",
                                new
                                {
                                    neutralizationAdventurerTurn,
                                    neutralizedCellIds = neutralizedCellIds.ToArray(),
                                    portalCasts,
                                    damage
                                });
                        }
                    }
                }
            }

            if (CombatRuntimeScenario.IsEliotropeProjectionBlocked(run.Scenario))
            {
                var blockedSummary = BuildEliotropeTurnSummary(run);
                var blockedIdleTurns = blockedSummary
                    .Where(turn => turn.AdventurerTurn > 0 && !turn.HadSpell && !turn.HadMark && !turn.HadDamage)
                    .Select(turn => turn.AdventurerTurn)
                    .ToArray();

                // ELIOTROPE_PROJECTION_BLOCKED_NO_IDLE: 2+ consecutive idle turns
                var maxConsecutiveIdle = 0;
                var currentConsecutive = 0;
                for (var turn = 1; turn <= run.AdventurerTurnCount; turn++)
                {
                    if (blockedIdleTurns.Contains(turn))
                    {
                        currentConsecutive++;
                        maxConsecutiveIdle = Math.Max(maxConsecutiveIdle, currentConsecutive);
                    }
                    else
                    {
                        currentConsecutive = 0;
                    }
                }

                if (maxConsecutiveIdle >= 2)
                {
                    yield return run.Violation("ELIOTROPE_PROJECTION_BLOCKED_NO_IDLE",
                        "Eliotrope had " + maxConsecutiveIdle + " consecutive idle turns during projection-blocked scenario (out of " + run.AdventurerTurnCount + " turns)",
                        new
                        {
                            maxConsecutiveIdle,
                            idleTurns = blockedIdleTurns,
                            totalTurns = run.AdventurerTurnCount,
                            portalCasts,
                            damage
                        });
                }

                // ELIOTROPE_PROJECTION_BLOCKED_ADAPTED: no portal casts AND no damage AND no movement
                var adventurerMoves = run.Actions.Count(IsAdventurerMove);
                if (portalCasts == 0 && !damage && adventurerMoves == 0 && run.AdventurerTurnCount >= 2)
                {
                    yield return run.Violation("ELIOTROPE_PROJECTION_BLOCKED_ADAPTED",
                        "Eliotrope did not adapt to blocked projection: no portal casts, no damage, no movement across " + run.AdventurerTurnCount + " turns",
                        new
                        {
                            portalCasts,
                            damage,
                            adventurerMoves,
                            totalTurns = run.AdventurerTurnCount,
                            maxActivePortals,
                            seeded = run.ScenarioSeededPortalCells.ToArray()
                        });
                }

                // ELIOTROPE_PROJECTION_BLOCKED_DAMAGE: zero damage
                if (!damage)
                {
                    yield return run.Violation("ELIOTROPE_PROJECTION_BLOCKED_DAMAGE",
                        "Eliotrope dealt no damage during projection-blocked scenario",
                        new { portalCasts, maxActivePortals, adventurerMoves, totalTurns = run.AdventurerTurnCount });
                }
            }
        }

        private static bool DidTargetMoveBetweenTurnStates(
            CombatRuntimeRun run,
            int adventurerTurn,
            double targetId)
        {
            var turn = run?.Turns?.FirstOrDefault(entry => entry != null
                && entry.Analyzed
                && entry.Turn == adventurerTurn);
            if (turn?.Start?.Targets == null || turn.End?.Targets == null)
                return false;

            return turn.Start.Targets.Any(start => start != null
                // Aimantation is cast on the Roublard itself (TargetId=-1),
                // but its cross can move any enemy in the affected zone. The
                // turn snapshot only contains enemies, so a changed target
                // cell is enough to prove the area placement effect.
                && (targetId == 0 || targetId == -1 || start.Id == targetId)
                && turn.End.Targets.Any(end => end != null
                    && end.Id == start.Id
                    && end.CellId != start.CellId));
        }

        private static CombatRuntimeViolation FindEliotropeUnsafeNetworkExtension(CombatRuntimeRun run)
        {
            var portalCellsByMark = new Dictionary<int, int>();
            var activePortalMarks = new HashSet<int>();
            var currentTurn = 0;
            var movedAfterNetworkReady = false;

            foreach (var action in run.Actions)
            {
                if (action == null)
                    continue;

                if (action.Kind == "turnStart" && action.ActorId == -1)
                {
                    currentTurn = action.AdventurerTurn;
                    movedAfterNetworkReady = false;
                    continue;
                }

                var activePortalCells = activePortalMarks
                    .Where(portalCellsByMark.ContainsKey)
                    .Select(markId => portalCellsByMark[markId])
                    .ToArray();

                if (IsAdventurerMove(action) && activePortalCells.Length >= 2)
                    movedAfterNetworkReady = true;

                if (action.Kind == "spell"
                    && action.ActorId == -1
                    && IsEliotropePortalSpell(action.SpellId)
                    && activePortalCells.Length >= 2)
                {
                    var castThroughNetwork = (action.PortalIds != null && action.PortalIds.Length > 0)
                        || activePortalCells.Contains(action.CellId);
                    // A direct cast is a valid extension while the team still
                    // has fewer than four active portals. The previous oracle
                    // rejected legal P3/P4 setup even when it improved the
                    // server projection and caused a false unsafe-extension
                    // failure. Once full, replacement must still go through
                    // the existing network unless runtime proves that the
                    // direct replacement improved projection and produced a
                    // routed hit within the next adventurer turn.
                    var actionIndex = run.Actions.IndexOf(action);
                    var directReplacementPayoff = actionIndex >= 0
                        && run.Actions
                            .Skip(actionIndex + 1)
                            .TakeWhile(next => next.AdventurerTurn <= currentTurn + 2)
                            .Any(next => IsAdventurerDamage(next)
                                || (next.Kind == "spell"
                                    && next.ActorId == -1
                                    && IsEliotropePortalSpell(next.SpellId)
                                    && next.PortalIds != null
                                    && next.PortalIds.Length >= 2));
                    if (!castThroughNetwork
                        && activePortalCells.Length >= FightPortalsManager.PortalsLimitPerTeam
                        && !directReplacementPayoff)
                    {
                        return run.Violation(
                            "ELIOTROPE_BUILD_NETWORK_UNSAFE_EXTENSION",
                            "Eliotrope cast Portal directly after its network was already online",
                            new
                            {
                                turn = currentTurn,
                                activePortals = activePortalCells,
                                castCell = action.CellId,
                                castThroughNetwork,
                                movedAfterNetworkReady
                            });
                    }
                }

                if (action.Kind == "mark" && action.ActorId == -1 && IsEliotropePortalSpell(action.SpellId))
                {
                    portalCellsByMark[action.MarkId] = action.CellId;
                    if (action.Active)
                        activePortalMarks.Add(action.MarkId);
                }
                else if (action.Kind == "unmark" && action.ActorId == -1)
                {
                    portalCellsByMark.Remove(action.MarkId);
                    activePortalMarks.Remove(action.MarkId);
                }
                else if (action.Kind == "markActivation" && action.ActorId == -1)
                {
                    if (action.Active && portalCellsByMark.ContainsKey(action.MarkId))
                        activePortalMarks.Add(action.MarkId);
                    else
                        activePortalMarks.Remove(action.MarkId);
                }
            }

            return null;
        }

        private sealed class EliotropeTurnSummary
        {
            public int AdventurerTurn;
            public bool HadSpell;
            public bool HadMark;
            public bool HadDamage;
            public bool HadPortalSetup;
        }

        private static List<EliotropeTurnSummary> BuildEliotropeTurnSummary(CombatRuntimeRun run)
        {
            var turns = new Dictionary<int, EliotropeTurnSummary>();
            foreach (var action in run.Actions)
            {
                if (action == null || action.AdventurerTurn <= 0)
                    continue;

                if (!turns.TryGetValue(action.AdventurerTurn, out var summary))
                {
                    summary = new EliotropeTurnSummary { AdventurerTurn = action.AdventurerTurn };
                    turns[action.AdventurerTurn] = summary;
                }

                if (action.Kind == "spell" && action.ActorId == -1)
                {
                    summary.HadSpell = true;
                    if (IsEliotropePortalSpell(action.SpellId))
                        summary.HadPortalSetup = true;
                }

                if (action.Kind == "mark" && action.ActorId == -1 && IsEliotropePortalSpell(action.SpellId))
                {
                    summary.HadMark = true;
                    summary.HadPortalSetup = true;
                }

                if (IsAdventurerDamage(action))
                    summary.HadDamage = true;
            }

            return turns.Values.OrderBy(turn => turn.AdventurerTurn).ToList();
        }

        private static bool IsEliotropePortalSpell(int spellId)
        {
            return EliotropePortalController.IsPortalSpell(spellId);
        }

        private static bool IsObservedEnemyDamageCast(
            CombatRuntimeRun run,
            CombatRuntimeAction cast)
        {
            var targetWasEnemy = run.Turns.Any(turn => turn != null
                && turn.Analyzed
                && turn.Turn == cast.AdventurerTurn
                && ((turn.Start?.Targets?.Any(target => target.Id == cast.TargetId) ?? false)
                    || (turn.End?.Targets?.Any(target => target.Id == cast.TargetId) ?? false)));
            if (!targetWasEnemy)
                return false;

            var castIndex = run.Actions.IndexOf(cast);
            if (castIndex < 0)
                return false;

            for (var index = castIndex + 1; index < run.Actions.Count; index++)
            {
                var next = run.Actions[index];
                if (next == null)
                    continue;

                if (next.AdventurerTurn > 0 && next.AdventurerTurn != cast.AdventurerTurn)
                    break;

                // Attribute only the effects emitted by this cast. A later
                // spell on the same target must prove its own damage.
                if (next.Kind == "spell" && next.ActorId == -1)
                    break;

                if (next.AdventurerTurn == cast.AdventurerTurn
                    && next.TargetId == cast.TargetId
                    && IsAdventurerDamage(next))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsIopBoost(CombatRuntimeRun run, CombatRuntimeAction action)
        {
            if (action == null || action.Kind != "spell" || action.ActorId != -1)
                return false;

            if (action.SpellId == 153)
                return true;

            if (action.SpellId == 145 && run.Element != ElementType.Air)
                return true;

            return false;
        }

        internal static bool HasFastDamagePayoff(CombatRuntimeRun run, IReadOnlyList<CombatRuntimeAction> actions, int boostIndex)
        {
            if (IsUsefulDivineAllyBuff(run, actions, boostIndex))
                return true;

            if (IsFreeDivineSelfFiller(run, actions, boostIndex))
                return true;

            var adventurerMoves = 0;
            for (var i = boostIndex + 1; i < actions.Count; i++)
            {
                var action = actions[i];
                if (IsAdventurerDamage(action))
                    return true;

                // A damage spell can push its caster before the life-loss message.
                // Count the enemy-targeted cast as the immediate payoff so that
                // the forced slide is not mistaken for a second positioning move.
                if (IsEnemyTargetedIopSpell(run, action))
                {
                    return true;
                }

                if (IsIopBoost(run, action))
                    return false;

                if (IsAdventurerMove(action))
                {
                    adventurerMoves++;
                    if (adventurerMoves >= 2)
                        return false;
                }
            }

            return false;
        }

        private static bool IsEnemyTargetedIopSpell(
            CombatRuntimeRun run,
            CombatRuntimeAction action)
        {
            return action != null
                && action.Kind == "spell"
                && action.ActorId == -1
                // The harness owner has a positive fighter id while spawned
                // opponents commonly use negative ids. Both are enemies of
                // the adventurer; only 0/no-target and -1/self are excluded.
                && action.TargetId != 0
                && action.TargetId != -1
                && !IsIopBoost(run, action);
        }

        private static bool IsFreeDivineSelfFiller(CombatRuntimeRun run, IReadOnlyList<CombatRuntimeAction> actions, int boostIndex)
        {
            if (run == null || actions == null || boostIndex < 0 || boostIndex >= actions.Count)
                return false;

            var boost = actions[boostIndex];
            if (boost == null
                || boost.SpellId != 145
                || boost.TargetId != -1
                || run.Element == ElementType.Air)
            {
                return false;
            }

            var turn = actions
                .Take(boostIndex + 1)
                .Where(action => action != null && action.Kind == "turnStart" && action.ActorId == -1)
                .Select(action => action.AdventurerTurn)
                .LastOrDefault();
            var probe = run.IopTurnProbes.FirstOrDefault(entry => entry != null && entry.Turn == turn);
            return probe != null && !probe.CanDamageAfterNormalMove;
        }

        private static bool HasAdventurerActionAfterTurnStart(IReadOnlyList<CombatRuntimeAction> actions, int turn)
        {
            if (actions == null || turn <= 0)
                return false;

            var startIndex = -1;
            for (var index = 0; index < actions.Count; index++)
            {
                var action = actions[index];
                if (action != null
                    && action.Kind == "turnStart"
                    && action.ActorId == -1
                    && action.AdventurerTurn == turn)
                {
                    startIndex = index;
                    break;
                }
            }

            if (startIndex < 0)
                return false;

            for (var index = startIndex + 1; index < actions.Count; index++)
            {
                var action = actions[index];
                if (action == null)
                    continue;

                if (action.Kind == "turnStart" && action.ActorId == -1)
                    return false;

                if (action.ActorId == -1
                    && (action.Kind == "spell" || action.Kind == "move" || action.Kind == "buff"))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsUsefulDivineAllyBuff(CombatRuntimeRun run, IReadOnlyList<CombatRuntimeAction> actions, int boostIndex)
        {
            if (run == null || actions == null || boostIndex < 0 || boostIndex >= actions.Count)
                return false;

            var boost = actions[boostIndex];
            if (boost == null
                || boost.SpellId != 145
                || run.Element == ElementType.Air)
            {
                return false;
            }

            for (var i = boostIndex + 1; i < actions.Count && i <= boostIndex + 6; i++)
            {
                var action = actions[i];
                if (action == null)
                    continue;

                if (action.Kind == "buff"
                    && action.ActorId == -1
                    && action.SpellId == 145
                    && action.TargetId != -1)
                {
                    return true;
                }

                if (IsAdventurerDamage(action))
                    return true;
            }

            return false;
        }

        private static bool IsAdventurerMove(CombatRuntimeAction action)
        {
            return action != null
                && action.Kind == "move"
                && action.ActorId == -1
                // A slide/exchange is forced movement emitted by the fight
                // engine. The target can be the adventurer (-1), but it is
                // not a movement selected by the AI and must not count as
                // route progress or an action after Neutral.
                && !(action.Display ?? string.Empty).StartsWith("slide ", StringComparison.OrdinalIgnoreCase)
                && !(action.Display ?? string.Empty).StartsWith("exchange ", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsEliotropePlannerAction(CombatRuntimeAction action)
        {
            if (action == null || action.ActorId != -1)
                return false;

            // Resource snapshots/bookkeeping are emitted around Neutral. They
            // describe the result of the turn and are not choices made by the
            // planner, so they cannot violate the "Neutral is last" rule.
            if (action.Kind != "spell" && action.Kind != "move")
                return false;

            if (action.Kind == "spell")
                return action.AdventurerTurn > 0;

            return IsAdventurerMove(action);
        }

        private static bool IsAdventurerDamage(CombatRuntimeAction action)
        {
            // A negative lifeLost on an enemy is the companion's life-steal or
            // absorb bookkeeping, not damage dealt by the adventurer.
            if (HasLifeLoss(action)
                && action.ActorId == -1
                && action.TargetId != -1
                && action.Loss > 0)
            {
                return true;
            }

            // A portal-routed attack can first remove an enemy shield without
            // producing a lifeLost message.  That is still a real offensive
            // payoff and must close the "many portals without damage" window.
            return action != null
                && action.Kind == "shield"
                && action.ActorId == -1
                && action.TargetId != -1
                && (action.Loss > 0 || action.Delta > 0);
        }

        private static bool DidRoublardMoveEnemyIntoSeededWall(
            CombatRuntimeRun run,
            IEnumerable<CombatRuntimeAction> placementMoves)
        {
            if (run?.ScenarioSeededBombCells == null || run.ScenarioSeededBombCells.Count < 2)
                return false;

            var first = new MapPoint((short)run.ScenarioSeededBombCells[0]);
            var second = new MapPoint((short)run.ScenarioSeededBombCells[1]);
            var wallCells = new System.Collections.Generic.HashSet<int>(
                first.GetCellsOnLineBetween(second)
                    .Select(point => (int)point.CellId)
                    .Where(cellId => cellId != first.CellId && cellId != second.CellId));

            return run.FinalEnemyCellId >= 0 && wallCells.Contains(run.FinalEnemyCellId)
                || (placementMoves ?? Enumerable.Empty<CombatRuntimeAction>()).Any(move => move != null
                && wallCells.Contains(move.EndCellId));
        }

        private static bool DidRoublardCreateFinalBombWallThroughEnemy(CombatRuntimeRun run)
        {
            if (run?.FinalOwnedBombCells == null || run.FinalOwnedBombCells.Count < 2 || run.FinalEnemyCellId < 0)
                return false;

            for (var firstIndex = 0; firstIndex < run.FinalOwnedBombCells.Count; firstIndex++)
            {
                var first = new MapPoint((short)run.FinalOwnedBombCells[firstIndex]);
                for (var secondIndex = firstIndex + 1; secondIndex < run.FinalOwnedBombCells.Count; secondIndex++)
                {
                    var second = new MapPoint((short)run.FinalOwnedBombCells[secondIndex]);
                    if (first.ManhattanDistanceTo(second) <= SummonedBomb.WallMinSize
                        || first.ManhattanDistanceTo(second) > SummonedBomb.WallMaxSize + 1)
                    {
                        continue;
                    }

                    if (first.GetCellsOnLineBetween(second)
                        .Any(point => point != null && point.CellId == run.FinalEnemyCellId))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool DidRoublardAimantationTriggerWallDamage(CombatRuntimeRun run)
        {
            if (run?.Actions == null)
                return false;

            var castIndex = run.Actions.FindIndex(action => action != null
                && action.Kind == "spell"
                && action.ActorId == -1
                && (action.SpellId == RoublardAimantationSpellId
                    || action.SpellId == 2801));
            if (castIndex < 0)
                return false;

            var castTurn = run.Actions[castIndex].AdventurerTurn;
            var aftermath = run.Actions
                .Skip(castIndex + 1)
                .TakeWhile(action => action == null || action.AdventurerTurn <= castTurn)
                .Where(action => action != null && action.AdventurerTurn == castTurn)
                .ToArray();
            return aftermath.Any(action => action.Kind == "mark" && SummonedBomb.IsWallSpellId(action.SpellId))
                && aftermath.Any(IsAdventurerDamage);
        }

        private static bool HasSummonerDamage(CombatRuntimeRun run)
        {
            return run != null
                && (run.Breed == PlayableBreedEnum.Osamodas || run.Breed == PlayableBreedEnum.Sadida)
                && run.Actions.Any(action => action != null
                    && action.Kind == "lifeLost"
                    && action.ActorId < -1
                    && HasLifeLoss(action));
        }

        private static bool HasSramTrapSetup(CombatRuntimeRun run)
        {
            return run != null
                && run.Breed == PlayableBreedEnum.Sram
                && run.Actions.Any(action => action != null
                    && action.Kind == "spell"
                    && action.ActorId == -1
                    && (action.SpellId == 65 || action.SpellId == 71 || action.SpellId == 77));
        }

        private static int CountPrimaryEliotropeTurns(CombatRuntimeRun run)
        {
            if (run == null)
                return 0;

            var detailedTurns = (run.Turns ?? new List<CombatRuntimeTurn>())
                .Count(turn => turn != null && turn.Analyzed && turn.ActorId == -1d);
            return detailedTurns > 0
                ? detailedTurns
                : run.AdventurerTurnCount;
        }
    }

    public sealed class CombatRuntimeReport
    {
        public const int MinimumFullProofTurns = 3;
        public const string RulesVersion = "adventurer-tactical-engine-v2";

        public string Verdict { get; set; }
        public CombatRuntimeOptions Options { get; set; }
        public List<CombatRuntimeRun> Runs { get; set; } = new List<CombatRuntimeRun>();
        public CombatRuntimeBatchStats CombatStats { get; set; }
        public List<CombatRuntimeViolation> Violations { get; set; } = new List<CombatRuntimeViolation>();
        public List<CombatRuntimeStall> Stalls { get; set; } = new List<CombatRuntimeStall>();
        public string[] Summary { get; set; }
        public string[] ShortTrace { get; set; }

        public static string BuildVerdict(CombatRuntimeOptions options, IReadOnlyCollection<CombatRuntimeViolation> violations)
        {
            if (violations != null && violations.Count > 0)
                return options != null && options.TraceMode ? "runtime-error" : "fail";

            return options != null && options.TraceMode ? "observed" : "pass";
        }

        public static string BuildVerdict(
            CombatRuntimeOptions options,
            IReadOnlyList<CombatRuntimeRun> runs,
            IReadOnlyCollection<CombatRuntimeViolation> violations)
        {
            var baseVerdict = BuildVerdict(options, violations);
            if (baseVerdict == "pass"
                && runs != null
                && runs.Any(run => run != null && run.ProofClass == "SMOKE_ONLY"))
            {
                return "SMOKE_ONLY";
            }

            return baseVerdict;
        }

        public static string BuildRunVerdict(CombatRuntimeOptions options, CombatRuntimeRun run)
        {
            if (run == null)
                return options != null && options.TraceMode ? "runtime-error" : "fail";

            var baseVerdict = BuildVerdict(options, run.Violations);
            if (baseVerdict == "pass" && run.ProofClass == "SMOKE_ONLY")
                return "SMOKE_ONLY";

            return baseVerdict;
        }

        public static void EnrichRunMetadata(CombatRuntimeRun run, CombatRuntimeOptions options)
        {
            if (run == null)
                return;

            run.RulesVersion = RulesVersion;
            run.AnalyzedTurnCount = (run.Turns ?? new List<CombatRuntimeTurn>())
                .Count(turn => turn != null && turn.Analyzed);
            var fightEnded = run.FightEndedBeforeRequestedTurns
                && string.Equals(run.StopReason, "fight-ended", StringComparison.OrdinalIgnoreCase);
            var earlyEnemyDefeatWithAction = fightEnded
                && run.FinalEnemyLife <= 0
                && (run.Actions ?? new List<CombatRuntimeAction>()).Any(action => action != null
                    && (action.ActorId < 0 || action.AdventurerActorId < 0)
                    && (action.Kind == "spell"
                        || action.Kind == "move"
                        || action.Kind == "summon"
                        || action.Kind == "buff"
                        || action.Kind == "mark"));
            var verifiedEarlyFightEnd = fightEnded
                && (run.AnalyzedTurnCount >= 2 || earlyEnemyDefeatWithAction);
            run.ProofClass = run.AnalyzedTurnCount < MinimumFullProofTurns
                && !verifiedEarlyFightEnd
                ? "SMOKE_ONLY"
                : "FULL";
            run.SourceRevision = ResolveRuntimeRevision();
            run.WorldServerDllHash = ComputeWorldServerDllHash();
            run.AlliedComposition = FormatComposition(options?.ResolveAlliedTeam());
            run.EnemyComposition = FormatComposition(options?.ResolveEnemyTeam());
            run.Placement = "map=" + run.MapId
                + " owner=" + run.OwnerCellId
                + " adventurer=" + run.RequestedAdventurerCellId
                + " prepAdventurer=" + run.PrepAdventurerCellId
                + " enemy=" + run.RequestedEnemyCellId
                + " opponent=" + run.RequestedOpponentCellId
                + " smartPrep=" + (options != null && options.SmartPrepPlacement ? "on" : "off");

            run.ActorVerdicts.Clear();
            var analyzedTurns = (run.Turns ?? new List<CombatRuntimeTurn>())
                .Where(turn => turn != null && turn.Analyzed && turn.ActorId != 0)
                .GroupBy(turn => turn.ActorId);
            foreach (var group in analyzedTurns)
            {
                var first = group.OrderBy(turn => turn.TimelineTurn).FirstOrDefault();
                var actorViolations = (run.Violations ?? new List<CombatRuntimeViolation>())
                    .Where(violation => violation != null && violation.ActorId == group.Key)
                    .ToList();
                run.ActorVerdicts.Add(new CombatRuntimeActorVerdict
                {
                    ActorId = group.Key,
                    ActorName = first?.ActorName,
                    ActorRole = first?.ActorRole,
                    ActorBreed = first?.ActorBreed,
                    ActorElement = first?.ActorElement,
                    AnalyzedTurns = group.Count(),
                    Violations = actorViolations.Select(violation => violation.Code).Distinct().ToList(),
                    Verdict = actorViolations.Count > 0
                        ? "fail"
                        : group.Count() < MinimumFullProofTurns && !verifiedEarlyFightEnd
                            ? "SMOKE_ONLY"
                            : "pass"
                });
            }

            run.TeamVerdict = run.Violations != null && run.Violations.Count > 0
                ? "fail"
                : run.ProofClass;

            run.IntelligenceStats.Clear();
            foreach (var group in analyzedTurns)
            {
                var first = group.OrderBy(turn => turn.TimelineTurn).FirstOrDefault();
                run.IntelligenceStats.Add(CombatRuntimeIntelligenceStats.Build(
                    group.Key,
                    first?.ActorName,
                    first?.ActorBreed,
                    run.Turns,
                    run.Actions));
            }
        }

        private static string FormatComposition(IReadOnlyList<CombatRuntimeTeamMember> team)
        {
            if (team == null || team.Count == 0)
                return "none";

            return string.Join(",", team.Select(member =>
                member.Breed + ":" + member.Element + ":lvl" + member.Level));
        }

        private static string ResolveRuntimeRevision()
        {
            var configured = Environment.GetEnvironmentVariable("SOLOFUS_REVISION");
            if (!string.IsNullOrWhiteSpace(configured))
                return configured;

            var assembly = typeof(CombatRuntimeCli).Assembly;
            return (assembly.GetName().Version ?? new Version(0, 0, 0, 0)).ToString();
        }

        private static string ComputeWorldServerDllHash()
        {
            try
            {
                var path = typeof(CombatRuntimeCli).Assembly.Location;
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    return "unavailable";

                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(path))
                {
                    return string.Concat(sha.ComputeHash(stream).Select(value => value.ToString("x2")));
                }
            }
            catch
            {
                return "unavailable";
            }
        }

        public static string[] BuildSummary(CombatRuntimeOptions options, IReadOnlyList<CombatRuntimeRun> runs, IReadOnlyList<CombatRuntimeViolation> violations)
        {
            var stalls = runs
                .Where(run => run != null)
                .SelectMany(run => run.StallReports)
                .ToList();
            var lines = new List<string>
            {
                "CombatRuntime runs=" + runs.Count +
                " verdict=" + BuildVerdict(options, runs, violations) +
                " proof=" + string.Join(",", runs.Where(run => run != null)
                    .Select(run => run.ProofClass).Distinct()) +
                " analyzed_turns=" + runs.Where(run => run != null)
                    .Sum(run => run.AnalyzedTurnCount) +
                " seed=" + string.Join(",", runs.Where(run => run != null)
                    .Select(run => run.Seed.HasValue ? run.Seed.Value.ToString() : "none")) +
                " breed=" + (options.AllBreeds ? "all" : options.BreedName) +
                " element=" + (options.AllElements ? "all" : options.ElementName) +
                " scenario=" + options.Scenario +
                " opponent=" + (options.MonsterId > 0
                    ? "monster:" + options.MonsterId + ":grade:" + options.MonsterGrade + ":count:" + options.EffectiveEnemyMonsterCount
                    : options.AdventurerDuel
                        ? "adventurer:" + options.ResolvedOpponentBreedName + ":" + options.ResolvedOpponentElementName + ":level:" + options.OpponentLevel + ":count:" + options.EffectiveEnemyAdventurerCount
                        : "owner") +
                " allied_adventurers=" + Math.Max(1, options.AlliedAdventurerCount) +
                " allied_monsters=" + options.AlliedMonsterCount +
                " enemy_adventurers=" + options.EffectiveEnemyAdventurerCount +
                " enemy_monsters=" + options.EffectiveEnemyMonsterCount +
                " map=" + options.MapId +
                " cell=" + options.CellId +
                " turns=" + options.Turns +
                " stalls=" + stalls.Count
            };

            foreach (var violation in violations.Take(20))
            {
                var actor = violation.ActorName
                    ?? violation.ActorBreed
                    ?? violation.ActorRole;
                lines.Add("- " + violation.Code + " run=" + violation.Iteration + " breed=" + violation.Breed + " element=" + violation.Element
                    + (string.IsNullOrWhiteSpace(actor) ? string.Empty : " actor=" + actor + " timeline=" + violation.TimelineTurn)
                    + " " + violation.Message);
            }

            foreach (var stall in stalls.Take(20))
                lines.Add("- stall " + stall.Code + " actor=" + (stall.ActorName ?? stall.ActorRole ?? "combat") +
                          " timeline=" + stall.StartTimelineTurn + "-" + stall.EndTimelineTurn + " " + stall.Message);

            return lines.ToArray();
        }

        public static string[] BuildShortTrace(IReadOnlyList<CombatRuntimeRun> runs)
        {
            if (runs == null)
                return new string[0];

            return runs
                .Where(run => run != null)
                .SelectMany(run => run.Turns.Select(turn =>
                    "run=" + run.Iteration +
                    " timeline=" + turn.TimelineTurn +
                    " turn=" + turn.Turn +
                    ActorPrefix(turn) +
                    " " + FormatState("start", turn.Start) +
                    " decisions=" + FormatEntries(turn.Decisions) +
                    " actions=" + FormatEntries(turn.Actions.Select(FormatAction)) +
                    " " + FormatState("end", turn.End) +
                    " reason=" + turn.EndReason))
                .ToArray();
        }

        private static string ActorPrefix(CombatRuntimeTurn turn)
        {
            if (turn == null || (string.IsNullOrWhiteSpace(turn.ActorName) && string.IsNullOrWhiteSpace(turn.ActorRole)))
                return string.Empty;

            return " actor=" + (turn.ActorName ?? "unknown") + ":" + (turn.ActorRole ?? "adventurer");
        }

        internal static string SerializeOnceForOutput(
            CombatRuntimeReport report,
            Func<CombatRuntimeReport, string> serializer,
            Action<string> persist)
        {
            if (serializer == null)
                throw new ArgumentNullException(nameof(serializer));

            var json = serializer(report);
            persist?.Invoke(json);
            return json;
        }

        public static void WriteWorkflowReport(CombatRuntimeReport report, string json)
        {
            try
            {
                var root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".workflow", "combat-runtime");
                Directory.CreateDirectory(root);
                var requestedName = report?.Options?.ReportName ?? "summary";
                var safeName = new string(requestedName
                    .Where(character => char.IsLetterOrDigit(character) || character == '-' || character == '_')
                    .ToArray());
                if (string.IsNullOrWhiteSpace(safeName))
                    safeName = "summary";
                File.WriteAllText(Path.Combine(root, safeName + ".json"), json ?? string.Empty);
                File.WriteAllLines(
                    Path.Combine(root, safeName + ".md"),
                    (report.Summary ?? new string[0]).Concat(report.ShortTrace ?? new string[0]));
            }
            catch
            {
                // Runtime proof file output is useful, but the JSON returned to the caller is the source of truth.
            }
        }

        private static string FormatState(string label, CombatRuntimeActorState state)
        {
            return label +
                   " cell=" + (state?.CellId ?? -1) +
                   " AP=" + (state?.Ap ?? 0) +
                   " MP=" + (state?.Mp ?? 0) +
                   " HP=" + (state?.LifePoints ?? 0);
        }

        private static string FormatEntries(IEnumerable<string> entries)
        {
            var values = entries?.Where(entry => !string.IsNullOrWhiteSpace(entry)).ToArray() ?? new string[0];
            return values.Length == 0 ? "none" : string.Join(" | ", values);
        }

        private static string FormatAction(CombatRuntimeAction action)
        {
            if (action == null)
                return null;

            var costs = new List<string>();
            if (action.ApCost > 0)
                costs.Add("AP=" + action.ApCost);
            if (action.MpCost > 0)
                costs.Add("MP=" + action.MpCost);

            return action.Display + (costs.Count == 0 ? string.Empty : " cost=" + string.Join("/", costs));
        }
    }

    internal static class CombatRuntimeEdgeScenario
    {
        private const string BlockedLineOfSight = "adventurer-blocked-los";
        private const string AlliedBlocker = "edge-allied-blocker";
        private const string FarTarget = "edge-far-target";
        private const string NarrowCorridor = "edge-narrow-corridor";
        private const string Gravity = "edge-gravity";
        private const string SelfInvisible = "edge-self-invisible";
        private const string Carried = "edge-carried";
        private const string HeavyDebuff = "edge-heavy-debuff";

        internal static bool IsGravity(string scenario) => Matches(scenario, Gravity);
        internal static bool IsSelfInvisible(string scenario) => Matches(scenario, SelfInvisible);
        internal static bool IsCarried(string scenario) => Matches(scenario, Carried);
        internal static bool IsHeavyDebuff(string scenario) => Matches(scenario, HeavyDebuff);

        private static bool Matches(string scenario, string expected)
        {
            return string.Equals(scenario, expected, StringComparison.OrdinalIgnoreCase);
        }

        public static void Apply(
            CombatRuntimeOptions options,
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor adventurer,
            FightActor enemy)
        {
            if (options == null
                || run == null
                || fight?.Map?.Cells == null
                || adventurer?.Cell == null
                || enemy?.Cell == null)
            {
                return;
            }

            if (string.Equals(
                options.Scenario,
                FarTarget,
                StringComparison.OrdinalIgnoreCase))
            {
                ApplyFarTargetPlacement(fight, adventurer, enemy, 12);
            }

            if (string.Equals(
                options.Scenario,
                NarrowCorridor,
                StringComparison.OrdinalIgnoreCase))
            {
                ApplyNarrowCorridorPlacement(run, fight, adventurer, enemy);
            }

            run.ScenarioStartDistance = (int)new MapPoint(adventurer.Cell)
                .ManhattanDistanceTo(new MapPoint(enemy.Cell));

            if (string.Equals(
                options.Scenario,
                BlockedLineOfSight,
                StringComparison.OrdinalIgnoreCase))
            {
                var isDuel = fight is FightDuel;
                var initiallyVisible = fight.CanBeSeen(
                    adventurer.Cell,
                    enemy.Cell,
                    false,
                    adventurer);
                if (initiallyVisible && !isDuel)
                {
                    // CombatRuntimeScenario.Apply is intentionally limited to
                    // FightDuel because the other fixtures seed duel-only
                    // mechanics.  The blocked-LOS stress case is also run
                    // against a real monster, so apply just this geometry
                    // fixture here with the actual enemy as its target.
                    CombatRuntimeScenario.TryApplyBlockedLineOfSightPlacement(
                        fight,
                        enemy,
                        adventurer);
                }

                if (isDuel
                    && fight.CanBeSeen(adventurer.Cell, enemy.Cell, false, adventurer))
                {
                    CombatRuntimeScenario.TryApplyBlockedLineOfSightPlacement(
                        fight,
                        enemy,
                        adventurer);
                }

                run.ScenarioLineOfSightBlocked = !fight.CanBeSeen(
                    adventurer.Cell,
                    enemy.Cell,
                    false,
                    adventurer);

                if (!run.ScenarioLineOfSightBlocked && !isDuel)
                {
                    run.Violations.Add(run.Violation(
                        "ADVENTURER_BLOCKED_LOS_SETUP_FAILED",
                        "Could not place the adventurer behind an obstacle with a reachable line-of-sight opening",
                        new
                        {
                            adventurerCell = adventurer.Cell?.Id ?? -1,
                            enemyCell = enemy.Cell?.Id ?? -1
                        }));
                }
            }

            if (string.Equals(
                options.Scenario,
                AlliedBlocker,
                StringComparison.OrdinalIgnoreCase))
            {
                SeedAlliedSummonBlocker(run, fight, adventurer, enemy);
            }

            if (IsGravity(options.Scenario))
            {
                run.ScenarioGravityApplied = ApplyPermanentState(
                    adventurer,
                    SpellStatesEnum.PESANTEUR_7);
            }

            if (IsSelfInvisible(options.Scenario))
            {
                adventurer.SetInvisibilityState(
                    GameActionFightInvisibilityStateEnum.INVISIBLE,
                    adventurer);
                run.ScenarioSelfInvisibleApplied = adventurer.VisibleState
                    == GameActionFightInvisibilityStateEnum.INVISIBLE;
            }

            if (IsCarried(options.Scenario))
                SeedCarrier(run, fight, adventurer);

            if (IsHeavyDebuff(options.Scenario))
                ApplyHeavyDebuff(run, adventurer);

        }

        private static bool ApplyPermanentState(
            FightActor actor,
            SpellStatesEnum stateId)
        {
            return ApplyPermanentState(actor, (int)stateId);
        }

        internal static bool ApplyPermanentState(
            FightActor actor,
            int stateId)
        {
            if (actor?.Cell == null)
                return false;

            var state = SpellManager.Instance.GetSpellState((uint)stateId);
            if (state == null)
                return false;

            var spell = actor.Spells.Values.FirstOrDefault(entry => entry != null);
            if (spell == null)
                return false;

            var effect = new AddState(
                new EffectDice(
                    (short)EffectsEnum.Effect_AddState,
                    (short)state.Id,
                    0,
                    0,
                    new EffectBase()),
                actor,
                null,
                actor.Cell,
                false);
            var buff = new StateBuff(
                actor.PopNextBuffId(),
                actor,
                actor,
                effect,
                spell,
                FightDispellableEnum.DISPELLABLE_BY_DEATH,
                state)
            {
                Duration = -1000
            };

            return actor.AddBuff(buff, true) && actor.HasState((int)stateId);
        }

        private static void SeedCarrier(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor adventurer)
        {
            var carrierCell = new MapPoint(adventurer.Cell)
                .GetAdjacentCells()
                .Where(point => point != null
                    && point.CellId >= 0
                    && point.CellId < fight.Map.Cells.Length)
                .Select(point => fight.Map.Cells[point.CellId])
                .FirstOrDefault(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.GetOneFighter(cell) == null);
            var monster = MonsterManager.Instance.GetMonsterGrade(
                (int)MonsterIdEnum.BOUFTOU,
                1);
            var carrier = AddAlliedSummon(fight, adventurer, monster, carrierCell);
            if (carrier == null)
                return;

            run.ScenarioCarrierActorId = carrier.Id;
            run.ScenarioCarriedApplied = carrier.CarryActor(
                adventurer,
                new EffectBase(),
                new Spell(693, 1),
                null);
        }

        private static void ApplyHeavyDebuff(
            CombatRuntimeRun run,
            CompanionActor adventurer)
        {
            SetTotal(adventurer.Stats[PlayerFields.AP], 6);
            SetTotal(adventurer.Stats[PlayerFields.MP], 2);
            SetTotal(adventurer.Stats[PlayerFields.Range], -6);
            run.ScenarioDebuffedAp = adventurer.Stats[PlayerFields.AP].Total;
            run.ScenarioDebuffedMp = adventurer.Stats[PlayerFields.MP].Total;
            run.ScenarioDebuffedRange = adventurer.Stats[PlayerFields.Range].Total;
        }

        private static void SetTotal(StatsData stat, int requestedTotal)
        {
            if (stat == null)
                return;

            // Some companion characteristics recalculate a derived point when
            // their modification event fires. Re-apply only the remaining
            // delta so the runtime value, not the backing field, is exact.
            for (var attempt = 0; attempt < 3 && stat.Total != requestedTotal; attempt++)
                stat.Additional += requestedTotal - stat.Total;
        }

        private static void ApplyFarTargetPlacement(
            IFight fight,
            CompanionActor adventurer,
            FightActor enemy,
            int minimumDistance)
        {
            var startPoint = new MapPoint(adventurer.Cell);
            var targetCell = fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && (fight.GetOneFighter(cell) == null
                        || fight.GetOneFighter(cell) == enemy))
                .Where(cell => startPoint.ManhattanDistanceTo(new MapPoint(cell))
                    >= minimumDistance)
                .OrderBy(cell => startPoint.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .FirstOrDefault(cell => FindGeometryPath(
                    fight,
                    adventurer.Cell.Id,
                    cell.Id,
                    -1) != null);
            if (targetCell != null)
                enemy.Position.Cell = targetCell;
        }

        private static void ApplyNarrowCorridorPlacement(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor adventurer,
            FightActor enemy)
        {
            var monster = MonsterManager.Instance.GetMonsterGrade(
                (int)MonsterIdEnum.BOUFTOU,
                1);
            if (monster == null)
                return;

            foreach (var startCell in fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && (fight.GetOneFighter(cell) == null
                        || fight.GetOneFighter(cell) == adventurer))
                .OrderBy(cell => cell.Id))
            {
                var neighbors = GetWalkableNeighborIds(fight, startCell.Id)
                    .Distinct()
                    .Select(cellId => fight.Map.Cells[cellId])
                    .Where(cell => cell != null
                        && (fight.GetOneFighter(cell) == null
                            || fight.GetOneFighter(cell) == adventurer))
                    .ToArray();
                if (neighbors.Length < 2)
                    continue;

                var enemyPoint = new MapPoint(enemy.Cell);
                var exitCell = neighbors
                    .Where(cell => FindGeometryPath(
                        fight,
                        cell.Id,
                        enemy.Cell.Id,
                        -1) != null)
                    .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(enemyPoint))
                    .ThenBy(cell => cell.Id)
                    .FirstOrDefault();
                if (exitCell == null)
                    continue;

                adventurer.Position.Cell = startCell;
                var blockerCount = 0;
                foreach (var blockerCell in neighbors.Where(cell => cell.Id != exitCell.Id))
                {
                    if (AddAlliedSummon(
                        fight,
                        adventurer,
                        monster,
                        blockerCell) != null)
                    {
                        blockerCount++;
                    }
                }

                if (blockerCount == 0)
                    continue;

                run.ScenarioCorridorExitCellId = exitCell.Id;
                run.ScenarioCorridorBlockerCount = blockerCount;
                run.ScenarioCorridorOpenExitCount = 1;
                return;
            }
        }

        private static void SeedAlliedSummonBlocker(
            CombatRuntimeRun run,
            IFight fight,
            CompanionActor adventurer,
            FightActor enemy)
        {
            var enemyPoint = new MapPoint(enemy.Cell);
            var startDistance = new MapPoint(adventurer.Cell)
                .ManhattanDistanceTo(enemyPoint);
            var blockerCell = new MapPoint(adventurer.Cell)
                .GetAdjacentCells()
                .Where(point => point != null
                    && point.CellId >= 0
                    && point.CellId < fight.Map.Cells.Length)
                .Select(point => fight.Map.Cells[point.CellId])
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fight.GetOneFighter(cell) == null)
                .Where(cell => new MapPoint(cell).ManhattanDistanceTo(enemyPoint) < startDistance)
                .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(enemyPoint))
                .ThenBy(cell => cell.Id)
                .FirstOrDefault();
            var monster = MonsterManager.Instance.GetMonsterGrade(
                (int)MonsterIdEnum.BOUFTOU,
                1);
            if (blockerCell == null || monster == null)
            {
                run.Violations.Add(run.Violation(
                    "EDGE_ALLIED_BLOCKER_SETUP_FAILED",
                    "Could not place an allied summon on the forward path",
                    new
                    {
                        adventurerCell = adventurer.Cell?.Id ?? -1,
                        enemyCell = enemy.Cell?.Id ?? -1
                    }));
                return;
            }

            var summon = AddAlliedSummon(
                fight,
                adventurer,
                monster,
                blockerCell);
            run.ScenarioAlliedBlockerCellId = blockerCell.Id;
            run.ScenarioAlliedBlockerIsSummoned =
                summon != null && summon.IsSummoned();
            run.ScenarioAlliedBlockerIsForward = true;
        }

        private static SummonedMonster AddAlliedSummon(
            IFight fight,
            CompanionActor adventurer,
            MonsterGrade monster,
            Cell cell)
        {
            if (fight == null
                || adventurer == null
                || monster == null
                || cell == null
                || fight.GetOneFighter(cell) != null)
            {
                return null;
            }

            var summon = new SummonedMonster(
                fight.GetNextContextualId(),
                adventurer.Team,
                adventurer,
                monster,
                cell);
            adventurer.AddSummon(summon);
            adventurer.Team.AddFighter(summon);
            return summon;
        }

        private static List<int> FindGeometryPath(
            IFight fight,
            int startCellId,
            int targetCellId,
            int excludedCellId)
        {
            if (startCellId == excludedCellId || targetCellId == excludedCellId)
                return null;

            var queue = new Queue<int>();
            var previous = new Dictionary<int, int>();
            queue.Enqueue(startCellId);
            previous[startCellId] = -1;

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (current == targetCellId)
                {
                    var path = new List<int>();
                    for (var cellId = current; cellId >= 0; cellId = previous[cellId])
                        path.Add(cellId);
                    path.Reverse();
                    return path;
                }

                foreach (var neighbor in GetWalkableNeighborIds(fight, current))
                {
                    if (neighbor == excludedCellId || previous.ContainsKey(neighbor))
                        continue;
                    previous[neighbor] = current;
                    queue.Enqueue(neighbor);
                }
            }

            return null;
        }

        private static IEnumerable<int> GetWalkableNeighborIds(
            IFight fight,
            int cellId)
        {
            if (fight?.Map?.Cells == null
                || cellId < 0
                || cellId >= fight.Map.Cells.Length
                || fight.Map.Cells[cellId] == null)
            {
                yield break;
            }

            foreach (var point in new MapPoint(fight.Map.Cells[cellId]).GetAdjacentCells())
            {
                if (point == null
                    || point.CellId < 0
                    || point.CellId >= fight.Map.Cells.Length)
                {
                    continue;
                }

                var cell = fight.Map.Cells[point.CellId];
                if (cell != null && cell.Walkable && !cell.NonWalkableDuringFight)
                    yield return cell.Id;
            }
        }
    }

    public sealed class CombatRuntimeRun
    {
        public string Verdict { get; set; } = "pass";
        public string Result { get; set; } = "invalid";
        public string WinningTeam { get; set; }
        public int EndTurn { get; set; }
        public string TeamVerdict { get; set; } = "SMOKE_ONLY";
        public string ProofClass { get; set; } = "SMOKE_ONLY";
        public int AnalyzedTurnCount { get; set; }
        public string AlliedComposition { get; set; }
        public string EnemyComposition { get; set; }
        public string Placement { get; set; }
        public string SourceRevision { get; set; }
        public string WorldServerDllHash { get; set; }
        public string RulesVersion { get; set; }
        public int Iteration { get; set; }
        public int FightId { get; set; }
        public PlayableBreedEnum Breed { get; set; }
        public ElementType Element { get; set; }
        public string Scenario { get; set; } = "duel";
        public int Level { get; set; }
        public int MapId { get; set; }
        public int OwnerCellId { get; set; }
        public int RequestedAdventurerCellId { get; set; }
        public int PrepAdventurerCellId { get; set; } = -1;
        public int RequestedOpponentCellId { get; set; }
        public int RequestedEnemyCellId { get; set; }
        public int TargetHp { get; set; }
        public int RequestedTurns { get; set; }
        public int? Seed { get; set; }
        public int AdventurerTurnCount { get; set; }
        public int TimelineTurnCount { get; set; }
        public int OpponentTurnCount { get; set; }
        public int MonsterTurnCount { get; set; }
        public int AlliedMonsterCount { get; set; }
        public int EnemyMonsterCount { get; set; }
        public int AlliedAdventurerCount { get; set; }
        public int EnemyAdventurerCount { get; set; }
        public int OwnerAutoPasses { get; set; }
        public bool FightCreated { get; set; }
        public bool PlacementStarted { get; set; }
        public bool FightStarted { get; set; }
        public bool FightEnded { get; set; }
        public bool FightEndedBeforeRequestedTurns { get; set; }
        public bool TurnCapReached { get; set; }
        public bool TechnicalError { get; set; }
        public string TechnicalErrorMessage { get; set; }
        public string StopReason { get; set; } = "not-started";
        public bool OwnerFighterCreated { get; set; }
        public int EnemyMonsterId { get; set; }
        public int EnemyMonsterGrade { get; set; }
        public bool EnemyFighterCreated { get; set; }
        public bool AdventurerRestored { get; set; }
        public bool OpponentAdventurerRestored { get; set; }
        public bool OwnerMapRestored { get; set; }
        public int SpellCastMessages { get; set; }
        public int MovementMessages { get; set; }
        public int MarkCellMessages { get; set; }
        public int PortalActivationMessages { get; set; }
        public int LifeLostMessages { get; set; }
        public int SerializedMessages { get; set; }
        public int SerializationErrors { get; set; }
        public object[] MessageTypes { get; set; }
        public List<int> ScenarioSeededPortalCells { get; } = new List<int>();
        public List<int> ScenarioSeededBombCells { get; } = new List<int>();
        public List<int> ScenarioSeededEnemyCells { get; } = new List<int>();
        public int ScenarioStartDistance { get; set; } = -1;
        public bool ScenarioLineOfSightBlocked { get; set; }
        public int ScenarioAlliedBlockerCellId { get; set; } = -1;
        public bool ScenarioAlliedBlockerIsSummoned { get; set; }
        public bool ScenarioAlliedBlockerIsForward { get; set; }
        public int ScenarioCorridorExitCellId { get; set; } = -1;
        public int ScenarioCorridorBlockerCount { get; set; }
        public int ScenarioCorridorOpenExitCount { get; set; }
        public bool ScenarioGravityApplied { get; set; }
        public bool ScenarioSelfInvisibleApplied { get; set; }
        public bool ScenarioCarriedApplied { get; set; }
        public double ScenarioCarrierActorId { get; set; }
        public int ScenarioDebuffedAp { get; set; } = -1;
        public int ScenarioDebuffedMp { get; set; } = -1;
        public int ScenarioDebuffedRange { get; set; }
        public bool ScenarioXelorTelefragFixtureValid { get; set; }
        public int ScenarioXelorSourceCellId { get; set; } = -1;
        public int ScenarioXelorAnchorCellId { get; set; } = -1;
        public int ScenarioXelorTargetCellId { get; set; } = -1;
        public double ScenarioXelorSequenceValue { get; set; }
        public double ScenarioXelorSimpleTurnValue { get; set; }
        public int ScenarioXelorTargetWaterResistance { get; set; }
        public int ScenarioXelorTargetFireResistance { get; set; }
        public int ScenarioXelorProofRound { get; set; } = -1;
        public bool ScenarioXelorAiguilleFixtureValid { get; set; }
        public double ScenarioXelorAiguilleActorId { get; set; }
        public double ScenarioXelorAiguilleTargetId { get; set; }
        public int ScenarioXelorAiguilleSpellId { get; set; }
        public int ScenarioXelorAiguilleLevel { get; set; }
        public int ScenarioXelorAiguilleConsumerSpellId { get; set; }
        public bool ScenarioXelorAiguilleCastAttempted { get; set; }
        public bool ScenarioXelorAiguilleCastSucceeded { get; set; }
        public int ScenarioXelorAiguilleApBefore { get; set; } = -1;
        public int ScenarioXelorAiguilleApAfter { get; set; } = -1;
        public bool ScenarioXelorAiguilleFollowUpAttempted { get; set; }
        public bool ScenarioXelorAiguilleCompliceSucceeded { get; set; }
        public bool ScenarioXelorAiguilleFrappeSucceeded { get; set; }
        public bool ScenarioXelorAiguilleConsumerSucceeded { get; set; }
        public double ScenarioEffect3792ActorId { get; set; }
        public int ScenarioEffect3792RootSpellId { get; set; }
        public int ScenarioEffect3792MetadataValueSpellId { get; set; }
        public int ScenarioEffect3792TargetCellId { get; set; } = -1;
        public bool ScenarioEffect3792RootCastAttempted { get; set; }
        public bool ScenarioEffect3792RootCastSucceeded { get; set; }
        public int ScenarioEffect3792ApBefore { get; set; } = -1;
        public int ScenarioEffect3792ApAfter { get; set; } = -1;
        public bool ScenarioDamageInterceptAttempted { get; set; }
        public bool ScenarioDamageInterceptSummonCastSucceeded { get; set; }
        public bool ScenarioDamageInterceptSpellCastSucceeded { get; set; }
        public bool ScenarioDamageInterceptBuffApplied { get; set; }
        public double ScenarioDamageInterceptInterceptorActorId { get; set; }
        public double ScenarioDamageInterceptProtectedActorId { get; set; }
        public double ScenarioDamageInterceptSourceActorId { get; set; }
        public int ScenarioDamageInterceptInterceptorCellId { get; set; } = -1;
        public int ScenarioDamageInterceptProtectedCellId { get; set; } = -1;
        public int ScenarioDamageInterceptSourceCellId { get; set; } = -1;
        public int ScenarioDamageInterceptInjectedDamage { get; set; }
        public int ScenarioDamageInterceptInterceptorLifeLost { get; set; }
        public int ScenarioDamageInterceptProtectedLifeLost { get; set; }
        public int ScenarioDamageInterceptCasterLifeLost { get; set; }
        public Dictionary<string, object> ScenarioTriggerProof { get; } = new Dictionary<string, object>();
        public List<int> FinalOwnedBombCells { get; } = new List<int>();
        public List<long> AdventurerTurnDurationsMs { get; } = new List<long>();
        public List<long> OpponentTurnDurationsMs { get; } = new List<long>();
        public int FinalAdventurerCellId { get; set; }
        public int FinalAdventurerAp { get; set; }
        public int FinalAdventurerMp { get; set; }
        public int FinalEnemyCellId { get; set; }
        public int FinalEnemyLife { get; set; }
        public List<CombatRuntimeFinalActorState> FinalAlliedActors { get; } = new List<CombatRuntimeFinalActorState>();
        public List<CombatRuntimeFinalActorState> FinalEnemyActors { get; } = new List<CombatRuntimeFinalActorState>();
        public List<CombatRuntimeSpellCoverageActor> SpellCoverageActors { get; } = new List<CombatRuntimeSpellCoverageActor>();
        public List<string> DecisionTrace { get; } = new List<string>();
        public List<string> OpponentDecisionTrace { get; } = new List<string>();
        public List<CombatRuntimePolicyEvent> PolicyEvents { get; } =
            new List<CombatRuntimePolicyEvent>();
        public List<CombatRuntimeAction> Actions { get; } = new List<CombatRuntimeAction>();
        public List<CombatRuntimeTurn> Turns { get; } = new List<CombatRuntimeTurn>();
        public List<CombatRuntimeIopTurnProbe> IopTurnProbes { get; } = new List<CombatRuntimeIopTurnProbe>();
        public List<EnemyScriptAction> EnemyScriptActions { get; } = new List<EnemyScriptAction>();
        public List<CombatRuntimeStall> StallReports { get; } = new List<CombatRuntimeStall>();
        public List<CombatRuntimeViolation> Violations { get; } = new List<CombatRuntimeViolation>();
        public List<CombatRuntimeActorVerdict> ActorVerdicts { get; } = new List<CombatRuntimeActorVerdict>();
        public List<CombatRuntimeIntelligenceStats> IntelligenceStats { get; } = new List<CombatRuntimeIntelligenceStats>();

        public CombatRuntimeViolation Violation(string code, string message, object evidence)
        {
            return new CombatRuntimeViolation
            {
                Code = code,
                Severity = "error",
                Message = message,
                Iteration = Iteration,
                Breed = Breed.ToString(),
                Element = Element.ToString(),
                MapId = MapId,
                CellId = OwnerCellId,
                Evidence = evidence
            };
        }
    }

    public sealed class CombatRuntimeActorVerdict
    {
        public double ActorId { get; set; }
        public string ActorName { get; set; }
        public string ActorRole { get; set; }
        public string ActorBreed { get; set; }
        public string ActorElement { get; set; }
        public int AnalyzedTurns { get; set; }
        public string Verdict { get; set; }
        public List<string> Violations { get; set; } = new List<string>();
    }

    /// <summary>
    /// Intelligence metrics for one analyzed fighter: how much damage the
    /// adventurer dealt versus took, how many PA it actually spent, how many
    /// turns produced nothing, and the damage efficiency of its casts. These
    /// numbers turn the harness from a legality check into an intelligence
    /// benchmark: a change is only an improvement when damage dealt rises,
    /// damage taken falls and idle turns shrink.
    /// </summary>
    public sealed class CombatRuntimeIntelligenceStats
    {
        public double ActorId { get; set; }
        public string ActorName { get; set; }
        public string ActorBreed { get; set; }
        public int AnalyzedTurns { get; set; }
        public int DamageDealt { get; set; }
        public int DamageTaken { get; set; }
        public double DamagePerTurn { get; set; }
        public double DamageTakenPerTurn { get; set; }
        public double DamageRatio { get; set; }
        public int HealsDone { get; set; }
        public int ApSpent { get; set; }
        public double DamagePerAp { get; set; }
        public int IdleTurns { get; set; }
        public double IdleTurnRate { get; set; }
        public int BuffCasts { get; set; }
        public int SummonCasts { get; set; }
        public int MoveActions { get; set; }
        public double EfficiencyScore { get; set; }

        public static CombatRuntimeIntelligenceStats Build(
            double actorId,
            string actorName,
            string actorBreed,
            IReadOnlyList<CombatRuntimeTurn> turns,
            IReadOnlyList<CombatRuntimeAction> actions)
        {
            var actorTurns = (turns ?? new List<CombatRuntimeTurn>())
                .Where(turn => turn != null && turn.ActorId == actorId)
                .ToList();
            var actorActions = (actions ?? new List<CombatRuntimeAction>())
                .Where(action => action != null && action.ActorId == actorId)
                .ToList();
            var analyzedTurnCount = actorTurns.Count(turn => turn.Analyzed);

            var stats = new CombatRuntimeIntelligenceStats
            {
                ActorId = actorId,
                ActorName = actorName,
                ActorBreed = actorBreed,
                AnalyzedTurns = analyzedTurnCount
            };
            if (analyzedTurnCount == 0)
                return stats;

            var turnActionIds = new HashSet<int>(actorTurns
                .SelectMany(turn => turn.Actions ?? new List<CombatRuntimeAction>())
                .Where(action => action != null)
                .Select(action => action.ActionId));

            foreach (var action in actions ?? new List<CombatRuntimeAction>())
            {
                if (action == null)
                    continue;

                if (string.Equals(action.Kind, "lifeLost", StringComparison.OrdinalIgnoreCase))
                {
                    // lifeLost: source = attacker, target = victim. Damage
                    // taken comes from the whole fight log (the attacker is
                    // usually the opponent), damage dealt from own casts.
                    if (action.TargetId == actorId)
                        stats.DamageTaken += Math.Max(0, action.Loss);
                    else if (action.ActorId == actorId)
                        stats.DamageDealt += Math.Max(0, action.Loss);
                    continue;
                }

                if (string.Equals(action.Kind, "heal", StringComparison.OrdinalIgnoreCase)
                    && action.ActorId == actorId
                    && action.TargetId == actorId)
                {
                    stats.HealsDone += Math.Max(0, action.Delta);
                    continue;
                }

                if (string.Equals(action.Kind, "spell", StringComparison.OrdinalIgnoreCase)
                    && turnActionIds.Contains(action.ActionId))
                {
                    stats.ApSpent += Math.Max(0, action.ApCost);
                    if (action.ActorId == actorId)
                    {
                        // A self-buff or utility cast is tracked so a class
                        // that only buffs can be distinguished from one that
                        // only punches.
                        if (action.TargetId == actorId)
                            stats.BuffCasts++;
                    }
                    continue;
                }

                if (string.Equals(action.Kind, "summon", StringComparison.OrdinalIgnoreCase)
                    && turnActionIds.Contains(action.ActionId))
                {
                    stats.SummonCasts += Math.Max(0, action.Delta);
                    continue;
                }

                if (string.Equals(action.Kind, "move", StringComparison.OrdinalIgnoreCase)
                    && turnActionIds.Contains(action.ActionId))
                {
                    stats.MoveActions++;
                }
            }

            var damageTurns = Math.Max(1, analyzedTurnCount);
            stats.DamagePerTurn = Math.Round(stats.DamageDealt / (double)damageTurns, 1);
            stats.DamageTakenPerTurn = Math.Round(stats.DamageTaken / (double)damageTurns, 1);
            stats.DamageRatio = stats.DamageTaken <= 0
                ? (stats.DamageDealt > 0 ? 99d : 0d)
                : Math.Round(stats.DamageDealt / (double)stats.DamageTaken, 2);
            stats.DamagePerAp = stats.ApSpent <= 0
                ? 0d
                : Math.Round(stats.DamageDealt / (double)stats.ApSpent, 2);

            // An idle turn is an analyzed turn where the fighter spent no AP
            // at all (no damage, no heal, no buff, no summon).
            stats.IdleTurns = actorTurns
                .Where(turn => turn.Analyzed)
                .Count(turn => !(turn.Actions ?? new List<CombatRuntimeAction>())
                    .Any(action => action != null
                        && action.ActorId == actorId
                        && action.ApCost > 0));
            stats.IdleTurnRate = Math.Round(stats.IdleTurns / (double)analyzedTurnCount, 2);

            // Composite efficiency: damage trade plus useful-action pressure,
            // penalised by idle turns. 100 is an excellent benchmark score.
            var activity = Math.Min(20d,
                (stats.BuffCasts + stats.SummonCasts + stats.HealsDone / 100d) * 2d);
            stats.EfficiencyScore = Math.Round(
                Math.Min(60d, stats.DamageRatio * 20d)
                + Math.Min(20d, stats.DamagePerTurn / 50d)
                + activity
                - stats.IdleTurnRate * 20d, 1);

            return stats;
        }
    }

    public sealed class CombatRuntimeTurn
    {
        public int TimelineTurn { get; set; }
        public int Turn { get; set; }
        public double ActorId { get; set; }
        public string ActorName { get; set; }
        public string ActorRole { get; set; }
        public string ActorBreed { get; set; }
        public string ActorElement { get; set; }
        public bool Analyzed { get; set; }
        public bool? AiExecuted { get; set; }
        public string ExecutionStatus { get; set; }
        public string ExecutionError { get; set; }
        public bool HasDirectLegalDamageAtStart { get; set; }
        public int DirectLegalDamageSpellId { get; set; }
        public double DirectLegalDamageTargetId { get; set; }
        public int DirectLegalDamageMovementCost { get; set; }
        public bool HasDirectLegalDamageAfterMovement { get; set; }
        public int DirectLegalDamageSpellIdAfterMovement { get; set; }
        public double DirectLegalDamageTargetIdAfterMovement { get; set; }
        public int DirectLegalDamageMovementCostAfterMovement { get; set; }
        public CombatRuntimeActorState Start { get; set; }
        public CombatRuntimeActorState End { get; set; }
        public List<string> Decisions { get; set; } = new List<string>();
        public List<CombatRuntimePolicyEvent> PolicyEvents { get; set; } =
            new List<CombatRuntimePolicyEvent>();
        public List<AdventurerSpellRejectionEvidence> SpellRejections { get; set; } =
            new List<AdventurerSpellRejectionEvidence>();
        public List<CombatRuntimeAction> Actions { get; set; } = new List<CombatRuntimeAction>();
        public long DurationMs { get; set; }
        public string EndReason { get; set; }
    }

    public sealed class CombatRuntimePolicyEvent
    {
        public double ActorId { get; set; }
        public string PolicyName { get; set; }
        public string Operation { get; set; }
        public bool SharedMovementPolicy { get; set; }

        public static CombatRuntimePolicyEvent From(AdventurerMovementPolicyEvidence evidence)
        {
            if (evidence == null)
                return null;

            return new CombatRuntimePolicyEvent
            {
                ActorId = evidence.ActorId,
                PolicyName = evidence.PolicyName,
                Operation = evidence.Operation,
                SharedMovementPolicy = true
            };
        }
    }

    public sealed class CombatRuntimeLegalAttackOpportunity
    {
        public int SpellId { get; set; }
        public double TargetId { get; set; }
        public int MovementCost { get; set; }
    }

    public sealed class CombatRuntimeActorState
    {
        public int CellId { get; set; }
        public int Ap { get; set; }
        public int Mp { get; set; }
        public int LifePoints { get; set; }
        public int MaxLifePoints { get; set; }
        public bool Alive { get; set; }
        public List<int> States { get; set; } = new List<int>();
        public List<int> BombCellIds { get; set; } = new List<int>();
        public List<int> WallCellIds { get; set; } = new List<int>();
        public List<CombatRuntimeTargetState> Targets { get; set; } = new List<CombatRuntimeTargetState>();

        public static CombatRuntimeActorState Capture(FightActor fighter, IFight fight)
        {
            var state = new CombatRuntimeActorState
            {
                CellId = fighter?.Cell?.Id ?? -1,
                Ap = fighter?.AP ?? 0,
                Mp = fighter?.MP ?? 0,
                LifePoints = fighter?.LifePoints ?? 0,
                MaxLifePoints = fighter?.MaxLifePoints ?? 0,
                Alive = fighter != null && fighter.IsAlive()
            };

            if (fighter != null)
            {
                state.States.AddRange(fighter.GetStates()
                    .Where(buff => buff?.State != null)
                    .Select(buff => buff.State.Id)
                    .Distinct());

                var bombs = fighter.Bombs
                    .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null && !bomb.IsCarried())
                    .Select(bomb => new RoublardTacticalBombState
                    {
                        Id = bomb.Id,
                        FamilyId = bomb.MonsterBombTemplate?.Template?.Id ?? 0,
                        BindingTemplateId = bomb.MonsterBombTemplate?.Id ?? 0,
                        CellId = bomb.Cell.Id,
                        IsCarried = bomb.IsCarried()
                    })
                    .ToArray();
                state.BombCellIds.AddRange(bombs.Select(bomb => (int)bomb.CellId));
                state.WallCellIds.AddRange(RoublardTacticalEvaluator.GetWallCellIds(bombs).Select(cellId => (int)cellId));
            }

            if (fighter != null && fight != null)
            {
                state.Targets.AddRange(fight.GetAllFighters()
                    .Where(target => target != null && target.Team != fighter.Team && target.Cell != null)
                    .Select(CombatRuntimeTargetState.Capture));
            }

            return state;
        }
    }

    public sealed class CombatRuntimeTargetState
    {
        public double Id { get; set; }
        public int CellId { get; set; }
        public int LifePoints { get; set; }
        public int MaxLifePoints { get; set; }
        public bool Alive { get; set; }
        public List<int> States { get; set; } = new List<int>();

        public static CombatRuntimeTargetState Capture(FightActor fighter)
        {
            var state = new CombatRuntimeTargetState
            {
                Id = fighter.Id,
                CellId = fighter.Cell?.Id ?? -1,
                LifePoints = fighter.LifePoints,
                MaxLifePoints = fighter.MaxLifePoints,
                Alive = fighter.IsAlive()
            };

            state.States.AddRange(fighter.GetStates()
                .Where(buff => buff?.State != null)
                .Select(buff => buff.State.Id)
                .Distinct());
            return state;
        }
    }

    public sealed class CombatRuntimeIopTurnProbe
    {
        public int Turn { get; set; }
        public int StartCellId { get; set; }
        public int TargetCellId { get; set; }
        public int DistanceToTarget { get; set; }
        public int MinDistanceAfterNormalMove { get; set; }
        public bool CanDamageAfterNormalMove { get; set; }
        public int BestDamageSpellId { get; set; }
        public int BestDamageTargetCellId { get; set; }
        public int BestDamageMoveCellId { get; set; }
        public int BestDamageMovementCost { get; set; }
    }

    public sealed class EnemyScriptAction
    {
        public int EnemyTurn { get; set; }
        public int TargetCellId { get; set; }
    }

    public sealed class CombatRuntimeStall
    {
        public string Code { get; set; }
        public double ActorId { get; set; }
        public string ActorName { get; set; }
        public string ActorRole { get; set; }
        public int StartTimelineTurn { get; set; }
        public int EndTimelineTurn { get; set; }
        public string Message { get; set; }
    }

    public sealed class CombatRuntimeViolation
    {
        public string Code { get; set; }
        public string Severity { get; set; }
        public string Message { get; set; }
        public int Iteration { get; set; }
        public string Breed { get; set; }
        public string Element { get; set; }
        public int MapId { get; set; }
        public int CellId { get; set; }
        public double ActorId { get; set; }
        public string ActorName { get; set; }
        public string ActorRole { get; set; }
        public string ActorBreed { get; set; }
        public string ActorElement { get; set; }
        public int TimelineTurn { get; set; }
        public object Evidence { get; set; }

        public static CombatRuntimeViolation System(string code, string message)
        {
            return new CombatRuntimeViolation
            {
                Code = code,
                Severity = "error",
                Message = message
            };
        }
    }

    internal sealed class CombatRuntimeWorldClient : WorldClient
    {
        public CombatRuntimeWorldClient(AccountData account, WorldAccount worldAccount)
            : base("headless:" + (account?.Login ?? "combat-runtime"))
        {
            Account = account;
            WorldAccount = worldAccount;
            UserGroup = AccountManager.Instance.GetGroupOrDefault(account?.UserGroupId ?? 0);
        }

        public CombatRuntimeRecorder Recorder { get; } = new CombatRuntimeRecorder();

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

            Recorder.Record(message, bytes, stopwatch.Elapsed.TotalMilliseconds, error);
            OnMessageSent(message);
        }

        public static CombatRuntimeWorldClient Create(int characterId, Stump.Server.WorldServer.Game.Maps.Map map, int cellId, int targetHp, List<CombatRuntimeViolation> failures)
        {
            var account = new AccountData
            {
                Id = characterId,
                Login = "codex-runtime-proof",
                Nickname = "CodexCombatRuntime",
                UserGroupId = 0
            };
            var worldAccount = new WorldAccount
            {
                Id = account.Id,
                Nickname = account.Nickname,
                Tokens = 0,
                NewTokens = 0
            };
            var client = new CombatRuntimeWorldClient(account, worldAccount);
            var breed = BreedManager.Instance.GetBreed(PlayableBreedEnum.Feca);
            if (breed == null)
            {
                failures.Add(CombatRuntimeViolation.System("COMBAT_RUNTIME_OWNER_BREED_MISSING", "Missing Feca breed template"));
                return client;
            }

            var record = new CharacterRecord(breed)
            {
                Id = characterId,
                Name = "CodexCombatRuntimeOwner",
                AccountId = account.Id,
                MapId = map.Id,
                CellId = (short)cellId,
                Direction = DirectionsEnum.DIRECTION_EAST,
                Kamas = 1000000,
                Experience = ExperienceManager.Instance.GetCharacterLevelExperience(60)
            };

            client.Characters = new List<CharacterRecord> { record };
            var character = new CombatRuntimeProbeCharacter(record, client);
            character.InitializeForCombatRuntime(map, cellId, 60, 0, targetHp);
            client.Character = character;
            return client;
        }
    }

    internal sealed class CombatRuntimeProbeCharacter : Character
    {
        public CombatRuntimeProbeCharacter(CharacterRecord record, WorldClient client)
            : base(record, client)
        {
        }

        public void InitializeForCombatRuntime(Stump.Server.WorldServer.Game.Maps.Map map, int cellId, ushort level, int initiative, int targetHp)
        {
            var breed = BreedManager.Instance.GetBreed(BreedId);
            var cell = map.Cells[cellId];
            var look = breed?.GetLook(Sex, true) ?? new ActorLook(1);

            CombatRuntimeReflection.SetCharacterPrivateProperty(this, "Breed", breed);
            CombatRuntimeReflection.SetCharacterPrivateProperty(this, "Head", BreedManager.Instance.GetHead(Record.Head));
            CombatRuntimeReflection.SetCharacterPrivateProperty(this, "Inventory", new Inventory(this));
            CombatRuntimeReflection.SetCharacterPrivateProperty(this, "Spells", new SpellInventory(this));
            CombatRuntimeReflection.SetCharacterPrivateProperty(this, "IdolInventory", new IdolInventory(this));
            CombatRuntimeReflection.SetCharacterPrivateProperty(this, "Jobs", new JobsCollection(this));
            CombatRuntimeReflection.SetCharacterPrivateProperty(this, "FriendsBook", new FriendsBook(this));
            CombatRuntimeReflection.SetCharacterPrivateProperty(this, "Shortcuts", new ShortcutBar(this));
            CombatRuntimeReflection.SetCharacterPrivateProperty(this, "Achievement", CreateCombatRuntimeAchievementTracker());
            Stats = new StatsFields(this);
            Stats.Initialize(Record);
            Stats[PlayerFields.Initiative].Additional = initiative;
            if (targetHp > 0)
            {
                Stats.Health.Base = targetHp;
                Stats[PlayerFields.Vitality].Base = 0;
                Stats.Health.DamageTaken = 0;
            }
            // Character.UpdateLook is called by the normal defeat/rejoin path.
            // The probe bypasses CharacterManager, so the record's persisted
            // default look is otherwise null even though the transient Look
            // is initialized; a defeated probe then crashes during cleanup.
            Record.DefaultLook = look.Clone();
            Look = look;
            Position = new ObjectPosition(map, cell, DirectionsEnum.DIRECTION_EAST);
            SetProbeLevel(level);
            CombatRuntimeReflection.SetCharacterRuntimeFlag(this, "m_inWorld", true);
            CombatRuntimeReflection.SetCharacterPrivateProperty(this, "IsLoggedIn", true);
        }

        private void SetProbeLevel(ushort level)
        {
            var setter = typeof(Character).GetProperty("Level")?.GetSetMethod(true);
            setter?.Invoke(this, new object[] { level });
        }

        private PlayerAchievement CreateCombatRuntimeAchievementTracker()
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

    internal static class CombatRuntimeReflection
    {
        public static void SetCharacterRuntimeFlag(Character character, string fieldName, bool value)
        {
            typeof(Character)
                .GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?.SetValue(character, value);
        }

        public static void SetCharacterPrivateProperty(Character character, string propertyName, object value)
        {
            var setter = typeof(Character)
                .GetProperty(propertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?.GetSetMethod(true);
            setter?.Invoke(character, new[] { value });
        }
    }
}
