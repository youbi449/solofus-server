using System;
using Stump.Server.WorldServer.Database.Achievements;
using Stump.Server.WorldServer.Game.Achievements.Criterions.Data;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Conditions;

namespace Stump.Server.WorldServer.Game.Achievements.Criterions
{
    public class BountyContractRarityCriterion : AbstractCriterion<BountyContractRarityCriterion, DefaultCriterionData>
    {
        public const string Identifier = "BR";
        private ushort? m_maxValue;

        public int Threshold => base[0][0];

        public int MinRarityRank => base[0][1];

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

        public BountyContractRarityCriterion(AchievementObjectiveRecord objective)
            : base(objective)
        {
        }

        public override DefaultCriterionData Parse(ComparaisonOperatorEnum @operator, params string[] parameters)
        {
            return new DefaultCriterionData(@operator, parameters);
        }

        public override bool Eval(Character character)
        {
            return BountyContractCompletionService.CountByMinimumRarity(character.Id, MinRarityRank) > Threshold;
        }

        public override bool Lower(AbstractCriterion left)
        {
            var other = (BountyContractRarityCriterion)left;
            return MinRarityRank == other.MinRarityRank && Threshold < other.Threshold;
        }

        public override bool Greater(AbstractCriterion left)
        {
            var other = (BountyContractRarityCriterion)left;
            return MinRarityRank == other.MinRarityRank && Threshold > other.Threshold;
        }

        public override ushort GetPlayerValue(PlayerAchievement player)
        {
            return (ushort)Math.Min(MaxValue,
                BountyContractCompletionService.CountByMinimumRarity(player.Owner.Id, MinRarityRank));
        }
    }
}
