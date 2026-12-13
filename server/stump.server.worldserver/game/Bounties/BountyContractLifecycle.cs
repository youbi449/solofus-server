using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public enum BountyProgressKind { Fight, Harvest, Craft, KolizeumWin, PvpHuntWin }

    public sealed class BountyProgressEvent
    {
        private BountyProgressEvent(BountyProgressKind kind, IReadOnlyList<int> targetIds,
            int quantity, int dungeonId, BountySlotRecord contract)
        {
            Kind = kind;
            TargetIds = targetIds ?? new int[0];
            Quantity = quantity;
            DungeonId = dungeonId;
            Contract = contract;
        }

        public BountyProgressKind Kind { get; }
        public IReadOnlyList<int> TargetIds { get; }
        public int Quantity { get; }
        public int DungeonId { get; }
        public BountySlotRecord Contract { get; }

        public static BountyProgressEvent Fight(IEnumerable<int> monsterIds, int dungeonId = 0)
        {
            IReadOnlyList<int> targets = monsterIds == null
                ? (IReadOnlyList<int>)new int[0]
                : new List<int>(monsterIds);
            return new BountyProgressEvent(BountyProgressKind.Fight, targets, 1, dungeonId, null);
        }

        public static BountyProgressEvent Harvest(int itemId, int quantity) => Single(BountyProgressKind.Harvest, itemId, quantity);
        public static BountyProgressEvent Craft(int itemId, int quantity) => Single(BountyProgressKind.Craft, itemId, quantity);
        public static BountyProgressEvent KolizeumWin(int arenaMode) => Single(BountyProgressKind.KolizeumWin, arenaMode, 1);

        public static BountyProgressEvent PvpHuntWin(BountySlotRecord contract)
        {
            return new BountyProgressEvent(BountyProgressKind.PvpHuntWin, new int[0], 1, 0, contract);
        }

        private static BountyProgressEvent Single(BountyProgressKind kind, int targetId, int quantity)
        {
            return new BountyProgressEvent(kind, new[] { targetId }, quantity, 0, null);
        }
    }

    public sealed class BountyAbandonRequest
    {
        private BountyAbandonRequest(bool all, int slotId) { All = all; SlotId = slotId; }
        public bool All { get; }
        public int SlotId { get; }
        public static BountyAbandonRequest One(int slotId) => new BountyAbandonRequest(false, slotId);
        public static BountyAbandonRequest AllActive() => new BountyAbandonRequest(true, 0);
    }

    public sealed class BountyLifecycleResult
    {
        private BountyLifecycleResult(bool success, int affectedCount, BountyTurnInResult turnInResult)
        {
            Success = success;
            AffectedCount = affectedCount;
            TurnInResult = turnInResult;
        }

        public bool Success { get; }
        public int AffectedCount { get; }
        public BountyTurnInResult TurnInResult { get; }
        internal static BountyLifecycleResult Applied(int count = 1, BountyTurnInResult turnIn = null) =>
            new BountyLifecycleResult(true, count, turnIn);
        internal static BountyLifecycleResult Rejected(BountyTurnInResult turnIn = null) =>
            new BountyLifecycleResult(false, 0, turnIn);
    }

    public sealed class BountyContractLifecycle
    {
        private static readonly BountyContractLifecycle s_instance =
            new BountyContractLifecycle(new BountyContractLifecycleBackend());
        private readonly IBountyContractLifecycleBackend m_backend;
        private readonly ConcurrentDictionary<int, object> m_characterLocks = new ConcurrentDictionary<int, object>();

        public static BountyContractLifecycle Instance { get { return s_instance; } }

        internal BountyContractLifecycle(IBountyContractLifecycleBackend backend)
        {
            if (backend == null) throw new ArgumentNullException(nameof(backend));
            m_backend = backend;
        }

        public BountyLifecycleResult Accept(Character character, int slotId)
        {
            if (character == null || slotId <= 0) return BountyLifecycleResult.Rejected();
            return Locked(character, () => m_backend.Accept(character, slotId)
                ? BountyLifecycleResult.Applied() : BountyLifecycleResult.Rejected());
        }

        public BountyLifecycleResult Progress(Character character, BountyProgressEvent progress)
        {
            if (character == null || progress == null) return BountyLifecycleResult.Rejected();
            return Locked(character, () => ApplyProgress(character, progress));
        }

        public BountyLifecycleResult TurnIn(Character character, int slotId) => TurnIn(character, slotId, null, null);

        public BountyLifecycleResult TurnIn(Character character, int slotId,
            Action<BountyTurnInResult> onAccepted, Action<BountySlotRecord> onCompleted)
        {
            if (character == null || slotId <= 0) return BountyLifecycleResult.Rejected();
            return Locked(character, () =>
            {
                var result = m_backend.TurnIn(character, slotId, onAccepted, onCompleted);
                return result != null && result.Success
                    ? BountyLifecycleResult.Applied(1, result) : BountyLifecycleResult.Rejected(result);
            });
        }

        public BountyLifecycleResult Abandon(Character character, BountyAbandonRequest request)
        {
            if (character == null || request == null || (!request.All && request.SlotId <= 0))
                return BountyLifecycleResult.Rejected();
            return Locked(character, () =>
            {
                var count = request.All ? m_backend.AbandonAll(character) : (m_backend.Abandon(character, request.SlotId) ? 1 : 0);
                return count > 0 ? BountyLifecycleResult.Applied(count) : BountyLifecycleResult.Rejected();
            });
        }

        private BountyLifecycleResult ApplyProgress(Character character, BountyProgressEvent progress)
        {
            if (progress.Kind == BountyProgressKind.Fight)
            {
                var count = 0;
                foreach (var monsterId in progress.TargetIds)
                    if (monsterId > 0) { m_backend.RecordMonsterKill(character, monsterId); count++; }
                if (progress.DungeonId > 0) { m_backend.RecordDungeonCompletion(character, progress.DungeonId); count++; }
                return count > 0 ? BountyLifecycleResult.Applied(count) : BountyLifecycleResult.Rejected();
            }

            if (progress.Kind == BountyProgressKind.PvpHuntWin)
            {
                if (progress.Contract == null) return BountyLifecycleResult.Rejected();
                m_backend.RecordPvpHuntWin(character, progress.Contract);
                return BountyLifecycleResult.Applied();
            }

            if (progress.TargetIds.Count != 1 || progress.TargetIds[0] <= 0 || progress.Quantity <= 0)
                return BountyLifecycleResult.Rejected();

            switch (progress.Kind)
            {
                case BountyProgressKind.Harvest: m_backend.RecordHarvest(character, progress.TargetIds[0], progress.Quantity); break;
                case BountyProgressKind.Craft: m_backend.RecordCraft(character, progress.TargetIds[0], progress.Quantity); break;
                case BountyProgressKind.KolizeumWin: m_backend.RecordKolizeumWin(character, progress.TargetIds[0]); break;
                default: return BountyLifecycleResult.Rejected();
            }
            return BountyLifecycleResult.Applied();
        }

        private BountyLifecycleResult Locked(Character character, Func<BountyLifecycleResult> operation)
        {
            var sync = m_characterLocks.GetOrAdd(character.Id, ignored => new object());
            lock (sync) return operation();
        }
    }

    internal interface IBountyContractLifecycleBackend
    {
        bool Accept(Character character, int slotId);
        BountyTurnInResult TurnIn(Character character, int slotId, Action<BountyTurnInResult> onAccepted, Action<BountySlotRecord> onCompleted);
        bool Abandon(Character character, int slotId);
        int AbandonAll(Character character);
        void RecordMonsterKill(Character character, int monsterId);
        void RecordDungeonCompletion(Character character, int dungeonId);
        void RecordHarvest(Character character, int itemId, int quantity);
        void RecordCraft(Character character, int itemId, int quantity);
        void RecordKolizeumWin(Character character, int arenaMode);
        void RecordPvpHuntWin(Character character, BountySlotRecord contract);
    }

    internal sealed class BountyContractLifecycleBackend : IBountyContractLifecycleBackend
    {
        public bool Accept(Character c, int id) => BountySlotManager.Instance.AcceptContract(c, id);
        public BountyTurnInResult TurnIn(Character c, int id, Action<BountyTurnInResult> accepted, Action<BountySlotRecord> completed) => BountyTurnInService.TryTurnIn(c, id, accepted, completed);
        public bool Abandon(Character c, int id) => BountySlotManager.Instance.AbandonContract(c, id);
        public int AbandonAll(Character c) => BountySlotManager.Instance.AbandonAllActiveContracts(c);
        public void RecordMonsterKill(Character c, int id) => BountySlotManager.Instance.RecordMonsterKill(c, id);
        public void RecordDungeonCompletion(Character c, int id) => BountySlotManager.Instance.RecordDungeonCompletion(c, id);
        public void RecordHarvest(Character c, int id, int q) => BountySlotManager.Instance.RecordHarvest(c, id, q);
        public void RecordCraft(Character c, int id, int q) => BountySlotManager.Instance.RecordCraft(c, id, q);
        public void RecordKolizeumWin(Character c, int mode) => BountySlotManager.Instance.RecordKolizeumWin(c, mode);
        public void RecordPvpHuntWin(Character c, BountySlotRecord contract) => BountySlotManager.Instance.RecordPvpHuntWin(c, contract);
    }
}
