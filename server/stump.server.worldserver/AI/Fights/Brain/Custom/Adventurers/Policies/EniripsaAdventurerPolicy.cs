using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class EniripsaAdventurerPolicy : AdventurerBreedPolicy
    {
        private static readonly int[] LapinoMonsterIds =
        {
            (int)MonsterIdEnum.LAPINO,
            (int)MonsterIdEnum.LAPINO_PROTECTEUR,
            39,
            7370
        };

        private static readonly HashSet<int> FireHybridSpells = new HashSet<int>
        {
            25858, // Mot Tapageur
            25856, // Vacarme
            25860, // Mot Turbulent
            25862  // Mot Distrayant
        };

        private static readonly HashSet<int> WaterAttackSpells = new HashSet<int>
        {
            25870, // Mot Vampirique
            25872, // Sanglots
            25871, // Lamentations
            25876, // Mot Défendu
            25873, // Mot Interdit
            25875, // Cryothérapie
            13217  // Mot Exsangue
        };

        private static readonly HashSet<int> AirAttackSpells = new HashSet<int>
        {
            25877, // Mot Espiègle
            25878, // Mot Malicieux
            25879, // Mot Farceur
            25882, // Mot Secret
            25880, // Mot Fleuri
            25881, // Bosquet Enchanté
            25883  // Murmure
        };

        private static readonly HashSet<int> DirectHealSpells = new HashSet<int>
        {
            25743, // Mot de Jouvence
            25874, // Fontaine de Jouvence
            13187  // Mot de Reconstitution
        };

        private static readonly HashSet<int> ActorTargetedRiderSpells = new HashSet<int>
        {
            25743, // Mot de Jouvence: heal rider, not a free-cell summon
            25874  // Fontaine de Jouvence: heal rider, not a free-cell summon
        };

        private static readonly HashSet<int> ProtectionSpells = new HashSet<int>();
        private static readonly HashSet<int> ControlSpells = new HashSet<int> { 13175, 25832, 25746, 25747, 25748, 25749 };
        private static readonly HashSet<int> MobilitySpells = new HashSet<int> { 13184 };
        private static readonly HashSet<int> LapinoSummonSpells = new HashSet<int> { 25795 };
        private static readonly HashSet<int> FreeCellSummonRiderSpells = new HashSet<int>
        {
            25742, // Mot Stimulant
            25744, // Mot Vivifiant
            25745, // Mot Galvanisant
            25746, // Mot de Déclin
            25747, // Moquerie (PA)
            25748, // Moquerie (PM)
            25749  // Moquerie (stats)
        };
        private static readonly HashSet<int> FallbackDamageSpells = new HashSet<int>
        {
            25858, 25857, 25856, 25860, 25862, 25861,
            25870, 25872, 25871, 25876, 25873, 25875, 13217,
            25867, 25869, 25865, 25868, 25863, 25864, 25866,
            25877, 25878, 25879, 25882, 25880, 25881, 25883
        };

        public EniripsaAdventurerPolicy()
            : base(PlayableBreedEnum.Eniripsa, "Eniripsa support line policy", 3, 6, false, 8d, 14d, 6d)
        {
        }

        public override IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (!LapinoSummonSpells.Contains(spellId) || ctx?.Fighter?.Fight?.Map == null)
                return null;

            if (HasOwnedLapino(ctx))
                return Enumerable.Empty<Cell>();

            var anchor = MostWoundedAlly(ctx) ?? ctx.Fighter;
            var origin = ctx.Fighter.Position.Point;
            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && !BlocksAlly(ctx, cell)
                    && DistanceToNearestEnemy(ctx, cell) >= 2)
                .OrderBy(cell => anchor?.Cell == null ? 0 : new MapPoint(cell).ManhattanDistanceTo(anchor.Position.Point))
                .ThenByDescending(cell => DistanceToNearestEnemy(ctx, cell))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(10)
                .ToList();
        }

        public override IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Fighter == null || semantic == null)
                return null;

            if (spellId == 25742)
            {
                return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => IsFriendly(ctx, ally) && IsUsefulStimTarget(ctx, ally))
                    .OrderByDescending(ally => ScoreStimTarget(ctx, ally))
                    .ThenBy(ally => ally.Id)
                    .ToList();
            }

            if (spellId == 25744 || spellId == 25745)
            {
                return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null
                        && ally.IsAlive()
                        && IsFriendly(ctx, ally)
                        && !ally.IsSummoned())
                    .OrderByDescending(ally => MissingHp(ally) + Math.Max(0, ally.MP) * 4d)
                    .ThenBy(ally => ally.Id)
                    .ToList();
            }

            if (IsEnemyDamageSpell(spellId, semantic))
            {
                var woundedAllies = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(IsMeaningfulHealTarget)
                    .OrderByDescending(ally => ScoreFireHybridTarget(ctx, ally, spellId, semantic));
                var enemies = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive())
                    .OrderByDescending(enemy => ScoreFireHybridTarget(ctx, enemy, spellId, semantic));

                return woundedAllies
                    .Concat(enemies)
                    .ToList();
            }

            if ((DirectHealSpells.Contains(spellId) && !IsEnemyDamageSpell(spellId, semantic))
                || ProtectionSpells.Contains(spellId)
                || spellId == 13184
                || ((semantic.IsHeal || (semantic.IsBuff && !semantic.TargetsEnemies))
                    && !ControlSpells.Contains(spellId)))
            {
                return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(IsPlayableHealTarget)
                    .OrderByDescending(ally => ScoreSupportTarget(ctx, ally, spellId))
                    .ThenBy(ally => ally.Id)
                    .ToList();
            }

            if (semantic.IsOffensive
                || semantic.IsControl
                || semantic.IsDebuff
                || ControlSpells.Contains(spellId)
                || FallbackDamageSpells.Contains(spellId))
            {
                return (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive())
                    .OrderByDescending(enemy => ScoreEnemyTarget(ctx, enemy, spellId, semantic))
                    .ThenBy(enemy => enemy.Id)
                    .ToList();
            }

            return null;
        }

        internal static bool IsEnemyDamageSpell(int spellId, SpellSemantic semantic)
        {
            return FireHybridSpells.Contains(spellId)
                && semantic != null
                && semantic.TargetsEnemies
                && semantic.TotalAverageDamage > 0;
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            reason = null;
            if (ctx?.Fighter == null || candidate == null)
                return false;

            if (candidate.SpellId == 25742 && !IsUsefulStimTarget(ctx, candidate.Target))
            {
                reason = "stimulate target has no useful turn";
                return true;
            }

            if (LapinoSummonSpells.Contains(candidate.SpellId) && HasOwnedLapino(ctx))
            {
                reason = "lapino already useful";
                return true;
            }

            if (candidate.SpellId == 13187 && !ShouldUseReconstitution(candidate.Target))
            {
                reason = "reconstitution reserved for emergency";
                return true;
            }

            if (candidate.SpellId == 13184 && !ShouldUseEnvol(ctx, candidate.Target))
            {
                reason = "envol has no safe payoff";
                return true;
            }

            if (candidate.SpellId == 13175 && !ShouldUseFrighteningWord(ctx, candidate.Target))
            {
                reason = "frayeur has no positioning payoff";
                return true;
            }

            if (candidate.IsHeal
                && DirectHealSpells.Contains(candidate.SpellId)
                && candidate.Target != null
                && !IsMeaningfulHealTarget(candidate.Target)
                && !HasNoEnemyDamagePlan(ctx))
            {
                reason = "minor heal over better action";
                return true;
            }

            return false;
        }

        public override bool AllowsHostileMovementTarget(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return ctx?.Breed == PlayableBreedEnum.Eniripsa
                && candidate?.Target != null
                && candidate.Target.IsAlive()
                && (candidate.SpellId == 13175 || candidate.SpellId == 13184);
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0d;

            candidate.UtilityPayoffReason = BuildDebugReason(ctx, candidate);

            var score = 0d;
            var target = candidate.Target;
            var missingHp = MissingHp(target);
            var lifeRatio = LifeRatio(target);

            if (lifeRatio <= 0.25d && target != null && target.IsAlive())
                score += candidate.SpellId == 13187 ? 110d : 70d;
            else if (lifeRatio <= 0.4d)
                score += candidate.IsHeal || ProtectionSpells.Contains(candidate.SpellId) ? 45d : 0d;

            if (candidate.IsHeal)
                score += Math.Min(candidate.EstimatedHeal, missingHp) * 1.4d;

            if (candidate.SpellId == 25742)
            {
                candidate.Priority = AdventurerCandidatePriority.StrategicSetup;
                score += 220d + ScoreStimTarget(ctx, target);
            }

            if (candidate.SpellId == 25744 || candidate.SpellId == 25745)
                score += 70d;

            if (candidate.SpellId == 25746 || candidate.SpellId == 25747
                || candidate.SpellId == 25748 || candidate.SpellId == 25749)
                score += 45d;

            if (ProtectionSpells.Contains(candidate.SpellId))
                score += ShouldUsePrevention(ctx, target) ? 55d : -30d;

            if (FireHybridSpells.Contains(candidate.SpellId)
                || WaterAttackSpells.Contains(candidate.SpellId)
                || AirAttackSpells.Contains(candidate.SpellId))
            {
                if (candidate.IsDamage && candidate.Target != null)
                    score += 18d;
            }

            if (AirAttackSpells.Contains(candidate.SpellId)
                && candidate.IsDamage
                && candidate.Target != null
                && !IsFriendly(ctx, candidate.Target))
            {
                // Current Alchi-Rhétorique drain spells can heal allies around their damage zone.
                score += EniripsaTacticalRules.GetAirCasterHealBonus(
                    ScoreMissingHpAround(ctx, ctx.Fighter, EniripsaTacticalRules.AirCasterHealRadius));
            }

            if (WaterAttackSpells.Contains(candidate.SpellId)
                && candidate.Target != null
                && !IsFriendly(ctx, candidate.Target))
            {
                // Water damage heals around the hit target.
                score += ScoreWaterHealAroundTarget(ctx, candidate.Target, candidate.SpellId);
            }

            if (FireHybridSpells.Contains(candidate.SpellId)
                && candidate.Target != null
                && IsFriendly(ctx, candidate.Target))
            {
                score += ScoreFireHealAroundTarget(ctx, candidate.Target, candidate.SpellId);
                // A fire drain cast on an ally also hits the enemies caught in
                // the same zone (Mot Selectif X3): every extra enemy hit is
                // real damage and must count toward the zone choice.
                score += ScoreFireEnemyHitsAroundTarget(ctx, candidate.Target, candidate.SpellId);
            }

            if (FireHybridSpells.Contains(candidate.SpellId)
                && HasWoundedAlly(ctx)
                && (IsFriendly(ctx, candidate.Target)
                    || ShouldUseImpartialHeal(ctx, candidate.Target)))
            {
                score += 28d;
            }

            if (candidate.SpellId == 25873
                && ctx?.DominantElement == AdventurerElement.Water)
                score += 90d;
            if (ControlSpells.Contains(candidate.SpellId))
            {
                score += 10d + Math.Min(24d, Math.Max(0, candidate.TargetAP) + Math.Max(0, candidate.TargetMP) * 2d);
                if (IsNearFighterOrAlly(ctx, candidate.Target, 2))
                    score += 22d;
            }

            if (LapinoSummonSpells.Contains(candidate.SpellId) && !HasOwnedLapino(ctx))
            {
                candidate.Priority = AdventurerCandidatePriority.Emergency;
                candidate.AllowLowPayoffMove = true;
                score += 1000d;
            }

            if (MobilitySpells.Contains(candidate.SpellId))
                score += ShouldUseEnvol(ctx, candidate.Target) ? 24d : -30d;

            if (FallbackDamageSpells.Contains(candidate.SpellId) && !HasWoundedAlly(ctx))
                score += 14d;

            if (candidate.IsDamage && IsLethal(candidate))
                score += 80d;

            return score;
        }

        private static string BuildDebugReason(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return "damage";

            if (candidate.SpellId == 25742)
                return "stimulate";
            if (LapinoSummonSpells.Contains(candidate.SpellId) && !HasOwnedLapino(ctx))
                return "lapino_priority";
            if (candidate.SpellId == 13187 || (candidate.IsHeal && LifeRatio(candidate.Target) <= 0.3d))
                return "emergency";
            if (ProtectionSpells.Contains(candidate.SpellId))
                return "shield";
            if (candidate.SpellId == 25743)
                return "cleanse";
            if (AirAttackSpells.Contains(candidate.SpellId)
                && candidate.IsDamage
                && ScoreMissingHpAround(ctx, ctx?.Fighter, EniripsaTacticalRules.AirCasterHealRadius) > 0d)
                return "damage_heal_caster";
            if (WaterAttackSpells.Contains(candidate.SpellId)
                && candidate.IsDamage
                && candidate.Target != null
                && !IsFriendly(ctx, candidate.Target)
                && ScoreWaterHealAroundTarget(ctx, candidate.Target, candidate.SpellId) > 0d)
                return "damage_heal";
            if (FireHybridSpells.Contains(candidate.SpellId)
                && (candidate.IsDamage || candidate.IsHeal)
                && HasWoundedAlly(ctx)
                && (IsFriendly(ctx, candidate.Target)
                    || ShouldUseImpartialHeal(ctx, candidate.Target)))
                return "damage_heal";
            if (ControlSpells.Contains(candidate.SpellId) || candidate.IsControl || candidate.IsDebuff)
                return "control";
            if (MobilitySpells.Contains(candidate.SpellId) || candidate.IsMovement)
                return "mobility";
            if (candidate.IsHeal)
                return "heal";
            if (candidate.IsDamage)
                return "damage";

            return "damage";
        }

        private static double ScoreSupportTarget(AdventurerContext ctx, FightActor ally, int spellId)
        {
            if (ally == null)
                return 0d;

            var missingHp = MissingHp(ally);
            var score = missingHp + (1d - LifeRatio(ally)) * 80d;
            if (ally == ctx?.Fighter)
                score += 4d;
            if (spellId == 13187 && LifeRatio(ally) <= 0.25d)
                score += 100d;
            if (spellId == 25743 && HasDangerousDebuff(ally))
                score += 55d;
            if (spellId == 13184 && ally.HasState(EniripsaTacticalRules.StimulatedState))
                score += 18d;

            return score;
        }

        private static double ScoreEnemyTarget(AdventurerContext ctx, FightActor enemy, int spellId, SpellSemantic semantic)
        {
            if (enemy == null)
                return 0d;

            var damage = semantic != null ? semantic.TotalAverageDamage : 0;
            var score = (double)Math.Min(damage, enemy.LifePoints > 0 ? enemy.LifePoints : damage);
            if (damage > 0 && enemy.LifePoints > 0 && damage >= enemy.LifePoints)
                score += 75d;
            if (ControlSpells.Contains(spellId))
                score += Math.Min(35d, enemy.AP + enemy.MP * 2d);
            if (IsNearFighterOrAlly(ctx, enemy, 2))
                score += spellId == 13175 ? 40d : 12d;
            if (WaterAttackSpells.Contains(spellId))
                score += ScoreWaterHealAroundTarget(ctx, enemy, spellId);

            return score;
        }

        private static double ScoreFireHybridTarget(AdventurerContext ctx, FightActor target, int spellId, SpellSemantic semantic)
        {
            if (IsFriendly(ctx, target))
            {
                return ScoreFireHealAroundTarget(ctx, target, spellId)
                    + ScoreFireEnemyHitsAroundTarget(ctx, target, spellId)
                    + MissingHp(target);
            }

            var enemyScore = ScoreEnemyTarget(ctx, target, spellId, semantic);
            var missingHpInZone = (int)ScoreMissingHpAround(ctx, target, EniripsaTacticalRules.GetFireZoneRadius(spellId));
            return enemyScore + EniripsaTacticalRules.GetEnemyCenteredHealBonus(spellId, missingHpInZone);
        }

        private static double ScoreFireHealAroundTarget(AdventurerContext ctx, FightActor target, int spellId)
        {
            if (target == null || !IsFriendly(ctx, target))
                return 0d;

            var radius = EniripsaTacticalRules.GetFireZoneRadius(spellId);
            return ScoreMissingHpAround(ctx, target, radius) * 1.5d;
        }

        private static double ScoreFireEnemyHitsAroundTarget(AdventurerContext ctx, FightActor target, int spellId)
        {
            if (target == null || !IsFriendly(ctx, target))
                return 0d;

            var radius = EniripsaTacticalRules.GetFireZoneRadius(spellId);
            if (radius <= 0 || ctx?.Enemies == null)
                return 0d;

            return ctx.Enemies
                .Where(enemy => enemy != null
                    && enemy.IsAlive()
                    && !enemy.IsSummoned()
                    && enemy.Cell != null
                    && target.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= radius)
                .Sum(enemy => 18d);
        }

        private static double ScoreWaterHealAroundTarget(AdventurerContext ctx, FightActor target, int spellId)
        {
            if (target == null || IsFriendly(ctx, target))
                return 0d;

            var radius = EniripsaTacticalRules.GetWaterHealRadius(spellId);
            var missingHp = ScoreMissingHpAround(ctx, target, radius);
            return missingHp > 0d ? missingHp * 1.5d + 18d : 0d;
        }

        public void ConfigureMovementForElement(AdventurerElement dominantElement)
        {
            int preferredMin;
            int preferredMax;
            double allySpacingWeight;
            EniripsaTacticalRules.ResolveMovementBand(
                dominantElement,
                out preferredMin,
                out preferredMax,
                out allySpacingWeight);
            MovementPolicy.SetPreferredBand(preferredMin, preferredMax);
            MovementPolicy.SetAllySpacingWeight(allySpacingWeight);
        }

        private static double ScoreMissingHpAround(AdventurerContext ctx, FightActor center, int radius)
        {
            if (ctx?.Allies == null || center?.Cell == null)
                return 0d;

            return ctx.Allies
                .Where(ally => ally != null
                    && ally.IsAlive()
                    && !ally.IsSummoned()
                    && ally.Cell != null)
                .Where(ally => center.Position.Point.ManhattanDistanceTo(ally.Position.Point) <= radius)
                .Sum(ally => (double)MissingHp(ally));
        }

        private static double ScoreStimTarget(AdventurerContext ctx, FightActor ally)
        {
            if (IsOwnedLapino(ctx, ally))
            {
                var coveredAllies = CountStimulableAlliesAround(ctx, ally);
                return coveredAllies > 0 ? 40d + 60d * coveredAllies : -100d;
            }

            if (!IsUsefulStimTarget(ctx, ally))
                return -100d;

            var score = 30d + Math.Max(0, ally.AP) * 2d;
            if (!ally.IsSummoned())
                score += 20d;
            if (LifeRatio(ally) <= 0.45d)
                score += 10d;
            if (IsNearEnemy(ctx, ally, 6))
                score += 16d;
            // Mot Stimulant range is 1-2: nearby allies are the absolute priority.
            if (ctx?.Fighter?.Cell != null
                && ally.Cell != null
                && ctx.Fighter.Position.Point.ManhattanDistanceTo(ally.Position.Point) <= 2)
                score += 40d;

            return score;
        }

        private static int CountStimulableAlliesAround(AdventurerContext ctx, FightActor center)
        {
            if (ctx?.Allies == null || center?.Cell == null)
                return 0;

            return EniripsaTacticalRules.CountStimulableAllies(
                ctx.Allies
                    .Where(ally => ally != null
                        && ally.Cell != null
                        && EniripsaTacticalRules.CanReceiveStimulation(ally))
                    .Select(ally => ally.Position.Point),
                center.Position.Point);
        }

        private static bool IsUsefulStimTarget(AdventurerContext ctx, FightActor ally)
        {
            if (IsOwnedLapino(ctx, ally))
                return CountStimulableAlliesAround(ctx, ally) > 0;

            return ally != null
                && ally.IsAlive()
                && ally != ctx?.Fighter
                && IsFriendly(ctx, ally)
                && !ally.HasState(EniripsaTacticalRules.StimulatedState)
                && !ally.HasState(EniripsaTacticalRules.IncurableState)
                && !ally.IsSummoned()
                && (ally.AP >= 2 || IsNearEnemy(ctx, ally, 8));
        }

        internal static bool SummonsOnlyOnFreeCell(int spellId)
        {
            return FreeCellSummonRiderSpells.Contains(spellId);
        }

        internal static bool IsActorTargetedRiderSpell(int spellId)
        {
            return ActorTargetedRiderSpells.Contains(spellId);
        }

        internal static bool HasMeaningfulActorTargetedHeal(
            AdventurerCandidate candidate,
            FightActor caster,
            FightActor target)
        {
            return candidate != null
                && candidate.IsHeal
                && IsActorTargetedRiderSpell(candidate.SpellId)
                && caster != null
                && target != null
                && target.IsAlive()
                && target.Team == caster.Team
                && target.LifePoints < target.MaxLifePoints;
        }

        internal static bool IsOwnedLapino(AdventurerContext ctx, FightActor actor)
        {
            var summon = actor as SummonedMonster;
            return summon != null
                && ctx?.Fighter != null
                && summon.IsAlive()
                && summon.Summoner == ctx.Fighter
                && summon.Monster != null
                && LapinoMonsterIds.Contains(summon.Monster.MonsterId);
        }

        private static bool ShouldUseReconstitution(FightActor ally)
        {
            return ally != null
                && ally.IsAlive()
                && !ally.HasState(EniripsaTacticalRules.IncurableState)
                && LifeRatio(ally) <= 0.25d
                && MissingHp(ally) >= Math.Max(150, ally.MaxLifePoints / 2);
        }

        private static bool ShouldUsePrevention(AdventurerContext ctx, FightActor ally)
        {
            return ally != null
                && ally.IsAlive()
                && !ally.HasState(EniripsaTacticalRules.IncurableState)
                && (LifeRatio(ally) <= 0.55d
                    || (MissingHp(ally) >= 120 && IsNearEnemy(ctx, ally, 2))
                    || (LifeRatio(ally) <= 0.75d && IsNearEnemy(ctx, ally, 1)));
        }

        private static bool ShouldUseRevitalisant(AdventurerContext ctx)
        {
            if (ctx?.Allies == null)
                return false;

            var stimulatedWounded = ctx.Allies.Count(ally => ally != null
                && ally.IsAlive()
                && !ally.IsSummoned()
                && ally.HasState(EniripsaTacticalRules.StimulatedState)
                && MissingHp(ally) >= 120);

            return stimulatedWounded >= 2 || (stimulatedWounded >= 1 && HasCriticalAlly(ctx));
        }

        private static bool ShouldUseImmediateHeal(AdventurerContext ctx)
        {
            return HasCriticalAlly(ctx);
        }

        private static bool ShouldUseEnvol(AdventurerContext ctx, FightActor ally)
        {
            return ally != null
                && ally.IsAlive()
                && ally != ctx?.Fighter
                && !(ally is SummonedMonster)
                && !ctx.Fighter.HasState(EniripsaTacticalRules.IncurableState)
                && (ally.HasState(EniripsaTacticalRules.StimulatedState) || IsNearEnemy(ctx, ctx.Fighter, 2) || IsNearEnemy(ctx, ally, 2));
        }

        private static bool ShouldUseImpartialHeal(AdventurerContext ctx, FightActor ally)
        {
            if (ally == null || !ally.IsAlive() || ally.HasState(EniripsaTacticalRules.IncurableState))
                return false;

            if (ally.IsSummoned())
                return false;

            return LifeRatio(ally) <= 0.55d
                || MissingHp(ally) >= Math.Max(140, ally.MaxLifePoints / 3)
                || IsNearEnemy(ctx, ally, 2) && LifeRatio(ally) <= 0.7d;
        }

        private static bool ShouldUseSacrificialWord(AdventurerContext ctx)
        {
            var fighter = ctx?.Fighter;
            if (fighter == null || !fighter.IsAlive())
                return false;

            return LifeRatio(fighter) <= 0.55d
                || IsNearEnemy(ctx, fighter, 2) && LifeRatio(fighter) <= 0.75d
                || fighter.AP <= 2 && IsNearEnemy(ctx, fighter, 3);
        }

        private static bool ShouldUseFrighteningWord(AdventurerContext ctx, FightActor target)
        {
            return target != null
                && target.IsAlive()
                && ctx?.Fighter?.Cell != null
                && target.Cell != null
                && target.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point) <= 1;
        }

        private static bool IsMeaningfulHealTarget(FightActor actor)
        {
            return actor != null
                && actor.IsAlive()
                && !actor.IsSummoned()
                && (LifeRatio(actor) <= 0.8d || MissingHp(actor) >= 120);
        }

        private static bool IsPlayableHealTarget(FightActor actor)
        {
            return actor != null && actor.IsAlive() && !actor.IsSummoned();
        }

        private static bool HasNoEnemyDamagePlan(AdventurerContext ctx)
        {
            return ctx?.Enemies == null || !ctx.Enemies.Any(enemy => enemy != null && enemy.IsAlive());
        }

        private static bool IsFriendly(AdventurerContext ctx, FightActor actor)
        {
            if (actor == null || ctx?.Fighter == null)
                return false;

            return actor.Team == ctx.Fighter.Team;
        }

        private static bool HasOwnedLapino(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Summons != null
                && ctx.Fighter.Summons
                    .OfType<SummonedMonster>()
                    .Any(summon => IsOwnedLapino(ctx, summon));
        }

        private static bool HasCriticalAlly(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && !ally.IsSummoned()
                    && LifeRatio(ally) <= 0.3d);
        }

        private static bool HasWoundedAlly(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && !ally.IsSummoned()
                    && MissingHp(ally) >= 80);
        }

        private static FightActor MostWoundedAlly(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null
                    && ally.IsAlive()
                    && !ally.IsSummoned()
                    && MissingHp(ally) > 0)
                .OrderBy(ally => LifeRatio(ally))
                .ThenByDescending(MissingHp)
                .FirstOrDefault();
        }

        private static bool IsNearEnemy(AdventurerContext ctx, FightActor actor, int distance)
        {
            return actor?.Cell != null
                && (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                    .Any(enemy => enemy != null
                        && enemy.IsAlive()
                        && enemy.Cell != null
                        && actor.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= distance);
        }

        private static bool IsNearFighterOrAlly(AdventurerContext ctx, FightActor enemy, int distance)
        {
            if (enemy?.Cell == null)
                return false;

            if (ctx?.Fighter?.Cell != null && enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point) <= distance)
                return true;

            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && ally.Cell != null
                    && enemy.Position.Point.ManhattanDistanceTo(ally.Position.Point) <= distance);
        }

        private static bool HasDangerousDebuff(FightActor actor)
        {
            return actor != null
                && (actor.HasState(EniripsaTacticalRules.IncurableState) || actor.AP <= 3 || actor.MP <= 1);
        }

        private static bool BlocksAlly(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Allies == null || cell == null)
                return false;

            var point = new MapPoint(cell);
            return ctx.Allies.Any(ally => ally != null
                && ally.IsAlive()
                && ally.Cell != null
                && point.ManhattanDistanceTo(ally.Position.Point) <= 1);
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (ctx?.Enemies == null || cell == null)
                return int.MaxValue;

            var point = new MapPoint(cell);
            var distances = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)point.ManhattanDistanceTo(enemy.Position.Point))
                .ToArray();

            return distances.Length == 0 ? int.MaxValue : distances.Min();
        }

        private static bool IsLethal(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsDamage
                && candidate.TargetLifePoints > 0
                && candidate.EstimatedDamage >= candidate.TargetLifePoints;
        }

        private static int MissingHp(FightActor actor)
        {
            return actor == null ? 0 : Math.Max(0, actor.MaxLifePoints - actor.LifePoints);
        }

        private static double LifeRatio(FightActor actor)
        {
            return actor == null || actor.MaxLifePoints <= 0
                ? 1d
                : Math.Max(0d, Math.Min(1d, actor.LifePoints / (double)actor.MaxLifePoints));
        }
    }
}
