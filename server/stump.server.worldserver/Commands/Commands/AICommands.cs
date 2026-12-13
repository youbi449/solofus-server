using System.Diagnostics;
using System.Linq;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.AI.Fights.Spells;
// using Stump.Server.WorldServer.AI.Fights.Telemetry; // namespace removed
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Population;

namespace Stump.Server.WorldServer.Commands.Commands
{
    public class AICommands : SubCommandContainer
    {
        public AICommands()
        {
            Aliases = new[] {"ai"};
            RequiredRole=RoleEnum.Administrator;
            Description = "Provides commands to manage and debug the ai";
        }
    }

    public class AIDebugCommand : InGameSubCommand
    {
        public AIDebugCommand()
        {
            Aliases = new[] {"debug"};
            RequiredRole=RoleEnum.Administrator;
            Description = "Enable/disable ai debug mode in current fight";
            ParentCommandType = typeof (AICommands);
        }

        public override void Execute(GameTrigger trigger)
        {
            if (!trigger.Character.IsInFight())
            {
                trigger.ReplyError("You must be in a fight");
                return;
            }

            trigger.Character.Fight.AIDebugMode = !trigger.Character.Fight.AIDebugMode;
            trigger.Reply("AI debug mode " + (trigger.Character.Fight.AIDebugMode ? "enabled" : "disabled"));
        }
    }

    public class AIPassCommand : InGameSubCommand
    {        
        public AIPassCommand()
        {
            Aliases = new[] {"pass"};
            RequiredRole=RoleEnum.Administrator;
            Description = "Pass current monster turn";
            ParentCommandType = typeof (AICommands);
        }

        public override void Execute(GameTrigger trigger)
        {
            if (!trigger.Character.IsInFight())
            {
                trigger.ReplyError("You must be in a fight");
                return;
            }

            if (!trigger.Character.Fight.AIDebugMode)
            {
                trigger.ReplyError("AI debug mode must be enabled");
                return;
            }

            if (!(trigger.Character.Fight.FighterPlaying is AIFighter))
            {
                trigger.ReplyError("Current fighter is not an AI fighter");
                return;
            }

            trigger.Character.Fight.FighterPlaying.PassTurn();
            trigger.Reply("Turn passed");
        }
    }

    public class AIActionsInfoCommand : InGameSubCommand
    {        
        public AIActionsInfoCommand()
        {
            Aliases = new[] {"actions"};
            RequiredRole=RoleEnum.Administrator;
            Description = "Get all possible actions of current ai";
            ParentCommandType = typeof (AICommands);
        }

        public override void Execute(GameTrigger trigger)
        {
            if (!trigger.Character.IsInFight())
            {
                trigger.ReplyError("You must be in a fight");
                return;
            }

            if (!trigger.Character.Fight.AIDebugMode)
            {
                trigger.ReplyError("AI debug mode must be enabled");
                return;
            }

            if (!(trigger.Character.Fight.FighterPlaying is AIFighter))
            {
                trigger.ReplyError("Current fighter is not an AI fighter");
                return;
            }

            var aiFighter = trigger.Character.Fight.FighterPlaying as AIFighter;

            foreach (var cast in aiFighter.Brain.SpellSelector.Possibilities)
            {
                trigger.Reply("(#1) Spell {0} ({1}) :: {2}", cast.Spell.Template.Name, cast.Spell.Id, SpellIdentifier.GetSpellCategories(cast.Spell));

                var dumper = new ObjectDumper(8)
                    {
                        MemberPredicate = (member) => !member.Name.Contains("Target")
                    };

                     trigger.Reply("\t{0} Targets", cast.Impacts.Count);
                    foreach (var impact in cast.Impacts)
                    {
                        trigger.Reply(dumper.DumpElement(impact));
}



            }
        }
    }
    public class AIActionExecuteCommand : InGameSubCommand
    {        
        public AIActionExecuteCommand()
        {
            Aliases = new[] {"exec"};
            RequiredRole=RoleEnum.Administrator;
            Description = "Force an ai to execute an action";
            ParentCommandType = typeof (AICommands);
            AddParameter("action", "a", "Index of the action to execute", 0);
        }

        public override void Execute(GameTrigger trigger)
        {
            if (!trigger.Character.IsInFight())
            {
                trigger.ReplyError("You must be in a fight");
                return;
            }

            if (!trigger.Character.Fight.AIDebugMode)
            {
                trigger.ReplyError("AI debug mode must be enabled");
                return;
            }

            if (!(trigger.Character.Fight.FighterPlaying is AIFighter))
            {
                trigger.ReplyError("Current fighter is not an AI fighter");
                return;
            }

            var aiFighter = trigger.Character.Fight.FighterPlaying as AIFighter;

            int index = trigger.Get<int>("action");

            if (index >= aiFighter.Brain.SpellSelector.Possibilities.Count)
            {
                trigger.ReplyError("Specify an index between 0 and " + (aiFighter.Brain.SpellSelector.Possibilities.Count - 1));
                return;
            }

            var cast = aiFighter.Brain.SpellSelector.Possibilities[index];

            //aiFighter.Brain.ExecuteSpellCast(cast);
        }
    }

