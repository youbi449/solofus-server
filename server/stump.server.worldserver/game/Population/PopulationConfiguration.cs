using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using NLog;

namespace Stump.Server.WorldServer.Game.Population
{
    /// <summary>
    /// Profil de densité de population pour une SubArea donnée.
    /// La densité est exprimée en PNJ par map éligible dans la SubArea.
    /// </summary>
    public class SubAreaPopulationProfile
    {
        public int SubAreaId { get; set; }
        /// <summary>PNJ par map éligible, borne basse.</summary>
        public float MinDensity { get; set; }
        /// <summary>PNJ par map éligible, borne haute.</summary>
        public float MaxDensity { get; set; }
    }

    public class PopulationConfiguration
    {
        private const string FileName = "world_populate.xml";
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        // --- Global ---
        public bool Enabled { get; private set; } = false;
        public bool SpawnEverywhereOnServerStart { get; private set; } = false;
        public bool KeepPopulationAliveWithoutPlayers { get; private set; } = false;
        public int ProgressiveSpawnBatchSize { get; private set; } = 1;
        public int ProgressiveSpawnIntervalMs { get; private set; } = 750;
        public int MaxDynamicPopulationPerSubArea { get; private set; } = 40;
        public int InactiveSubAreaDespawnDelaySeconds { get; private set; } = 90;
        public int MaxDynamicPopulationGlobal { get; private set; } = 350;
        public int MaxLivePopulationGlobal { get; private set; } = 120;
        public int MaxGhostPopulationGlobal { get; private set; } = 8000;
        public int GhostMovementBudgetPerTick { get; private set; } = 80;

        // --- Densité globale (fallback quand aucun profil SubArea) ---
        /// <summary>Densité minimale par défaut : PNJ / map éligible.</summary>
        public float DefaultMinDensity { get; private set; } = 0.3f;
        /// <summary>Densité maximale par défaut : PNJ / map éligible.</summary>
        public float DefaultMaxDensity { get; private set; } = 0.8f;
        /// <summary>Plafond de PNJ sur une seule map individuelle.</summary>
        public int MaxPerSingleMap { get; private set; } = 3;
        public int DynamicPopulationTargetPerMap { get; private set; } = 3;
        public string PopulationGuildName { get; private set; } = "Aventuriers";
        /// <summary>Chance qu'un acteur porte le tag guilde configuré (le reste n'a pas de guilde).</summary>
        public int PopulationGuildChancePercent { get; private set; } = 40;

        // --- Niveaux ---
        public int MinLevel { get; private set; } = 1;
        public int MaxLevel { get; private set; } = 200;

        // --- Timers de mouvement ---
        public int MinMoveDelaySeconds { get; private set; } = 60;
        public int MaxMoveDelaySeconds { get; private set; } = 180;
        public int MapReturnCooldownSeconds { get; private set; } = 60;
        public int MovementTickIntervalMs { get; private set; } = 5000;
        public int MapChangeChancePercent { get; private set; } = 12;
        public bool PopulationLoadGuardEnabled { get; private set; } = true;
        public int PopulationLoadPauseThresholdPercent { get; private set; } = 85;
        public int PopulationLoadResumeThresholdPercent { get; private set; } = 70;

        // --- Profils comportementaux ---
        public int IdleProfilePercent { get; private set; } = 60;
        public int TravellerProfilePercent { get; private set; } = 40;
        public int GathererProfilePercent { get; private set; } = 0;
        public bool EnableGatherActivity { get; private set; } = false;
        public int GatherRetryDelaySeconds { get; private set; } = 10;

        // --- Ambient fights ---
        public bool EnableAmbientPopulationFights { get; private set; } = false;
        public int AmbientFightChancePercent { get; private set; } = 5;
        public int AmbientFightMinDelaySeconds { get; private set; } = 45;
        public int AmbientFightMaxDelaySeconds { get; private set; } = 120;
        public int MaxAmbientFightsPerMap { get; private set; } = 1;
        public int MaxAmbientFightsPerSubArea { get; private set; } = 2;
        public bool AmbientFightNoReward { get; private set; } = true;

