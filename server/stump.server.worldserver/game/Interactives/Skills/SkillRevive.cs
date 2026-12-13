using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Database.Interactives;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Interactives.Skills
{
    [Discriminator((int)SkillTemplateEnum.REVIVE, typeof(Skill), typeof(int), typeof(InteractiveSkillTemplate), typeof(InteractiveObject))]
    [Discriminator("Revive", typeof(Skill), typeof(int), typeof(InteractiveCustomSkillRecord), typeof(InteractiveObject))]
    public class SkillRevive : Skill
    {
        private readonly InteractiveCustomSkillRecord m_record;

        public SkillRevive(int id, InteractiveSkillTemplate skillTemplate, InteractiveObject interactiveObject)
            : base(id, skillTemplate, interactiveObject)
        {
        }

        public SkillRevive(int id, InteractiveCustomSkillRecord skillTemplate, InteractiveObject interactiveObject)
            : base(id, skillTemplate.Template, interactiveObject)
        {
            m_record = skillTemplate;
        }

        public override bool IsEnabled(Character character) => character.PlayerLifeStatus == PlayerLifeStatusEnum.STATUS_PHANTOM && AreConditionsFilled(character);

        public override bool AreConditionsFilled(Character character)
        {
            return m_record == null || m_record.AreConditionsFilled(character);
        }

        public override int StartExecute(Character character)
        {
            character.Energy = 1000;
            character.RefreshStats();

            character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 33);

            return base.StartExecute(character);
        }
    }
}
