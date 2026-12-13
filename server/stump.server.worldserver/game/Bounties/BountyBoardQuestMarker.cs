using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public static class BountyBoardQuestMarker
    {
        public const int BOUNTY_BOARD_QUEST_ID = 32500;
        private const uint BOUNTY_BOARD_QUEST_NAME_ID = 31804;
        private const string BOUNTY_BOARD_QUEST_FINGERPRINT = "bounty_board_marker_v1";

        public static bool HasAvailableContracts(Character character, int subAreaId)
        {
            if (character == null || subAreaId <= 0)
                return false;

            var slots = BountySlotManager.Instance.GetPersistedSlotsForZone(character, subAreaId);
            return slots != null && slots.Any(slot => slot.Status == BountySlotStatus.Available);
        }

        public static void EnsureOverlay(WorldClient client)
        {
            if (client == null)
                return;

            if (IsOverlayCached(client))
                return;

            SendQuestOverlay(client);
            SendI18n(client);
            client.QuestOverlayFingerprints[BOUNTY_BOARD_QUEST_ID] = BOUNTY_BOARD_QUEST_FINGERPRINT;
        }

        private static bool IsOverlayCached(WorldClient client)
        {
            return client.QuestOverlayFingerprints.TryGetValue(BOUNTY_BOARD_QUEST_ID, out var fingerprint) &&
                   fingerprint == BOUNTY_BOARD_QUEST_FINGERPRINT;
        }

        private static void SendQuestOverlay(WorldClient client)
        {
            var questData = BuildQuestData();
            var items = new List<ClientOverlayService.OverlayItem>
            {
                new ClientOverlayService.OverlayItem { Id = (uint)BOUNTY_BOARD_QUEST_ID, Obj = questData }
            };

            ClientOverlayService.Instance.SendOverlayDirect(client, "Quests", items);
        }

        private static Dictionary<string, object> BuildQuestData()
        {
            return new Dictionary<string, object>
            {
                { "id", BOUNTY_BOARD_QUEST_ID },
                { "nameId", BOUNTY_BOARD_QUEST_NAME_ID },
                { "stepIds", new object[0] },
                { "categoryId", 9 },
                { "repeatType", 1 },
                { "repeatLimit", 0 },
                { "isDungeonQuest", false },
                { "levelMin", 1 },
                { "levelMax", 200 },
                { "isPartyQuest", false },
                { "startCriterion", "" },
                { "followable", true }
            };
        }

        private static void SendI18n(WorldClient client)
        {
            var i18nPairs = new Dictionary<uint, string>
            {
                { BOUNTY_BOARD_QUEST_NAME_ID, "Tableau des primes" }
            };

            ClientOverlayService.Instance.SendI18nPairs(client, i18nPairs);
        }
    }
}
