using Stump.Server.BaseServer.Database;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Interactives;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Interactives;

namespace Stump.Server.WorldServer.Game.Interactives.Skills
{
    [Discriminator((int)SkillTemplateEnum.BE_TRANSPORTED, typeof(Skill), typeof(int), typeof(InteractiveSkillTemplate), typeof(InteractiveObject))]
    [Discriminator("ZaapiTeleport", typeof(Skill), typeof(int), typeof(InteractiveCustomSkillRecord), typeof(InteractiveObject))]
    public class SkillZaapiTeleport : Skill
    {
        private readonly InteractiveCustomSkillRecord m_record;

        public SkillZaapiTeleport(int id, InteractiveSkillTemplate record, InteractiveObject interactiveObject)
            : base(id, record, interactiveObject)
        {
        }

        public SkillZaapiTeleport(int id, InteractiveCustomSkillRecord record, InteractiveObject interactiveObject)
            : base(id, record.Template, interactiveObject)
        {
            m_record = record;
        }

        public override bool AreConditionsFilled(Character character)
        {
            return m_record == null || m_record.AreConditionsFilled(character);
        }

        public override int StartExecute(Character character)
        {
            var dialog = new ZaapiDialog(character, InteractiveObject);
            dialog.Open();

            return base.StartExecute(character);
        }
    }
}
