using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Interactives;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Interactives.Skills;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Handlers.Interactives;
using System;

namespace Stump.Server.WorldServer.Game.Interactives
{
    public class InteractiveObject : WorldObject
    {
        readonly Dictionary<int, Skill> m_skills = new Dictionary<int, Skill>();

        public InteractiveObject(Map map, InteractiveSpawn spawn)
        {
            Spawn = spawn;
            Position = new ObjectPosition(map, spawn.CellId);
            CharacterCanSee = new List<Character>();

            GenerateSkills();
        }

        public InteractiveSpawn Spawn
        {
            get;
        }

        public List<Character> CharacterCanSee;

        public bool Animated => Spawn.Animated || m_skills.Values.Any(x => x is SkillHarvest);

        public InteractiveStateEnum State
        {
            get;
            set;
        }

        public override int Id
        {
            get { return Spawn.Id; }
            protected set { Spawn.Id = value; }
        }

        public int ElementId => Spawn.Id;

        public int GraphicalElementId => Spawn.ElementId;

        /// <summary>
        /// Can be null
        /// </summary>
        public InteractiveTemplate Template => Spawn.Template;

        public override bool CanBeSee(WorldObject byObj)
        {
            if(Map.IsInstantiated && CharacterCanSee.Count != 0)
            {
                if(base.CanBeSee(byObj) && CharacterCanSee.Contains((byObj as Character)))
                {
                    return true;
                }
                else
                {
                    return false;
                }
            }

            return base.CanBeSee(byObj);
        }

        public void SetInteractiveState(InteractiveStateEnum state)
        {
            if (state == InteractiveStateEnum.STATE_ANIMATED && !Animated)
                return;

            State = state;

            InteractiveHandler.SendStatedElementUpdatedMessage(Map.Clients, ElementId, Cell.Id, (int) State);
        }

        void GenerateSkills()
        {
            foreach (var skillRecord in Spawn.GetSkills())
            {
                try
                {
                    var id = InteractiveManager.Instance.PopSkillId();
                    var skill = skillRecord.GenerateSkill(id, this);
                    var consult = skill as SkillConsultMerchant;

                    if (consult != null && TryMergeConsultMerchantSkill(id, consult))
                        continue;

                    m_skills.Add(id, skill);
                }
                catch (Exception ex)
                {
                    logger.Error($"Cannot generate skills of spawn {Spawn.Id} interactive ({Spawn.Template}) : {ex.Message}");
                }
            }

            EnsureBidHouseConsultSkill();
        }

        bool TryMergeConsultMerchantSkill(int id, SkillConsultMerchant consult)
        {
            var existing = m_skills.FirstOrDefault(entry => entry.Value is SkillConsultMerchant);
            if (existing.Value == null)
                return false;

            var existingConsult = (SkillConsultMerchant)existing.Value;
            if (consult.TypeCount > existingConsult.TypeCount)
            {
                m_skills.Remove(existing.Key);
                InteractiveManager.Instance.FreeSkillId(existing.Key);
                m_skills.Add(id, consult);
            }
            else
            {
                InteractiveManager.Instance.FreeSkillId(id);
            }

            return true;
        }

        void EnsureBidHouseConsultSkill()
        {
            if (Template == null || m_skills.Values.Any(skill => skill is SkillConsultMerchant))
                return;

            int skillId;
            if (!TryGetBidHouseConsultSkillId(Template.Id, out skillId))
                return;

            var skillRecord = InteractiveManager.Instance.GetCustomSkill(skillId);
            if (skillRecord == null)
            {
                logger.Warn("Bid house interactive {0} on map {1} cannot find Consult skill {2}.", Spawn.Id, Map.Id, skillId);
                return;
            }

            try
            {
                var runtimeSkillId = InteractiveManager.Instance.PopSkillId();
                m_skills.Add(runtimeSkillId, skillRecord.GenerateSkill(runtimeSkillId, this));
            }
            catch (Exception ex)
            {
                logger.Error($"Cannot generate bid house Consult skill {skillId} of spawn {Spawn.Id} interactive ({Spawn.Template}) : {ex.Message}");
            }
        }

