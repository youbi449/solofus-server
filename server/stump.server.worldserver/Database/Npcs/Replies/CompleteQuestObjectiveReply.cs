using System.Linq;
using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;

namespace Stump.Server.WorldServer.Database.Npcs.Replies
{
    [Discriminator("Objective", typeof(NpcReply), typeof(NpcReplyRecord))]
    public class CompleteQuestObjectiveReply : NpcReply
    {
        public CompleteQuestObjectiveReply(NpcReplyRecord record)
            : base(record)
        {
        }

        public int ObjectiveId
        {
            get { return Record.GetParameter<int>(0); }
            set { Record.SetParameter(0, value); }
        }

        public override bool CanShow(Npc npc, Character character)
        {
            // Show this reply if the objective exists and is NOT finished yet
            var objective = character.Quests
                .SelectMany(x => x.CurrentStep.Objectives)
                .FirstOrDefault(x => x.Template.Id == ObjectiveId);

            var canShow = base.CanShow(npc, character) && 
                          objective != null && 
                          !objective.Finished;  // Changed: show when NOT finished

            System.Console.WriteLine($"[CompleteQuestObjectiveReply] CanShow: ObjectiveId={ObjectiveId}, " +
                                    $"objectiveExists={objective != null}, " +
                                    $"finished={objective?.Finished ?? false}, " +
                                    $"result={canShow} (Character={character?.Name})");

            return canShow;
        }

        public override bool CanExecute(Npc npc, Character character)
        {
            if (!base.CanExecute(npc, character))
                return false;

            var objective = character.Quests
                .SelectMany(x => x.CurrentStep.Objectives)
                .FirstOrDefault(x => x.Template.Id == ObjectiveId);

            var canExecute = objective != null && !objective.Finished;

            System.Console.WriteLine($"[CompleteQuestObjectiveReply] CanExecute: ObjectiveId={ObjectiveId}, " +
                                    $"objectiveExists={objective != null}, " +
                                    $"finished={objective?.Finished ?? false}, " +
                                    $"result={canExecute} (Character={character?.Name})");

            return canExecute;
        }

        public override bool Execute(Npc npc, Character character)
        {
            var objective = character.Quests.SelectMany(x => x.CurrentStep.Objectives).FirstOrDefault(x => x.Template.Id == ObjectiveId);

            if (objective == null || objective.Finished)
                return false;

            objective.CompleteObjective();
            return base.Execute(npc, character);
        }
    }
}