using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using SpellBuffType = Stump.Server.WorldServer.Game.Spells.Semantics.BuffType;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class SpecialSpellRuleRegistry
    {
        public static readonly SpecialSpellRuleRegistry Instance = new SpecialSpellRuleRegistry();

        private static readonly int[] HuppermageRuneStates = { 290, 291, 292, 293 };
        private static readonly int[] EcaflipColorCardSpells = { 12864, 12848, 12870, 12866, 12882, 29680 };

        private readonly Dictionary<int, SpecialSpellRule> m_rules;

        public SpecialSpellRuleRegistry()
        {
            m_rules = BuildRules();
        }

        public bool Allows(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            SpecialSpellRule rule;
            return candidate == null
                || !m_rules.TryGetValue(candidate.SpellId, out rule)
                || rule.Allow == null
                || rule.Allow(ctx, candidate);
        }

        public double GetBonus(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            SpecialSpellRule rule;
            if (candidate == null || !m_rules.TryGetValue(candidate.SpellId, out rule) || rule.Bonus == null)
                return 0d;

            return rule.Bonus(ctx, candidate);
        }

        private static Dictionary<int, SpecialSpellRule> BuildRules()
        {
            var rules = new Dictionary<int, SpecialSpellRule>
            {
                { 13114, AllowIopBurstSetup() },
                { 13118, AllowIopBurstSetup() },
                { 13107, AllowIopJumpEngage() },
                { 13106, BonusWhenStrongOrLethal(24d) },
                { 12844, AllowEcaflipBondDuFelin() },
                { 12854, AllowEcaflipOdorat() },
                { 12858, AllowEcaflipToutOuRien() },
                { 12843, AllowEcaflipBonnePioche() },
                { 13249, AllowXelorAdvisorTeleportation() },
                { 13245, AllowXelorRollbackSetup() },
                { 13672, RequireRuneOrStrongDamage() },
                { 13670, RequireOffensiveFollowUp(8d) },
                { 13722, DenyAlways() },
                { 12993, AllowFecaControl() },
                { 12908, AllowSramTacticalSpell() },
                { 12906, AllowSramTacticalSpell() },
                { 12914, AllowSramTacticalSpell() },
                { 12937, BonusWhenStrongOrLethal(16d) },
                { 13695, RequireRunePayoff(1) },
                { 13696, DenyAlways() },
                { 13684, RequireOffensiveFollowUp(30d) },
                { 13771, AllowOuginakArcanin() },
                { 13219, DenyAlways() },
                { 13862, DenyAlways() },
                { 13836, AllowSteamerSecourisme() },
                { 13838, DenyAlways() },
                { 13701, DenyAlways() },
                { 13793, DenyAlways() },
                { 13871, DenyAlways() },
                { 12550, DenyAlways() },
                { 13250, DenyAlways() },
                { 13251, DenyAlways() },
                // 94 (Contre) is the Xelor breed self-defense: the breed
                // policy now gates it on a real threat or missing health,
                // so the historic blanket ban no longer applies.
                { 13255, AllowXelorContre() },
                { 13244, RequireTargetApAtLeast(4) },
                { 13256, RequireTargetApAtLeast(4) },
                { 13261, AllowXelorSablier() },
                { 14592, AllowEliotropePortalDamage() },
                { 13020, DenyAlways() },
                { 13773, DenyOuginakSetupLoop() },
                { 13772, AllowOuginakProtectiveFur() },
                { 13748, AllowOuginakPreyMark() },
                { 13781, DenyAlways() },
                { 13788, DenyAlways() },
                { 13432, RequireActiveBombs() },
                { 13431, DenyAlways() },
                { 13437, AllowRoublardMechanicTarget() },
                { 13444, AllowRoublardBombPlacement() },
                { 13435, AllowRoublardBombPlacement() },
                { 13436, AllowRoublardBombPlacement() },
                { 13445, AllowRoublardMechanicTarget() },
                { 13434, AllowRoublardBotte() },
                { 13441, RequireActiveBombs() },
                { 13480, DenyAlways() },
                { 13442, RequireActiveBombsAndRemainingMp() },

                { 13052, AllowCraSelfBuff() },
                { 13058, AllowCraSelfBuff() },
                { 13243, DenyAlways() },
                { 13998, AllowOsamodasSummon() },
                { 14006, AllowOsamodasSummon() },
                { 14007, AllowOsamodasSummon() },
                { 14008, AllowOsamodasSummon() },
                { 14009, AllowOsamodasSummon() },
                { 14010, AllowOsamodasSummon() },
                { 12554, RequireOwnedSummonTarget() },
                { 14026, AllowOsamodasChargeSpell() },
                { 14028, AllowOsamodasChargeSpell() },
                { 25742, AllowEniripsaStimulatingWord() },
                { 13175, AllowEniripsaFrighteningWord() },
                { 13184, AllowEniripsaEnvol() },
                { 13262, DenyAlways() },
                { 13519, AllowSadidaTree() },
                { 13514, AllowSadidaTremblement() },
                { 13525, AllowSadidaSoothingBramble() },
                { 13529, DenyAlways() },
                { 13530, AllowSadidaPuissanceSylvestre() },
                { 14574, AllowEliotropePortalSetup() },
                { 14577, DenyAlways() },
                { 14580, DenyAlways() },
                { 14585, RequireOffensiveFollowUp(35d) },
                { 14616, DenyAlways() },
                { 14591, AllowEliotropeFocus() },
                { 14596, AllowEliotropeEntraide() },
                { 13679, AllowImmediateDamageOrFollowUp() },
                { 13682, DenyUnlessFollowUp() },
                { 13079, RequireBeaconPlacement() },
                { 12865, DenyAlways() },
                { 12876, DenyAlways() },
                { 9448, DenyAlways() },
                { 14617, DenyAlways() },
                { 14621, DenyAlways() },
                { 13532, AllowSadidaNaturalGift() },
                { 13533, AllowSadidaPoisonParalysant() },
                { 12606, DenyAlways() },
                { 12617, DenyAlways() },
                { 12618, DenyAlways() },
                { 12777, DenyAlways() },
                { 13346, DenyAlways() },
                { 13359, DenyAlways() },
                { 13369, DenyAlways() },
                { 13372, DenyAlways() },
                { 13716, DenyAlways() },
                { 13143, DenyAlways() },
                { 13749, AllowOuginakPreyTool(26d) },
                { 13790, RequireTargetState(516) },
                { 13798, DenyAlways() },
                { 13564, AllowSadidaFolle() },
                { 13566, DenyAlways() },
                { 13569, AllowSadidaAirMechanic() },
                { 13578, DenyAlways() },
                { 12942, AllowSramTacticalSpell() },
                { 13282, DenyAlways() },
                { 13285, DenyAlways() },
                { 13287, AllowXelorComplice() },
                { 13289, DenyAlways() },
                { 13295, DenyAlways() },
                { 13296, DenyUnlessFollowUp() },
                { 13386, AllowZobalMask() },
                { 13387, AllowZobalMask() },
                { 13388, AllowZobalMask() },
                { 13404, DenyAlways() },
                { 13397, AllowZobalTeamShield() },
                { 18651, AllowImmediateDamageOrFollowUp() },
                { 12739, AllowSacrieurSacrifice() },
                { 12741, AllowSacrieurPunition() },
                { 12764, DenyAlways() },
                { 13479, DenyAlways() },
                { 13491, AllowRoublardBombPlacement() },
                { 10067, DenyAlways() },
                { 12852, AllowEcaflipPerception() },
                { 13470, DenyAlways() }
            };

            return rules;
        }

        private static SpecialSpellRule AllowOsamodasSummon()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Osamodas
            };
        }

        private static SpecialSpellRule RequireOffensiveFollowUp(double bonus)
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => HasConcreteFollowUp(ctx, candidate),
                Bonus = (ctx, candidate) => HasConcreteFollowUp(ctx, candidate) ? bonus : 0d
            };
        }

        // A vulnerability debuff (+X% damage taken) is only worth a cast when
        // the team is already focusing the target: the spec asks to weaken a
        // target that will take several hits.
        // Flèche Tyrannique procs on push/pull damage: only cast it when a
        // knockback from the same turn can trigger the state.
        // Mise en Garde only pays off when one of the caster's glyphs is
        // already on the board: it boosts then triggers the elemental glyphs.
        // Arcanin spends a Rage stack for Puissance before the strike.
        private static SpecialSpellRule AllowOuginakArcanin()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx?.Fighter != null
                    && ctx.Fighter.HasState(514)
                    && HasConcreteFollowUp(ctx, candidate),
                Bonus = (ctx, candidate) => 40d
            };
        }

        private static SpecialSpellRule AllowZobalMask()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Zobal
                    && candidate != null,
                Bonus = (ctx, candidate) => 20d
            };
        }

        private static SpecialSpellRule AllowZobalTeamShield()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Zobal
                    && ctx.Allies != null
                    && ((ctx.Fighter?.Fight?.TimeLine?.RoundNumber ?? 0) <= 1
                        || ctx.Allies.Any(ally => ally != null
                            && ally.IsAlive()
                            && ally.MaxLifePoints > 0
                            && ally.LifePoints / (double)ally.MaxLifePoints <= 0.50d)),
                Bonus = (ctx, candidate) => 32d
            };
        }

        private static SpecialSpellRule AllowEniripsaStimulatingWord()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Eniripsa
                    && candidate != null
                    && candidate.Target != null
                    && candidate.Target != ctx.Fighter
                    && (EniripsaAdventurerPolicy.IsOwnedLapino(ctx, candidate.Target)
                        || !candidate.Target.IsSummoned())
                    && candidate.Target.IsAlive()
                    && !candidate.Target.HasState(349),
                Bonus = (ctx, candidate) => 60d
            };
        }

        private static SpecialSpellRule AllowEniripsaRegenerationWord()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Eniripsa
                    && candidate?.Target != null
                    && IsFriendlyTarget(ctx, candidate.Target)
                    && !(candidate.Target is SummonedMonster)
                    && MissingHp(candidate.Target) >= 80
                    && LifeRatio(candidate.Target) > 0.3d,
                Bonus = (ctx, candidate) => 12d
            };
        }

        private static SpecialSpellRule AllowEniripsaFrighteningWord()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Eniripsa
                    && candidate?.Target != null
                    && candidate.Target.IsAlive()
                    && IsEnemyTarget(ctx, candidate.Target)
                    && IsNearFighter(ctx, candidate.Target, 1),
                Bonus = (ctx, candidate) => 20d
            };
        }

        private static SpecialSpellRule AllowEnutrofAccelerationTarget()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Enutrof
                    && candidate != null
                    && candidate.Target != null
                    && candidate.Target.IsAlive()
                    && (candidate.Target == ctx.Fighter
                        || (candidate.Target is CharacterFighter
                            && !candidate.Target.IsSummoned()
                            && IsFriendlyTarget(ctx, candidate.Target))),
                Bonus = (ctx, candidate) => candidate != null && candidate.Target == ctx?.Fighter ? 8d : 18d
            };
        }

        private static SpecialSpellRule AllowEniripsaEnvol()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Eniripsa
                    && ctx.Fighter != null
                    && candidate?.Target != null
                    && candidate.Target != ctx.Fighter
                    && IsFriendlyTarget(ctx, candidate.Target)
                    && candidate.Target.IsAlive()
                    && !(candidate.Target is SummonedMonster)
                    && !ctx.Fighter.HasState(76)
                    && (candidate.Target.HasState(349)
                        || IsNearEnemy(ctx, ctx.Fighter, 2)
                        || IsNearEnemy(ctx, candidate.Target, 2)),
                Bonus = (ctx, candidate) => candidate.Target.HasState(349) ? 12d : 6d
            };
        }

        private static SpecialSpellRule AllowEniripsaAgonyWord()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Eniripsa
                    || ctx.DominantElement == AdventurerElement.Earth,
                Bonus = (ctx, candidate) => ctx != null && ctx.DominantElement == AdventurerElement.Earth ? 12d : -8d
            };
        }

        private static SpecialSpellRule AllowEniripsaRegenerationMark()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Eniripsa
                    || HasLowHpFriendly(ctx),
                Bonus = (ctx, candidate) => HasLowHpFriendly(ctx) ? 10d : -20d
            };
        }

        private static SpecialSpellRule AllowEniripsaVivifyingWord()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Eniripsa
                    || (candidate?.Target != null
                        && IsFriendlyTarget(ctx, candidate.Target)
                        && candidate.Target.HasState(349)),
                Bonus = (ctx, candidate) => candidate?.Target != null && candidate.Target.HasState(349) ? 8d : -16d
            };
        }

        private static SpecialSpellRule AllowSadidaTree()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Sadida
                    || (candidate?.CastCell != null
                        && ctx.Fighter != null
                        && ctx.Fighter.CanSummon()
                        && !HasOwnedSadidaSummon(ctx, SadidaSummonIdentity.IsTreeMonsterId)
                        && (ctx.DominantElement == AdventurerElement.Fire
                            || ctx.DominantElement != AdventurerElement.Air
                                && SadidaAdventurerPolicy.ShouldOfferTreeAnchor(
                                    candidate.SpellId,
                                    false,
                                    ctx.Fighter.Spells != null
                                        && ctx.Fighter.Spells.ContainsKey(13519)))
                        && (SadidaTremblementRuntimeAdapter.CountNewlyCoveredEnemies(
                                ctx,
                                candidate.CastCell) > 0
                            || candidate.MechanicPayoffEvaluated
                                && candidate.PlannedFollowUpSpellId == 13564)),
                Bonus = (ctx, candidate) => ctx?.DominantElement == AdventurerElement.Fire
                    ? 24d + 12d * SadidaTremblementRuntimeAdapter.CountNewlyCoveredEnemies(
                        ctx,
                        candidate?.CastCell)
                    : 32d
            };
        }

        private static SpecialSpellRule AllowSadidaPuissanceSylvestre()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Sadida
                    || IsOwnedSadidaTree(ctx, candidate?.Target),
                Bonus = (ctx, candidate) =>
                    IsOwnedSadidaTree(ctx, candidate?.Target)
                        ? 18d
                        : 0d
            };
        }

        private static SpecialSpellRule AllowSadidaFolle()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Sadida
                    || (candidate?.CastCell != null
                        && IsOwnedSadidaTree(ctx, candidate.Target)
                        && ctx.Fighter != null
                        && ctx.Fighter.CanSummon()
                        && !HasOwnedSadidaSummon(ctx, SadidaSummonIdentity.IsFolleMonsterId)
                        && ctx.Enemies != null
                        && ctx.Enemies.Count(enemy => enemy != null && enemy.IsAlive()) >= 2),
                Bonus = (ctx, candidate) => 14d
            };
        }

        private static SpecialSpellRule AllowSadidaTremblement()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) =>
                    SadidaTremblementCandidateAdapter.HasRealDamageProof(
                        ctx,
                        candidate),
                Bonus = (ctx, candidate) =>
                    SadidaTremblementCandidateAdapter.HasRealDamageProof(
                        ctx,
                        candidate)
                        ? System.Math.Max(24d, candidate.EstimatedDamage)
                        : 0d
            };
        }

        private static SpecialSpellRule AllowSadidaSoothingBramble()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Sadida
                    || (candidate?.Target != null
                        && IsFriendlyTarget(ctx, candidate.Target)
                        && MissingHp(candidate.Target) >= 120),
                Bonus = (ctx, candidate) => candidate?.Target != null && IsSadidaInfected(candidate.Target) ? 18d : 8d
            };
        }

        private static SpecialSpellRule AllowSadidaNaturalGift()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Sadida
                    || (IsOwnedSadidaTree(ctx, candidate?.Target)
                        && ctx.Fighter != null
                        && MissingHp(ctx.Fighter) >= System.Math.Max(200, ctx.Fighter.MaxLifePoints / 5)),
                Bonus = (ctx, candidate) => IsOwnedSadidaTree(ctx, candidate?.Target) ? 40d : -40d
            };
        }

        private static SpecialSpellRule AllowSadidaAirMechanic()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) =>
                    SadidaAirMechanicCandidateAdapter.HasRealDamageProof(
                        ctx,
                        candidate)
            };
        }

        private static SpecialSpellRule AllowSacrieurSacrifice()
        {
            return new SpecialSpellRule
            {
                Allow = SacrieurMechanicAdvisor.IsSafeSacrificeCandidate,
                Bonus = (ctx, candidate) => SacrieurMechanicAdvisor.IsSafeSacrificeCandidate(ctx, candidate)
                    ? 180d
                    : 0d
            };
        }

        private static SpecialSpellRule AllowSacrieurPunition()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed == PlayableBreedEnum.Sacrieur,
                Bonus = SacrieurPunitionBonus
            };
        }

        private static double SacrieurPunitionBonus(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null)
                return 0d;

            var lifeRatio = ctx.Fighter.MaxLifePoints > 0
                ? ctx.Fighter.LifePoints / (double)ctx.Fighter.MaxLifePoints
                : 1d;
            var permanentDamages = ctx.Fighter.Stats?.Health?.PermanentDamages ?? 0;
            return SacrieurTacticalRules.ShouldChainPunition(lifeRatio, permanentDamages)
                ? 40d + permanentDamages * 0.35d
                : 0d;
        }

        private static SpecialSpellRule AllowIopBurstSetup()
        {
            return new SpecialSpellRule
            {
                Allow = IopBurstSetupCandidateAdapter.TryEvaluateAndApply
            };
        }

        private static SpecialSpellRule AllowSteamerSecourisme()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Steamer
                    && candidate?.Target != null
                    && IsFriendlyTarget(ctx, candidate.Target)
                    && candidate.Target.MaxLifePoints > 0
                    && candidate.Target.LifePoints / (double)candidate.Target.MaxLifePoints <= 0.50d
                    && ctx.Fighter?.Summons != null
                    && ctx.Fighter.Summons
                        .OfType<SummonedTurret>()
                        .Any(SteamerTurretSnapshot.Snapshot.IsGardienne),
                Bonus = (ctx, candidate) => 70d
            };
        }

        private static SpecialSpellRule AllowSadidaTreeConversion()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Sadida,
                Bonus = (ctx, candidate) => -40d
            };
        }

        private static SpecialSpellRule AllowSadidaPoisonParalysant()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Sadida
                    || (candidate?.Target != null
                        && IsEnemyTarget(ctx, candidate.Target)
                        && !candidate.Target.HasState(263)
                        && candidate.Target.LifePoints > System.Math.Max(120, candidate.EstimatedDamage)),
                Bonus = (ctx, candidate) => 14d
            };
        }

        private static SpecialSpellRule AllowSadidaHarassingBramble()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Sadida
                    || (candidate?.Target != null && IsEnemyTarget(ctx, candidate.Target) && candidate.Target.MP > 0),
                Bonus = (ctx, candidate) => candidate?.Target != null && IsSadidaInfected(candidate.Target) ? 18d : 10d
            };
        }

        private static SpecialSpellRule AllowEliotropePortalSetup()
        {
            return new SpecialSpellRule
            {
                Allow = IsAllowedEliotropePortalSetup,
                Bonus = (ctx, candidate) => 20d
            };
        }

        private static bool IsAllowedEliotropePortalSetup(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null
                || ctx.Breed != PlayableBreedEnum.Eliotrope
                || ctx.Fighter == null
                || ctx.Fighter.Fight == null
                || candidate == null
                || candidate.CastCell == null)
            {
                return false;
            }

            var portalCount = CountTeamActivePortals(ctx);
            // The common planner rewrites the display reason after ranking,
            // but it keeps the module intent separately.  Portal setup must
            // use that preserved intent; otherwise a valid second/third
            // portal is mistaken for a blind generic cast during execution.
            var advisorPlacement = candidate.Reason != null
                && candidate.Reason.StartsWith("advisor:", System.StringComparison.OrdinalIgnoreCase)
                || candidate.IntentPurpose != null
                && candidate.IntentPurpose.StartsWith("advisor:", System.StringComparison.OrdinalIgnoreCase)
                || candidate.IntentSource != null
                && candidate.IntentSource.IndexOf("Eliotrope", System.StringComparison.OrdinalIgnoreCase) >= 0;

            if (IsFreeUnmarkedCell(ctx, candidate.CastCell)
                && !HasTeamPortalOnCell(ctx, candidate.CastCell.Id)
                && portalCount == 0)
            {
                return true;
            }

            if (IsFreeUnmarkedCell(ctx, candidate.CastCell)
                && !HasTeamPortalOnCell(ctx, candidate.CastCell.Id)
                && portalCount > 0)
            {
                return advisorPlacement
                    || HasImmediatePortalDamageAfterSetup(ctx, candidate.CastCell, candidate.ApCost);
            }

            if (portalCount < 2 || !HasTeamPortalOnCell(ctx, candidate.CastCell.Id))
                return false;

            if (advisorPlacement)
                return true;

            var projectedCell = PreviewEliotropePortalSpawnCell(ctx, candidate.CastCell);
            return IsFreeNonPortalCell(ctx, projectedCell)
                && HasImmediatePortalDamageAfterSetup(ctx, projectedCell, candidate.ApCost);
        }

        private static SpecialSpellRule AllowEliotropePortalDamage()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Eliotrope
                    && candidate != null
                    && candidate.CastCell != null
                    && (EliotropePortalController.AllowsDirectFallback(ctx)
                        || (CountTeamActivePortals(ctx) >= 2
                            && HasTeamPortalOnCell(ctx, candidate.CastCell.Id))),
                Bonus = (ctx, candidate) => 18d
            };
        }

        private static SpecialSpellRule AllowEliotropeFocus()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Eliotrope
                    && candidate != null
                    && IsFriendlyTarget(ctx, candidate.Target)
                    && CountTeamActivePortals(ctx) >= 2
                    && HasConcreteFollowUp(ctx, candidate),
                Bonus = (ctx, candidate) => 8d
            };
        }

        private static SpecialSpellRule AllowEliotropeEntraide()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Eliotrope
                    && candidate != null
                    && CountTeamActivePortals(ctx) > 0
                    && HasConcreteFollowUp(ctx, candidate),
                Bonus = (ctx, candidate) => 6d
            };
        }

        private static SpecialSpellRule AllowEcaflipBondDuFelin()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Ecaflip
                    || (ctx.Fighter != null
                        && candidate?.Target == ctx.Fighter
                        && !TargetHasBuffFromSpell(candidate)),
                Bonus = (ctx, candidate) => IsNearEnemy(ctx, ctx?.Fighter, 6) ? 8d : -20d
            };
        }

        private static SpecialSpellRule AllowEcaflipPerception()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Ecaflip
                    || EcaflipTacticalRules.CanUsePerception(ctx, candidate?.Target),
                Bonus = (ctx, candidate) => EcaflipTacticalRules.CanUsePerception(ctx, candidate?.Target)
                    ? (candidate.Target.MaxLifePoints - candidate.Target.LifePoints >= 200 ? 18d : 6d)
                    : -100d
            };
        }

        private static SpecialSpellRule AllowEcaflipOdorat()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Ecaflip
                    || (ctx.Fighter != null
                        && ctx.Fighter.AP >= 8
                        && (IsNearEnemy(ctx, ctx.Fighter, 5) || HasConcreteFollowUp(ctx, candidate))),
                Bonus = (ctx, candidate) => HasConcreteFollowUp(ctx, candidate) ? 8d : -18d
            };
        }

        private static SpecialSpellRule AllowEcaflipToutOuRien()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Ecaflip
                    || (candidate?.Target != null
                        && IsEnemyTarget(ctx, candidate.Target)
                        && !HasCriticalFriendly(ctx)
                        && CountEnemiesNear(ctx, candidate.Target, 2) >= CountFriendliesNear(ctx, candidate.Target, 2)),
                Bonus = (ctx, candidate) => CountEnemiesNear(ctx, candidate?.Target, 2) >= 2 ? 14d : -8d
            };
        }

        private static SpecialSpellRule AllowEcaflipBonnePioche()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Ecaflip
                    || HasCastableColorCardFollowUp(ctx, candidate),
                Bonus = (ctx, candidate) => !HasCastableColorCardFollowUp(ctx, candidate)
                    ? -30d
                    : EcaflipBonnePiocheHandBonus(EcaflipCardHand.Count(ctx?.Fighter))
            };
        }

        internal static double EcaflipBonnePiocheHandBonus(int cardsInHand)
        {
            if (cardsInHand <= 0)
                return 34d;

            return cardsInHand == 1 ? 18d : 6d;
        }

        private static bool HasCastableColorCardFollowUp(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate == null)
                return false;

            var remainingAp = System.Math.Max(0, ctx.Fighter.AP - candidate.ApCost);
            if (remainingAp <= 0)
                return false;

            var actions = new AdventurerActions(ctx);
            return actions.GetKnownSpellFacts().Any(facts =>
                facts != null
                && EcaflipColorCardSpells.Contains(facts.SpellId)
                && facts.Semantic != null
                && facts.Semantic.TotalAverageDamage > 0
                && facts.Semantic.ApCost <= remainingAp
                && (ctx.Enemies ?? Enumerable.Empty<FightActor>()).Any(enemy =>
                    enemy != null
                    && enemy.IsAlive()
                    && actions.FindCastPlan(facts.SpellId, enemy) != null));
        }

        private static SpecialSpellRule DenyOuginakSetupLoop()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) =>
                    ctx == null
                    || ctx.Breed != PlayableBreedEnum.Ouginak
                    || !BlocksOuginakPressure(ctx, candidate)
            };
        }

        private static SpecialSpellRule AllowOuginakProtectiveFur()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Ouginak
                    || IsThreatenedOuginakProtectionTarget(ctx, candidate),
                Bonus = (ctx, candidate) => IsThreatenedOuginakProtectionTarget(ctx, candidate) ? 12d : 0d
            };
        }

        // Bouclier Temporel (13297) is the Contre variant: the ally only gets
        // the shield when a real contact threat is already in range.
        private static SpecialSpellRule AllowXelorContre()
        {
            return new SpecialSpellRule
            {
                // The Xelor policy owns the timing veto (threat or missing
                // health); the registry only keeps the rule explicit here so
                // no other breed can ever cast it.
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed == PlayableBreedEnum.Xelor
                    || candidate == null
                    || candidate.Target == ctx.Fighter
                    || candidate.SpellId != 94
            };
        }

        private static bool IsThreatenedOuginakProtectionTarget(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate?.Target == null)
                return false;

            if (!IsFriendlyToFighter(ctx.Fighter, candidate.Target))
                return false;

            if (candidate.Target.LifePoints >= candidate.Target.MaxLifePoints)
                return false;

            var lifeRatio = candidate.Target.MaxLifePoints <= 0
                ? 1d
                : candidate.Target.LifePoints / (double)candidate.Target.MaxLifePoints;

            return lifeRatio <= 0.45d;
        }

        // The Proie mark is owned by the Ouginak controller, which proves the
        // healing payoff and the follow-up route before proposing it. The
        // registry only keeps the breed lock; the policy vetoes any mark that
        // does not carry the controller intent source.
        private static SpecialSpellRule AllowOuginakPreyMark()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed == PlayableBreedEnum.Ouginak
            };
        }

        // Acharnement amplifies the damage the Prey receives. It is a pure
        // follow-up tool: without the prey state the 115% vulnerability has no
        // anchor, so the cast stays denied.
        private static SpecialSpellRule AllowOuginakPreyTool(double bonus)
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed != PlayableBreedEnum.Ouginak
                    || candidate?.IntentSource != null
                        && candidate.IntentSource.IndexOf(
                            "Ouginak:controller",
                            System.StringComparison.OrdinalIgnoreCase) >= 0
                    || candidate?.Target != null && candidate.Target.HasState(516),
                Bonus = (ctx, candidate) => ctx?.Breed == PlayableBreedEnum.Ouginak
                    && candidate?.Target != null
                    && candidate.Target.HasState(516)
                        ? bonus
                        : 0d
            };
        }

        private static SpecialSpellRule RequireOffensiveFollowUpWithoutRedundantBuff(double bonus)
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => !TargetHasBuffFromSpell(candidate)
                    && CountRunesOnTarget(ctx, candidate) == 0
                    && HasConcreteFollowUp(ctx, candidate),
                Bonus = (ctx, candidate) => HasConcreteFollowUp(ctx, candidate) ? bonus : 0d
            };
        }

        private static SpecialSpellRule BonusWhenStrongOrLethal(double bonus)
        {
            return new SpecialSpellRule
            {
                Bonus = (ctx, candidate) =>
                    candidate.Priority == AdventurerCandidatePriority.Kill || candidate.EstimatedDamage >= 70 ? bonus : 0d
            };
        }

        private static SpecialSpellRule RequireRuneOrStrongDamage()
        {
            return new SpecialSpellRule
            {
                Allow = HuppermageRuneAdvisor.ShouldUseDrain,
                Bonus = (ctx, candidate) =>
                {
                    if (!TargetHasAnyRune(ctx, candidate))
                        return 0d;

                    var runeCount = CountRunesOnTarget(ctx, candidate);
                    return HuppermageRuneProfile.EstimateDrainStrategicValue(
                        candidate.EstimatedDamage,
                        runeCount);
                }
            };
        }

        private static bool BlocksOuginakPressure(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx?.Fighter == null || candidate == null)
                return false;

            if (candidate.Target != null && candidate.Target != ctx.Fighter)
                return false;

            var enemies = ctx.Enemies?
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .ToList();
            if (enemies == null || enemies.Count == 0)
                return false;

            var nearest = enemies
                .Min(enemy => (int)ctx.Fighter.Position.Point.ManhattanDistanceTo(enemy.Position.Point));

            return nearest <= 2 || AdventurerPlanner.NeedsEnemyEngagement(ctx);
        }

        private static SpecialSpellRule RequireMeaningfulDetonation()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) =>
                {
                    if (ctx?.Fighter == null || candidate?.CastCell == null)
                        return false;

                    var bomb = ctx.Fighter.Bombs.FirstOrDefault(entry => entry != null
                        && entry.IsAlive()
                        && entry.Cell != null
                        && entry.Cell.Id == candidate.CastCell.Id);
                    if (bomb == null)
                        return false;

                    var target = ctx.Enemies?
                        .Where(entry => entry != null && entry.IsAlive())
                        .OrderBy(entry => bomb.Position.Point.ManhattanDistanceTo(entry.Position.Point))
                        .FirstOrDefault();
                    if (target == null)
                        return false;

                    return RoublardBombNetworkSnapshot.Snapshot.Create(ctx, target).IsDetonationReady;
                },
                Bonus = (ctx, candidate) => 6d
            };
        }

        private static SpecialSpellRule RequireBeaconPlacement()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx?.Fighter?.Fight != null
                    && candidate?.CastCell != null
                    && IsFreeUnmarkedCell(ctx, candidate.CastCell)
                    && !HasOwnedBeacon(ctx)
            };
        }

        private static SpecialSpellRule RequireTrapPlacement()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx?.Fighter?.Fight != null
                    && candidate?.CastCell != null
                    && ctx.Fighter.Cell != null
                    && candidate.CastCell.Id != ctx.Fighter.Cell.Id
                    && !HasOwnedTrap(ctx)
                    && IsFreeUnmarkedCell(ctx, candidate.CastCell)
            };
        }

        private static SpecialSpellRule RequireOwnedSummonTarget()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx?.Fighter != null
                    && candidate?.Target != null
                    && candidate.Target.IsAlive()
                    && candidate.Target != ctx.Fighter
                    && candidate.Target.Summoner == ctx.Fighter
            };
        }

        private static SpecialSpellRule AllowFecaControl()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => IsFecaEnemyControl(ctx, candidate),
                Bonus = (ctx, candidate) => IsFecaEnemyControl(ctx, candidate) ? 24d : 0d
            };
        }

        private static SpecialSpellRule AllowFecaTeleglyph()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => IsFecaWithOwnedGlyph(ctx),
                Bonus = (ctx, candidate) => IsFecaWithOwnedGlyph(ctx) ? 12d : 0d
            };
        }

        private static SpecialSpellRule AllowOsamodasChargeSpell()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Breed == PlayableBreedEnum.Osamodas,
                Bonus = (ctx, candidate) => OsamodasAdventurerPolicy.CanUseChargeSpell(ctx, candidate)
                    ? 40d
                    : 0d
            };
        }

        private static SpecialSpellRule RequireOwnedSummon()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx?.Fighter != null
                    && ctx.Fighter.Summons.Any(summon => summon != null && summon.IsAlive())
            };
        }

        private static bool IsOwnedOsamodasSummonTarget(AdventurerContext ctx, FightActor target)
        {
            if (ctx?.Fighter == null
                || target == null
                || target == ctx.Fighter
                || target.Summoner == null)
            {
                return false;
            }

            return target.Summoner == ctx.Fighter
                || ctx.Fighter.Summoner != null && target.Summoner == ctx.Fighter.Summoner
                || target.Summoner.Summoner != null && target.Summoner.Summoner == ctx.Fighter;
        }

        private static bool IsFecaEnemyControl(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return ctx?.Breed == PlayableBreedEnum.Feca
                && candidate?.Target != null
                && IsEnemyTarget(ctx, candidate.Target);
        }

        private static bool IsFecaWithOwnedGlyph(AdventurerContext ctx)
        {
            return ctx?.Breed == PlayableBreedEnum.Feca
                && ctx.Fighter?.Fight != null
                && ctx.Fighter.Fight.GetTriggers()
                    .OfType<Glyph>()
                    .Any(entry => entry.Caster == ctx.Fighter);
        }

        private static SpecialSpellRule RequireTargetState(int stateId)
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => candidate?.Target != null
                    && candidate.Target.HasState(stateId)
            };
        }

        private static SpecialSpellRule RequireSummonCell()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx?.Fighter != null
                    && candidate?.CastCell != null
                    && ctx.Fighter.CanSummon()
                    && ctx.Fighter.Fight != null
                    && ctx.Fighter.Fight.IsCellFree(candidate.CastCell)
            };
        }

        private static bool HasOwnedBeacon(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Fight != null
                && ctx.Fighter.Fight.GetTriggers()
                    .Any(entry => entry.Caster == ctx.Fighter
                        && entry.CastedSpell != null
                        && entry.CastedSpell.Id == 9312);
        }

        private static bool HasOwnedTrap(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Fight != null
                && ctx.Fighter.Fight.GetTriggers()
                    .OfType<Trap>()
                    .Any(entry => entry.Caster == ctx.Fighter);
        }

        private static int CountTeamActivePortals(AdventurerContext ctx)
        {
            return ctx?.Fighter?.Fight == null
                ? 0
                : ctx.Fighter.Fight.GetTriggers()
                    .OfType<Portal>()
                    .Count(entry => entry.Caster != null
                        && entry.Caster.Team == ctx.Fighter.Team
                        && entry.IsActive
                        && entry.CenterCell != null);
        }

        private static bool HasTeamPortalOnCell(AdventurerContext ctx, short cellId)
        {
            return ctx?.Fighter?.Fight != null
                && ctx.Fighter.Fight.GetTriggers()
                    .OfType<Portal>()
                    .Any(entry => entry.Caster != null
                        && entry.Caster.Team == ctx.Fighter.Team
                        && entry.IsActive
                        && entry.CenterCell != null
                        && entry.CenterCell.Id == cellId);
        }

        private static Cell PreviewEliotropePortalSpawnCell(AdventurerContext ctx, Cell entryCell)
        {
            if (ctx?.Fighter?.Fight?.PortalsManager == null || entryCell == null)
                return null;

            var portalCells = ctx.Fighter.Fight.GetTriggers()
                .OfType<Portal>()
                .Where(entry => entry.Caster != null
                    && entry.Caster.Team == ctx.Fighter.Team
                    && entry.IsActive
                    && entry.CenterCell != null
                    && ctx.Fighter.Fight.GetOneFighter(entry.CenterCell) == null)
                .OrderBy(entry => entry.Id)
                .Select(entry => entry.CenterCell)
                .ToList();

            var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                ctx.Fighter,
                ctx.Fighter.Cell,
                entryCell,
                entryCell,
                portalCells);
            return projection.IsCastedInPortal ? projection.TargetedCell : null;
        }

        private static bool IsFreeNonPortalCell(AdventurerContext ctx, Cell cell)
        {
            return ctx?.Fighter?.Fight != null
                && cell != null
                && cell.Walkable
                && !cell.NonWalkableDuringFight
                && ctx.Fighter.Fight.IsCellFree(cell)
                && !ctx.Fighter.Fight.GetTriggers()
                    .OfType<Portal>()
                    .Any(entry => entry.CenterCell != null && entry.CenterCell.Id == cell.Id);
        }

        private static bool HasImmediatePortalDamageAfterSetup(AdventurerContext ctx, Cell newPortalCell, int setupApCost)
        {
            if (ctx?.Fighter?.Fight?.PortalsManager == null
                || ctx.Fighter.Cell == null
                || newPortalCell == null
                || ctx.Enemies == null)
            {
                return false;
            }

            var remainingAp = System.Math.Max(0, ctx.Fighter.AP - setupApCost);
            if (remainingAp <= 0)
                return false;

            var portalCells = ctx.Fighter.Fight.GetTriggers()
                .OfType<Portal>()
                .Where(portal => portal.Caster != null
                    && portal.Caster.Team == ctx.Fighter.Team
                    && portal.IsActive
                    && portal.CenterCell != null)
                .OrderBy(portal => portal.Id)
                .Select(portal => portal.CenterCell)
                .Concat(new[] { newPortalCell })
                .GroupBy(cell => cell.Id)
                .Select(group => group.First())
                .ToList();

            if (portalCells.Count < 2)
                return false;

            var actions = new AdventurerActions(ctx);
            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts?.Semantic == null
                    || facts.Semantic.ApCost > remainingAp
                    || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic))
                {
                    continue;
                }

                foreach (var entry in portalCells)
                {
                    if (!actions.CanCastOnCellFromCurrentCell(facts.SpellId, entry))
                        continue;

                    var projection = ctx.Fighter.Fight.PortalsManager.PreviewPortalProjection(
                        ctx.Fighter,
                        ctx.Fighter.Cell,
                        entry,
                        entry,
                        portalCells);
                    if (!projection.IsCastedInPortal || projection.TargetedCell == null)
                        continue;

                    if (ctx.Enemies.Any(enemy => enemy != null
                        && enemy.IsAlive()
                        && enemy.Cell != null
                        && actions.WouldDamageHitTarget(facts.SpellId, enemy, projection.TargetedCell)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsFreeUnmarkedCell(AdventurerContext ctx, Cell cell)
        {
            return ctx?.Fighter?.Fight != null
                && cell != null
                && ctx.Fighter.Fight.IsCellFree(cell)
                && !ctx.Fighter.Fight.GetTriggers()
                    .Any(entry => entry.CenterCell != null && entry.CenterCell.Id == cell.Id);
        }

        private static SpecialSpellRule RequireOwnedBombTarget()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Fighter != null
                    && candidate != null
                    && candidate.CastCell != null
                    && ctx.Fighter.Bombs.Any(bomb => bomb != null
                        && bomb.IsAlive()
                        && bomb.Cell != null
                        && bomb.Cell.Id == candidate.CastCell.Id),
                Bonus = (ctx, candidate) => 6d
            };
        }

        private static SpecialSpellRule RequireDamagedTarget()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => candidate != null
                    && candidate.Target != null
                    && candidate.Target.LifePoints < candidate.Target.MaxLifePoints
            };
        }

        private static SpecialSpellRule RequireHealTargetMissingHp()
        {
            return RequireDamagedTarget();
        }

        private static SpecialSpellRule RequireDamagedAllyTarget()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Fighter != null
                    && candidate != null
                    && candidate.Target != null
                    && candidate.Target.LifePoints < candidate.Target.MaxLifePoints
                    && IsFriendlyToFighter(ctx.Fighter, candidate.Target)
            };
        }

        private static bool IsFriendlyToFighter(FightActor fighter, FightActor target)
        {
            if (fighter == null || target == null)
                return false;

            if (fighter.Id == target.Id)
                return true;

            if (target.Summoner == fighter || fighter.Summoner == target)
                return true;

            if (fighter.Summoner != null && fighter.Summoner == target.Summoner)
                return true;

            return !fighter.IsEnnemyWith(target);
        }

        private static bool TargetHasBuffFromSpell(AdventurerCandidate candidate)
        {
            return candidate?.Target != null
                && candidate.Target.GetBuffs(entry => entry.Spell != null && entry.Spell.Id == candidate.SpellId).Any();
        }

        private static SpecialSpellRule RequireActiveBombs()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Fighter != null
                    && ctx.Fighter.Bombs.Any(bomb => bomb != null && bomb.IsAlive())
            };
        }

        private static SpecialSpellRule RequireActiveBombsAndRemainingMp()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Fighter != null
                    && ctx.Fighter.MP > 0
                    && ctx.Fighter.Bombs.Any(bomb => bomb != null && bomb.IsAlive())
            };
        }

        private static SpecialSpellRule AllowRoublardBotte()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Roublard
                    && ctx.Fighter != null
                    && (candidate?.Target != null
                        && (candidate.Target.Team != ctx.Fighter.Team
                            || candidate.Target is SummonedBomb && candidate.Target.Summoner == ctx.Fighter)
                        || HasRoublardWallControl(ctx, candidate, 13434))
            };
        }

        private static SpecialSpellRule AllowRoublardMechanicTarget()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Roublard
                    && ctx.Fighter != null
                    && (candidate?.Target != null || HasRoublardWallControl(ctx, candidate, 13437))
            };
        }

        private static bool HasRoublardWallControl(AdventurerContext ctx, AdventurerCandidate candidate, int spellId)
        {
            return candidate?.SpellId == spellId
                && candidate.CastCell != null
                && RoublardWallControlGeometry.FindEnemyEntry(
                    ctx,
                    spellId,
                    candidate.CastCell,
                    RoublardBombNetworkSnapshot.Snapshot.Create(ctx, null)) != null;
        }

        private static SpecialSpellRule RequireReadyBombNetwork()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) =>
                {
                    if (ctx?.Fighter == null)
                        return false;

                    var target = candidate?.Target ?? ctx.Enemies?.FirstOrDefault(entry => entry != null && entry.IsAlive());
                    return target != null
                        && ctx.Fighter.Bombs.Any(bomb => bomb != null && bomb.IsAlive())
                        && RoublardBombNetworkSnapshot.Snapshot.Create(ctx, target).IsDetonationReady;
                },
                Bonus = (ctx, candidate) => 4d
            };
        }

        private static SpecialSpellRule RequireRunePayoff(int minimumRunes)
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => CountRunesOnTarget(ctx, candidate) >= minimumRunes
            };
        }

        private static SpecialSpellRule DenyAlways()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => false
            };
        }

        private static SpecialSpellRule AllowCraSelfBuff()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Cra
                    && candidate != null
                    && !candidate.IsDamage
                    && (candidate.Target == null || candidate.Target == ctx.Fighter)
            };
        }

        private static SpecialSpellRule AllowSramTacticalSpell()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx?.Breed == PlayableBreedEnum.Sram
            };
        }

        private static SpecialSpellRule AllowRoublardBombPlacement()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && candidate != null
                    && ctx.Breed == PlayableBreedEnum.Roublard
                    && candidate.CastCell != null
                    && IsRoublardBombAllowedForCurrentNetwork(ctx, candidate.SpellId)
            };
        }

        private static bool IsRoublardBombAllowedForCurrentNetwork(AdventurerContext ctx, int spellId)
        {
            var preferredSpell = GetRoublardPreferredBombSpell(ctx != null ? ctx.DominantElement : AdventurerElement.Unknown);
            if (spellId == preferredSpell)
                return true;

            var monsterId = GetRoublardBombMonsterId(spellId);
            return monsterId.HasValue
                && ctx?.Fighter?.Bombs != null
                && ctx.Fighter.Bombs.Any(bomb => bomb != null
                    && bomb.IsAlive()
                    && bomb.MonsterBombTemplate != null
                    && bomb.MonsterBombTemplate.Template != null
                    && bomb.MonsterBombTemplate.Template.Id == monsterId.Value);
        }

        private static int GetRoublardPreferredBombSpell(AdventurerElement element)
        {
            switch (element)
            {
                case AdventurerElement.Air:
                    return 13435;
                case AdventurerElement.Water:
                    return 13436;
                case AdventurerElement.Earth:
                    return 13491;
                case AdventurerElement.Fire:
                default:
                    return 13444;
            }
        }

        private static int? GetRoublardBombMonsterId(int spellId)
        {
            switch (spellId)
            {
                case 13444:
                    return (int)MonsterIdEnum.EXPLOBOMBE;
                case 13435:
                    return (int)MonsterIdEnum.TORNABOMBE;
                case 13436:
                    return (int)MonsterIdEnum.BOMBE_A_EAU;
                case 13491:
                    return (int)MonsterIdEnum.SISMOBOMBE;
                default:
                    return null;
            }
        }

        private static SpecialSpellRule RequireTargetApAtLeast(int minimumAp)
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => candidate != null
                    && candidate.Target != null
                    && candidate.Target.AP >= minimumAp
            };
        }

        private static SpecialSpellRule AllowIopJumpEngage()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && candidate != null
                    && ctx.Breed == PlayableBreedEnum.Iop
                    && candidate.Target != null
                    && candidate.Target.IsAlive()
                    && !IopHasReachableDirectDamage(ctx)
                    && (AdventurerPlanner.NeedsEnemyEngagement(ctx)
                        || !new AdventurerActions(ctx).HasCurrentCellDirectDamage()),
                Bonus = (ctx, candidate) => IopHasReachableDirectDamage(ctx)
                    ? -80d
                    : AdventurerPlanner.NeedsEnemyEngagement(ctx) ? 36d : 10d
            };
        }

        private static bool IopHasReachableDirectDamage(AdventurerContext ctx)
        {
            if (ctx?.Fighter == null || ctx.Fighter.AP <= 0 || ctx.Enemies == null)
                return false;

            var actions = new AdventurerActions(ctx);
            var enemies = ctx.Enemies
                .Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null)
                .ToList();
            if (enemies.Count == 0)
                return false;

            foreach (var facts in actions.GetKnownSpellFacts())
            {
                if (facts == null
                    || facts.SpellId == 142
                    || facts.Semantic == null
                    || !AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic)
                    || facts.Semantic.ApCost > ctx.Fighter.AP)
                {
                    continue;
                }

                foreach (var enemy in enemies)
                {
                    var plan = actions.FindCastPlan(facts.SpellId, enemy);
                    if (plan != null && !actions.WouldHitAlly(facts.SpellId, plan.CastCell))
                        return true;
                }
            }

            return false;
        }

        private static SpecialSpellRule DenyUnlessFollowUp()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => HasConcreteFollowUp(ctx, candidate)
            };
        }

        private static SpecialSpellRule AllowXelorComplice()
        {
            return new SpecialSpellRule
            {
                Allow = XelorTelefragTacticalRules.IsVerifiedCompliceSequence
            };
        }

        private static SpecialSpellRule AllowXelorAdvisorTeleportation()
        {
            return new SpecialSpellRule
            {
                Allow = XelorTelefragTacticalRules.IsVerifiedAnchorTeleport
            };
        }

        private static SpecialSpellRule AllowXelorRollbackSetup()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Xelor
                    && candidate != null
                    && (candidate.MechanicPayoffEvaluated
                        || XelorTelefragTacticalRules.IsVerifiedRollbackSetup(ctx, candidate))
            };
        }

        private static SpecialSpellRule AllowXelorSablier()
        {
            return new SpecialSpellRule
            {
                // Spell 100 is Sablier de Xelor in the live spell data.  It
                // was inherited from the old companion deny list, which made
                // a Fire Xelor reject its only direct Fire hit and finish a
                // turn with all PA.  Keep it scoped to a real damage
                // candidate so the id cannot become a generic utility cast.
                Allow = (ctx, candidate) => ctx != null
                    && ctx.Breed == PlayableBreedEnum.Xelor
                    && candidate != null
                    && candidate.IsDamage
                    && candidate.EstimatedDamage > 0d,
                Bonus = (ctx, candidate) => 8d
            };
        }

        private static SpecialSpellRule DenyWhenImmediateDamageAvailable()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => ctx == null
                    || ctx.Fighter == null
                    || !new AdventurerActions(ctx).HasCurrentCellDirectDamage()
            };
        }

        private static SpecialSpellRule AllowImmediateDamageOrFollowUp()
        {
            return new SpecialSpellRule
            {
                Allow = (ctx, candidate) => IsImmediateDamage(candidate) || HasConcreteFollowUp(ctx, candidate),
                Bonus = (ctx, candidate) => IsImmediateDamage(candidate) ? 4d : 0d
            };
        }

        private static bool IsImmediateDamage(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.IsDamage
                && candidate.EstimatedDamage > 0
                && candidate.Target != null
                && candidate.Target.IsAlive();
        }

        private static bool IsFriendlyTarget(AdventurerContext ctx, FightActor target)
        {
            if (ctx?.Fighter == null || target == null)
                return false;

            return IsFriendlyToFighter(ctx.Fighter, target);
        }

        private static bool IsEnemyTarget(AdventurerContext ctx, FightActor target)
        {
            return target != null
                && (ctx?.Enemies ?? Enumerable.Empty<FightActor>()).Any(enemy => enemy == target);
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

            if (ctx?.Fighter?.Cell != null
                && enemy.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point) <= distance)
            {
                return true;
            }

            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && ally.Cell != null
                    && enemy.Position.Point.ManhattanDistanceTo(ally.Position.Point) <= distance);
        }

        private static bool IsNearFighter(AdventurerContext ctx, FightActor actor, int distance)
        {
            return ctx?.Fighter?.Cell != null
                && actor?.Cell != null
                && actor.Position.Point.ManhattanDistanceTo(ctx.Fighter.Position.Point) <= distance;
        }

        private static bool IsSadidaInfected(FightActor actor)
        {
            return actor != null && (actor.HasState(259) || actor.HasState(263));
        }

        private static bool HasOwnedSadidaSummon(AdventurerContext ctx, System.Func<int, bool> matchesMonsterId)
        {
            return ctx?.Fighter?.Summons != null
                && ctx.Fighter.Summons
                    .OfType<SummonedMonster>()
                    .Any(summon => summon != null
                        && summon.IsAlive()
                        && summon.Summoner == ctx.Fighter
                        && summon.Monster != null
                        && matchesMonsterId(summon.Monster.MonsterId));
        }

        private static bool IsOwnedSadidaTree(AdventurerContext ctx, FightActor actor)
        {
            var summon = actor as SummonedMonster;
            return summon != null
                && ctx?.Fighter != null
                && summon.IsAlive()
                && summon.Summoner == ctx.Fighter
                && SadidaSummonIdentity.IsTree(summon);
        }

        private static bool HasLowHpFriendly(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && ally.MaxLifePoints > 0
                    && ally.LifePoints / (double)ally.MaxLifePoints <= 0.4d);
        }

        private static bool HasCriticalFriendly(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Any(ally => ally != null
                    && ally.IsAlive()
                    && ally.MaxLifePoints > 0
                    && ally.LifePoints / (double)ally.MaxLifePoints <= 0.3d);
        }

        private static int CountSafeAllies(AdventurerContext ctx)
        {
            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Count(ally => ally != null && ally.IsAlive() && LifeRatio(ally) > 0.45d);
        }

        private static int CountActiveEnemies(AdventurerContext ctx)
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

        private static int CountFriendliesNear(AdventurerContext ctx, FightActor actor, int distance)
        {
            if (actor?.Cell == null)
                return 0;

            return (ctx?.Allies ?? Enumerable.Empty<FightActor>())
                .Count(ally => ally != null
                    && ally.IsAlive()
                    && ally.Cell != null
                    && actor.Position.Point.ManhattanDistanceTo(ally.Position.Point) <= distance);
        }

        private static int MissingHp(FightActor actor)
        {
            return actor == null ? 0 : System.Math.Max(0, actor.MaxLifePoints - actor.LifePoints);
        }

        private static double LifeRatio(FightActor actor)
        {
            return actor == null || actor.MaxLifePoints <= 0
                ? 1d
                : System.Math.Max(0d, System.Math.Min(1d, actor.LifePoints / (double)actor.MaxLifePoints));
        }

        private static int CountRunesOnTarget(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (candidate?.Target == null)
                return 0;

            return HuppermageRuneStates.Count(stateId => candidate.Target.HasState(stateId));
        }

        private static bool TargetHasAnyRune(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            return CountRunesOnTarget(ctx, candidate) > 0;
        }

        private static bool HasConcreteFollowUp(AdventurerContext ctx, AdventurerCandidate candidate)
        {
            if (ctx == null || ctx.Fighter == null || candidate == null)
                return candidate != null && candidate.EstimatedDamage > 0;

            var remainingAp = System.Math.Max(0, ctx.Fighter.AP - candidate.ApCost);
            var actions = new AdventurerActions(ctx);
            return actions.GetKnownSpellFacts().Any(facts =>
                facts != null
                && facts.SpellId != candidate.SpellId
                && facts.Semantic != null
                && facts.Semantic.TotalAverageDamage > 0
                && facts.Semantic.ApCost <= remainingAp
                && AdventurerActions.IsDirectOffensiveSpell(facts.SpellId, facts.Semantic)
                && (ctx.Enemies ?? Enumerable.Empty<FightActor>()).Any(enemy =>
                    enemy != null
                    && enemy.IsAlive()
                    && actions.FindCastPlan(facts.SpellId, enemy) != null));
        }
    }
}