        static bool TryGetBidHouseConsultSkillId(int templateId, out int skillId)
        {
            switch (templateId)
            {
                case 313: // Resources
                    skillId = 10759;
                    return true;
                case 314: // Equipment
                    skillId = 10758;
                    return true;
                case 315: // Consumables
                    skillId = 10760;
                    return true;
                case 318: // Runes
                    skillId = 11870;
                    return true;
                case 319: // Creatures
                    skillId = 12145;
                    return true;
                case 320: // Souls
                    skillId = 12136;
                    return true;
                case 381: // Cosmetics
                    skillId = 12131;
                    return true;
                default:
                    skillId = 0;
                    return false;
            }
        }

        public Skill GetSkill(int id)
        {
            Skill result;
            return !m_skills.TryGetValue(id, out result) ? null : result;
        }

        public IEnumerable<Skill> GetSkills() => m_skills.Values;

        public IEnumerable<Skill> GetEnabledSkills(Character character) => m_skills.Values.Where(entry => entry.IsEnabled(character));

        public IEnumerable<Skill> GetDisabledSkills(Character character) => m_skills.Values.Where(entry => entry is SkillHarvest && !entry.IsEnabled(character));

        public IEnumerable<InteractiveElementSkill> GetEnabledElementSkills(Character character)
            => m_skills.Values.Where(entry => entry.IsEnabled(character) && IsClientDisplayableSkill(entry)).Select(entry => entry.GetInteractiveElementSkill());

        public IEnumerable<InteractiveElementSkill> GetDisabledElementSkills(Character character)
            => m_skills.Values.Where(entry => !entry.IsEnabled(character) && IsClientDisplayableSkill(entry) && IsClientDisplayableDisabledSkill(entry)).Select(entry => entry.GetInteractiveElementSkill());

        private static bool IsClientDisplayableSkill(Skill skill)
        {
            if (skill == null)
                return false;

            if (!IsClientKnownSkillTemplate(skill.SkillTemplate))
                return false;

            // Custom interactives are server-defined actions. If their reused D2O template is hidden
            // or missing, filtering them out leaves the client with no skill and no clickable element.
            return skill.SkillTemplate?.ClientDisplay == true || skill is CustomSkill || (skill is SkillGeneric generic && generic.IsCustom);
        }

        private static bool IsClientKnownSkillTemplate(InteractiveSkillTemplate skillTemplate)
        {
            return skillTemplate != null &&
                Enum.IsDefined(typeof(SkillTemplateEnum), skillTemplate.Id);
        }

        private static bool IsClientDisplayableDisabledSkill(Skill skill)
        {
            return skill is SkillHarvest || (skill.SkillTemplate?.ParentJobId ?? 0) > 0;
        }

        private int ResolveElementTypeId()
        {
            if (Template != null)
                return Template.Id;

            // For custom interactives without a D2O template, resolve the element type
            // from the first available skill's InteractiveId, which points back to the
            // interactive template that owns the skill (e.g. 129 = generic).
            foreach (var skill in m_skills.Values)
            {
                if (skill.SkillTemplate?.InteractiveId > 0)
                    return skill.SkillTemplate.InteractiveId;
            }

            // Ultimate fallback: generic interactive (Dofus default "Interactive" ID).
            return 129;
        }

        public InteractiveElement GetInteractiveElement(Character character)
        {
            return new InteractiveElement(ElementId, ResolveElementTypeId(), GetEnabledElementSkills(character).ToArray(), GetDisabledElementSkills(character).ToArray(), true);
        }

        public InteractiveElement GetInteractiveElementWithBonus(Character character)
        {
            var typeId = ResolveElementTypeId();
            if (m_skills.Values.Any(x => x is ISkillWithAgeBonus))
                return new InteractiveElementWithAgeBonus(ElementId, typeId, GetEnabledElementSkills(character).ToArray(), GetDisabledElementSkills(character).ToArray(), true, m_skills.Values.OfType<ISkillWithAgeBonus>().Max(x => x.AgeBonus));

            return new InteractiveElement(ElementId, typeId, GetEnabledElementSkills(character).ToArray(), GetDisabledElementSkills(character).ToArray(), true);
        }

        public StatedElement GetStatedElement() => new StatedElement(ElementId, (ushort)Cell.Id, (uint)State, true);
    }
}
