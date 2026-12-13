using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.I18n;
using Stump.Server.WorldServer.Database.Quests;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Actors.RolePlay;

namespace Stump.Server.WorldServer.Game.Quests.Objectives
{
    public class DiscoverAreaObjective : QuestObjective
    {
        public DiscoverAreaObjective(Character character, QuestObjectiveTemplate template, bool finished, int subAreaId) : base(character, template, finished)
        {
            SubArea = World.Instance.GetSubArea(subAreaId);
        }

        public DiscoverAreaObjective(Character character, QuestObjectiveTemplate template, QuestObjectiveStatus finished, int subAreaId) : base(character, template, finished)
        {
            SubArea = World.Instance.GetSubArea(subAreaId);
        }

        public SubArea SubArea
        {
            get;
            set;
        }

        public override bool CanSee()
        {
            return true;
        }


        public override void EnableObjective()
        {
            Character.EnterMap += CharacterEnterMap;
        }


        public override void DisableObjective()
        {
            Character.EnterMap -= CharacterEnterMap;
        }

        private void CharacterEnterMap(RolePlayActor actor, Map map)
        {
            if (map.SubArea != SubArea)
                return;
            CompleteObjective();
        }

        public override QuestObjectiveInformations GetQuestObjectiveInformations()
        {
            // Protocol: objectiveStatus = true means ACTIVE, false means COMPLETED
            var targetName = string.Empty;

            try
            {
                if (SubArea != null)
                {
                    if (!string.IsNullOrWhiteSpace(SubArea.Record?.Name) && !string.Equals(SubArea.Record.Name, TextManager.MissingTextPlaceholder, System.StringComparison.Ordinal))
                    {
                        targetName = SubArea.Record.Name;
                    }
                    else if (SubArea.Area != null && !string.IsNullOrWhiteSpace(SubArea.Area.Record?.Name))
                    {
                        targetName = SubArea.Area.Record.Name;
                    }
                }
            }
            catch
            {
                // ignore resolution errors
            }

            if (string.IsNullOrWhiteSpace(targetName))
            {
                targetName = string.Format("Zone {0}", Template.Parameter0);
            }

            return new QuestObjectiveInformations((ushort)Template.Id, !ObjectiveRecord.Status, new[] { targetName });
        }

        public override int Completion()
        {
            return 0;
        }
    }
}
