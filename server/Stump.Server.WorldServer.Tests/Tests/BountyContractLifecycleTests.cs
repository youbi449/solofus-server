using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class BountyContractLifecycleTests
    {
        [Fact]
        public void Accept_DelegatesOnceAndReturnsStableResult()
        {
            var backend = new RecordingBackend { AcceptResult = true };
            var lifecycle = new BountyContractLifecycle(backend);

            var result = lifecycle.Accept(CreateCharacter(10), 42);

            Assert.True(result.Success);
            Assert.Equal(new[] { "accept:42" }, backend.Calls);
        }

        [Fact]
        public void FightProgress_GroupsMonstersAndDungeonUnderOneCommand()
        {
            var backend = new RecordingBackend();
            var lifecycle = new BountyContractLifecycle(backend);

            var result = lifecycle.Progress(CreateCharacter(11),
                BountyProgressEvent.Fight(new[] { 100, 101, 102 }, 77));

            Assert.True(result.Success);
            Assert.Equal(4, result.AffectedCount);
            Assert.Equal(new[] { "monster:100", "monster:101", "monster:102", "dungeon:77" }, backend.Calls);
        }

        [Fact]
        public void TurnIn_PreservesBackendFailureMessage()
        {
            var backend = new RecordingBackend
            {
                TurnInResult = BountyTurnInResult.Fail("missing items")
            };
            var lifecycle = new BountyContractLifecycle(backend);

            var result = lifecycle.TurnIn(CreateCharacter(12), 5);

            Assert.False(result.Success);
            Assert.Equal("missing items", result.TurnInResult.Message);
            Assert.Equal(new[] { "turnin:5" }, backend.Calls);
        }

        [Fact]
        public void Abandon_AllReturnsAffectedCount()
        {
            var backend = new RecordingBackend { AbandonAllResult = 3 };
            var lifecycle = new BountyContractLifecycle(backend);

            var result = lifecycle.Abandon(CreateCharacter(13), BountyAbandonRequest.AllActive());

            Assert.True(result.Success);
            Assert.Equal(3, result.AffectedCount);
            Assert.Equal(new[] { "abandon-all" }, backend.Calls);
        }

        [Fact]
        public async Task CommandsForSameCharacter_AreSerialized()
        {
            var backend = new RecordingBackend { AcceptResult = true, DelayAccept = true };
            var lifecycle = new BountyContractLifecycle(backend);
            var character = CreateCharacter(14);

            await Task.WhenAll(
                Task.Run(() => lifecycle.Accept(character, 1)),
                Task.Run(() => lifecycle.Accept(character, 2)));

            Assert.Equal(1, backend.MaximumConcurrentAccepts);
        }

        private static Character CreateCharacter(int id)
        {
            return new Character(new CharacterRecord { Id = id }, null);
        }

        private sealed class RecordingBackend : IBountyContractLifecycleBackend
        {
            public List<string> Calls { get; } = new List<string>();
            public bool AcceptResult { get; set; }
            public bool DelayAccept { get; set; }
            public int MaximumConcurrentAccepts { get; private set; }
            public int AbandonAllResult { get; set; }
            public BountyTurnInResult TurnInResult { get; set; } = BountyTurnInResult.Fail("rejected");
            private int m_concurrentAccepts;

            public bool Accept(Character character, int slotId)
            {
                var concurrent = Interlocked.Increment(ref m_concurrentAccepts);
                MaximumConcurrentAccepts = Math.Max(MaximumConcurrentAccepts, concurrent);
                Calls.Add("accept:" + slotId);
                if (DelayAccept) Thread.Sleep(30);
                Interlocked.Decrement(ref m_concurrentAccepts);
                return AcceptResult;
            }
            public BountyTurnInResult TurnIn(Character character, int slotId,
                Action<BountyTurnInResult> onAccepted, Action<BountySlotRecord> onCompleted)
            {
                Calls.Add("turnin:" + slotId);
                return TurnInResult;
            }
            public bool Abandon(Character character, int slotId) { Calls.Add("abandon:" + slotId); return true; }
            public int AbandonAll(Character character) { Calls.Add("abandon-all"); return AbandonAllResult; }
            public void RecordMonsterKill(Character character, int monsterId) { Calls.Add("monster:" + monsterId); }
            public void RecordDungeonCompletion(Character character, int dungeonId) { Calls.Add("dungeon:" + dungeonId); }
            public void RecordHarvest(Character character, int itemId, int quantity) { Calls.Add("harvest:" + itemId + ":" + quantity); }
            public void RecordCraft(Character character, int itemId, int quantity) { Calls.Add("craft:" + itemId + ":" + quantity); }
            public void RecordKolizeumWin(Character character, int arenaMode) { Calls.Add("kolizeum:" + arenaMode); }
            public void RecordPvpHuntWin(Character character, BountySlotRecord contract) { Calls.Add("pvp:" + contract.Id); }
        }
    }
}
