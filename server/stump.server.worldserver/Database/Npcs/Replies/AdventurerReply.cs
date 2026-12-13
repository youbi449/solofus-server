using Stump.Server.WorldServer.Game.Adventurers;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Companions;

namespace Stump.Server.WorldServer.Database.Npcs.Replies
{
    [Discriminator("Adventurer", typeof(NpcReply), typeof(NpcReplyRecord))]
    public class AdventurerReply : NpcReply
    {
        public AdventurerReply(NpcReplyRecord record)
            : base(record)
        {
        }

        /// <summary>
        /// Parameter 0 - Race du adventurer (Feca, Iop, Eniripsa, etc.) ou "Aléatoire"
        /// </summary>
        public string AdventurerRace
        {
            get { return Record.GetParameter<string>(0); }
            set { Record.SetParameter(0, value); }
        }

        /// <summary>
        /// Race effective du adventurer (gère le cas "Aléatoire")
        /// </summary>
        public PlayableBreedEnum GetEffectiveAdventurerRace()
        {
            // Si la race est "Aléatoire", choisir une race au hasard parmi les disponibles
            if (string.Equals(AdventurerRace, "Aléatoire", StringComparison.OrdinalIgnoreCase))
            {
                var availableBreeds = BreedManager.AvailableBreeds.ToArray();
                var random = new Random();
                return availableBreeds[random.Next(availableBreeds.Length)];
            }

            // Sinon, parser la race spécifiée
            PlayableBreedEnum parsedBreed;
            if (Enum.TryParse(AdventurerRace, true, out parsedBreed))
            {
                return parsedBreed;
            }

            throw new ArgumentException($"Race de adventurer invalide: {AdventurerRace}");
        }

        /// <summary>
        /// Parameter 1 - Niveau du adventurer (optionnel, utilise le niveau du joueur si non spécifié)
        /// </summary>
        public int AdventurerLevel
        {
            get { return Record.GetParameter<int>(1, true); }
            set { Record.SetParameter(1, value); }
        }

        /// <summary>
        /// Parameter 2 - Mode manuel (1) ou automatique (0) du adventurer (optionnel, défaut = automatique)
        /// </summary>
        public bool AdventurerManualMode
        {
            get { return Record.GetParameter<int>(2, true) == 1; }
            set { Record.SetParameter(2, value ? 1 : 0); }
        }

        /// <summary>
        /// Vérifie si une race est disponible pour un niveau donné
        /// </summary>
        private bool HasAIForBreedAndLevel(PlayableBreedEnum breed, int level)
        {
            return BreedManager.Instance?.GetBreed(breed) != null;
        }

        /// <summary>
        /// Obtient la liste des races disponibles pour un niveau donné
        /// </summary>
        private List<PlayableBreedEnum> GetBreedsWithAIForLevel(int level)
        {
            return BreedManager.AvailableBreeds
                .Where(breed => BreedManager.Instance?.GetBreed(breed) != null)
                .ToList();
        }

        /// <summary>
        /// Détermine la race effective du adventurer avec logique de fallback
        /// </summary>
        private PlayableBreedEnum DetermineEffectiveBreed(int adventurerLevel, Character character, out string raceDisplayName, out bool wasFallback)
        {
            wasFallback = false;
            var random = new Random();

            // Cas 1 : Race spécifique demandée
            if (!string.Equals(AdventurerRace, "Aléatoire", StringComparison.OrdinalIgnoreCase))
            {
                PlayableBreedEnum parsedBreed;
                if (Enum.TryParse(AdventurerRace, true, out parsedBreed))
                {
                    // Vérifier si cette race a un AI pour le niveau demandé
                    if (HasAIForBreedAndLevel(parsedBreed, adventurerLevel))
                    {
                        raceDisplayName = AdventurerRace;
                        return parsedBreed;
                    }
                    else
                    {
                        // Race spécifique non disponible pour ce niveau
                        character.SendServerMessage("Les aventuriers ont l'air endormis... revenez plus tard !", Color.Orange);
                        raceDisplayName = AdventurerRace;
                        return parsedBreed; // On retourne quand même la race pour échouer proprement
                    }
                }
                else
                {
                    // Race invalide
                    character.SendServerMessage($"Race '{AdventurerRace}' invalide !", Color.Red);
                    raceDisplayName = "Inconnue";
                    throw new ArgumentException($"Race de adventurer invalide: {AdventurerRace}");
                }
            }

            // Cas 2 : Aléatoire - chercher une race valide avec fallback
            var validBreeds = GetBreedsWithAIForLevel(adventurerLevel);
            if (validBreeds.Count == 0)
            {
                // Aucune race disponible pour ce niveau
                character.SendServerMessage("Aucun adventurer n'est disponible pour votre niveau actuel.", Color.Orange);
                raceDisplayName = "Aucune";
                throw new InvalidOperationException("No adventurers available for the specified level");
            }

            // Sélectionner une race au hasard parmi celles valides
            var selectedBreed = validBreeds[random.Next(validBreeds.Count)];
            raceDisplayName = selectedBreed.ToString();

            // Si la race sélectionnée est différente de celle qui serait choisie au hasard normalement
            // c'est un fallback (ça peut arriver si la race aléatoire "normale" n'a pas d'AI pour ce niveau)
            var allAvailableBreeds = BreedManager.AvailableBreeds.ToList();
            if (allAvailableBreeds.Count > validBreeds.Count)
            {
                wasFallback = true;
            }

            return selectedBreed;
        }