        // --- PvM population fights ---
        public bool EnablePopulationPvmFights { get; private set; } = false;
        public int PopulationPvmFightChancePercent { get; private set; } = 25;
        public int PopulationPvmMinDelaySeconds { get; private set; } = 120;
        public int PopulationPvmMaxDelaySeconds { get; private set; } = 240;
        public int PopulationPvmPlacementSeconds { get; private set; } = 8;
        public int MaxPopulationPvmFightsGlobal { get; private set; } = 3;
        public int MaxPopulationPvmFightsPerMap { get; private set; } = 1;
        public int MaxPopulationPvmFightsPerSubArea { get; private set; } = 1;
        public int MaxPopulationPvmMonsterGroupSize { get; private set; } = 3;
        public int MaxPopulationPvmLevelDelta { get; private set; } = 15;
        public int PopulationPvmMaxDurationSeconds { get; private set; } = 180;
        /// <summary>Ignore les groupes monstre trop proches d'un vrai joueur.</summary>
        public int PopulationPvmPlayerAvoidDistanceCells { get; private set; } = 8;

        // --- Exclusions ---
        public HashSet<int> ExcludedMapIds { get; } = new HashSet<int>();
        public HashSet<int> ExcludedSubAreaIds { get; } = new HashSet<int>();

        // --- Profils par SubArea ---
        public Dictionary<int, SubAreaPopulationProfile> SubAreaProfiles { get; }
            = new Dictionary<int, SubAreaPopulationProfile>();

        public string SourcePath { get; private set; }

