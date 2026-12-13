using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Initialization;

namespace Stump.Server.WorldServer.Services
{
    /// <summary>
    /// Service qui exporte les enums du serveur vers des fichiers JSON partagés.
    /// Cela permet à Solofus_Editor d'utiliser les mêmes types que le serveur.
    /// Le serveur C# est la source de vérité (maître).
    /// </summary>
    public class SharedTypesExporter
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        
        /// <summary>
        /// Chemin relatif vers le dossier shared depuis le dossier d'exécution
        /// </summary>
        private static readonly string SharedFolderPath = Path.Combine("..", "..", "..", "shared");

        /// <summary>
        /// Classe typée pour sérialiser les types d'objectifs
        /// </summary>
        private class ObjectiveTypeEntry
        {
            public int id { get; set; }
            public string code { get; set; }
            public string label { get; set; }
        }

        [Initialization(InitializationPass.Last, Silent = true)]
        public static void ExportAllTypes()
        {
            try
            {
                ExportQuestObjectiveTypes();
                logger.Info("SharedTypesExporter: Exported all shared types successfully");
            }
            catch (Exception ex)
            {
                logger.Warn(ex, "SharedTypesExporter: Failed to export shared types (non-blocking)");
            }
        }

        /// <summary>
        /// Exporte QuestObjectiveTypeEnum vers shared/questObjectiveTypes.json
        /// </summary>
        private static void ExportQuestObjectiveTypes()
        {
            var outputPath = Path.GetFullPath(Path.Combine(SharedFolderPath, "questObjectiveTypes.json"));
            
            // Ensure directory exists
            var directory = Path.GetDirectoryName(outputPath);
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Build type list from enum using typed class
            var types = new List<ObjectiveTypeEntry>();
            foreach (QuestObjectiveTypeEnum value in Enum.GetValues(typeof(QuestObjectiveTypeEnum)))
            {
                types.Add(new ObjectiveTypeEntry
                {
                    id = (int)value,
                    code = value.ToString(),
                    label = GetFriendlyLabel(value)
                });
            }

            // Build the complete JSON structure
            var data = new
            {
                _metadata = new
                {
                    description = "Source de vérité pour les types d'objectifs de quête. Généré automatiquement par le WorldServer C#.",
                    generatedAt = DateTime.UtcNow.ToString("o"),
                    sourceEnum = "Stump.DofusProtocol.Enums.QuestObjectiveTypeEnum"
                },
                types = types.OrderBy(t => t.id),
                aliases = new Dictionary<string, string>
                {
                    { "kill", "DEFEAT_MONSTERS" },
                    { "collect", "BRING_ITEMS_TO" },
                    { "talk", "NPC_TALK" },
                    { "explore", "DISCOVER_MAP" },
                    { "escort", "ESCORT" }
                }
            };

            // Serialize with formatting
            var json = JsonConvert.SerializeObject(data, Formatting.Indented);
            File.WriteAllText(outputPath, json);
            
            logger.Debug("SharedTypesExporter: Exported QuestObjectiveTypes to {0}", outputPath);
        }

        /// <summary>
        /// Retourne un label lisible pour chaque type d'objectif
        /// </summary>
        private static string GetFriendlyLabel(QuestObjectiveTypeEnum type)
        {
            switch (type)
            {
                case QuestObjectiveTypeEnum.NONE:
                    return "Aucun objectif";
                case QuestObjectiveTypeEnum.NPC_TALK:
                    return "Parler à un PNJ";
                case QuestObjectiveTypeEnum.BRING_ITEMS_TO:
                    return "Apporter des objets";
                case QuestObjectiveTypeEnum.GIVE_ITEMS_TO:
                    return "Donner des objets";
                case QuestObjectiveTypeEnum.DISCOVER_MAP:
                    return "Découvrir une carte";
                case QuestObjectiveTypeEnum.DISCOVER_AREA:
                    return "Explorer une zone";
                case QuestObjectiveTypeEnum.DEFEAT_MONSTERS_ONE_FIGHT:
                    return "Vaincre des monstres en un combat";
                case QuestObjectiveTypeEnum.DEFEAT_MONSTERS:
                    return "Vaincre des monstres";
                case QuestObjectiveTypeEnum.USE_ITEM:
                    return "Utiliser un objet";
                case QuestObjectiveTypeEnum.NPC_TALK_BACK:
                    return "Retourner voir le PNJ";
                case QuestObjectiveTypeEnum.ESCORT:
                    return "Escorter un PNJ";
                case QuestObjectiveTypeEnum.DEFEAT_PLAYERS_IN_DUEL:
                    return "Vaincre des joueurs en duel";
                case QuestObjectiveTypeEnum.BRING_SOULS_TO:
                    return "Apporter des âmes";
                case QuestObjectiveTypeEnum.DEFEAT_ONE:
                    return "Vaincre une cible";
                case QuestObjectiveTypeEnum.DEFEAT_MULTI:
                    return "Vaincre plusieurs cibles";
                case QuestObjectiveTypeEnum.WIN_KROSMASTER:
                    return "Gagner un match de Krosmaster";
                case QuestObjectiveTypeEnum.CRAFT_ITEM:
                    return "Fabriquer un objet";
                case QuestObjectiveTypeEnum.HARVEST_ITEM:
                    return "Récolter une ressource";
                default:
                    return type.ToString();
            }
        }
    }
}
