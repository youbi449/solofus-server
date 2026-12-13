using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Database.Interactives;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Exchanges.HavenBag;
using Stump.Server.WorldServer.Game.HavenBags;

namespace Stump.Server.WorldServer.Game.Interactives.Skills
{
    [Discriminator("HavenBagChest", typeof(Skill), typeof(int), typeof(InteractiveCustomSkillRecord), typeof(InteractiveObject))]
    public class SkillHavenBagChest : CustomSkill
    {
        public SkillHavenBagChest(int id, InteractiveCustomSkillRecord record, InteractiveObject interactiveObject)
            : base(id, record, interactiveObject)
        {
        }

        public override bool AreConditionsFilled(Character character)
        {
            return base.AreConditionsFilled(character) &&
                   HavenBagManager.Instance.IsHavenBagMap(character.Map.Id) &&
                   character.Record.HavenBagOwnerId == character.Id;
        }

        public override int StartExecute(Character character)
        {
            new HavenBagChestDialog(character).Open();
            return base.StartExecute(character);
        }
    }
}