        public static PopulationConfiguration Load()
        {
            var configuration = new PopulationConfiguration();
            var path = ResolvePath();

            if (path == null)
            {
                Logger.Warn("Population config file '{0}' not found. Population stays disabled (fail closed).", FileName);
                return configuration;
            }

            try
            {
                var document = new XmlDocument();
                document.Load(path);

                var root = document.DocumentElement;
                if (root == null || root.Name != "WorldPopulate")
                {
                    Logger.Warn("Population config file '{0}' is invalid. Expected <WorldPopulate>. Population stays disabled (fail closed).", path);
                    return configuration;
                }

                configuration.SourcePath = path;
                configuration.Enabled = ReadBool(root, "Enabled", configuration.Enabled);
                configuration.SpawnEverywhereOnServerStart = ReadBool(root, "SpawnEverywhereOnServerStart", configuration.SpawnEverywhereOnServerStart);
                configuration.KeepPopulationAliveWithoutPlayers = ReadBool(root, "KeepPopulationAliveWithoutPlayers", configuration.KeepPopulationAliveWithoutPlayers);
                configuration.ProgressiveSpawnBatchSize = ReadInt(root, "ProgressiveSpawnBatchSize", configuration.ProgressiveSpawnBatchSize, 1, 20);
                configuration.ProgressiveSpawnIntervalMs = ReadInt(root, "ProgressiveSpawnIntervalMs", configuration.ProgressiveSpawnIntervalMs, 250, 10000);
                configuration.MaxDynamicPopulationPerSubArea = ReadInt(root, "MaxDynamicPopulationPerSubArea", configuration.MaxDynamicPopulationPerSubArea, 1, 1000);
                configuration.InactiveSubAreaDespawnDelaySeconds = ReadInt(root, "InactiveSubAreaDespawnDelaySeconds", configuration.InactiveSubAreaDespawnDelaySeconds, 30, 86400);
                configuration.MaxDynamicPopulationGlobal = ReadInt(root, "MaxDynamicPopulationGlobal", configuration.MaxDynamicPopulationGlobal, 1, 10000);
                configuration.MaxLivePopulationGlobal = ReadInt(root, "MaxLivePopulationGlobal", configuration.MaxLivePopulationGlobal, 1, 10000);
                configuration.MaxGhostPopulationGlobal = ReadInt(root, "MaxGhostPopulationGlobal", configuration.MaxGhostPopulationGlobal, 1, 100000);
                configuration.GhostMovementBudgetPerTick = ReadInt(root, "GhostMovementBudgetPerTick", configuration.GhostMovementBudgetPerTick, 1, 1000);

                configuration.DefaultMinDensity = ReadFloat(root, "DefaultMinDensity", configuration.DefaultMinDensity, 0f, 50f);
                configuration.DefaultMaxDensity = ReadFloat(root, "DefaultMaxDensity", configuration.DefaultMaxDensity, 0f, 50f);
                configuration.MaxPerSingleMap = ReadInt(root, "MaxPerSingleMap", configuration.MaxPerSingleMap, 1, 50);
                configuration.DynamicPopulationTargetPerMap = ReadInt(root, "DynamicPopulationTargetPerMap", configuration.DynamicPopulationTargetPerMap, 1, 50);
                configuration.PopulationGuildName = ReadString(root, "PopulationGuildName", configuration.PopulationGuildName);
                configuration.PopulationGuildChancePercent = ReadInt(root, "PopulationGuildChancePercent", configuration.PopulationGuildChancePercent, 0, 100);

                configuration.MinLevel = ReadInt(root, "MinLevel", configuration.MinLevel, 1, 200);
                configuration.MaxLevel = ReadInt(root, "MaxLevel", configuration.MaxLevel, 1, 200);
                configuration.MinMoveDelaySeconds = ReadInt(root, "MinMoveDelaySeconds", configuration.MinMoveDelaySeconds, 1, 3600);
                configuration.MaxMoveDelaySeconds = ReadInt(root, "MaxMoveDelaySeconds", configuration.MaxMoveDelaySeconds, 1, 3600);
                configuration.MapReturnCooldownSeconds = ReadInt(root, "MapReturnCooldownSeconds", configuration.MapReturnCooldownSeconds, 1, 3600);
                configuration.MovementTickIntervalMs = ReadInt(root, "MovementTickIntervalMs", configuration.MovementTickIntervalMs, 250, 60000);
                configuration.MapChangeChancePercent = ReadInt(root, "MapChangeChancePercent", configuration.MapChangeChancePercent, 0, 100);
                configuration.PopulationLoadGuardEnabled = ReadBool(root, "PopulationLoadGuardEnabled", configuration.PopulationLoadGuardEnabled);
                configuration.PopulationLoadPauseThresholdPercent = ReadInt(root, "PopulationLoadPauseThresholdPercent", configuration.PopulationLoadPauseThresholdPercent, 1, 100);
                configuration.PopulationLoadResumeThresholdPercent = ReadInt(root, "PopulationLoadResumeThresholdPercent", configuration.PopulationLoadResumeThresholdPercent, 1, 100);
                configuration.IdleProfilePercent = ReadInt(root, "IdleProfilePercent", configuration.IdleProfilePercent, 0, 100);
                configuration.TravellerProfilePercent = ReadInt(root, "TravellerProfilePercent", configuration.TravellerProfilePercent, 0, 100);
                configuration.GathererProfilePercent = ReadInt(root, "GathererProfilePercent", configuration.GathererProfilePercent, 0, 100);
                configuration.EnableGatherActivity = ReadBool(root, "EnableGatherActivity", configuration.EnableGatherActivity);
                configuration.GatherRetryDelaySeconds = ReadInt(root, "GatherRetryDelaySeconds", configuration.GatherRetryDelaySeconds, 1, 3600);
                configuration.EnableAmbientPopulationFights = ReadBool(root, "EnableAmbientPopulationFights", configuration.EnableAmbientPopulationFights);
                configuration.AmbientFightChancePercent = ReadInt(root, "AmbientFightChancePercent", configuration.AmbientFightChancePercent, 0, 100);
                configuration.AmbientFightMinDelaySeconds = ReadInt(root, "AmbientFightMinDelaySeconds", configuration.AmbientFightMinDelaySeconds, 1, 3600);
                configuration.AmbientFightMaxDelaySeconds = ReadInt(root, "AmbientFightMaxDelaySeconds", configuration.AmbientFightMaxDelaySeconds, 1, 3600);
                configuration.MaxAmbientFightsPerMap = ReadInt(root, "MaxAmbientFightsPerMap", configuration.MaxAmbientFightsPerMap, 0, 50);
                configuration.MaxAmbientFightsPerSubArea = ReadInt(root, "MaxAmbientFightsPerSubArea", configuration.MaxAmbientFightsPerSubArea, 0, 200);
                configuration.AmbientFightNoReward = ReadBool(root, "AmbientFightNoReward", configuration.AmbientFightNoReward);
                configuration.EnablePopulationPvmFights = ReadBool(root, "EnablePopulationPvmFights", configuration.EnablePopulationPvmFights);
                configuration.PopulationPvmFightChancePercent = ReadInt(root, "PopulationPvmFightChancePercent", configuration.PopulationPvmFightChancePercent, 0, 100);
                configuration.PopulationPvmMinDelaySeconds = ReadInt(root, "PopulationPvmMinDelaySeconds", configuration.PopulationPvmMinDelaySeconds, 1, 3600);
                configuration.PopulationPvmMaxDelaySeconds = ReadInt(root, "PopulationPvmMaxDelaySeconds", configuration.PopulationPvmMaxDelaySeconds, 1, 3600);
                configuration.PopulationPvmPlacementSeconds = ReadInt(root, "PopulationPvmPlacementSeconds", configuration.PopulationPvmPlacementSeconds, 3, 60);
                configuration.MaxPopulationPvmFightsGlobal = ReadInt(root, "MaxPopulationPvmFightsGlobal", configuration.MaxPopulationPvmFightsGlobal, 0, 50);
                configuration.MaxPopulationPvmFightsPerMap = ReadInt(root, "MaxPopulationPvmFightsPerMap", configuration.MaxPopulationPvmFightsPerMap, 0, 50);
                configuration.MaxPopulationPvmFightsPerSubArea = ReadInt(root, "MaxPopulationPvmFightsPerSubArea", configuration.MaxPopulationPvmFightsPerSubArea, 0, 200);
                configuration.MaxPopulationPvmMonsterGroupSize = ReadInt(root, "MaxPopulationPvmMonsterGroupSize", configuration.MaxPopulationPvmMonsterGroupSize, 1, 8);
                configuration.MaxPopulationPvmLevelDelta = ReadInt(root, "MaxPopulationPvmLevelDelta", configuration.MaxPopulationPvmLevelDelta, 0, 200);
                configuration.PopulationPvmMaxDurationSeconds = ReadInt(root, "PopulationPvmMaxDurationSeconds", configuration.PopulationPvmMaxDurationSeconds, 10, 3600);
                configuration.PopulationPvmPlayerAvoidDistanceCells = ReadInt(root, "PopulationPvmPlayerAvoidDistanceCells", configuration.PopulationPvmPlayerAvoidDistanceCells, 0, 40);

                NormalizeRanges(configuration);

                configuration.ExcludedMapIds.Clear();
                foreach (var id in ParseIdList(ReadString(root, "ExcludedMapIds", string.Empty)))
                    configuration.ExcludedMapIds.Add(id);

                configuration.ExcludedSubAreaIds.Clear();
                foreach (var id in ParseIdList(ReadString(root, "ExcludedSubAreaIds", string.Empty)))
                    configuration.ExcludedSubAreaIds.Add(id);

                // Profils par SubArea
                configuration.SubAreaProfiles.Clear();
                var profilesNode = root.SelectSingleNode("SubAreaProfiles");
                if (profilesNode != null)
                {
                    foreach (XmlNode node in profilesNode.SelectNodes("SubAreaProfile"))
                    {
                        var el = node as XmlElement;
                        if (el == null) continue;

                        int subAreaId;
                        float minD, maxD;
                        if (!int.TryParse(el.GetAttribute("subAreaId"), out subAreaId)) continue;
                        if (!float.TryParse(el.GetAttribute("minDensity"), System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out minD)) continue;
                        if (!float.TryParse(el.GetAttribute("maxDensity"), System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out maxD)) continue;

                        minD = Math.Max(0f, minD);
                        maxD = Math.Max(minD, maxD);

                        configuration.SubAreaProfiles[subAreaId] = new SubAreaPopulationProfile
                        {
                            SubAreaId = subAreaId,
                            MinDensity = minD,
                            MaxDensity = maxD,
                        };
                    }
                }

                Logger.Info("Population config loaded from {0} — {1} subarea profile(s)", path, configuration.SubAreaProfiles.Count);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to load population config. Population stays disabled (fail closed).");
                return new PopulationConfiguration();
            }

            return configuration;
        }

