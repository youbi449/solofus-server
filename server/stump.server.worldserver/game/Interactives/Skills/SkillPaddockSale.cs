using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Database.Interactives;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Paddocks;
using Stump.Server.WorldServer.Game.Maps.Paddocks;

namespace Stump.Server.WorldServer.Game.Interactives.Skills
{
    /// <summary>« Acheter l'enclos » : proposée à un membre de guilde ayant le droit d'achat quand l'enclos est abandonné ou en vente.</summary>
    [Discriminator("PaddockBuy", typeof(Skill), typeof(int), typeof(InteractiveCustomSkillRecord), typeof(InteractiveObject))]
    public class SkillPaddockBuy : CustomSkill
    {
        public SkillPaddockBuy(int id, InteractiveCustomSkillRecord record, InteractiveObject interactiveObject)
            : base(id, record, interactiveObject)
        {
        }

        public override bool IsEnabled(Character character)
            => base.IsEnabled(character) && PaddockManager.Instance.GetOrCreateByMap(InteractiveObject.Map).CanBuy(character);

        public override int StartExecute(Character character)
        {
            new PaddockSaleDialog(character, PaddockManager.Instance.GetOrCreateByMap(InteractiveObject.Map), false).Open();
            return base.StartExecute(character);
        }
    }

    /// <summary>« Vendre l'enclos » : réservée à la guilde propriétaire, qui n'a pas encore mis l'enclos en vente.</summary>
    [Discriminator("PaddockSell", typeof(Skill), typeof(int), typeof(InteractiveCustomSkillRecord), typeof(InteractiveObject))]
    public class SkillPaddockSell : CustomSkill
    {
        public SkillPaddockSell(int id, InteractiveCustomSkillRecord record, InteractiveObject interactiveObject)
            : base(id, record, interactiveObject)
        {
        }

        public override bool IsEnabled(Character character)
        {
            var paddock = PaddockManager.Instance.GetPaddockByMap(InteractiveObject.Map.Id);
            return base.IsEnabled(character) && paddock != null && !paddock.OnSale && paddock.CanSell(character);
        }

        public override int StartExecute(Character character)
        {
            new PaddockSaleDialog(character, PaddockManager.Instance.GetPaddockByMap(InteractiveObject.Map.Id), true).Open();
            return base.StartExecute(character);
        }
    }

    /// <summary>« Modifier le prix de vente » : même fenêtre, tant que l'enclos est en vente par la guilde propriétaire.</summary>
    [Discriminator("PaddockModifySell", typeof(Skill), typeof(int), typeof(InteractiveCustomSkillRecord), typeof(InteractiveObject))]
    public class SkillPaddockModifySell : CustomSkill
    {
        public SkillPaddockModifySell(int id, InteractiveCustomSkillRecord record, InteractiveObject interactiveObject)
            : base(id, record, interactiveObject)
        {
        }

        public override bool IsEnabled(Character character)
        {
            var paddock = PaddockManager.Instance.GetPaddockByMap(InteractiveObject.Map.Id);
            return base.IsEnabled(character) && paddock != null && paddock.OnSale && paddock.CanSell(character);
        }

        public override int StartExecute(Character character)
        {
            new PaddockSaleDialog(character, PaddockManager.Instance.GetPaddockByMap(InteractiveObject.Map.Id), true).Open();
            return base.StartExecute(character);
        }
    }
}
