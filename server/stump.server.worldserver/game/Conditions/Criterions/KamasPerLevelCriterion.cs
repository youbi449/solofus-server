using System;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Conditions.Criterions
{
    /// <summary>
    /// Critère qui évalue le ratio kamas/niveau d'un joueur.
    /// Utile pour créer des conditions économiques adaptatives qui tiennent compte
    /// de la progression du joueur plutôt que de valeurs absolues.
    ///
    /// Token : PKL
    /// Format : PKL>200 (plus de 200 kamas par niveau)
    ///
    /// Exemples d'utilisation :
    /// - PKL>100 : le joueur a plus de 100 kamas par niveau
    /// - PKL<=50 : le joueur a 50 kamas par niveau ou moins
    /// - PL>10&PKL>150 : niveau > 10 ET plus de 150 kamas/niveau
    /// </summary>
    public class KamasPerLevelCriterion : Criterion
    {
        public const string Identifier = "PKL";

        public int Ratio
        {
            get;
            set;
        }

        public override bool Eval(Character character)
        {
            if (character.Level == 0)
                return false;

            int kamasPerLevel = (int)(character.Kamas / character.Level);
            return Compare(kamasPerLevel, Ratio);
        }

        public override void Build()
        {
            int ratio;

            if (!int.TryParse(Literal, out ratio))
                throw new Exception(string.Format("Cannot build KamasPerLevelCriterion, {0} is not a valid ratio", Literal));

            Ratio = ratio;
        }

        public override string ToString()
        {
            return FormatToString(Identifier);
        }
    }
}