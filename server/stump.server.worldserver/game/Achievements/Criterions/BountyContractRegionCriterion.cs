using System;
using Stump.Server.WorldServer.Database.Achievements;
using Stump.Server.WorldServer.Game.Achievements.Criterions.Data;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Conditions;

namespace Stump.Server.WorldServer.Game.Achievements.Criterions
{
    public class BountyContractRegionCriterion : AbstractCriterion<BountyContractRegionCriterion, BountyContractRegionCriterionData>
    {
        public const string Identifier = "BG";
        private ushort? m_maxValue;

        public int Threshold => this[0].Threshold;

        public int[] AreaIds => this[0].AreaIds;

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

        public BountyContractRegionCriterion(AchievementObjectiveRecord objective)
            : base(objective)
        {
        }

        public override BountyContractRegionCriterionData Parse(ComparaisonOperatorEnum @operator, params string[] parameters)
        {
            return new BountyContractRegionCriterionData(@operator, parameters);
        }

        public override bool Eval(Character character)
        {
            return BountyContractCompletionService.CountByAreas(character.Id, AreaIds) > Threshold;
        }

        public override bool Lower(AbstractCriterion left)
        {
            var other = (BountyContractRegionCriterion)left;
            return string.Join(",", AreaIds) == string.Join(",", other.AreaIds) && Threshold < other.Threshold;
        }

        public override bool Greater(AbstractCriterion left)
        {
            var other = (BountyContractRegionCriterion)left;
            return string.Join(",", AreaIds) == string.Join(",", other.AreaIds) && Threshold > other.Threshold;
        }

        public override ushort GetPlayerValue(PlayerAchievement player)
        {
            return (ushort)Math.Min(MaxValue, BountyContractCompletionService.CountByAreas(player.Owner.Id, AreaIds));
        }
    }
}
