using System;
using Stump.Server.WorldServer.Database.Achievements;
using Stump.Server.WorldServer.Game.Achievements.Criterions.Data;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Conditions;

namespace Stump.Server.WorldServer.Game.Achievements.Criterions
{
    public class BountyContractCountCriterion : AbstractCriterion<BountyContractCountCriterion, DefaultCriterionData>
    {
        public const string Identifier = "BC";
        private ushort? m_maxValue;

        public int Threshold => base[0][0];

        public override bool IsIncrementable => true;

        public override ushort MaxValue
        {
            get
            {
                if (m_maxValue == null)
                    m_maxValue = BuildMaxValue(Threshold);

                return m_maxValue.Value;
            }
        }

        public BountyContractCountCriterion(AchievementObjectiveRecord objective)
            : base(objective)
        {
        }

        public override DefaultCriterionData Parse(ComparaisonOperatorEnum @operator, params string[] parameters)
        {
            return new DefaultCriterionData(@operator, parameters);
        }

        public override bool Eval(Character character)
        {
            return BountyContractCompletionService.CountTotal(character.Id) > Threshold;
        }

        public override bool Lower(AbstractCriterion left)
        {
            return Threshold < ((BountyContractCountCriterion)left).Threshold;
        }

        public override bool Greater(AbstractCriterion left)
        {
            return Threshold > ((BountyContractCountCriterion)left).Threshold;
        }

        public override ushort GetPlayerValue(PlayerAchievement player)
        {
            return (ushort)Math.Min(MaxValue, BountyContractCompletionService.CountTotal(player.Owner.Id));
        }

        protected ushort BuildMaxValue(int threshold)
        {
            return (ushort)Math.Min(ushort.MaxValue, Math.Max(0, threshold) + 1);
        }
    }
}
