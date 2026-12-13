using System;
using System.Collections.Generic;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Game.Bounties
{
    /// <summary>Player-facing campaign rules; progress stays in the existing hunting series.</summary>
    internal static class BountyCampaign
    {
        public const short ScoutTitleId = 32001;
        public const uint ScoutTitleTextId = 3200101;
        public const string ScoutTitle = "Éclaireur de la milice";

        public static string GetChapterName(int chapter)
        {
            switch (chapter)
            {
                case 1: return "Prendre pied";
                case 2: return "Élargir la patrouille";
                case 3: return "Préparer l'assaut";
                default: return "L'épreuve du donjon";
            }
        }

        public static string GetMissionName(int slot)
        {
            switch (slot)
            {
                case 0: return "Reconnaissance";
                case 1: return "Patrouille";
                default: return "Menace locale";
            }
        }

        // A total budget, not a quota multiplied by each additional target.
        public static int GetKillBudget(int zoneLevel, int chapter, int slot)
        {
            var levelBonus = Math.Min(2, Math.Max(0, zoneLevel - 1) / 70);
            if (slot == 2)
                return 3 + levelBonus;
            return 4 + levelBonus + (slot == 1 ? 2 : 0) + Math.Min(2, Math.Max(0, chapter - 1));
        }

        public static int GetTargetCount(int chapter, int slot)
        {
            return slot == 1 ? (chapter >= 3 ? 3 : 2) : 1;
        }

        public static bool CanComplete(BountyHuntingSeriesState state, BountySlotRecord contract)
        {
            return state != null && !state.IsComplete && contract != null &&
                state.CharacterId == contract.CharacterId && contract.IsHuntingSeries &&
                contract.SeriesBatch == state.CurrentChapter &&
                contract.IsHuntingSeriesFinal == state.IsFinale;
        }

        public static void SendTitleOverlay(WorldClient client)
        {
            if (client == null || !client.Connected)
                return;
            ClientOverlayService.Instance.SendI18nPairs(client, new Dictionary<uint, string>
            {
                [ScoutTitleTextId] = ScoutTitle,
                [ScoutTitleTextId + 1] = "Éclaireuse de la milice"
            });
            ClientOverlayService.Instance.SendOverlayDirect(client, "Titles", new List<ClientOverlayService.OverlayItem>
            {
                new ClientOverlayService.OverlayItem
                {
                    Id = (uint)ScoutTitleId,
                    Obj = new Dictionary<string, object>
                    {
                        ["id"] = ScoutTitleId, ["nameMaleId"] = ScoutTitleTextId,
                        ["nameFemaleId"] = ScoutTitleTextId + 1, ["visible"] = true, ["categoryId"] = 1
                    }
                }
            });
        }
    }
}
