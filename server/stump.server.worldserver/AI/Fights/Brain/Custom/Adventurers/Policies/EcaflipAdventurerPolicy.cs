using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class EcaflipAdventurerPolicy : AdventurerBreedPolicy
    {
        private const int Roulette = 12840;
        private const int PileOuFace = 12841;
        private const int BondDuFelin = 12844;
        private const int RoueDeLaFortune = 12863;
        private const int EspritFelin = 12847;
        private const int Rekop = 12853;
        private const int GriffeJoueuse = 12849;
        private const int Perception = 12852;
        private const int Odorat = 12854;
        private const int GriffeInvocatrice = 12856;
        private const int Reflexes = 12857;
        private const int ToutOuRien = 12858;
        private const int Destin = 12859;
        private const int Felintion = 12861;
        private const int CaresseInvocatrice = 12869;
        private const int Feulement = 12872;
        private const int Fanfaronnade = 12878;
        private const int Infortune = 12880;
        private const int Tromperie = 12881;
        private const int Bluff = 29785;
        private const int Jass = 12864;
        private const int Baraka = 12848;
        private const int Blakjak = 12870;
        private const int Belote = 12866;
        private const int Toupet = 12882;
        private const int Yams = 29680;

        private const int BonnePioche = 12843;
        private const int ChateauDeCartes = 12845;
        private const int Predation = 12867;
        private const int BonneEtoile = 12876;
        private const int Redistribution = 12877;
        private const int SecondeChance = 12842;
        private const int NeufVies = 12874;

        private static readonly HashSet<int> FireDamageSpells = new HashSet<int>
        {
            12846, 12855, Blakjak, Feulement, 14310, 14311,
            Tromperie, Bluff, Rekop
        };

        private static readonly HashSet<int> WaterDamageSpells = new HashSet<int>
        {
            Felintion, Infortune, Bluff, GriffeJoueuse, Baraka, Yams, 12883,
            Tromperie, Rekop
        };

        private static readonly HashSet<int> EarthDamageSpells = new HashSet<int>
        {
            PileOuFace, Destin, EspritFelin, Rekop, Belote, 12873, 12879,
            Tromperie, Bluff
        };

        private static readonly HashSet<int> AirDamageSpells = new HashSet<int>
        {
            Fanfaronnade, Bluff, 12851, Reflexes, Jass, Toupet, 12875,
            Tromperie, Rekop
        };

        private static readonly HashSet<int> AdaptiveDamageSpells = new HashSet<int>
        {
            Tromperie, Bluff, Rekop
        };

        private static readonly HashSet<int> AllowedUtilitySpells = new HashSet<int>
        {
            Roulette, BondDuFelin, RoueDeLaFortune, Perception, Predation, Odorat,
            BonnePioche, Redistribution, ChateauDeCartes, BonneEtoile, SecondeChance, NeufVies,
            GriffeInvocatrice, CaresseInvocatrice, ToutOuRien
        };

        private static readonly HashSet<int> DominantDamageSpells = new HashSet<int>(
            FireDamageSpells
                .Concat(WaterDamageSpells)
                .Concat(EarthDamageSpells)
                .Concat(AirDamageSpells));

        private static readonly HashSet<int> ColorCardSpells = new HashSet<int>
        {
            Jass, Baraka, Blakjak, Belote, Toupet, Yams
        };

        internal const double CardHandColorBonusPerCard = 12d;

        private static readonly HashSet<int> RiskSpells = new HashSet<int>
        {
            Roulette, Odorat, ToutOuRien
        };

        private static readonly HashSet<int> ShieldSpells = new HashSet<int> { ChateauDeCartes, SecondeChance };
        private static readonly HashSet<int> SustainSpells = new HashSet<int> { Perception, BonneEtoile, NeufVies };
        private static readonly HashSet<int> PushSpells = new HashSet<int> { Felintion, Destin, 12851, Fanfaronnade };
        private static readonly HashSet<int> MobilitySpells = new HashSet<int> { BondDuFelin, 12851, Destin };
        private static readonly HashSet<int> ErosionSpells = new HashSet<int> { Reflexes };

        public EcaflipAdventurerPolicy()
            : base(PlayableBreedEnum.Ecaflip, "Ecaflip mid-range risk policy", 3, 5, false, 10d, 14d, 4d)
        {
        }

        public override IEnumerable<Cell> SelectCellTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Fighter?.Fight?.Map == null)
                return null;

            if (spellId != GriffeInvocatrice && spellId != CaresseInvocatrice)
                return null;

            var origin = ctx.Fighter.Position.Point;
            return ctx.Fighter.Fight.Map.Cells
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && ctx.Fighter.Fight.IsCellFree(cell)
                    && !BlocksAlly(ctx, cell))
                .OrderBy(cell => ScoreSummonCell(ctx, cell, spellId))
                .ThenBy(cell => origin.ManhattanDistanceTo(new MapPoint(cell)))
                .ThenBy(cell => cell.Id)
                .Take(10)
                .ToList();
        }

        public override IEnumerable<FightActor> SelectActorTargets(AdventurerContext ctx, int spellId, SpellSemantic semantic)
        {
            if (ctx?.Fighter == null || semantic == null)
                return null;

            // 2.73 Roulette is a range-0 self cast: random buffs on the
            // caster's team (mask a,A, shape a1), never a placed wheel. Left
            // to the generic enemy targeting every candidate tried to reach
            // an enemy at range 0, so the signature coin spell was rejected
            // with "no legal cast plan" on every turn of the fight.
            if (spellId == BondDuFelin || spellId == Odorat || spellId == Roulette)
                return new[] { ctx.Fighter };

            if (spellId == RoueDeLaFortune)
            {
                var enemies = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive())
                    .OrderByDescending(enemy => enemy.AP)
                    .ThenBy(enemy => enemy.Id);
                var allies = (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null && ally.IsAlive() && IsFriendly(ctx, ally))
                    .OrderByDescending(ally => ScoreProtectionTarget(ctx, ally, spellId))
                    .ThenBy(ally => ally.Id);

                return enemies
                    .Concat(allies)
                    .GroupBy(target => target.Id)
                    .Select(group => group.First())
                    .ToList();
            }

            if (spellId == Perception)
            {
                return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null && ally.IsAlive() && IsFriendly(ctx, ally))
                    .OrderByDescending(ally => ScoreProtectionTarget(ctx, ally, spellId))
                    .ThenBy(ally => ally.Id)
                    .ToList();
            }

            if (spellId == ChateauDeCartes || spellId == BonneEtoile || spellId == SecondeChance || spellId == NeufVies)
            {
                return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                    .Where(ally => ally != null && ally.IsAlive())
                    .OrderByDescending(ally => ScoreProtectionTarget(ctx, ally, spellId))
                    .ThenBy(ally => ally.Id)
                    .ToList();
            }

            if (semantic.IsOffensive
                || semantic.IsDebuff
                || semantic.IsControl
                || DominantDamageSpells.Contains(spellId))
            {
                return (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive())
                    .OrderByDescending(enemy => ScoreEnemyTarget(ctx, enemy, spellId, semantic))
                    .ThenBy(enemy => enemy.Id)
                    .ToList();
            }

            return null;
        }

        public override bool TryRejectCandidate(AdventurerContext ctx, AdventurerCandidate candidate, out string reason)
        {
            return TryRejectCandidate(ctx, null, candidate, out reason);
        }

        public override bool TryRejectCandidate(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate,
            out string reason)
        {
            reason = null;
            if (ctx?.Fighter == null || candidate == null)
                return false;

            if (!IsAllowedRouteSpell(ctx, actions, candidate))
                return RejectUnless(false, "ecaflip route spell not allowed", out reason);

            if (DominantDamageSpells.Contains(candidate.SpellId)
                && !IsAllowedRouteDamage(ctx.DominantElement, candidate.SpellId))
            {
                candidate.AllowOffDominantElement = true;
            }

            if (AdaptiveDamageSpells.Contains(candidate.SpellId))
                candidate.AllowOffDominantElement = true;

            switch (candidate.SpellId)
            {
                case Roulette:
                    // 2.73 Roulette is a team buff: all 23 effects target the
                    // caster's side (mask a,A) and the server handler for its
                    // erosion stat applies a plain stat buff. The generic
                    // control payoff gate read the spell as an enemy control
                    // ("control needs enemy target") and rejected every self
                    // cast, so the signature coin spell never left the planner.
                    if (ShouldUseRoulette(ctx))
                    {
                        candidate.IsControl = false;
                        candidate.IsDebuff = false;
                        candidate.IsBuff = true;
                    }

                    return RejectUnless(ShouldUseRoulette(ctx), "roulette needs ap and a living enemy", out reason);
                case BondDuFelin:
                    return RejectUnless(ShouldUseBond(ctx), "mobility no better final cell", out reason);
                case RoueDeLaFortune:
                    return RejectUnless(IsRoueTarget(ctx, candidate.Target), "roue requires a live ally or enemy target", out reason);
                case EspritFelin:
                    return RejectUnless(ShouldUseMeleeCommit(ctx, candidate), "risk_spell unsafe melee teleport", out reason);
                case ChateauDeCartes:
                case SecondeChance:
                    return RejectUnless(ShouldUseProtection(ctx, candidate.Target), "protection target safe", out reason);
                case BonneEtoile:
                case NeufVies:
                    return RejectUnless(candidate.Target != null && candidate.Target.IsAlive() && LifeRatio(candidate.Target) < 0.90d, "sustain target is healthy", out reason);
                case Perception:
                    return RejectUnless(ShouldUsePerception(ctx, candidate.Target), "sustain perception no value", out reason);
                case Fanfaronnade:
                    return RejectUnless(ShouldUseFanfaronnade(ctx), "push fanfaronnade already active", out reason);
                case Odorat:
                    return RejectUnless(ShouldUseOdorat(ctx), "risk_spell odorat AP/PM downside unsafe", out reason);
                case GriffeInvocatrice:
                case CaresseInvocatrice:
                    return RejectUnless(ShouldSummonKitten(ctx), "fallback_damage direct spell is available", out reason);
                case ToutOuRien:
                    return RejectUnless(ShouldUseToutOuRien(ctx, candidate), "risk_spell tout_ou_rien is not a safe lethal finisher", out reason);
            }

            return false;
        }

        public override bool AllowsHostileMovementTarget(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return ctx?.Breed == PlayableBreedEnum.Ecaflip
                && candidate?.Target != null
                && candidate.Target.IsAlive()
                && (candidate.SpellId == Destin || candidate.SpellId == Felintion || candidate.SpellId == 12851);
        }

        public override double ScoreCandidate(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return 0d;

            candidate.UtilityPayoffReason = BuildDebugReason(ctx, candidate);

            var score = 0d;
            if (candidate.IsDamage && DominantDamageSpells.Contains(candidate.SpellId))
                score += IsDominantElement(ctx, candidate) ? 24d : -12d;

            if (candidate.IsDamage && IsLethal(candidate))
                score += 80d;

            if (ColorCardSpells.Contains(candidate.SpellId))
                score += CardHandColorBonus(EcaflipCardHand.Count(ctx?.Fighter));

            if (candidate.SpellId == PileOuFace)
                score += IsDominantElement(ctx, candidate) ? 22d : 0d;
            if (candidate.SpellId == GriffeJoueuse)
                score += IsDominantElement(ctx, candidate) ? 18d : -8d;
            if (candidate.SpellId == Felintion)
                score += (NeedsSustain(ctx) ? 55d : 12d) + (IsNearEnemy(ctx, ctx.Fighter, 3) ? 18d : 0d);
            if (candidate.SpellId == Infortune)
                score += IsDominantElement(ctx, candidate) ? 26d : -10d;
            if (candidate.SpellId == Feulement)
                score += IsDominantElement(ctx, candidate) ? 32d : -10d;
            if (candidate.SpellId == Fanfaronnade)
                score += ShouldUseFanfaronnade(ctx) ? (IsDominantElement(ctx, candidate) ? 34d : 10d) : -90d;
            if (candidate.SpellId == Tromperie)
                score += IsDominantElement(ctx, candidate) ? 38d : 8d;
            if (candidate.SpellId == Reflexes)
                score += HasHighHpEnemy(ctx) ? 34d : 4d;
            if (candidate.SpellId == Destin)
                score += IsNearEnemy(ctx, ctx.Fighter, 5) ? 24d : 8d;
            if (candidate.SpellId == EspritFelin)
                score += ShouldUseMeleeCommit(ctx, candidate) ? 34d : -90d;
            if (candidate.SpellId == ChateauDeCartes || candidate.SpellId == SecondeChance)
                score += ShouldUseProtection(ctx, candidate.Target) ? 62d : -55d;
            if (candidate.SpellId == BonneEtoile || candidate.SpellId == NeufVies)
                score += candidate.Target != null ? MissingHp(candidate.Target) * 0.12d : -40d;
            if (candidate.SpellId == BondDuFelin)
                score += ShouldUseBond(ctx) ? 30d : -70d;
            if (candidate.SpellId == Odorat)
                score += ShouldUseOdorat(ctx) ? 20d : -70d;
            if (candidate.SpellId == Roulette)
                score += ShouldUseRoulette(ctx) ? 250d : -100d;
            if (candidate.SpellId == ToutOuRien)
                score += ShouldUseToutOuRien(ctx, candidate) ? 60d : -80d;
            if (candidate.SpellId == GriffeInvocatrice || candidate.SpellId == CaresseInvocatrice)
                score += ShouldSummonKitten(ctx) ? 28d : -70d;

            if (RiskSpells.Contains(candidate.SpellId) && NeedsSustain(ctx))
                score -= 35d;

            return score;
        }

        private static bool IsAllowedRouteSpell(
            AdventurerContext ctx,
            AdventurerActions actions,
            AdventurerCandidate candidate)
        {
            if (ctx == null || candidate == null)
                return false;

            if (AllowedUtilitySpells.Contains(candidate.SpellId))
                return true;

            return AllowsSpellOnRoute(
                ctx.DominantElement,
                candidate.SpellId,
                DominantElementOffensePolicy.HasLegalDamagePlan(
                    ctx,
                    actions,
                    RouteDamageSpells(ctx.DominantElement)));
        }

        internal static bool AllowsSpellOnRoute(
            AdventurerElement element,
            int spellId,
            bool routeDamageAvailableThisTurn)
        {
            if (AllowedUtilitySpells.Contains(spellId))
                return true;

            if (IsAllowedRouteDamage(element, spellId))
                return true;

            return !routeDamageAvailableThisTurn && DominantDamageSpells.Contains(spellId);
        }

        private static IEnumerable<int> RouteDamageSpells(AdventurerElement element)
        {
            switch (element)
            {
                case AdventurerElement.Fire:
                    return FireDamageSpells;
                case AdventurerElement.Water:
                    return WaterDamageSpells;
                case AdventurerElement.Earth:
                    return EarthDamageSpells;
                case AdventurerElement.Air:
                    return AirDamageSpells;
                default:
                    return Enumerable.Empty<int>();
            }
        }

        internal static bool IsAllowedRouteDamage(AdventurerElement element, int spellId)
        {
            switch (element)
            {
                case AdventurerElement.Fire:
                    return FireDamageSpells.Contains(spellId);
                case AdventurerElement.Water:
                    return WaterDamageSpells.Contains(spellId);
                case AdventurerElement.Earth:
                    return EarthDamageSpells.Contains(spellId);
                case AdventurerElement.Air:
                    return AirDamageSpells.Contains(spellId);
                default:
                    return false;
            }
        }

        private static bool RejectUnless(bool allowed, string rejection, out string reason)
        {
            reason = allowed ? null : rejection;
            return !allowed;
        }

        private static string BuildDebugReason(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return "fallback_damage";

            if (candidate.SpellId == Perception)
                return "perception_area_payoff";

            if (ShieldSpells.Contains(candidate.SpellId))
                return "shield";
            if (SustainSpells.Contains(candidate.SpellId) || candidate.IsHeal)
                return "sustain";
            if (PushSpells.Contains(candidate.SpellId))
                return "push";
            if (MobilitySpells.Contains(candidate.SpellId) || candidate.IsMovement)
                return "mobility";
            if (ErosionSpells.Contains(candidate.SpellId))
                return "erosion";
            if (candidate.SpellId == RoueDeLaFortune)
                return "random_effect_control";
            if (RiskSpells.Contains(candidate.SpellId))
                return "risk_spell";
            if (candidate.IsDamage && IsDominantElement(ctx, candidate))
                return "dominant_damage";

            return candidate.IsDamage ? "fallback_damage" : "fallback_damage";
        }

        private static bool ShouldUseBond(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return false;

            return ShouldUseBondForMovement(
                HasCurrentDirectEnemyCast(ctx),
                AdventurerMovementPolicy.IsCellSafeFromEnemyAttackNextTurn(ctx, ctx.Fighter.Cell),
                ctx.Trace?.HasMarker(AdventurerDecisionMarker.MovementExecuted) == true,
                HasUsefulBondDestination(ctx));
        }

        internal static bool ShouldUseBondForMovement(
            bool hasCurrentDirectEnemyCast,
            bool currentCellSafe,
            bool movementAlreadyExecuted,
            bool hasUsefulExtraMove)
        {
            return !hasCurrentDirectEnemyCast
                && !currentCellSafe
                && !movementAlreadyExecuted
                && hasUsefulExtraMove;
        }

        private static bool HasUsefulBondDestination(AdventurerContext ctx)
        {
            var fighter = ctx?.Fighter;
            if (fighter?.Fight?.Map == null || fighter.Cell == null)
                return false;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(fighter.Fight, fighter));
            var currentMp = Math.Max(0, fighter.MP);
            var currentReachable = new HashSet<short>(
                pathfinder.FindReachableCells(fighter.Position.Point, currentMp)
                    .Where(point => point != null)
                    .Select(point => point.CellId));
            var extendedReachable = pathfinder.FindReachableCells(fighter.Position.Point, currentMp + 1);
            var currentDistance = DistanceToNearestEnemy(ctx, fighter.Cell);
            var actions = new AdventurerActions(ctx);

            return extendedReachable
                .Where(point => point != null
                    && !currentReachable.Contains(point.CellId)
                    && point.CellId >= 0
                    && point.CellId < fighter.Fight.Map.Cells.Length)
                .Select(point => fighter.Fight.Map.Cells[point.CellId])
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && fighter.Fight.IsCellFree(cell))
                .Any(cell => IsUsefulBondDestination(
                    AdventurerMovementPolicy.IsCellSafeFromEnemyAttackNextTurn(ctx, cell),
                    OpensDominantDirectDamageFromCell(ctx, actions, cell),
                    currentDistance,
                    DistanceToNearestEnemy(ctx, cell)));
        }

        private static bool OpensDominantDirectDamageFromCell(
            AdventurerContext ctx,
            AdventurerActions actions,
            Cell sourceCell)
        {
            if (ctx?.Fighter?.Spells == null || actions == null || sourceCell == null)
                return false;

            var bond = ctx.Fighter.GetSpell(BondDuFelin);
            var remainingAp = ctx.Fighter.AP - (bond?.CurrentSpellLevel != null
                ? (int)bond.CurrentSpellLevel.ApCost
                : 1);
            if (remainingAp <= 0)
                return false;

            return ctx.Fighter.Spells.Values
                .Where(spell => spell?.CurrentSpellLevel != null
                    && spell.CurrentSpellLevel.ApCost <= remainingAp
                    && IsAllowedRouteDamage(ctx.DominantElement, spell.Id))
                .Any(spell => (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                    .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                    .Any(enemy => actions.CanCastOnCellFromCell(spell.Id, sourceCell, enemy.Cell)));
        }

        internal static bool IsUsefulBondDestination(
            bool safer,
            bool opensAttack,
            int currentEnemyDistance,
            int destinationEnemyDistance)
        {
            return safer
                || opensAttack
                || destinationEnemyDistance > currentEnemyDistance;
        }

        private static bool ShouldUseOdorat(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && ctx.Fighter.AP >= 8
                && NearestEnemyDistance(ctx) > 5
                && ctx.Fighter.MP <= 3
                && !NeedsSustain(ctx)
                && !HasOdoratUnsafeFriendlyInArea(ctx);
        }

        private static bool ShouldUseRoulette(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && ctx.Fighter.AP >= 2
                && ActiveEnemyCount(ctx) > 0
                && !NeedsSustain(ctx);
        }

        private static bool ShouldUseProtection(AdventurerContext ctx, FightActor target)
        {
            return target != null
                && target.IsAlive()
                && IsFriendly(ctx, target)
                && (LifeRatio(target) <= 0.65d || HasIncomingEnemyThreat(ctx, target));
        }

        private static bool ShouldUsePerception(AdventurerContext ctx, FightActor target)
        {
            return EcaflipTacticalRules.CanUsePerception(ctx, target);
        }

        private static bool ShouldUseFanfaronnade(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && !ctx.Fighter.GetBuffs(entry => entry.Spell != null && entry.Spell.Id == Fanfaronnade).Any();
        }

        private static bool ShouldUseToutOuRien(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return ctx != null
                && candidate?.Target != null
                && candidate.Target.IsAlive()
                && candidate.EstimatedDamage >= candidate.Target.LifePoints
                && !HasCriticalAlly(ctx);
        }

        private static bool ShouldSummonKitten(AdventurerContext ctx)
        {
            return ctx?.Fighter != null
                && !NeedsSustain(ctx)
                && !HasOwnedKitten(ctx)
                && !HasCurrentDirectEnemyCast(ctx)
                && (HasHighHpEnemy(ctx) || ActiveEnemyCount(ctx) >= 2);
        }

        private static bool ShouldUseMeleeCommit(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            return IsLethal(candidate)
                || (IsDominantElement(ctx, candidate)
                    && IsNearEnemy(ctx, ctx?.Fighter, 2)
                    && !NeedsSustain(ctx));
        }

        private static bool IsDominantElement(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null || candidate == null)
                return false;

            var applicableElements = AdventurerContractOutcomeEvaluator.Instance
                .GetApplicableDamageElements(
                    candidate.Spell,
                    ctx.Breed,
                    ctx.Fighter,
                    candidate.Target,
                    candidate.CastCell ?? candidate.Target?.Cell);
            if (applicableElements.Count > 0)
                return applicableElements.Contains(ctx.DominantElement);

            if (candidate.Semantic?.PrimaryElement == null)
                return false;

            var element = AdventurerElementResolver.FromElementType(candidate.Semantic.PrimaryElement.Value);
            return element == ctx.DominantElement;
        }

        private static bool IsLethal(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsDamage
                && candidate.TargetLifePoints > 0
                && candidate.EstimatedDamage >= candidate.TargetLifePoints;
        }

        internal static double CardHandColorBonus(int cardsInHand)
        {
            if (cardsInHand <= 0)
                return 0d;

            return Math.Min(cardsInHand, EcaflipCardHand.MaxCards) * CardHandColorBonusPerCard;
        }

        private static bool NeedsSustain(AdventurerContext ctx)
        {
            return LifeRatio(ctx?.Fighter) <= 0.42d || HasCriticalAlly(ctx);
        }

        private static bool HasPreferredDistance(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Cell == null || ctx.Enemies == null)
                return false;

            var distance = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point))
                .DefaultIfEmpty(99)
                .Min();

            return distance >= 3 && distance <= 5;
        }

        private static int NearestEnemyDistance(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Cell == null)
                return int.MaxValue;

            return (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point))
                .DefaultIfEmpty(int.MaxValue)
                .Min();
        }

        private static bool HasCurrentDirectEnemyCast(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null)
                return false;

            // This must answer the same question as the real fallback: is a
            // dominant-element direct hit executable from the current cell?
            // A semantic-only scan incorrectly counted off-element spells and
            // blocked/contract-rejected casts, preventing Bond or the kitten.
            return new AdventurerActions(ctx).HasCurrentCellDirectDamage();
        }

        private static double ScoreProtectionTarget(AdventurerContext ctx, FightActor ally, int spellId)
        {
            if (ally == null)
                return 0d;

            var score = MissingHp(ally) + (1d - LifeRatio(ally)) * 100d;
            if (ally == ctx?.Fighter)
                score += 10d;
            if (IsNearEnemy(ctx, ally, 4))
                score += 35d;
            return score;
        }

        private static double ScoreEnemyTarget(AdventurerContext ctx, FightActor enemy, int spellId, SpellSemantic semantic)
        {
            if (enemy == null)
                return 0d;

            var damage = semantic != null ? semantic.TotalAverageDamage : 0;
            var score = (double)Math.Min(damage, enemy.LifePoints > 0 ? enemy.LifePoints : damage);
            if (damage >= enemy.LifePoints && enemy.LifePoints > 0)
                score += 80d;
            if (spellId == Reflexes && enemy.MaxLifePoints >= 1800)
                score += 35d;
            if (PushSpells.Contains(spellId) && IsNearFighterOrAlly(ctx, enemy, 3))
                score += 30d;
            return score;
        }

        private static int ScoreSummonCell(AdventurerContext ctx, Cell cell, int spellId)
        {
            if (ctx?.Fighter?.Cell == null || cell == null)
                return 999;

            var enemyDistance = DistanceToNearestEnemy(ctx, cell);
            var allyDistance = DistanceToNearestAlly(ctx, cell);
            const int preferredEnemyDistance = 2;
            return Math.Abs(enemyDistance - preferredEnemyDistance) * 8
                + (allyDistance <= 1 ? 40 : 0)
                + (int)new MapPoint(cell).ManhattanDistanceTo(ctx.Fighter.Position.Point);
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

        private static bool HasOwnedKitten(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Summons != null
                && ctx.Fighter.Summons.OfType<SummonedMonster>().Any(summon => summon != null && summon.IsAlive());
        }

        private static bool HasHighHpEnemy(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null && enemy.IsAlive() && enemy.MaxLifePoints >= 1800);
        }

        private static bool HasCriticalAlly(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null && ally.IsAlive() && LifeRatio(ally) <= 0.30d);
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

        private static bool HasIncomingEnemyThreat(AdventurerContext ctx, FightActor actor)
        {
            if (actor?.Cell == null)
                return false;

            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && enemy.AP > 0
                    && actor.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= Math.Max(0, enemy.MP) + 2);
        }

        private static bool HasOdoratUnsafeFriendlyInArea(AdventurerContext ctx)
        {
            if (ctx?.Fighter?.Cell == null)
                return false;

            return (ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && ally.Cell != null
                    && ally.Id != ctx.Fighter.Id
                    && ally.MP <= 1
                    && ctx.Fighter.Position.Point.ManhattanDistanceTo(ally.Position.Point) <= 3);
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

        private static bool IsFriendly(AdventurerContext ctx, FightActor actor)
        {
            return actor != null
                && ctx?.Fighter != null
                && actor.Team == ctx.Fighter.Team;
        }

        private static bool IsRoueTarget(AdventurerContext ctx, FightActor actor)
        {
            return actor != null
                && actor.IsAlive()
                && ((ctx?.Enemies ?? Enumerable.Empty<FightActor>()).Any(enemy => enemy == actor)
                    || (ctx?.Allies ?? Enumerable.Empty<FightActor>()).Any(ally => ally == actor && IsFriendly(ctx, ally)));
        }

        private static int ActiveEnemyCount(AdventurerContext ctx)
        {
            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Count(enemy => enemy != null && enemy.IsAlive());
        }

        private static int CountEnemiesNear(AdventurerContext ctx, FightActor actor, int distance)
        {
            if (actor?.Cell == null)
                return 0;

            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Count(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && actor.Position.Point.ManhattanDistanceTo(enemy.Position.Point) <= distance);
        }

        private static int DistanceToNearestEnemy(AdventurerContext ctx, Cell cell)
        {
            if (cell == null)
                return 99;

            return (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .Select(enemy => (int)new MapPoint(cell).ManhattanDistanceTo(enemy.Position.Point))
                .DefaultIfEmpty(99)
                .Min();
        }

        private static int DistanceToNearestAlly(AdventurerContext ctx, Cell cell)
        {
            if (cell == null)
                return 99;

            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Where(ally => ally != null && ally.IsAlive() && ally.Cell != null)
                .Select(ally => (int)new MapPoint(cell).ManhattanDistanceTo(ally.Position.Point))
                .DefaultIfEmpty(99)
                .Min();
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