        private static void NormalizeRanges(PopulationConfiguration c)
        {
            if (c.DefaultMinDensity > c.DefaultMaxDensity)
                c.DefaultMaxDensity = c.DefaultMinDensity;

            c.DynamicPopulationTargetPerMap = Math.Min(
                Math.Max(1, c.DynamicPopulationTargetPerMap),
                Math.Max(1, c.MaxPerSingleMap));

            if (c.MinLevel > c.MaxLevel)
                c.MaxLevel = c.MinLevel;

            if (c.MinMoveDelaySeconds > c.MaxMoveDelaySeconds)
                c.MaxMoveDelaySeconds = c.MinMoveDelaySeconds;

            if (c.AmbientFightMinDelaySeconds > c.AmbientFightMaxDelaySeconds)
                c.AmbientFightMaxDelaySeconds = c.AmbientFightMinDelaySeconds;

            if (c.PopulationPvmMinDelaySeconds > c.PopulationPvmMaxDelaySeconds)
                c.PopulationPvmMaxDelaySeconds = c.PopulationPvmMinDelaySeconds;

            // Gathering remains available in code for compatibility but is no longer
            // a population profile. The runtime must never assign it.
            c.GathererProfilePercent = 0;
            c.EnableGatherActivity = false;

            var totalProfilePercent = c.IdleProfilePercent + c.TravellerProfilePercent;
            if (totalProfilePercent <= 0)
            {
                c.IdleProfilePercent = 100;
                c.TravellerProfilePercent = 0;
                c.GathererProfilePercent = 0;
            }
        }

