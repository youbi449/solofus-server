using System;
using Stump.Server.WorldServer.Database.Achievements;
using Stump.Server.WorldServer.Game.Achievements.Criterions.Data;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Conditions;

namespace Stump.Server.WorldServer.Game.Achievements.Criterions
{
    public class BountyReputationRankCriterion : AbstractCriterion<BountyReputationRankCriterion, DefaultCriterionData>
    {
        public const string Identifier = "BP";
        private ushort? m_maxValue;

        public int RankMinusOne => base[0][0];

        public int RequiredRank => RankMinusOne + 1;

        public int AreaId => base[0][1];

        public override bool IsIncrementable => true;

        public override ushort MaxValue
        {
            get
            {
                if (m_maxValue == null)
                    m_maxValue = (ushort)Math.Min(ushort.MaxValue, Math.Max(1, RequiredRank));

                return m_maxValue.Value;
            }
        }

        public BountyReputationRankCriterion(AchievementObjectiveRecord objective)
            : base(objective)
        {
        }

        public override DefaultCriterionData Parse(ComparaisonOperatorEnum @operator, params string[] parameters)
        {
            return new DefaultCriterionData(@operator, parameters);
        }

        public override bool Eval(Character character)
        {
            return BountyReputationService.GetRank(character.Id, AreaId) > RankMinusOne;
        }

        public override bool Lower(AbstractCriterion left)
        {
            var other = (BountyReputationRankCriterion)left;
            return AreaId == other.AreaId && RankMinusOne < other.RankMinusOne;
        }

        public override bool Greater(AbstractCriterion left)
        {
            var other = (BountyReputationRankCriterion)left;
            return AreaId == other.AreaId && RankMinusOne > other.RankMinusOne;
        }

        public override ushort GetPlayerValue(PlayerAchievement player)
        {
            return (ushort)Math.Min(MaxValue, BountyReputationService.GetRank(player.Owner.Id, AreaId));
        }
    }
}
