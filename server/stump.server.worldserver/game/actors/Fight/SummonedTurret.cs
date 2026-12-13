using System;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Interfaces;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.States;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Actors.Fight
{
    public sealed class SummonedTurret : SummonedFighter, ICreature
    {
        private readonly StatsFields m_stats;
        private Spell m_spell;
        private ElementType? m_harpoonerElement;
        private SpellStatesEnum? m_harpoonerElementState;

        public static bool IsTurretMonster(int monsterId)
        {
            switch ((MonsterIdEnum)NormalizeMonsterId(monsterId))
            {
                case MonsterIdEnum.HARPONNEUSE:
                case MonsterIdEnum.GARDIENNE:
                case MonsterIdEnum.TACTIRELLE:
                case MonsterIdEnum.CHALUTIER:
                case MonsterIdEnum.FOREUSE:
                case MonsterIdEnum.BATHYSCAPHE:
                    return true;
                default:
                    return false;
            }
        }

        public static int NormalizeMonsterId(int monsterId)
        {
            switch (monsterId)
            {
                case 5837:
                    return (int)MonsterIdEnum.TACTIRELLE;
                case 5836:
                    return (int)MonsterIdEnum.HARPONNEUSE;
                case 5835:
                    return (int)MonsterIdEnum.GARDIENNE;
                case 5832:
                    return (int)MonsterIdEnum.CHALUTIER;
                case 5833:
                    return (int)MonsterIdEnum.FOREUSE;
                case 5831:
                    return (int)MonsterIdEnum.BATHYSCAPHE;
                default:
                    return monsterId;
            }
        }

        public SummonedTurret(int id, FightActor summoner, MonsterGrade template, Spell spell, Cell cell)
            : base(id, summoner.Team, template.Spells, summoner, cell, template.Template.Id, template)
        {
            Caster = summoner;
            Monster = template;
            Look = Monster.Template.EntityLook.Clone();

            AlreadyRecursive = false;

            m_spell = spell;
            m_stats = new StatsFields(this);
            m_stats.Initialize(template);

            m_stats.MP.Modified += OnMPModified;

            AdjustStats();
            ConfigureHarpoonerElement();

            if ((MonsterIdEnum)NormalizeMonsterId(Monster.Template.Id) == MonsterIdEnum.TACTIRELLE)
                Team.FighterAdded += OnFighterAdded;
        }

        public bool AlreadyRecursive
        {
            get;
            set;
        }

        public override void OnTurnStarted(IFight fight, FightActor fighter)
        {
            AlreadyRecursive = false;

            if (fighter != this)
                return;

            Spell spellToCast = null;
            FightActor target = null;

            switch ((MonsterIdEnum)NormalizeMonsterId(Monster.Template.Id))
            {
                case MonsterIdEnum.TACTIRELLE:
                    {
                        if (this.GetStates().FirstOrDefault(x => x.State.Id == (int)SpellStatesEnum.EVOLUTION_III_135 && !x.IsDisabled) != null)
                        {
                            target = Fight.Fighters.FirstOrDefault(x => this != x && x.HasState((int)SpellStatesEnum.TRANSKO_364) &&
                               !x.HasState((int)SpellStatesEnum.ENRACINE_6) && !x.HasState((int)SpellStatesEnum.INDEPLACABLE_97));

                            if (target == null)
                                spellToCast = new Spell((int)SpellIdEnum.TRANSKO_3240, 1);
                            else
                                spellToCast = new Spell((int)SpellIdEnum.TRANSKO_3240, target.GetStates().FirstOrDefault(x => x.State.Id == (int)SpellStatesEnum.TRANSKO_364 && !x.IsDisabled).Spell.CurrentLevel);
                        }
                        break;
                    }
                case MonsterIdEnum.GARDIENNE:
                    {
                        if (!HasState((int)SpellStatesEnum.EVOLUTION_III_135)) break;
                        spellToCast = new Spell((int)SpellIdEnum.RESCUE_3244, 1);
                        target = fighter.Team.Fighters.FirstOrDefault(x => x.HasState((int)SpellStatesEnum.SECOURISME_131));
                        break;
                    }


                case MonsterIdEnum.HARPONNEUSE:
                    {
                        PlayHarpoonerTurn(fight);
                        return;
                    }

                case MonsterIdEnum.CHALUTIER:
                    {
                        if (!HasState((int)SpellStatesEnum.EVOLUTION_III_135)) break;
                        spellToCast = new Spell(9881, 1);
                        target = Fight.Fighters.FirstOrDefault(x => this != x && (x.HasState((int)SpellStatesEnum.LONGUE_VUE_132))
                                    && !x.HasState((int)SpellStatesEnum.ENRACINE_6) && !x.HasState((int)SpellStatesEnum.INDEPLACABLE_97));
                        if (target == null)
                            target = Fight.Fighters.FirstOrDefault(x => this != x && (x.HasState((int)SpellStatesEnum.COURTE_VUE_147))
                                    && !x.HasState((int)SpellStatesEnum.ENRACINE_6) && !x.HasState((int)SpellStatesEnum.INDEPLACABLE_97));
                        break;
                    }

                case MonsterIdEnum.FOREUSE:
                    {
                        if (!HasState((int)SpellStatesEnum.EVOLUTION_III_135)) break;
                        spellToCast = new Spell(9883, 1);
                        target = fighter.OpposedTeam.Fighters.FirstOrDefault(x => x.HasState((int)SpellStatesEnum.EMBUSCADE_130));
                        break;
                    }

                case MonsterIdEnum.BATHYSCAPHE:
                    {
                        if (!HasState((int)SpellStatesEnum.EVOLUTION_III_135)) break;
                        spellToCast = new Spell(9887, 1);
                        target = fighter.Team.Fighters.FirstOrDefault(x => x.HasState((int)SpellStatesEnum.SECOURISME_131));
                        break;
                    }
            }

            if (spellToCast == null || target == null)
            {
                base.OnTurnStarted(fight, fighter);
                return;
            }

            CastAutoSpell(spellToCast, target.Cell);

            base.OnTurnStarted(fight, fighter);
        }

        private void PlayHarpoonerTurn(IFight fight)
        {
            try
            {
                EnsureHarpoonerElementState();
                logger.Info("[HarpoonerAI] turn start id={0} summoner={1} element={2} enemies={3} evo3={4}",
                    Id,
                    Summoner?.GetMapRunningFighterName(),
                    m_harpoonerElement,
                    OpposedTeam.Fighters.Count(x => x.IsAlive()),
                    HasState((int)SpellStatesEnum.EVOLUTION_III_135));

                TryCastHarpoonerNaturalShotsOnEnemies();
            }
            finally
            {
                if (!fight.AIDebugMode)
                    fight.StopTurn();
            }
        }

        public static void TriggerHarpoonerEmbuscadeSpecials(FightActor caster, FightActor target)
        {
            if (caster == null || target == null || !target.IsAlive() || !target.HasState((int)SpellStatesEnum.EMBUSCADE_130))
                return;

            foreach (var harpooner in caster.Summons
                .OfType<SummonedTurret>()
                .Where(x => x.IsAlive() && (MonsterIdEnum)NormalizeMonsterId(x.Monster.Template.Id) == MonsterIdEnum.HARPONNEUSE)
                .ToList())
            {
                harpooner.TryCastHarpoonerEmbuscadeSpecial(target, caster);
            }
        }

        private bool TryCastHarpoonerEmbuscadeSpecial(FightActor target, FightActor triggerer)
        {
            if ((MonsterIdEnum)NormalizeMonsterId(Monster.Template.Id) != MonsterIdEnum.HARPONNEUSE
                || !IsAlive()
                || !HasState((int)SpellStatesEnum.EVOLUTION_III_135)
                || target == null
                || !target.IsAlive()
                || target.Team == Team
                || !target.HasState((int)SpellStatesEnum.EMBUSCADE_130))
            {
                return false;
            }

            EnsureHarpoonerElementState();

            var spellToCast = GetHarpoonerDamageSpell();
            if (spellToCast == null)
                return false;

            var cast = new SpellCastInformations(this, spellToCast, target.Cell)
            {
                Force = true,
                Silent = true,
                ApFree = true
            };

            if (!CastSpell(cast))
            {
                logger.Warn("[HarpoonerAI] embuscade special failed spell={0} element={1} target={2} triggerer={3}",
                    spellToCast.Id,
                    m_harpoonerElement,
                    target.Id,
                    triggerer?.Id);
                return false;
            }

            logger.Info("[HarpoonerAI] embuscade special cast spell={0} element={1} target={2} triggerer={3}",
                spellToCast.Id,
                m_harpoonerElement,
                target.Id,
                triggerer?.Id);
            return true;
        }

        private bool TryCastHarpoonerNaturalShotsOnEnemies()
        {
            var element = ResolveHarpoonerElement(Summoner);
            m_harpoonerElement = element;

            var naturalSpells = GetHarpoonerNaturalSpellIds(element)
                .Select(GetSpell)
                .Where(spell => spell != null)
                .OrderByDescending(spell => spell.CurrentSpellLevel.Range)
                .ToList();

            if (!naturalSpells.Any())
            {
                logger.Warn("[HarpoonerAI] no natural spell for element={0} id={1}", element, Id);
                return false;
            }

            var casted = false;
            foreach (var target in OpposedTeam.Fighters
                .Where(x => x.IsAlive())
                .OrderBy(x => Position.Point.ManhattanDistanceTo(x.Position.Point))
                .ToList())
            {
                foreach (var spell in naturalSpells)
                {
                    var cast = new SpellCastInformations(this, spell, target.Cell)
                    {
                        Silent = true,
                        ApFree = true,
                        BypassedConditions = new[]
                        {
                            SpellCastResult.NOT_ENOUGH_AP,
                            SpellCastResult.STATE_FORBIDDEN
                        }
                    };

                    var result = CanCastSpell(cast);
                    if (result != SpellCastResult.OK)
                    {
                        logger.Debug("[HarpoonerAI] natural skip spell={0} target={1} result={2}",
                            spell.Id,
                            target.Id,
                            result);
                        continue;
                    }

                    if (CastSpell(cast))
                    {
                        casted = true;
                        logger.Info("[HarpoonerAI] natural cast spell={0} element={1} target={2}",
                            spell.Id,
                            element,
                            target.Id);
                        break;
                    }
                }
            }

            if (!casted)
                logger.Warn("[HarpoonerAI] natural no cast id={0} element={1} enemies={2}",
                    Id,
                    element,
                    OpposedTeam.Fighters.Count(x => x.IsAlive()));

            return casted;
        }

        private Spell GetHarpoonerDamageSpell()
        {
            switch (m_harpoonerElement ?? ResolveHarpoonerElement(Summoner))
            {
                case ElementType.Earth:
                    return new Spell((int)SpellIdEnum.BOOBOOME, 1);
                case ElementType.Water:
                    return new Spell((int)SpellIdEnum.BWOOBWOOM, 1);
                case ElementType.Air:
                    return new Spell(10083, 1);
                case ElementType.Fire:
                    return new Spell((int)SpellIdEnum.BOOBOOMF, 1);
                default:
                    return null;
            }
        }

        void OnFighterAdded(FightTeam team, FightActor actor)
        {
            if (actor != this)
                return;

            CastAutoSpell(new Spell((int)SpellIdEnum.TRANSKO, 1), Cell);
        }

        void AdjustStats()
        {
            var baseCoef = 0.25;

            switch ((MonsterIdEnum)NormalizeMonsterId(Monster.Template.Id))
            {
                case MonsterIdEnum.HARPONNEUSE:
                case MonsterIdEnum.FOREUSE:
                    baseCoef = 0.3;
                    break;
                case MonsterIdEnum.GARDIENNE:
                case MonsterIdEnum.BATHYSCAPHE:
                    baseCoef = 0.25;
                    break;
                case MonsterIdEnum.TACTIRELLE:
                case MonsterIdEnum.CHALUTIER:
                    baseCoef = 0.2;
                    break;
            }

            var coef = baseCoef + (0.02 * (m_spell.CurrentLevel - 1));
            m_stats.Health.Base += (int)(((Summoner.Level - 1) * 5 + 55) * coef) + (int)((Summoner.MaxLifePoints) * coef);

            m_stats.Intelligence.Base = (short)(Summoner.Stats.Intelligence.Base * (1 + (Summoner.Level / 100d)));
            m_stats.Chance.Base = (short)(Summoner.Stats.Chance.Base * (1 + (Summoner.Level / 100d)));
            m_stats.Strength.Base = (short)(Summoner.Stats.Strength.Base * (1 + (Summoner.Level / 100d)));
            m_stats.Agility.Base = (short)(Summoner.Stats.Agility.Base * (1 + (Summoner.Level / 100d)));
            m_stats.Wisdom.Base = (short)(Summoner.Stats.Wisdom.Base * (1 + (Summoner.Level / 100d)));

            m_stats[PlayerFields.DamageBonus].Base = Summoner.Stats[PlayerFields.DamageBonus].Equiped;
            m_stats[PlayerFields.DamageBonusPercent].Base = Summoner.Stats[PlayerFields.DamageBonusPercent].Equiped;
            m_stats[PlayerFields.AirDamageBonus].Base = Summoner.Stats[PlayerFields.AirDamageBonus].Equiped;
            m_stats[PlayerFields.FireDamageBonus].Base = Summoner.Stats[PlayerFields.FireDamageBonus].Equiped;
            m_stats[PlayerFields.WaterDamageBonus].Base = Summoner.Stats[PlayerFields.WaterDamageBonus].Equiped;
            m_stats[PlayerFields.EarthDamageBonus].Base = Summoner.Stats[PlayerFields.EarthDamageBonus].Equiped;
            m_stats[PlayerFields.PushDamageBonus].Base = Summoner.Stats[PlayerFields.PushDamageBonus].Equiped;
        }

        private void ConfigureHarpoonerElement()
        {
            if ((MonsterIdEnum)NormalizeMonsterId(Monster.Template.Id) != MonsterIdEnum.HARPONNEUSE)
                return;

            var element = ResolveHarpoonerElement(Summoner);
            m_harpoonerElement = element;

            var state = GetHarpoonerElementState(element);
            m_harpoonerElementState = state;
            if (state.HasValue)
                ApplyCompanionTurretTargetState(this, state.Value, -1000);
        }

        private void EnsureHarpoonerElementState()
        {
            if ((MonsterIdEnum)NormalizeMonsterId(Monster.Template.Id) != MonsterIdEnum.HARPONNEUSE)
                return;

            var element = ResolveHarpoonerElement(Summoner);
            m_harpoonerElement = element;

            var state = GetHarpoonerElementState(element);
            m_harpoonerElementState = state;
            if (state.HasValue)
                ApplyCompanionTurretTargetState(this, state.Value, -1000);
        }

        private static ElementType ResolveHarpoonerElement(FightActor summoner)
        {
            return GetBestHarpoonerElement(summoner);
        }

        private static SpellStatesEnum? GetHarpoonerElementState(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire:
                    return SpellStatesEnum.ARDENT_129;
                case ElementType.Water:
                    return SpellStatesEnum.AQUATIQUE_128;
                case ElementType.Earth:
                    return SpellStatesEnum.TELLURIQUE_127;
                default:
                    return null;
            }
        }

        private static ElementType GetBestHarpoonerElement(FightActor summoner)
        {
            var earth = summoner.Stats[PlayerFields.Strength].TotalSafe;
            var water = summoner.Stats[PlayerFields.Chance].TotalSafe;
            var air = summoner.Stats[PlayerFields.Agility].TotalSafe;
            var fire = summoner.Stats[PlayerFields.Intelligence].TotalSafe;
            var best = Math.Max(Math.Max(earth, water), Math.Max(air, fire));

            if (earth == best)
                return ElementType.Earth;

            if (water == best)
                return ElementType.Water;

            if (air == best)
                return ElementType.Air;

            return ElementType.Fire;
        }

        private static int[] GetHarpoonerNaturalSpellIds(ElementType element)
        {
            switch (element)
            {
                case ElementType.Earth:
                    return s_harpoonerEarthSpells;
                case ElementType.Water:
                    return s_harpoonerWaterSpells;
                case ElementType.Air:
                    return s_harpoonerAirSpells;
                case ElementType.Fire:
                    return s_harpoonerFireSpells;
                default:
                    return new int[0];
            }
        }

        private void ApplyCompanionTurretTargetState(FightActor target, SpellStatesEnum stateId, short duration = 1)
        {
            if (target == null || target.HasState((int)stateId))
                return;

            var state = SpellManager.Instance.GetSpellState((uint)stateId);
            if (state == null)
                return;

            var effect = new EffectDice(EffectsEnum.Effect_AddState, (short)state.Id, 0, 0);
            var handler = new AddState(effect, this, null, target.Cell, false);
            var buff = new StateBuff(
                target.PopNextBuffId(),
                target,
                this,
                handler,
                m_spell,
                FightDispellableEnum.DISPELLABLE_BY_DEATH,
                state)
            {
                Duration = duration
            };

            target.AddBuff(buff, true);
        }

        static void OnMPModified(StatsData mpStats, int amount)
        {
            if (amount == 0 || mpStats.Context == 0)
                return;

            mpStats.Context = 0;
        }

        private static readonly int[] s_cadranMonsterIds =
        {
            (int)MonsterIdEnum.CADRAN_DE_XELOR_264,
            (int)MonsterIdEnum.CADRAN,
            (int)MonsterIdEnum.CADRAN_DE_XELOR_3960,
            (int)MonsterIdEnum.CADRAN_DE_XELOR_DU_DOPEUL
        };

        private static readonly int[] s_harpoonerFireSpells = { 3222, 3225, 3228 };
        private static readonly int[] s_harpoonerWaterSpells = { 3223, 3226, 3229 };
        private static readonly int[] s_harpoonerAirSpells = { 10082 };
        private static readonly int[] s_harpoonerEarthSpells = { 3224, 3227, 3230 };

        public override bool CanSwitchPos() => s_cadranMonsterIds.Contains(Monster.Template.Id);

        public override bool CanTackle(FightActor fighter) => false;

        public override bool CanMove() => base.CanMove() && MonsterGrade.MovementPoints > 0;

        public FightActor Caster
        {
            get;
        }

        public MonsterGrade Monster
        {
            get;
        }

        public MonsterGrade MonsterGrade => Monster;

        public override string Name => Monster.Template.Name;

        public override ObjectPosition MapPosition => Position;

        public override ushort Level => Summoner.Level;

        public override StatsFields Stats => m_stats;

        public override string GetMapRunningFighterName() => Name;

        protected override void OnDisposed()
        {
            m_stats.MP.Modified -= OnMPModified;
            base.OnDisposed();
        }

        public override GameFightFighterInformations GetGameFightFighterInformations(WorldClient client = null)
        {
            return new GameFightMonsterInformations(Id, Look.GetEntityLook(), GetEntityDispositionInformations(),
                (sbyte)Team.Id, 0, IsAlive(), GetGameFightMinimalStats(), new ushort[0], (ushort)Monster.MonsterId, (sbyte)Monster.GradeId, (short)Monster.Level);
        }

        public override FightTeamMemberInformations GetFightTeamMemberInformations()
        {
            return new FightTeamMemberMonsterInformations(Id, Monster.Template.Id, (sbyte)Monster.GradeId);
        }

        public override GameFightMinimalStats GetGameFightMinimalStats(WorldClient client = null)
        {
            return WithFightPreviewStats(new GameFightMinimalStats(
                (uint)Stats.Health.Total,
                (uint)Stats.Health.TotalMax,
                (uint)Stats.Health.TotalMaxWithoutPermanentDamages,
                (uint)Stats[PlayerFields.PermanentDamagePercent].Total,
                (uint)Stats.Shield.TotalSafe,
                (short)Stats.AP.Total,
                (short)Stats.AP.TotalMax,
                (short)Stats.MP.Total,
                (short)Stats.MP.TotalMax,
                Summoner.Id,
                true,
                (short)Stats[PlayerFields.NeutralResistPercent].Total,
                (short)Stats[PlayerFields.EarthResistPercent].Total,
                (short)Stats[PlayerFields.WaterResistPercent].Total,
                (short)Stats[PlayerFields.AirResistPercent].Total,
                (short)Stats[PlayerFields.FireResistPercent].Total,
                (short)Stats[PlayerFields.NeutralElementReduction].Total,
                (short)Stats[PlayerFields.EarthElementReduction].Total,
                (short)Stats[PlayerFields.WaterElementReduction].Total,
                (short)Stats[PlayerFields.AirElementReduction].Total,
                (short)Stats[PlayerFields.FireElementReduction].Total,
                (short)Stats[PlayerFields.CriticalDamageReduction].Total,
                (short)Stats[PlayerFields.PushDamageReduction].Total,
                (short)Stats[PlayerFields.PvpNeutralResistPercent].Total,
                (short)Stats[PlayerFields.PvpEarthResistPercent].Total,
                (short)Stats[PlayerFields.PvpWaterResistPercent].Total,
                (short)Stats[PlayerFields.PvpAirResistPercent].Total,
                (short)Stats[PlayerFields.PvpFireResistPercent].Total,
                (short)Stats[PlayerFields.PvpNeutralElementReduction].Total,
                (short)Stats[PlayerFields.PvpEarthElementReduction].Total,
                (short)Stats[PlayerFields.PvpWaterElementReduction].Total,
                (short)Stats[PlayerFields.PvpAirElementReduction].Total,
                (short)Stats[PlayerFields.PvpFireElementReduction].Total,
                (ushort)Stats[PlayerFields.DodgeAPProbability].Total,
                (ushort)Stats[PlayerFields.DodgeMPProbability].Total,
                (short)Stats[PlayerFields.TackleBlock].Total,
                (short)Stats[PlayerFields.TackleEvade].Total,
                0,
                (sbyte)(client == null ? VisibleState : GetVisibleStateFor(client.Character)), // invisibility state
                (ushort)(100 + Stats[PlayerFields.MeleeDamageReceivedPercent].Total),
                    (ushort)(100 + Stats[PlayerFields.RangedDamageReceivedPercent].Total),
                    (ushort)(100 + Stats[PlayerFields.WeaponDamageReceivedPercent].Total),
                    (ushort)(100 + Stats[PlayerFields.SpellDamageReceivedPercent].Total)
                ));
        }
    }
}