    public class AIShowMovesCommand : InGameSubCommand
    {
        public AIShowMovesCommand()
          {
            Aliases = new[] {"showmoves"};
            RequiredRole=RoleEnum.Administrator;
            Description = "Show different possibles moves";
            ParentCommandType = typeof (AICommands);
            AddParameter("los", "los", "Show LoS", true, true);
          }

        public override void Execute(GameTrigger trigger)
        {
            if (!trigger.Character.IsInFight())
            {
                trigger.ReplyError("You must be in a fight");
                return;
            }

            if (!trigger.Character.Fight.AIDebugMode)
            {
                trigger.ReplyError("AI debug mode must be enabled");
                return;
            }

            if (!(trigger.Character.Fight.FighterPlaying is AIFighter))
            {
                trigger.ReplyError("Current fighter is not an AI fighter");
                return;
            }

            var aiFighter = trigger.Character.Fight.FighterPlaying as AIFighter;

            trigger.Character.ClearHighlight();

            var enemy =aiFighter.Brain.Environment.GetNearestEnemy();

            if (trigger.IsArgumentDefined("los"))
                trigger.Reply(trigger.Color("Cast with LoS", trigger.Character.HighlightCells(aiFighter.Brain.Environment.GetCellsWithLoS(enemy.Cell))));

            foreach (var spell in aiFighter.Spells.Values)
            {
                var cell = aiFighter.Brain.Environment.GetCellToCastSpell(new TargetCell(enemy.Cell), spell, spell.CurrentSpellLevel.CastTestLos);
                if (cell != null)
                    trigger.Reply(trigger.Color("Cast " + spell, trigger.Character.HighlightCell(cell)));
            }

            var fleeCell = aiFighter.Brain.Environment.GetCellToFlee();
            trigger.Reply(trigger.Color("Flee cell", trigger.Character.HighlightCell(fleeCell)));

        }
    }

    /// <summary>
    /// .ai pop — Affiche le nombre de PNJ-IA dans la sous-zone et la zone courante.
    /// Usage : .ai pop
    /// </summary>
    public class AIPopulationInfoCommand : InGameSubCommand
    {
        public AIPopulationInfoCommand()
        {
            Aliases           = new[] { "pop", "population" };
            RequiredRole      = RoleEnum.Player;
            Description       = "Affiche le nombre de PNJ-IA dans votre sous-zone et votre zone";
            ParentCommandType = typeof(AICommands);
        }

        public override void Execute(GameTrigger trigger)
        {
            var character = trigger.Character;
            var map       = character.Map;
            var subArea   = map?.SubArea;
            var area      = subArea?.Area;

            if (map == null || subArea == null || area == null)
            {
                trigger.ReplyError("Impossible de déterminer votre position.");
                return;
            }

            var manager = PopulationManager.Instance;

            // Comptage SubArea
            int subAreaCount = manager.GetPopulationCount(subArea);

            // Comptage Area = somme de toutes les SubAreas de la zone
            int areaCount = area.SubAreas
                .Sum(sa => manager.GetPopulationCount(sa));

            // Comptage map courante
            int mapCount = manager.GetPopulationCount(map);

            trigger.Reply("--- Population IA ---");
            trigger.Reply("Map actuelle ({0}) : {1} IA", map.Id, mapCount);
            trigger.Reply("Sous-zone {0} (id {1}) : {2} IA", subArea.Record.Name ?? subArea.Id.ToString(), subArea.Id, subAreaCount);
            trigger.Reply("Zone {0} (id {1}) : {2} IA", area.Name ?? area.Id.ToString(), area.Id, areaCount);
            trigger.Reply("Total serveur : {0} IA sur {1} maps", manager.GetTotalPopulationCount(), manager.GetPopulatedMapCount());

            var runtime = manager.GetPopulationRuntimeStats();
            trigger.Reply(
                "Bootstrap mondial : {0}/{1} IA, maps {2}/{3}, attente {4}, file {5}",
                runtime.CurrentActorCount,
                runtime.TargetActorCount,
                runtime.PopulatedMapCount,
                runtime.EligibleMapCount,
                runtime.PendingActorCount,
                runtime.SpawnQueueLength);
            trigger.Reply(
                "Migrations : actives {0}, faites {1}, refusees {2}; replacements demandes {3}; charge {4}% ({5})",
                runtime.ActiveMigrationCount,
                runtime.MigrationsCompleted,
                runtime.MigrationsRejected,
                runtime.QueuedRefillCount,
                runtime.ObservedLoadPercent,
                runtime.CreationPaused ? "pause" : "active");
        }
    }

}