        private static string ResolvePath()
        {
            var candidates = new List<string>();

            AddCandidate(candidates, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName));
            AddCandidate(candidates, Path.Combine(Environment.CurrentDirectory, FileName));

            var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            for (int i = 0; i < 5 && directory != null; i++)
            {
                AddCandidate(candidates, Path.Combine(directory.FullName, FileName));
                directory = directory.Parent;
            }

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                    return candidate;
            }

            return null;
        }

        private static void AddCandidate(ICollection<string> candidates, string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && !candidates.Contains(path))
                candidates.Add(path);
        }

        private static string ReadString(XmlElement root, string elementName, string defaultValue)
        {
            var node = root.SelectSingleNode(elementName);
            return string.IsNullOrWhiteSpace(node?.InnerText) ? defaultValue : node.InnerText.Trim();
        }

        private static bool ReadBool(XmlElement root, string elementName, bool defaultValue)
        {
            bool value;
            return bool.TryParse(ReadString(root, elementName, null), out value) ? value : defaultValue;
        }

        private static int ReadInt(XmlElement root, string elementName, int defaultValue, int min, int max)
        {
            int value;
            if (!int.TryParse(ReadString(root, elementName, null), out value))
                return defaultValue;

            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static float ReadFloat(XmlElement root, string elementName, float defaultValue, float min, float max)
        {
            float value;
            if (!float.TryParse(ReadString(root, elementName, null),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out value))
                return defaultValue;

            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static IEnumerable<int> ParseIdList(string rawValue)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
                yield break;

            var parts = rawValue.Split(new[] { ',', ';', ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                int id;
                if (int.TryParse(part.Trim(), out id))
                    yield return id;
            }
        }
    }
}
