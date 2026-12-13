using Stump.Server.WorldServer.Database.Interactives;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Interactives.Skills
{
    public class SkillGeneric : Skill
    {
        private readonly InteractiveCustomSkillRecord m_record;

        public SkillGeneric(int id, InteractiveSkillTemplate record, InteractiveObject interactiveObject)
            : base(id, record, interactiveObject)
        {
        }

        public SkillGeneric(int id, InteractiveCustomSkillRecord record, InteractiveObject interactiveObject)
            : base(id, record.Template, interactiveObject)
        {
            m_record = record;
        }

        public bool IsCustom => m_record != null;

        public override bool AreConditionsFilled(Character character)
        {
            return m_record == null || m_record.AreConditionsFilled(character);
        }

        public override int StartExecute(Character character)
        {
            return -1;
        }
    }
}
