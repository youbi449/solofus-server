using System.Drawing;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Bounties
{
    /// <summary>
    /// SOLOFUS: one-shot announcement telling a character who just reached the
    /// city-board unlock level that the capital militias recruit for the whole
    /// World of the Twelve. Kept side-effect free except for the message send.
    /// </summary>
    public static class BountyCityBoardsNotifier
    {
        public const ushort CityBoardsUnlockLevel = 50;

        public const string RecruitmentMessage =
            "Niveau 50 atteint ! Les tableaux de contrats de Bonta et Brakmar recrutent des aventuriers pour le monde des Douze. Rends-t'en à la Milice de ta capitale.";

        internal static readonly Color RecruitmentMessageColor = Color.Gold;

        public static bool ShouldAnnounceOnLevelUp(ushort currentLevel, int difference)
        {
            return difference > 0 && currentLevel >= CityBoardsUnlockLevel &&
                   currentLevel - difference < CityBoardsUnlockLevel;
        }

        public static void AnnounceCityBoardsUnlock(Character character)
        {
            character?.SendServerMessage(RecruitmentMessage, RecruitmentMessageColor);
        }
    }
}
