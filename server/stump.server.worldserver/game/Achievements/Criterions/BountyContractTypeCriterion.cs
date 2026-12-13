using System;
using System.Linq;
using Stump.Server.WorldServer.Database.Achievements;
using Stump.Server.WorldServer.Game.Achievements.Criterions.Data;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Conditions;

namespace Stump.Server.WorldServer.Game.Achievements.Criterions
{
    public class BountyContractTypeCriterion : AbstractCriterion<BountyContractTypeCriterion, BountyContractTypeCriterionData>
    {
        public const string Identifier = "BT";
        private ushort? m_maxValue;

        public int Threshold => this[0].Threshold;

        public int ObjectiveType => ObjectiveTypes.Length > 0 ? ObjectiveTypes[0] : 0;

        public int[] ObjectiveTypes => this[0].ObjectiveTypes;

        public override bool IsIncrementable => true;

        public override ushort MaxValue
        {
            get
            {
                if (m_maxValue == null)
                    m_maxValue = (ushort)Math.Min(ushort.MaxValue, Math.Max(0, Threshold) + 1);

                return m_maxValue.Value;
            }
        }

        public BountyContractTypeCriterion(AchievementObjectiveRecord objective)
            : base(objective)
        {
        }

        public override BountyContractTypeCriterionData Parse(ComparaisonOperatorEnum @operator, params string[] parameters)
        {
            return new BountyContractTypeCriterionData(@operator, parameters);
        }

        public override bool Eval(Character character)
        {
            return CountFor(character.Id) > Threshold;
        }

        public override bool Lower(AbstractCriterion left)
        {
            var other = (BountyContractTypeCriterion)left;
            return TypesKey == other.TypesKey && Threshold < other.Threshold;
        }

        public override bool Greater(AbstractCriterion left)
        {
            var other = (BountyContractTypeCriterion)left;
            return TypesKey == other.TypesKey && Threshold > other.Threshold;
        }

        public override ushort GetPlayerValue(PlayerAchievement player)
        {
            return (ushort)Math.Min(MaxValue, CountFor(player.Owner.Id));
        }

        private int CountFor(int characterId)
        {
            return ObjectiveTypes.Sum(objectiveType =>
                BountyContractCompletionService.CountByObjectiveType(characterId, objectiveType));
        }

        private string TypesKey => string.Join(",", ObjectiveTypes);
    }
}
