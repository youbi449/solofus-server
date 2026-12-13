using System;
using System.Drawing;
using System.Linq;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Database.Dopple;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Handlers.Context;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Starts the daily Dopeul fight from a temple trainer.
    /// ActionJson format: {"type":"dopeul", "monsterId":160}
    /// </summary>
    public sealed class DopeulReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            return string.Equals(actionJson["type"]?.ToString(), "dopeul", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[DopeulReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                var monsterIdToken = actionJson["monsterId"];
                if (monsterIdToken == null)
                {
                    ReplyParserLogger.LogMissingParameter("dopeul", "monsterId", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (!int.TryParse(monsterIdToken.ToString(), out var monsterId) || monsterId <= 0)
                {
                    ReplyParserLogger.LogValidationFailure("dopeul", $"Invalid monsterId '{monsterIdToken}'", character, dialog, actionJson.ToString());
                    dialog.Close();
                    return;
                }

                var now = DateTime.Now;
                var previousFight = character.DoppleCollection?.Dopeul?
                    .FirstOrDefault(entry => entry != null && entry.DopeulId == monsterId);

                if (previousFight != null && previousFight.Time > now)
                {
                    var remaining = previousFight.Time - now;
                    character.SendServerMessage(
                        $"Tu ne peux pas encore combattre ce Dopeul. Reviens dans <b>{remaining.Hours} heures et {remaining.Minutes} minutes</b>.",
                        Color.PaleVioletRed);
                    dialog.Close();
                    return;
                }

                var gradeId = GetGradeId(character.Level);
                var grade = Singleton<MonsterManager>.Instance.GetMonsterGrade(monsterId, gradeId);
                if (grade == null)
                {
                    ReplyParserLogger.LogValidationFailure(
                        "dopeul",
                        $"Monster {monsterId} has no grade {gradeId}",
                        character,
                        dialog,
                        actionJson.ToString());
                    dialog.Close();
                    return;
                }

                if (character.Map == null || character.Cell == null || character.Client == null)
                {
                    ReplyParserLogger.LogError("dopeul", character, dialog, "Character has no map, cell, or client");
                    dialog.Close();
                    return;
                }

                if (previousFight != null)
                    character.DoppleCollection.DeleteDopeul.Add(previousFight);

                var position = new ObjectPosition(character.Map, character.Cell, (DirectionsEnum)5);
                var monster = new Monster(grade, new MonsterGroup(0, position));
                var fight = Singleton<FightManager>.Instance.CreatePvDFight(character.Map);

                fight.ChallengersTeam.AddFighter(character.CreateFighter(fight.ChallengersTeam));
                fight.DefendersTeam.AddFighter(new MonsterFighter(fight.DefendersTeam, monster));
                fight.StartPlacement();

                dialog.Close();
                ContextHandler.HandleGameFightJoinRequestMessage(
                    character.Client,
                    new GameFightJoinRequestMessage(character.Fighter.Id, (ushort)fight.Id));
                character.SaveLater();

                Logger.Info(
                    "[DopeulReplyParser] Started Dopeul fight: character={0}, monster={1}, grade={2}, fight={3}",
                    character.Id,
                    monsterId,
                    gradeId,
                    fight.Id);
                ReplyParserLogger.LogSuccess("dopeul", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("dopeul", character, dialog, "Exception during fight initiation", ex, actionJson.ToString());
                dialog.Close();
            }
        }

        private static int GetGradeId(int characterLevel)
        {
            var gradeId = 1;
            while (gradeId < 12 && characterLevel > gradeId * 20 + 10)
                gradeId++;

            return gradeId;
        }
    }
}
