using System;
using System.Linq;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.Quests;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Fights;

namespace Stump.Server.WorldServer.Game.Quests.Objectives
{
    public class DefeatMonstersObjective : QuestObjective
    {
        private int m_completion;

        public DefeatMonstersObjective(Character character, QuestObjectiveTemplate template, bool finished, int monsterId, int amount)
            : base(character, template, finished)
        {
            Monster = MonsterManager.Instance.GetTemplate(monsterId);
            Amount = amount;
            System.Console.WriteLine($"[DefeatMonster] Constructor1: char={character.Name}, monsterId={monsterId}, monsterName={Monster?.Name}, amount={amount}, finished={finished}, currentCompletion={Completions}");
        }

        public DefeatMonstersObjective(Character character, QuestObjectiveTemplate template, QuestObjectiveStatus finished, int monsterId, int amount)
          : base(character, template, finished)
        {
            Monster = MonsterManager.Instance.GetTemplate(monsterId);
            Amount = amount;
            System.Console.WriteLine($"[DefeatMonster] Constructor2: char={character.Name}, monsterId={monsterId}, monsterName={Monster?.Name}, amount={amount}, status={finished.Status}, currentCompletion={Completions}");
        }

        public MonsterTemplate Monster
        {
            get;
        }

        public int Amount
        {
            get;
        }

        public int Completions
        {
            get { return ObjectiveRecord.Completion; }
            private set
            {
                m_completion = value;
                ObjectiveRecord.Completion = value;
            }
        }

        public override void EnableObjective()
        {
            System.Console.WriteLine($"[DefeatMonster] EnableObjective: char={Character.Name}, monsterId={Monster?.Id}, monsterName={Monster?.Name}, subscribing to FightEnded event");
            Character.FightEnded += OnFightEnded;
        }

        private void OnFightEnded(Character character, CharacterFighter fighter)
        {
            // Log entry
            var questId = StepTemplate?.QuestId ?? -1;
            var monsterId = Monster?.Id ?? Template.Parameter0;
            System.Console.WriteLine($"[DefeatMonster] OnFightEnded called: character={character.Name}, questId={questId}, monsterId={monsterId}, currentCompletion={Completions}/{Amount}");

            // Check if it's a PvM fight
            if (!(fighter.Fight is FightPvM))
            {
                System.Console.WriteLine($"[DefeatMonster] Not a PvM fight, skipping");
                return;
            }

            // Check if it's arena
            if ((fighter.Fight as FightPvM).IsPvMArenaFight)
            {
                System.Console.WriteLine($"[DefeatMonster] Arena fight, skipping");
                return;
            }

            // Check if player won the fight
            if (fighter.Fight.Winners != fighter.Team)
            {
                System.Console.WriteLine($"[DefeatMonster] Player lost the fight, skipping");
                return;
            }

            // Count dead monsters of the target type
            var count = fighter.OpposedTeam.Fighters.OfType<MonsterFighter>().Count(x => x.IsDead() && x.Monster.Template == Monster);
            System.Console.WriteLine($"[DefeatMonster] Found {count} dead monsters of type {Monster?.Name ?? monsterId.ToString()}");

            if (count > 0)
            {
                var oldCompletions = Completions;
                Completions += count;
                System.Console.WriteLine($"[DefeatMonster] Updated completions: {oldCompletions} -> {Completions} (goal: {Amount})");

                if (Completions >= Amount)
                {
                    System.Console.WriteLine($"[DefeatMonster] Objective completed! Calling CompleteObjective()");
                    CompleteObjective();
                }
                else
                {
                    SendProgressUpdate();
                }
            }
            else
            {
                System.Console.WriteLine($"[DefeatMonster] No matching monsters killed");
            }
        }

        public override void DisableObjective()
        {
            Character.FightEnded -= OnFightEnded;
        }

        public override QuestObjectiveInformations GetQuestObjectiveInformations()
        {
            var monsterName = Monster != null
                ? $"{{chatmonster,{Monster.Id}::[{Monster.Name}]}}"
                : Template.Parameter0.ToString();
            
            // Cap the displayed completion at the required amount
            var displayedCompletion = Math.Min(Completions, Amount);
            var currentCount = displayedCompletion.ToString();
            var requiredCount = Amount.ToString();

            var dialogParams = new[]
            {
                monsterName,
                currentCount,
                requiredCount
            };

            // Protocol: objectiveStatus = true means ACTIVE (not completed), false means COMPLETED
            // DB: Status = false (0) means active, true (1) means completed
            // So we need to invert: !ObjectiveRecord.Status
            return new QuestObjectiveInformationsWithCompletion(
                (ushort)Template.Id,
                !ObjectiveRecord.Status,  // Invert: DB false (active) -> protocol true (active)
                dialogParams,
                (ushort)displayedCompletion,
                (ushort)Amount);
        }

        public override bool CanSee()
        {
            return true;
        }

        public override int Completion()
        {
            return Completions;
        }
    }
}
