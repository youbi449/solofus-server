using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Quests;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Database.Npcs;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Database.Npcs.Actions;

namespace Stump.Server.WorldServer.Game.Quests.Objectives
{
    public class TalkToObjective : QuestObjective
    {
        public TalkToObjective(Character character, QuestObjectiveTemplate template, bool finished, int npcId) : base(character, template, finished)
        {
            Npc = NpcManager.Instance.GetNpcTemplate(npcId);
        }

        public TalkToObjective(Character character, QuestObjectiveTemplate template, QuestObjectiveStatus finished, int npcId) : base(character, template, finished)
        {
            Npc = NpcManager.Instance.GetNpcTemplate(npcId);
        }

        public NpcTemplate Npc
        {
            get;
            set;
        }

        public override bool CanSee()
        {
            return Character.Quests.Any(x => x.CurrentStep.Objectives.Any(y => y.Template.Parameter0 == Npc.Id));
        }

        public override void EnableObjective()
        {
            Character.InteractingWith += CharacterInteractingWith;

            // Feature: Immediate validation for NPCs already in dialog
            // If the player is already talking to the target NPC, validate immediately
            if (Character.IsTalkingWithNpc())
            {
                var dialog = Character.Dialog as Dialogs.Npcs.NpcDialog;
                if (dialog != null && dialog.Npc != null && dialog.Npc.Template.Id == Template.Parameter0)
                {
                    // Manually trigger validation check
                    CharacterInteractingWith(Character, dialog.Npc, NpcActionTypeEnum.ACTION_TALK, null);
                }
            }
        }

        public override void DisableObjective()
        {
            Character.InteractingWith -= CharacterInteractingWith;
        }

        private void CharacterInteractingWith(Character character, Npc npc, DofusProtocol.Enums.NpcActionTypeEnum actionType, Database.Npcs.Actions.NpcAction npcAction)
        {
            // npcAction can be null when manually triggered from EnableObjective
            bool isTalkAction = npcAction == null || npcAction is NpcTalkAction;

            if (!isTalkAction || npc.Template.Id != Template.Parameter0)
                return;

            if (Template.Type == QuestObjectiveTypeEnum.NPC_TALK_BACK)
            {
                // Return-to-NPC objectives finish when the dedicated reply is chosen,
                // not immediately when the dialog opens.
                return;
            }

            CompleteObjective();
        }

        public override QuestObjectiveInformations GetQuestObjectiveInformations()
        {
            // Build dialogParams with NPC name for client-side text formatting
            // Format: "Retourner voir #1" where #1 = NPC name
            var npcName = Npc != null ? Npc.Name : Template.Parameter0.ToString();

            var dialogParams = new[]
            {
                npcName  // #1 parameter for PatternDecoder
            };

            // Protocol: objectiveStatus = true means ACTIVE, false means COMPLETED
            return new QuestObjectiveInformations((ushort)Template.Id, !ObjectiveRecord.Status, dialogParams);
        }

        public override int Completion()
        {
            return 0;
        }
    }
}
