using System.Collections.Generic;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Bounties;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    /// <summary>
    /// The live QuestStepInfoMessage dialogParams MUST match the overlay's
    /// format: [<c>{chatmonster,id}</c> or <c>{item,id}</c>, count].
    /// Sending [currentCount, targetCount] (the pre-fix bug) breaks the
    /// grimoire renderer because the text format uses #1=name, #2=count.
    /// </summary>
    public class BountyQuestBridgeDialogParamsTests
    {
        [Fact]
        public void BuildLiveDialogParams_DefeatMonsters_ReturnsChatmonsterTag()
        {
            var slot = BuildSlot(BountyObjectiveType.DefeatMonsters, monsterId: 1234, targetCount: 5);
            var dp = BountyQuestBridge.BuildLiveDialogParams(slot, slot.Targets[0]);
            Assert.StartsWith("{chatmonster,", dp[0]);
            Assert.Equal("5", dp[1]);
        }

        [Fact]
        public void BuildLiveDialogParams_HarvestItems_ReturnsItemTag()
        {
            var slot = BuildSlot(BountyObjectiveType.HarvestItems, monsterId: 888, targetCount: 10);
            var dp = BountyQuestBridge.BuildLiveDialogParams(slot, slot.Targets[0]);
            Assert.StartsWith("{item,", dp[0]);
            Assert.Equal("10", dp[1]);
        }

        [Fact]
        public void BuildLiveDialogParams_CraftItems_ReturnsItemTag()
        {
            var slot = BuildSlot(BountyObjectiveType.CraftItems, monsterId: 999, targetCount: 3);
            var dp = BountyQuestBridge.BuildLiveDialogParams(slot, slot.Targets[0]);
            Assert.StartsWith("{item,", dp[0]);
            Assert.Equal("3", dp[1]);
        }

        [Fact]
        public void BuildLiveDialogParams_MatchesOverlayDialogParams()
        {
            var slot = BuildSlot(BountyObjectiveType.DefeatMonsters, monsterId: 42, targetCount: 7);
            var live = BountyQuestBridge.BuildLiveDialogParams(slot, slot.Targets[0]);
            var overlay = BountyQuestBridge.GetObjectiveDialogParams(slot, slot.Targets[0]);
            Assert.Equal(overlay.Length, live.Length);
            for (int i = 0; i < live.Length; i++)
                Assert.Equal(overlay[i], live[i]);
        }

        [Fact]
        public void BuildQuestActiveInformations_UsesChatmonsterTag()
        {
            var slot = BuildSlot(BountyObjectiveType.DefeatMonsters, monsterId: 1234, targetCount: 5);
            var active = BountyQuestBridge.BuildQuestActiveInformations(slot);
            var obj = Assert.Single(active.Objectives);
            var wc = Assert.IsType<QuestObjectiveInformationsWithCompletion>(obj);
            Assert.StartsWith("{chatmonster,", wc.DialogParams[0]);
            Assert.Equal("5", wc.DialogParams[1]);
            Assert.Equal(0, wc.CurCompletion);
            Assert.Equal(5, wc.MaxCompletion);
        }

        [Fact]
        public void BuildQuestActiveInformations_PvpHunt_UsesTargetNameWithoutCompletionCounter()
        {
            var slot = BuildSlot(BountyObjectiveType.PvpHunt, monsterId: 13, targetCount: 28);
            slot.PendingPvpTarget = new BountyPvpTargetRecord { TargetName = "IronWraith", TargetMapId = 193200130 };

            var active = BountyQuestBridge.BuildQuestActiveInformations(slot);
            var obj = Assert.Single(active.Objectives);

            Assert.IsType<QuestObjectiveInformations>(obj);
            Assert.IsNotType<QuestObjectiveInformationsWithCompletion>(obj);
            Assert.Equal(new[] { "IronWraith", "Sous-zone #45" }, obj.DialogParams);
            Assert.Equal("Trouver et abattre #1 dans #2", BountyQuestBridge.GetObjectiveDisplayText(slot, slot.Targets[0]));
            Assert.Equal(new object[] { "IronWraith", "Sous-zone #45" }, BountyQuestBridge.GetObjectiveDialogParams(slot, slot.Targets[0]));
            Assert.Equal((int)Stump.DofusProtocol.Enums.QuestObjectiveTypeEnum.NONE,
                BountyQuestBridge.ResolveQuestObjectiveTypeId(BountyObjectiveType.PvpHunt));
        }

        [Fact]
        public void BuildQuestActiveInformations_MultiTarget_PerTargetTags()
        {
            var slot = new BountySlotRecord
            {
                Id = 17, CharacterId = 1, SubAreaId = 45,
                ObjectiveType = (int)BountyObjectiveType.DefeatMonsters,
                Rarity = BountyRarity.Rare,
                Targets = new List<BountyTarget>
                {
                    new BountyTarget(100, 4),
                    new BountyTarget(200, 6)
                }
            };
            var active = BountyQuestBridge.BuildQuestActiveInformations(slot);
            Assert.Equal(2, active.Objectives.Length);
            var first = Assert.IsType<QuestObjectiveInformationsWithCompletion>(active.Objectives[0]);
            var second = Assert.IsType<QuestObjectiveInformationsWithCompletion>(active.Objectives[1]);
            Assert.StartsWith("{chatmonster,", first.DialogParams[0]);
            Assert.Equal("4", first.DialogParams[1]);
            Assert.StartsWith("{chatmonster,", second.DialogParams[0]);
            Assert.Equal("6", second.DialogParams[1]);
        }

        [Fact]
        public void BuildQuestName_HuntingSeries_UsesTargetCountsNotBrokenDisplayName()
        {
            var slot = BuildSlot(BountyObjectiveType.DefeatMonsters, monsterId: 31, targetCount: 7);
            slot.CycleRoute = BountyHuntingSeriesService.SlotMarker;
            slot.DisplayName = "Chapitre 1 — Chasse ((not found))";

            var name = BountyQuestBridge.BuildQuestName(slot);

            Assert.Contains("7x", name);
            Assert.DoesNotContain("((not found))", name);
            Assert.DoesNotContain("Chapitre 1", name);
        }

        [Fact]
        public void ReleaseSessionIds_RecycledSlotGetsFreshQuestAndObjectiveIds()
        {
            var client = new TestWorldClient();
            var slot = BuildSlot(BountyObjectiveType.HarvestItems, monsterId: 311, targetCount: 20);
            slot.Id = 597;

            var firstQuestId = BountyQuestBridge.GetQuestIdForSlot(client, slot);
            var firstObjectiveId = BountyQuestBridge.GetObjectiveIdForTarget(client, slot, 0);

            BountyQuestBridge.ReleaseSessionIds(client, slot);

            var nextQuestId = BountyQuestBridge.GetQuestIdForSlot(client, slot);
            var nextObjectiveId = BountyQuestBridge.GetObjectiveIdForTarget(client, slot, 0);

            Assert.NotEqual(firstQuestId, nextQuestId);
            Assert.NotEqual(firstObjectiveId, nextObjectiveId);
            Assert.DoesNotContain(firstQuestId, client.BountyQuestSlotIds.Keys);
            Assert.Contains(firstQuestId, client.RetiredBountyQuestIds);
        }

        private static BountySlotRecord BuildSlot(BountyObjectiveType type, int monsterId, int targetCount)
        {
            return new BountySlotRecord
            {
                Id = 7, CharacterId = 1, SubAreaId = 45,
                ObjectiveType = (int)type, Rarity = BountyRarity.Common,
                Targets = new List<BountyTarget> { new BountyTarget(monsterId, targetCount) }
            };
        }

        private sealed class TestWorldClient : WorldClient
        {
            public TestWorldClient()
                : base("test")
            {
            }

            public override void Send(Message message)
            {
            }
        }
    }
}
