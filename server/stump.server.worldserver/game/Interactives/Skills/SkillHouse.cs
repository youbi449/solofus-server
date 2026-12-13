using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Database.Interactives;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Houses;
using Stump.Server.WorldServer.Game.Houses;

namespace Stump.Server.WorldServer.Game.Interactives.Skills
{
    /// <summary>« Acheter » (compétence 97) : proposée tant que la maison est sans propriétaire ou mise en vente par un autre joueur.</summary>
    [Discriminator("HouseBuy", typeof(Skill), typeof(int), typeof(InteractiveCustomSkillRecord), typeof(InteractiveObject))]
    public class SkillHouseBuy : CustomSkill
    {
        public SkillHouseBuy(int id, InteractiveCustomSkillRecord record, InteractiveObject interactiveObject)
            : base(id, record, interactiveObject)
        {
        }

        public override bool IsEnabled(Character character)
        {
            var house = HouseManager.Instance.GetOrCreate(InteractiveObject);
            return base.IsEnabled(character) && HouseManager.IsForSale(house) && house.OwnerCharacterId != character.Id;
        }

        public override int StartExecute(Character character)
        {
            var house = HouseManager.Instance.GetOrCreate(InteractiveObject);
            new HouseDialog(character, house, true).Open();
            return base.StartExecute(character);
        }
    }

    /// <summary>« Vendre » (compétence 98) : réservée au propriétaire, fixe ou retire le prix demandé.</summary>
    [Discriminator("HouseSell", typeof(Skill), typeof(int), typeof(InteractiveCustomSkillRecord), typeof(InteractiveObject))]
    public class SkillHouseSell : CustomSkill
    {
        public SkillHouseSell(int id, InteractiveCustomSkillRecord record, InteractiveObject interactiveObject)
            : base(id, record, interactiveObject)
        {
        }

        public override bool IsEnabled(Character character)
        {
            var house = HouseManager.Instance.GetOrCreate(InteractiveObject);
            return base.IsEnabled(character) && house.OwnerCharacterId == character.Id;
        }

        public override int StartExecute(Character character)
        {
            var house = HouseManager.Instance.GetOrCreate(InteractiveObject);
            new HouseDialog(character, house, false).Open();
            return base.StartExecute(character);
        }
    }
}
