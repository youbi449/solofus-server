using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public sealed class BountyTurnInResult
    {
        public bool Success { get; }
        public string Message { get; }
        public int Deposited { get; }
        public int Current { get; }
        public int Target { get; }
        public bool Completed { get; }

        private BountyTurnInResult(bool success, string message, int deposited, int current, int target, bool completed)
        {
            Success = success;
            Message = message;
            Deposited = deposited;
            Current = current;
            Target = target;
            Completed = completed;
        }

        public static BountyTurnInResult Fail(string message)
        {
            return new BountyTurnInResult(false, message, 0, 0, 0, false);
        }

        public static BountyTurnInResult Ok(int deposited, BountySlotRecord slot)
        {
            return new BountyTurnInResult(true, string.Empty, deposited, slot.CurrentCount, slot.TargetCount, slot.IsObjectiveComplete);
        }

        public static BountyTurnInResult Ok(int deposited, BountySlotRecord slot, BountyTarget target)
        {
            return new BountyTurnInResult(true, string.Empty, deposited,
                target?.CurrentCount ?? slot.CurrentCount,
                target?.TargetCount ?? slot.TargetCount,
                slot.IsObjectiveComplete);
        }
    }

    public static class BountyTurnInService
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public static BountyTurnInResult TryTurnIn(Character character, int slotId,
            Action<BountyTurnInResult> onAccepted = null,
            Action<BountySlotRecord> onCompleted = null)
        {
            if (!TryGetValidTurnInSlot(character, slotId, out var slot, out var errorMessage))
                return BountyTurnInResult.Fail(errorMessage);

            var incompleteTargets = GetIncompleteTargets(slot);
            if (incompleteTargets.Count == 0)
                return BountyTurnInResult.Fail("Contrat deja complete.");

            var availableByItemId = BuildAvailableItemCounts(character, slot, incompleteTargets);
            var depositTargets = GetFullyDepositableTargets(slot, availableByItemId);
            if (depositTargets.Count == 0)
            {
                var missingTarget = incompleteTargets
                    .Select(target => new
                    {
                        Target = target,
                        Missing = GetRemainingCount(target) - GetAvailableCount(availableByItemId, target.MonsterId)
                    })
                    .FirstOrDefault(entry => entry.Missing > 0);

                return BountyTurnInResult.Fail(BuildMissingDepositMessage(
                    missingTarget?.Target,
                    Math.Max(1, missingTarget?.Missing ?? 1)));
            }

            var completedTargetIndexes = new List<int>();
            var deposited = 0;

            foreach (var target in depositTargets)
            {
                var remaining = GetRemainingCount(target);
                var items = GetMatchingItems(character, slot, target);
                RemoveItems(character, items, remaining);
                ApplyProgress(slot, target, remaining);
                deposited += remaining;

                if (target.IsComplete)
                    completedTargetIndexes.Add(slot.Targets.IndexOf(target));
            }

            if (!BountySlotManager.Instance.PersistTurnInAtomic(character, slot))
            {
                return BountyTurnInResult.Fail(
                    "Le depot n'a pas ete enregistre. Aucun avancement de prime n'a ete valide.");
            }

            var completedContract = slot.IsObjectiveComplete;
            var result = BountyTurnInResult.Ok(deposited, slot);
            onAccepted?.Invoke(result);

            if (!completedContract)
                BountyQuestBridge.OnBountyProgressUpdated(character, slot);

            if (!completedContract)
            {
                foreach (var targetIndex in completedTargetIndexes.Where(index => index >= 0))
                    BountyQuestBridge.OnBountyObjectiveCompleted(character, slot, targetIndex, refreshFollowedTracker: false);
            }

            if (completedContract)
            {
                BountySlotManager.Instance.CompleteContract(character, slot,
                    completedSlot => onCompleted?.Invoke(completedSlot));
            }

            Logger.Info("[BountyTurnInService] {0} deposited {1} item(s) for slot {2}", character.Name, deposited, slot.Id);

            return result;
        }

        private static void ApplyProgress(BountySlotRecord slot, BountyTarget target, int amount)
        {
            if (target == null)
            {
                slot.CurrentCount += amount;
                return;
            }

            target.CurrentCount += amount;
            slot.SyncTargetsToJson();
        }

        private static bool TryGetValidTurnInSlot(Character character, int slotId, out BountySlotRecord slot, out string errorMessage)
        {
            slot = null;
            if (character == null)
            {
                errorMessage = "Personnage invalide.";
                return false;
            }

            slot = BountySlotManager.Instance.GetSlotById(slotId);
            if (slot == null)
            {
                errorMessage = "Contrat introuvable.";
                return false;
            }

            if (slot.CharacterId != character.Id)
            {
                errorMessage = "Contrat invalide pour ce personnage.";
                return false;
            }

            if (slot.Status != BountySlotStatus.Active)
            {
                errorMessage = "Ce contrat n'est pas actif.";
                return false;
            }

            if (!slot.RequiresTurnIn)
            {
                errorMessage = "Ce contrat ne necessite pas de depot.";
                return false;
            }

            if (GetIncompleteTargets(slot).Count == 0)
            {
                errorMessage = "Contrat deja complete.";
                return false;
            }

            errorMessage = string.Empty;
            return true;
        }

        private static List<BountyTarget> GetIncompleteTargets(BountySlotRecord slot)
        {
            return slot?.Targets?.Where(target => !target.IsComplete).ToList() ?? new List<BountyTarget>();
        }

        internal static List<BountyTarget> GetFullyDepositableTargets(BountySlotRecord slot, IDictionary<int, int> availableByItemId)
        {
            var result = new List<BountyTarget>();
            if (slot?.Targets == null || availableByItemId == null)
                return result;

            var remainingAvailability = new Dictionary<int, int>(availableByItemId);
            foreach (var target in slot.Targets.Where(target => !target.IsComplete))
            {
                var remaining = GetRemainingCount(target);
                if (remaining <= 0)
                    continue;

                var available = GetAvailableCount(remainingAvailability, target.MonsterId);
                if (available < remaining)
                    continue;

                remainingAvailability[target.MonsterId] = available - remaining;
                result.Add(target);
            }

            return result;
        }

        private static Dictionary<int, int> BuildAvailableItemCounts(Character character, BountySlotRecord slot, IEnumerable<BountyTarget> targets)
        {
            return targets
                .GroupBy(target => target.MonsterId)
                .ToDictionary(
                    group => group.Key,
                    group => GetMatchingItems(character, slot, group.First()).Sum(item => (int)item.Stack));
        }

        private static int GetAvailableCount(IDictionary<int, int> availableByItemId, int itemId)
        {
            return availableByItemId.TryGetValue(itemId, out var available) ? available : 0;
        }

        private static int GetRemainingCount(BountyTarget target)
        {
            return Math.Max(0, target.TargetCount - target.CurrentCount);
        }

        internal static string BuildMissingDepositMessage(BountyTarget target, int missing)
        {
            var safeMissing = Math.Max(1, missing);
            if (target == null)
                return $"Il manque {safeMissing} objet(s) pour ce depot.";

            var itemId = target.MonsterId;
            return $"Il manque {safeMissing} objet(s) de {GetItemName(itemId)} pour ce depot.";
        }

        private static string GetItemName(int itemId)
        {
            var template = ItemManager.Instance.TryGetTemplate(itemId);
            return template?.Name ?? $"Item#{itemId}";
        }

        private static List<BasePlayerItem> GetMatchingItems(Character character, BountySlotRecord slot, BountyTarget target)
        {
            return character.Inventory.GetItems()
                .Where(item => !item.IsEquiped())
                .Where(item => item.Template.Id == target.MonsterId)
                .Where(item => slot.ObjectiveTypeEnum != BountyObjectiveType.CraftItems || HasSelfCraftedEffect(item, character.Id))
                .OrderByDescending(item => item.Stack)
                .ToList();
        }

        private static bool HasSelfCraftedEffect(BasePlayerItem item, int characterId)
        {
            return item.Effects
                .OfType<EffectInteger>()
                .Any(effect => effect.EffectId == EffectsEnum.Effect_SelfCrafted && effect.Value == characterId);
        }

        private static void RemoveItems(Character character, List<BasePlayerItem> items, int count)
        {
            var remaining = count;
            foreach (var item in items)
            {
                if (remaining <= 0)
                    return;

                var stack = (int)item.Stack;
                var toRemove = remaining > stack ? stack : remaining;
                character.Inventory.RemoveItem(item, toRemove);
                remaining -= toRemove;
            }
        }
    }
}
