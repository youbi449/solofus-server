using Newtonsoft.Json.Linq;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    /// <summary>
    /// Interface for parsing and executing NPC reply actions from ActionJson
    /// Feature: 001-npc-overlay-migration
    /// </summary>
    public interface IReplyParser
    {
        /// <summary>
        /// Determines if this parser can handle the given ActionJson
        /// </summary>
        /// <param name="actionJson">Parsed ActionJson object</param>
        /// <returns>True if parser can handle this action type</returns>
        bool CanParse(JObject actionJson);

        /// <summary>
        /// Executes the reply action for the character
        /// </summary>
        /// <param name="character">Character executing the reply</param>
        /// <param name="dialog">Current NPC dialog context</param>
        /// <param name="actionJson">Parsed ActionJson object with action parameters</param>
        void Execute(Character character, NpcDialog dialog, JObject actionJson);
    }
}
