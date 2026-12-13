using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums.Custom;
using Stump.Server.WorldServer.Database.Achievements;
using Stump.Server.WorldServer.Game.Achievements.Criterions.Data;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Conditions;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Stump.Server.WorldServer.Game.Achievements.Criterions
{
    public abstract class AbstractCriterion<T, Data> : AbstractCriterion
        where T : AbstractCriterion<T, Data>
        where Data : CriterionData
    {
        // FIELDS
        private List<Data> m_criterions;

        // PROPERTIES
        public Data this[int index]
        {
            get
            {
                return this.m_criterions[index];
            }
        }

        // CONSTRUCTORS
        public AbstractCriterion(AchievementObjectiveRecord objective)
        {
            this.m_criterions = new List<Data>();

            this.Parse(objective);
        }

        // METHODS
        public abstract Data Parse(ComparaisonOperatorEnum @operator, params string[] parameters);
        public override void Parse(AchievementObjectiveRecord objective)
        {
            base.m_defaultObjective = objective;
            var expectedName = AbstractCriterion.GetIdentifier(GetType());

            // First split by | (OR), then handle & (AND) within each part
            var orCriterions = objective.Criterion.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var orItem in orCriterions)
            {
                // Split by & (AND) to handle composite criterions like "OA=116&SC=5&ST=2"
                // We only care about the FIRST criterion that matches our type
                var andParts = orItem.Split(new char[] { '&' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var item in andParts)
                {
                    var match = Regex.Match(NormalizeCriterionPart(item), "^(?<name>[a-zA-Z]{2})(?<operator>[<=>]{1})(?<content>[^)&|]*)");
                    if (match.Success)
                    {
                        // Only parse criterions that match this concrete criterion type.
                        var criterionName = match.Groups["name"].Value;

                        if (criterionName == expectedName)
                        {
                            this.m_criterions.Add(this.Parse(
                                AbstractCriterion.GetOperator(match.Groups["operator"].Value[0]),
                                match.Groups["content"].Value.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries)));
                            break; // Only parse the first matching criterion per OR group
                        }
                    }
                }
            }
        }

        private static string NormalizeCriterionPart(string criterion)
        {
            var result = (criterion ?? string.Empty).Trim();

            while (result.StartsWith("("))
                result = result.Substring(1).TrimStart();

            while (result.EndsWith(")"))
                result = result.Substring(0, result.Length - 1).TrimEnd();

            return result;
        }

        public T GetNext()
        {
            return base.Next as T;
        }
    }

    public abstract class AbstractCriterion
    {
        // FIELDS
        protected AchievementObjectiveRecord m_defaultObjective;
        protected List<AchievementTemplate> m_usefullFor;
        private AbstractCriterion m_next;
        private static readonly string[] KnownIdentifiers =
        {
            AchievementCriterion.Identifier,
            AchievementPointsCriterion.Identifier,
            CraftCountCriterion.Identifier,
            DecraftCountCriterion.Identifier,
            LevelCriterion.Identifier,
            JobLevelCriterion.Identifier,
            ChallengeCountCriterion.Identifier,
            ChallengeInDungeonCountCriterion.Identifier,
            QuestFinishedCountCriterion.Identifier,
            KillMonsterWithChallengeCriterion.Identifier,
            KillBossCriterion.Identifier,
            KillBossWithChallengeCriterion.Identifier,
            IdolsScoreCriterion.Identifier,
            QuestFinishedCriterion.Identifier,
            HaveItemCriterion.Identifier,
            BountyContractCountCriterion.Identifier,
            BountyContractAreaCriterion.Identifier,
            BountyContractRegionCriterion.Identifier,
            BountyContractSubAreaCriterion.Identifier,
            BountyContractTypeCriterion.Identifier,
            BountyContractRarityCriterion.Identifier,
            BountyReputationRankCriterion.Identifier
        };

        // PROPERTIES
        public string Criterion
        {
            get
            {
                return this.m_defaultObjective.Criterion;
            }
        }
        public AchievementObjectiveRecord DefaultObjective
        {
            get
            {
                return this.m_defaultObjective;
            }
        }
        public IReadOnlyList<AchievementTemplate> UsefullFor
        {
            get
            {
                return this.m_usefullFor.AsReadOnly();
            }
        }
        public virtual ushort MaxValue
        {
            get
            {
                return 1;
            }
        }
        public virtual bool IsIncrementable
        {
            get
            {
                return false;
            }
        }
        public AbstractCriterion Next
        {
            get
            {
                return this.m_next;
            }
            set
            {
                this.m_next = value;
            }
        }

        // CONSTRUCTORS
        public AbstractCriterion()
        {
            this.m_usefullFor = new List<AchievementTemplate>();
        }

        // METHODS
        public static ComparaisonOperatorEnum GetOperator(char c)
        {
            ComparaisonOperatorEnum result;
            switch (c)
            {
                case '<':
                    result = ComparaisonOperatorEnum.INFERIOR;
                    break;
                case '>':
                    result = ComparaisonOperatorEnum.SUPERIOR;
                    break;
                case '=':
                    result = ComparaisonOperatorEnum.EQUALS;
                    break;

                default:
                    throw new Exception("");
            }

            return result;
        }

        public static AbstractCriterion CreateCriterion(AchievementObjectiveRecord objective)
        {
            AbstractCriterion result;
            var name = ExtractKnownIdentifier(objective.Criterion);
            if (!string.IsNullOrWhiteSpace(name))
            {
                if (!Singleton<AchievementManager>.Instance.TryGetAbstractCriterion(objective.Criterion, out result))
                {
                    switch (name)
                    {
                        case AchievementCriterion.Identifier:
                            var achievementCriterion = new AchievementCriterion(objective);
                            result = achievementCriterion;

                            if (achievementCriterion.Achievement != null)
                            {
                                Singleton<AchievementManager>.Instance.AddAchievementCriterion(achievementCriterion);
                            }
                            break;

                        case AchievementPointsCriterion.Identifier:
                            result = new AchievementPointsCriterion(objective);
                            break;
                        
                        case CraftCountCriterion.Identifier:
                            result = new CraftCountCriterion(objective);
                            break;

                        case DecraftCountCriterion.Identifier:
                            result = new DecraftCountCriterion(objective);
                            break;

                        case LevelCriterion.Identifier:
                            result = new LevelCriterion(objective);
                            break;
                        
                        case JobLevelCriterion.Identifier:
                            result = new JobLevelCriterion(objective);
                            break;

                        case ChallengeCountCriterion.Identifier:
                            result = new ChallengeCountCriterion(objective);
                            break;

                        case ChallengeInDungeonCountCriterion.Identifier:
                            result = new ChallengeInDungeonCountCriterion(objective);
                            break;

                        case QuestFinishedCountCriterion.Identifier:
                            result = new QuestFinishedCountCriterion(objective);
                            break;

                        case KillMonsterWithChallengeCriterion.Identifier:
                            var monsterCriterion = new KillMonsterWithChallengeCriterion(objective);
                            result = monsterCriterion;
                            if (monsterCriterion.Monster != null)
                                Singleton<AchievementManager>.Instance.AddKillMonsterWithChallengeCriterion(
                                    monsterCriterion);
                            break;
                        case KillBossCriterion.Identifier:
                            var bossCriterion = new KillBossCriterion(objective);
                            result = bossCriterion;
                            if (bossCriterion.Monster != null)
                                Singleton<AchievementManager>.Instance.AddKillBossCriterion(
                                    bossCriterion);
                            break;
                        
                        case KillBossWithChallengeCriterion.Identifier:
                            var bossChallCriterion = new KillBossWithChallengeCriterion(objective);
                            result = bossChallCriterion;
                            if (bossChallCriterion.Monster != null)
                                Singleton<AchievementManager>.Instance.AddKillBossWithChallengeCriterion(
                                    bossChallCriterion);
                            break;

                        case IdolsScoreCriterion.Identifier:
                            var idolsCriterion = new IdolsScoreCriterion(objective);
                            result = idolsCriterion;
                            if (idolsCriterion.Monster != null)
                                Singleton<AchievementManager>.Instance.AddIdolsScoreCriterion(
                                    idolsCriterion);
                            break;

                        case QuestFinishedCriterion.Identifier:
                            var questFinishedCriterion = new QuestFinishedCriterion(objective);
                            result = questFinishedCriterion;
                                Singleton<AchievementManager>.Instance.AddQuestFinishedCriterion(
                                    questFinishedCriterion);
                            break;

                        case HaveItemCriterion.Identifier:
                            var haveItemCriterion = new HaveItemCriterion(objective);
                            result = haveItemCriterion;
                            Singleton<AchievementManager>.Instance.AddhaveItemCriterion(
                                haveItemCriterion);
                            break;

                        case BountyContractCountCriterion.Identifier:
                            result = new BountyContractCountCriterion(objective);
                            break;

                        case BountyContractAreaCriterion.Identifier:
                            result = new BountyContractAreaCriterion(objective);
                            break;

                        case BountyContractRegionCriterion.Identifier:
                            result = new BountyContractRegionCriterion(objective);
                            break;

                        case BountyContractSubAreaCriterion.Identifier:
                            result = new BountyContractSubAreaCriterion(objective);
                            break;

                        case BountyContractTypeCriterion.Identifier:
                            result = new BountyContractTypeCriterion(objective);
                            break;

                        case BountyContractRarityCriterion.Identifier:
                            result = new BountyContractRarityCriterion(objective);
                            break;

                        case BountyReputationRankCriterion.Identifier:
                            result = new BountyReputationRankCriterion(objective);
                            break;

                        default:
                            return null;
                    }

                    Singleton<AchievementManager>.Instance.AddCriterion(result);
                }
            }
            else
            {
                result = null;
            }

            return result;
        }

        public static string GetIdentifier(Type criterionType)
        {
            var field = criterionType.GetField("Identifier");
            return field == null ? string.Empty : field.GetValue(null) as string;
        }

        private static string ExtractKnownIdentifier(string criterion)
        {
            if (string.IsNullOrWhiteSpace(criterion))
                return null;

            var matches = Regex.Matches(criterion, "(?<name>[a-zA-Z]{2})(?=[<=>])");
            foreach (Match match in matches)
            {
                var name = match.Groups["name"].Value;
                foreach (var identifier in KnownIdentifiers)
                {
                    if (name == identifier)
                        return name;
                }
            }

            return null;
        }

        public void AddUsefullness(AchievementTemplate template)
        {
            if (template != null)
            {
                this.m_usefullFor.Add(template);
            }
        }

        public abstract void Parse(AchievementObjectiveRecord objective);

        public virtual DofusProtocol.Types.AchievementObjective GetAchievementObjective(AchievementObjectiveRecord objectiveRecord, PlayerAchievement player)
        {
            return new DofusProtocol.Types.AchievementObjective(objectiveRecord.Id, this.MaxValue);
        }

        public virtual bool Eval(Character character)
        {
            return false;
        }

        public virtual bool Lower(AbstractCriterion left)
        {
            return false;
        }
        public virtual bool Greater(AbstractCriterion left)
        {
            return false;
        }

        public static bool operator <(AbstractCriterion right, AbstractCriterion left)
        {
            return right.Lower(left);
        }
        public static bool operator >(AbstractCriterion right, AbstractCriterion left)
        {
            return right.Greater(left);
        }

        public virtual ushort GetPlayerValue(PlayerAchievement player)
        {
            return 0;
        }
    }
}
