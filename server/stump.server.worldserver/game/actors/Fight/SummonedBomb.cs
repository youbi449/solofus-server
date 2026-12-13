using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Interfaces;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Damage;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Handlers.Basic;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Actors.Fight
{
    public sealed class RoublardExplosionEffectDamage
    {
        public RoublardExplosionEffectDamage(int minimum, int maximum, bool appliesToTarget)
        {
            Minimum = minimum;
            Maximum = maximum;
            AppliesToTarget = appliesToTarget;
        }

        public int Minimum { get; }
        public int Maximum { get; }
        public bool AppliesToTarget { get; }
    }

    public sealed class RoublardExplosionDamageRange
    {
        public int Minimum { get; set; }
        public int Maximum { get; set; }
        public int ApplicableEffectCount { get; set; }
        public bool CanHit => ApplicableEffectCount > 0 && Maximum > 0;
    }

    public sealed class RoublardExplosionDamageProfile
    {
        public RoublardExplosionEffectDamage[] Effects { get; set; }
            = new RoublardExplosionEffectDamage[0];
        public int ElementalStat { get; set; }
        public int DamageBonusPercent { get; set; }
        public int FlatDamageBonus { get; set; }
        public double ZoneEfficiency { get; set; } = 1d;
        public int PercentResistance { get; set; }
        public int FixedResistance { get; set; }
        public int CriticalReduction { get; set; }
        public double ReceivedDamagePercent { get; set; }
        public int SpellBoost { get; set; }

        public RoublardExplosionDamageRange Calculate(double comboEfficiency)
        {
            return RoublardExplosionDamageRules.Calculate(
                Effects,
                comboEfficiency,
                ElementalStat,
                DamageBonusPercent,
                FlatDamageBonus,
                ZoneEfficiency,
                PercentResistance,
                FixedResistance,
                CriticalReduction,
                ReceivedDamagePercent,
                SpellBoost);
        }
    }

    public static class RoublardExplosionDamageRules
    {
        public static RoublardExplosionDamageRange Calculate(
            IEnumerable<RoublardExplosionEffectDamage> effects,
            double comboEfficiency,
            int elementalStat,
            int damageBonusPercent,
            int flatDamageBonus,
            double zoneEfficiency,
            int percentResistance,
            int fixedResistance,
            int criticalReduction,
            double receivedDamagePercent,
            int spellBoost = 0)
        {
            var result = new RoublardExplosionDamageRange();
            foreach (var effect in effects ?? Enumerable.Empty<RoublardExplosionEffectDamage>())
            {
                if (effect == null || !effect.AppliesToTarget)
                    continue;

                result.ApplicableEffectCount++;
                result.Minimum += CalculateEffectDamage(
                    effect.Minimum,
                    comboEfficiency,
                    elementalStat,
                    damageBonusPercent,
                    flatDamageBonus,
                    zoneEfficiency,
                    percentResistance,
                    fixedResistance,
                    criticalReduction,
                    receivedDamagePercent,
                    spellBoost);
                result.Maximum += CalculateEffectDamage(
                    effect.Maximum,
                    comboEfficiency,
                    elementalStat,
                    damageBonusPercent,
                    flatDamageBonus,
                    zoneEfficiency,
                    percentResistance,
                    fixedResistance,
                    criticalReduction,
                    receivedDamagePercent,
                    spellBoost);
            }

            return result;
        }

        private static int CalculateEffectDamage(
            int rawDamage,
            double comboEfficiency,
            int elementalStat,
            int damageBonusPercent,
            int flatDamageBonus,
            double zoneEfficiency,
            int percentResistance,
            int fixedResistance,
            int criticalReduction,
            double receivedDamagePercent,
            int spellBoost)
        {
            var afterCombo = (short)(rawDamage * comboEfficiency) + spellBoost;
            var afterBombBonuses = CombatDamageRules.ApplyBombBonuses(
                afterCombo,
                elementalStat,
                damageBonusPercent,
                flatDamageBonus);
            var afterZone = (int)(afterBombBonuses * zoneEfficiency);
            return Math.Max(0, CombatDamageRules.ApplyResistance(
                afterZone,
                percentResistance,
                fixedResistance,
                criticalReduction,
                receivedDamagePercent));
        }
    }

    public class SummonedBomb : FightActor, INamedActor, ICreature
    {
        // Game rules: hardcoded on purpose, not configurable.
        public static int BombLimit = 3;
        public static int WallMinSize = 1;
        public static int WallMaxSize = 6;
        public static int ExplosionZone = 2;

        static readonly Dictionary<int, SpellIdEnum> wallsSpells = new Dictionary<int, SpellIdEnum>
        {
            {2, SpellIdEnum.WALL_OF_FIRE_13458},
            {3, SpellIdEnum.WALL_OF_AIR_13461},
            {4, SpellIdEnum.WALL_OF_WATER_13465},
            {5, SpellIdEnum.WALL_OF_EARTH_13501},
        };

        static readonly Dictionary<int, Color> wallsColors = new Dictionary<int, Color>()
        {
            {2, Color.FromArgb(255, 0, 0)},
            {3, Color.FromArgb(128, 128, 0)},
            {4, Color.FromArgb(128, 128, 255)},
            {5, Color.FromArgb(131, 73, 15)}
        };

        public static bool IsWallSpellId(int spellId)
            => wallsSpells.ContainsValue((SpellIdEnum) spellId);

        public static bool CanInitialize(SpellBombTemplate spellBombTemplate)
        {
            if (spellBombTemplate == null
                || !wallsSpells.TryGetValue(spellBombTemplate.WallId, out var wallSpellId)
                || !wallsColors.ContainsKey(spellBombTemplate.WallId)
                || spellBombTemplate.ExplodReactionSpell == null)
                return false;

            return SpellManager.Instance.GetSpellTemplate((int)wallSpellId) != null;
        }

        readonly List<WallsBinding> m_wallsBinding = new List<WallsBinding>();
        readonly Color m_color;

        readonly StatsFields m_stats;
        readonly bool m_initialized;

        public SummonedBomb(int id, FightTeam team, SpellBombTemplate spellBombTemplate, MonsterGrade monsterBombTemplate, FightActor summoner, Cell cell)
            : base(team)
        {
            Id = id;
            Position = summoner.Position.Clone();
            Look = monsterBombTemplate.Template.EntityLook.Clone();
            Cell = cell;

            // Position starts as a clone of the summoner, so assigning the
            // bomb cell while the fight is running leaves that transient
            // summoner cell in MovementHistory.  ReturnToLastPos must see the
            // bomb's actual spawn cell as its only initial position; otherwise
            // a freshly summoned bomb can "rollback" to its summoner and fire
            // TP reactions such as Stratagème without having moved.
            while (MovementHistory.PopPreviousPosition() != null)
            {
            }
            FightStartPosition = Position.Clone();
            MovementHistory.RegisterEntry(FightStartPosition.Cell);

            MonsterBombTemplate = monsterBombTemplate;
            Summoner = summoner;
            SpellBombTemplate = spellBombTemplate;
            m_stats = new StatsFields(this);
            m_stats.Initialize(monsterBombTemplate);
            var wallSpellId = wallsSpells[SpellBombTemplate.WallId];
            WallSpell = new Spell(SpellManager.Instance.GetSpellTemplate((int)wallSpellId),
                (byte)MonsterBombTemplate.GradeId);
            m_color = wallsColors[SpellBombTemplate.WallId];
            AdjustStats();

            ExplodSpell = new Spell(spellBombTemplate.ExplodReactionSpell, (byte)MonsterBombTemplate.GradeId);

            Fight.TurnStarted += OnTurnStarted;
            Team.FighterAdded += OnFighterAdded;

            m_initialized = true;
        }

        void OnFighterAdded(FightTeam team, FightActor actor)
        {
            if (actor != this)
            {
                return;
            }

            CastAutoSpell(new Spell((int)SpellIdEnum.IGNITION_2928, 1), Cell);
            CheckAndBuildWalls();
        }

        void OnTurnStarted(IFight fight, FightActor player)
        {
            if (IsFighterTurn())
            {
                PassTurn();
            }
        }

        void AdjustStats()
        {
            m_stats.Health.Base = (int)Math.Floor(MonsterBombTemplate.LifePoints + 10 + (Summoner.LifePoints / 4.0));
        }

        public override sealed int Id
        {
            get;
            protected set;
        }

        public override bool HasResult => false;

        public override ObjectPosition MapPosition => Position;

        public MonsterGrade MonsterBombTemplate
        {
            get;
        }

        public MonsterGrade MonsterGrade => MonsterBombTemplate;

        public SpellBombTemplate SpellBombTemplate
        {
            get;
        }

        public Spell ExplodSpell
        {
            get;
        }

        public Spell WallSpell
        {
            get;
        }

        public bool Exploded
        {
            get;
            private set;
        }

        public int DamageBonusPercent => Stats[PlayerFields.ComboBonus].TotalSafe;

        public override bool CanPlay() => false;

        public override bool CanMove() => base.CanMove() && MonsterGrade.MovementPoints > 0;

        public override ushort Level => (ushort)MonsterBombTemplate.Level;

        public override StatsFields Stats => m_stats;

        public ReadOnlyCollection<WallsBinding> Walls => m_wallsBinding.AsReadOnly();

        public override Spell GetSpell(int id)
        {
            return null;
        }

        public override bool HasSpell(int id) => false;

        public override string GetMapRunningFighterName() => MonsterBombTemplate.Id.ToString(CultureInfo.InvariantCulture);

        public string Name => MonsterBombTemplate.Template.Name;

        public override Damage CalculateDamageBonuses(Damage damage, bool isMeele)
        {
            var stats = GetElementalStatField(damage.School);

            damage.Amount = CombatDamageRules.ApplyBombBonuses(
                damage.Amount,
                Summoner.Stats[stats].Total,
                Summoner.Stats[PlayerFields.DamageBonusPercent].Total,
                Summoner.Stats[PlayerFields.DamageBonus].Total);

            return damage;
        }

        public RoublardExplosionDamageProfile BuildExplosionDamageProfile(FightActor target)
        {
            if (target == null || target.Cell == null || ExplodSpell?.CurrentSpellLevel == null)
                return new RoublardExplosionDamageProfile();

            var castHandler = SpellManager.Instance.GetSpellCastHandler(
                new SpellCastInformations(this, ExplodSpell, Cell)
                {
                    Force = true,
                    ApFree = true,
                    Efficiency = 1d
                });
            if (!castHandler.Initialize())
                return new RoublardExplosionDamageProfile();

            var damageHandlers = castHandler.GetEffectHandlers()
                .OfType<DirectDamage>()
                .ToArray();
            var firstDamage = damageHandlers.FirstOrDefault();
            if (firstDamage == null)
                return new RoublardExplosionDamageProfile();

            var school = DirectDamage.GetEffectSchool((EffectsEnum)firstDamage.Dice.EffectId);
            var elementalStat = GetElementalStatField(school);
            var isMelee = Position.Point.ManhattanDistanceTo(target.Position.Point) <= 1;
            var percentResistance = Math.Min(
                target.CalculateTotalResistances(school, true, false),
                StatsFields.ResistanceLimit);
            var fixedResistance = Math.Min(
                target.CalculateTotalResistances(school, false, false),
                StatsFields.ResistanceLimit);
            var additionalDamage = (int)ExplodSpell.AdditionalDamage;

            return new RoublardExplosionDamageProfile
            {
                Effects = damageHandlers.Select(handler =>
                {
                    var minimum = Math.Min(handler.Dice.DiceNum, handler.Dice.DiceFace);
                    var maximum = Math.Max(handler.Dice.DiceNum, handler.Dice.DiceFace);
                    if (minimum == 0)
                        minimum = maximum;

                    return new RoublardExplosionEffectDamage(
                        minimum + additionalDamage,
                        maximum + additionalDamage,
                        handler.GetAffectedActors().Contains(target));
                }).ToArray(),
                ElementalStat = Summoner.Stats[elementalStat].Total,
                DamageBonusPercent = Summoner.Stats[PlayerFields.DamageBonusPercent].Total,
                FlatDamageBonus = Summoner.Stats[PlayerFields.DamageBonus].Total,
                ZoneEfficiency = target.GetShapeEfficiency(
                    Position.Point,
                    target.Position.Point,
                    firstDamage.EffectZone),
                PercentResistance = percentResistance,
                FixedResistance = fixedResistance,
                CriticalReduction = 0,
                ReceivedDamagePercent = target.Stats[
                    isMelee
                        ? PlayerFields.MeleeDamageReceivedPercent
                        : PlayerFields.RangedDamageReceivedPercent].Total,
                SpellBoost = GetSpellBoost(ExplodSpell)
            };
        }

        private static PlayerFields GetElementalStatField(EffectSchoolEnum school)
        {
            switch (school)
            {
                case EffectSchoolEnum.Neutral:
                case EffectSchoolEnum.Earth:
                    return PlayerFields.Strength;
                case EffectSchoolEnum.Air:
                    return PlayerFields.Agility;
                case EffectSchoolEnum.Fire:
                    return PlayerFields.Intelligence;
                case EffectSchoolEnum.Water:
                    return PlayerFields.Chance;
                default:
                    return PlayerFields.Strength;
            }
        }

        public bool IsBoundWith(SummonedBomb bomb)
        {
            var dist = Position.Point.ManhattanDistanceTo(bomb.Position.Point);

            return dist > WallMinSize && dist <= (WallMaxSize + 1) && // check the distance
                MonsterBombTemplate == bomb.MonsterBombTemplate && // bombs are from the same type
                !IsCarried() && !bomb.IsCarried() && // bombs are not carried
                Position.Point.IsOnSameLine(bomb.Position.Point) && // bombs are in alignment
                Summoner.Bombs.All(x => x == this || x == bomb
                || !x.Position.Point.IsBetween(Position.Point, bomb.Position.Point)
                || (x.Position.Point.IsBetween(Position.Point, bomb.Position.Point) && MonsterBombTemplate != x.MonsterBombTemplate)); // there are no others bombs from the same type between them
        }

        public bool IsInExplosionZone(SummonedBomb bomb)
        {
            if (IsCarried() || bomb.IsCarried())
            {
                return false;
            }

            var dist = Position.Point.ManhattanDistanceTo(bomb.Position.Point);

            return dist <= ExplosionZone;
        }

        public SummonedBomb[] GetBombsBoundedWith()
        {
            var bombs = new List<SummonedBomb> { this };
            foreach (var bomb in Summoner.Bombs.Where(bomb => !bombs.Contains(bomb)).Where(x => IsBoundWith(x) || IsInExplosionZone(x)))
            {
                bombs.Add(bomb);
                var bomb1 = bomb;
                foreach (var bomb2 in Summoner.Bombs.Where(bomb2 => !bombs.Contains(bomb2)).Where(x => bomb1.IsBoundWith(x) || bomb1.IsInExplosionZone(x)))
                {
                    bombs.Add(bomb2);
                }
            }

            return bombs.ToArray();
        }

        public void Explode()
        {
            // check reaction
            var bombs = new List<SummonedBomb> { this };
            foreach (var bomb in Summoner.Bombs.Where(bomb => !bombs.Contains(bomb)).Where(x => IsBoundWith(x) || IsInExplosionZone(x)))
            {
                bombs.Add(bomb);
                var bomb1 = bomb;
                foreach (var bomb2 in Summoner.Bombs.Where(bomb2 => !bombs.Contains(bomb2)).Where(x => bomb1.IsBoundWith(x) || bomb1.IsInExplosionZone(x)))
                {
                    bombs.Add(bomb2);
                }
            }

            if (bombs.Count > 1)
            {
                ExplodeInReaction(bombs);
            }
            else
            {
                Explode(DamageBonusPercent);
            }
        }

        void Explode(int currentBonus)
        {
            if (Exploded)
            {
                return;
            }

            Exploded = true;
            CastSpell(new SpellCastInformations(this, ExplodSpell, Cell)
            {
                Force = true,
                ApFree = true,
                Efficiency = 1 + currentBonus / 100d,
            });

            if (currentBonus <= 0)
            {
                return;
            }
        }

        public static void ExplodeInReaction(ICollection<SummonedBomb> bombs)
        {
            var bonus = bombs.Sum(x => x.DamageBonusPercent);

            foreach (var bomb in bombs)
            {
                bomb.Explode(bonus);
            }
        }

        public void IncreaseDamageBonus(int bonus)
        {
            Stats[PlayerFields.ComboBonus].Context += bonus;
        }

        protected override void OnPositionChanged(ObjectPosition position)
        {
            if (m_initialized && Position != null && Fight.State == FightState.Fighting)
            {
                CheckAndBuildWalls();
            }

            base.OnPositionChanged(position);
        }

        public bool CheckAndBuildWalls()
        {
            if (Fight.State == FightState.Ended)
            {
                return false;
            }

            // if the current bomb is in a wall we destroy it to create 2 new walls
            foreach (var bomb in Summoner.Bombs)
            {
                var toDelete = new List<WallsBinding>();
                if (bomb != this)
                {
                    toDelete.AddRange(bomb.m_wallsBinding.Where(binding => binding.Contains(Cell)));
                }

                foreach (var binding in toDelete)
                {
                    binding.Delete();
                }
            }

            // check all wall bindings if they are still valid or if they must be adjusted (resized)
            var unvalidBindings = new List<WallsBinding>();
            foreach (var binding in m_wallsBinding)
            {
                if (!binding.IsValid())
                {
                    unvalidBindings.Add(binding);
                }
                else if (binding.MustBeAdjusted())
                {
                    binding.AdjustWalls();
                }
            }

            foreach (var binding in unvalidBindings)
            {
                binding.Delete();
            }

            // we check all possible combinations each time because there are too many cases
            // since there is only 3 bombs, it's 6 iterations so still cheap
            foreach (var bomb1 in Summoner.Bombs.ToArray())
            {
                foreach (var bomb2 in Summoner.Bombs.ToArray())
                {
                    if (bomb1 == bomb2 || !bomb1.m_wallsBinding.All(x => x.Bomb1 != bomb2 && x.Bomb2 != bomb2) || !bomb1.IsBoundWith(bomb2))
                    {
                        continue;
                    }

                    var binding = new WallsBinding(bomb1, bomb2, bomb1.m_color);
                    binding.AdjustWalls();
                    bomb1.AddWallsBinding(binding);
                    bomb2.AddWallsBinding(binding);
                }
            }

            return true;
        }

        public void AddWallsBinding(WallsBinding binding)
        {
            binding.Removed += OnWallsRemoved;
            m_wallsBinding.Add(binding);
        }

        void OnWallsRemoved(WallsBinding obj)
        {
            m_wallsBinding.Remove(obj);
        }

        public override bool CanTackle(FightActor fighter) => false;

        public override int GetTackledAP(int mp, Cell cell) => 0;

        public override int GetTackledMP(int mp, Cell cell) => 0;

        protected override void OnDead(FightActor killedBy, bool passTurn = true, bool isKillEffect = false)
        {
            base.OnDead(killedBy, passTurn, isKillEffect);

            Summoner.RemoveBomb(this);

            foreach (var binding in m_wallsBinding.ToArray())
            {
                binding.Delete();
            }

            Fight.TurnStarted -= OnTurnStarted;
            Team.FighterAdded -= OnFighterAdded;

            CheckAndBuildWalls();
        }


        public override GameFightFighterInformations GetGameFightFighterInformations(WorldClient client = null)
            => new GameFightMonsterInformations(Id, Look.GetEntityLook(), GetEntityDispositionInformations(),
                (sbyte)Team.Id, 0, IsAlive(), GetGameFightMinimalStats(), new ushort[0], (ushort)MonsterBombTemplate.MonsterId,
                (sbyte)MonsterBombTemplate.GradeId, (short)MonsterBombTemplate.Level);

        public override FightTeamMemberInformations GetFightTeamMemberInformations()
            => new FightTeamMemberMonsterInformations(Id, MonsterBombTemplate.Template.Id, (sbyte)MonsterBombTemplate.GradeId);

        public override GameFightMinimalStats GetGameFightMinimalStats(WorldClient client = null)
            => WithFightPreviewStats(new GameFightMinimalStats(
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
