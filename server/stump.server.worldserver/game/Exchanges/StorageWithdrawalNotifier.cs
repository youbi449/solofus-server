using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Exchanges
{
    /// <summary>
    /// Feedback joueur des retraits par quantites depuis un stockage (banque,
    /// coffre de havre-sac, inventaire de monture). Un plan peut etre reduit
    /// aux pods disponibles (crafts entiers) ou refuse : le joueur doit voir
    /// ce qui a bouge et ce qui n'a pas pu etre pris.
    /// </summary>
    internal static class StorageWithdrawalNotifier
    {
        /// <summary>
        /// Resolve un guid demande : nom du template, poids unitaire et
        /// quantite encore presente dans le stockage source.
        /// </summary>
        internal delegate (string name, long unitWeight) StackInfoResolver(uint itemGuid);

        internal static void Notify(
            Character character,
            StorageWithdrawalResult result,
            StackInfoResolver resolveStack)
        {
            if (character == null || result == null)
                return;

            switch (result.Status)
            {
                case StorageWithdrawalStatus.Applied:
                    NotifyApplied(character, result, resolveStack);
                    break;

                case StorageWithdrawalStatus.NoCapacity:
                    character.SendServerMessage(BuildRefusalMessage(result, resolveStack,
                        "Transfert annule : tes pods ne permettent meme pas un seul lot."));
                    break;

                case StorageWithdrawalStatus.AmbiguousRecipe:
                    character.SendServerMessage(BuildRefusalMessage(result, resolveStack,
                        "Transfert annule : la selection ne correspond pas a une quantite transferrable (verifie tes pods)."));
                    break;

                case StorageWithdrawalStatus.InvalidRequest when result.RequestedItems.Count > 0:
                    // UIDs que le stockage reel ne connait pas : vue recettes
                    // perimee ou objets situes dans un autre stockage (coffre,
                    // monture) que la fenetre ouverte.
                    character.SendServerMessage(BuildRefusalMessage(result, resolveStack,
                        "Transfert annule : ce stockage ne contient pas (ou plus) ces objets - rouvre-le pour rafraichir la liste."));
                    break;

                // StorageChanged : etat transitoire, rien a expliquer au client.
            }
        }

        private static void NotifyApplied(
            Character character,
            StorageWithdrawalResult result,
            StackInfoResolver resolveStack)
        {
            var requestedByGuid = result.RequestedItems
                .GroupBy(item => item.ItemGuid)
                .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Quantity));
            var movedByGuid = result.MovedItems
                .GroupBy(item => item.ItemGuid)
                .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Quantity));

            var shortages = new List<string>();
            long totalRequested = 0;
            long totalMoved = 0;

            foreach (var pair in requestedByGuid)
            {
                movedByGuid.TryGetValue(pair.Key, out var moved);
                totalRequested += pair.Value;
                totalMoved += moved;

                var shortage = pair.Value - moved;
                if (shortage <= 0)
                    continue;

                shortages.Add($"{shortage} x {ResolveName(resolveStack, pair.Key)}");
            }

            if (shortages.Count == 0)
                return;

            character.SendServerMessage(
                $"Transfert limite par tes pods : {totalMoved} sur {totalRequested} unites prises. " +
                $"Non transfere : {string.Join(", ", shortages)}.");
        }

        private static string ResolveName(StackInfoResolver resolveStack, uint itemGuid)
        {
            var name = resolveStack?.Invoke(itemGuid).name;
            return string.IsNullOrEmpty(name) ? $"objet #{itemGuid}" : name;
        }

        private static string BuildRefusalMessage(
            StorageWithdrawalResult result,
            StackInfoResolver resolveStack,
            string reason)
        {
            var names = result.RequestedItems
                .Select(item => ResolveName(resolveStack, item.ItemGuid))
                .Distinct()
                .Take(5)
                .ToArray();

            return names.Length > 0
                ? $"{reason} Objets concernes : {string.Join(", ", names)}."
                : reason;
        }
    }
}