        public override bool CanExecute(Npc npc, Character character)
        {
            // Vérifications de base
            if (!base.CanExecute(npc, character))
                return false;

            // Vérifier si le personnage est en combat
            if (character.IsFighting())
            {
                character.SendServerMessage("Vous ne pouvez pas invoquer un adventurer pendant un combat !", Color.Red);
                return false;
            }

            // Vérifier si le personnage a déjà trop de adventurers
            var manager = AdventurerManager.Instance;
            if (!AdventurerSlotManager.CanAddAdventurer(character))
            {
                var statusMessage = AdventurerSlotManager.GetSlotStatusMessage(character);
                character.SendServerMessage(statusMessage, Color.Orange);
                return false;
            }

            // Vérifier que la race du adventurer est valide
            if (string.IsNullOrEmpty(AdventurerRace))
            {
                character.SendServerMessage("Aucune race de adventurer spécifiée !", Color.Red);
                return false;
            }

            // Déterminer le niveau du adventurer
            int level = AdventurerLevel > 0 ? AdventurerLevel : character.Level;
            level = Math.Max(1, Math.Min(200, level)); // Limiter entre 1 et 200

            // Tester la détermination de la race (avec logique de fallback)
            try
            {
                DetermineEffectiveBreed(level, character, out _, out _);

                // Si on arrive ici, c'est qu'une race valide est disponible
                return true;
            }
            catch (ArgumentException)
            {
                // Erreur de race invalide - déjà gérée dans DetermineEffectiveBreed
                return false;
            }
            catch (InvalidOperationException)
            {
                // Aucun adventurer disponible pour ce niveau - déjà gérée dans DetermineEffectiveBreed
                return false;
            }
        }

        public override bool Execute(Npc npc, Character character)
        {
            if (!CanExecute(npc, character))
                return false;

            try
            {
                var manager = AdventurerManager.Instance;

                // Déterminer le niveau du adventurer
                int level = AdventurerLevel > 0 ? AdventurerLevel : character.Level;
                level = Math.Max(1, Math.Min(200, level)); // Limiter entre 1 et 200

                // Déterminer la race effective avec logique de fallback
                PlayableBreedEnum effectiveBreed;
                string raceDisplayName;
                bool wasFallback;

                try
                {
                    effectiveBreed = DetermineEffectiveBreed(level, character, out raceDisplayName, out wasFallback);
                }
                catch (ArgumentException)
                {
                    // Erreur de race invalide - déjà gérée dans DetermineEffectiveBreed
                    return false;
                }
                catch (InvalidOperationException)
                {
                    // Aucun adventurer disponible pour ce niveau - déjà gérée dans DetermineEffectiveBreed
                    return false;
                }

                // Vérifier les kamas avant d'invoquer
                var slotNumber = AdventurerSlotManager.GetNextSlotNumber(character);
                var cost = AdventurerCostCalculator.CalculateHiringCost(character, level, slotNumber);
                
                if (!AdventurerCostCalculator.CanAffordAdventurer(character, level, slotNumber))
                {
                    var costMessage = AdventurerCostCalculator.GetCostMessage(character, level);
                    character.SendServerMessage(costMessage, Color.Red);
                    return false;
                }

                // Invoquer le adventurer avec le niveau spécifié
                var adventurer = manager.SummonAdventurer(character, effectiveBreed, (ushort)level);

                if (adventurer != null)
                {
                    // Appliquer le mode manuel si spécifié
                    if (AdventurerManualMode)
                    {
                        adventurer.AdventurerManualMode = true;
                        character.SendServerMessage($"Votre adventurer {raceDisplayName} niveau {level} est en mode manuel.", Color.LightGreen);
                    }

                    // Messages de succès RP améliorés avec information sur le coût
                    var costText = cost == 0 ? "gratuitement" : $"pour {cost:N0} kamas";
                    if (string.Equals(AdventurerRace, "Aléatoire", StringComparison.OrdinalIgnoreCase))
                    {
                        if (wasFallback)
                        {
                            character.SendServerMessage($"Les aventuriers de votre choix sont occupés... mais un {raceDisplayName} niveau {level} rejoint votre aventure !", Color.Green);
                            character.SendServerMessage($"Le destin vous a envoyé un {raceDisplayName} qui vous suivra et vous assistera au combat {costText}.", Color.LightBlue);
                        }
                        else
                        {
                            character.SendServerMessage($"Les sorts vous ont favorisés ! Un {raceDisplayName} niveau {level} rejoint votre aventure !", Color.Green);
                            character.SendServerMessage($"Le hasard vous a accordé un {raceDisplayName} qui vous suivra et vous assistera au combat {costText}.", Color.LightBlue);
                        }
                    }
                    else
                    {
                        character.SendServerMessage($"Votre adventurer {raceDisplayName} niveau {level} rejoint votre aventure !", Color.Green);
                        character.SendServerMessage($"{adventurer.Name} vous suivra et vous assistera au combat {costText}.", Color.LightBlue);
                    }

                    // Information sur les slots restants
                    var slotStatus = AdventurerSlotManager.GetSlotStatusMessage(character);
                    character.SendServerMessage(slotStatus, Color.Yellow);

                    return true;
                }
                else
                {
                    character.SendServerMessage("Erreur lors de l'invocation du adventurer. Veuillez réessayer.", Color.Red);
                    return false;
                }
            }
            catch (Exception)
            {
                character.SendServerMessage("Une erreur s'est produite lors de l'invocation du adventurer.", Color.Red);
                return false;
            }
        }
    }
}
