using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Actions;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Maps.Cells.Shapes;
using Stump.Server.WorldServer.Game.Maps.Cells.Shapes.Set;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Casts;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using TreeSharp;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public enum AdventurerActionExecutionResult
    {
        None,
        Executed,
        PolicyRejected,
        RuntimeRejected
    }

    public class AdventurerActions
    {
        [ThreadStatic]
        private static int s_currentCellDamageDepth;

        private readonly HashSet<string> m_eliotropeDirectDamageTraceKeys = new HashSet<string>();
        private readonly HashSet<string> m_sramInvisibilityTraceKeys = new HashSet<string>();
        private readonly HashSet<string> m_unsafeFullMoveTraceKeys = new HashSet<string>();
        private readonly HashSet<string> m_rejectedMoveTraceKeys = new HashSet<string>();
        private readonly HashSet<string> m_rejectedCastTraceKeys = new HashSet<string>();

        private static readonly HashSet<int> s_nonDirectAutoDamageSpells = new HashSet<int>
        {
            13250, // Paradoxe Temporel, conditional Xelor utility that can spend AP without payoff
            12606, // Baume Protecteur, runtime self-damage/no observable shield in bench traces
            12609, // Déplumage, summon-family sacrifice payload, not generic enemy damage
            12617, // Relais, conditional trigger that can spend AP with no visible payoff
            18535, // Tandem Animal, summon-charge support without direct enemy damage
            12554, // Piqûre Motivante
            12564, // Rappel, owned-summon sacrifice/refund only
            13521, // Ronce Insolente
            13514, // Tremblement, conditional self-centered Sadida trigger; no-effect without exact runtime setup
            13530, // Sadida setup utility
            13445, // Remission, bomb/trigger protection utility without direct enemy payoff
            13432, // Detonateur, must be accepted by the Roublard bomb advisor only
            5835, // Huppermage elemental combination payoff, requires rune tracking
            5837, // Rune Water
            5836, // Drain Elementaire, only useful with the right elemental state
            5846, // Huppermage utility
            6190, // Rune Air
            6191, // Rune Earth
            6192, // Rune Earth
            6422, // Huppermage elemental combination payoff, requires rune tracking
            9794, // Piege Perfide
            9312, // Balise Tactique
            9330, // Coup du Sort
            14393, // Sadida setup utility
            13296, // Desynchronisation
            10020, // Explobombe Latente, delayed bomb setup
            10023, // Tornabombe Latente, delayed bomb setup
            10027, // Bombe a Eau Latente, delayed bomb setup
            10028, // Explobombe Collante, sticky bomb setup
            10035, // Sismobombe Latente, delayed bomb setup
            10067, // Avalanche Roublarde, triggered bomb payload
            10072, // Explobombe Collante triggered payload
            13287, // Complice, Xelor setup utility
            13289, // Distorsion Temporelle, conditional self-centered Xelor trigger; no-effect without exact runtime setup
            67,   // Peur, swap utility with strict range
            6226, // Propagation, requires runes on targets
            6227, // Polarite, requires Huppermage rune state on target
            9315, // Fleche Tyrannique, beacon payoff not modeled
            18535, // Tandem Animal, requires an owned summon payoff
            9691, // Museliere, prey/setup-dependent utility in advisor traces
            9685, // Calcaneus, conditional Ouginak movement trigger that can no-effect after pressure
            9703, // Acharnement, prey setup/control without direct damage in runtime traces
            12619, // Remplacement, owned summon replacement only
            8307, // Rage Ouginak, self-form setup without direct enemy payoff
            8335, // Aboiement, self/allied setup without direct enemy payoff
            9701, // Rogne, self setup that can loop before prey damage
            5397, // Brimade, line push damage can no-effect in cornered harness lanes
            9530, // Tetanie, damage classification but no-effect in Feca split harness
            9520, // Attraction Naturelle, pull/damage target masks can no-effect in split lanes
            9693, // Chasse, prey/setup payload can no-effect through blocked-lane casts
            9687, // Aboi, prey-state wrapper can no-effect on unmarked targets
            9684, // Machoire, Ouginak wrapper can no-effect when runtime subspell conditions are absent
            9855, // Transition, heal on full HP is no-effect
            9863, // Surtension, heal on full HP is no-effect
            3217, // Armure de Sel, defensive utility without enemy payoff
            3219, // Steamer turret utility, runtime no-effect in open range
            6413, // Contribution, rune-transfer utility without modeled payoff
            9475, // Clef de bras, control/heal utility without observed payoff
            9410, // Mot Sacrificiel, self defensive buff through enemy target, not direct damage
            9523, // Bourrasque, Air push/zone target mask can no-effect in Feca harness lanes
            9535, // Tension, Water push/zone target mask can no-effect in Feca harness lanes
            9866, // Steamer utility, runtime no-effect without payoff
            9876, // Sonar, push utility can damage allies without enemy payoff
            10019 // Roublard bomb utility, runtime no-effect without active bomb network
        };

        private static readonly AdventurerTeamOutcomePublisher s_teamOutcomePublisher =
            new AdventurerTeamOutcomePublisher();

        private static readonly HashSet<int> s_directDamageWithSecondarySetupSpells = new HashSet<int>
        {
            9538, // Glyphe de Perception: direct Fire damage, then a Feca glyph side effect.
            9526  // Glyphe Fulminant: direct Air damage, then a Feca aura side effect.
            ,
            23750, // Muspel: direct Fire AoE, then Forgelance lance recall/cleanup subspells.
            23268  // Jormun: direct Water damage, then Lance movement/cleanup subspells.
        };

        private const int FecaTeleglyph = 11;

        private static readonly HashSet<int> s_movedSelfZoneTriggerDamageSpells = new HashSet<int>
        {
            9630 // Fendoir: moving into its triggered zone can make the Iop hit itself and end in bad contact.
        };

        private static readonly HashSet<int> s_delayedMovementProgressSpells = new HashSet<int>
        {
            66,   // Fourberie poison: damage is applied later, not during the turn.
            9796, // Sram air poison variant.
            9803  // Sram air poison variant.
        };

        private readonly HashSet<int> m_knownTestSpells;
        private readonly HashSet<int> m_castableTestSpells;
        private readonly HashSet<int> m_reachableTestSpells;
        private readonly List<AdventurerSpellFacts> m_testSpellFacts;
        private readonly bool m_testFriendlyFire;
        private readonly List<AdventurerCandidate> m_proposedCandidates =
            new List<AdventurerCandidate>();
        private int m_proposalDepth;
        private bool m_executionEnabled;
        private Cell m_pendingIntentMoveCell;
        private int m_pendingIntentMovementCost;
        private string m_pendingIntentMoveSource;
        private string m_pendingIntentMoveReason;
        private bool m_pendingIntentAllowTeamPortalTraversal;
        private bool m_pendingIntentAllowUnsafeActionMove;
        private string m_intentSource;

        public AdventurerActions(AdventurerContext context)
        {
            Context = context;
        }

        public AdventurerActions(
            AdventurerContext context,
            IEnumerable<int> knownSpells,
            IEnumerable<int> castableSpells,
            IEnumerable<int> reachableAfterMoveSpells = null,
            bool friendlyFire = false,
            IEnumerable<AdventurerSpellFacts> spellFacts = null)
            : this(context)
        {
            m_knownTestSpells = new HashSet<int>(knownSpells ?? Enumerable.Empty<int>());
            m_castableTestSpells = new HashSet<int>(castableSpells ?? Enumerable.Empty<int>());
            m_reachableTestSpells = new HashSet<int>(reachableAfterMoveSpells ?? Enumerable.Empty<int>());
            m_testSpellFacts = spellFacts?.Where(entry => entry != null).ToList();
            m_testFriendlyFire = friendlyFire;
        }

        protected AdventurerContext Context { get; }

        protected CompanionActor Fighter => Context?.Fighter;

        public AdventurerActionExecutionResult LastExecutionResult { get; private set; }

        /// <summary>
        /// Advisors and breed controllers use this scope to describe actions.
        /// They must not mutate the fight while the common planner is collecting
        /// the turn-wide candidate pool.
        /// </summary>
        public IDisposable BeginIntentCollection()
        {
            m_proposalDepth++;
            return new IntentCollectionScope(this);
        }

        internal IDisposable BeginIntentSource(string source)
        {
            return new IntentSourceScope(this, source);
        }

        public IReadOnlyList<AdventurerCandidate> ProposedCandidates =>
            m_proposedCandidates.AsReadOnly();

        internal bool IsCollectingIntents => m_proposalDepth > 0 && !m_executionEnabled;

        internal void ClearProposedCandidates()
        {
            m_proposedCandidates.Clear();
            m_pendingIntentMoveCell = null;
            m_pendingIntentMovementCost = 0;
            m_pendingIntentMoveSource = null;
            m_pendingIntentMoveReason = null;
            m_pendingIntentAllowTeamPortalTraversal = false;
            m_pendingIntentAllowUnsafeActionMove = false;
        }

        /// <summary>
        /// A mechanic may decide that moving is the useful action for this
        /// snapshot and stop before it has a spell to attach to that move.
        /// Keep that decision in the same candidate pool as spells instead of
        /// silently dropping it at the end of proposal collection.
        /// </summary>
        internal void FlushPendingIntentMovement()
        {
            if (!IsCollectingIntents || m_pendingIntentMoveCell == null)
                return;

            var moveCell = m_pendingIntentMoveCell;
            var movementCost = m_pendingIntentMovementCost;
            var source = m_pendingIntentMoveSource ?? m_intentSource ?? "unknown";
            var reason = m_pendingIntentMoveReason ?? "mechanic movement intention";
            var allowTeamPortalTraversal = m_pendingIntentAllowTeamPortalTraversal;
            var allowUnsafeActionMove = m_pendingIntentAllowUnsafeActionMove;
            var isEliotropeEscape = source.IndexOf("Eliotrope", StringComparison.OrdinalIgnoreCase) >= 0
                && (reason.IndexOf("escape", StringComparison.OrdinalIgnoreCase) >= 0
                    || reason.IndexOf("flee", StringComparison.OrdinalIgnoreCase) >= 0
                    || reason.IndexOf("emergency", StringComparison.OrdinalIgnoreCase) >= 0);
            var alreadyAttached = m_proposedCandidates.Any(candidate => candidate != null
                && candidate.MoveCell != null
                && candidate.MoveCell.Id == moveCell.Id);
            if (!alreadyAttached)
            {
                var movement = new AdventurerCandidate
                {
                    SpellId = 0,
                    MoveCell = moveCell,
                    MovementCost = movementCost,
                    IsMovement = true,
                    AllowTeamPortalTraversal = allowTeamPortalTraversal,
                    AllowLowPayoffMove = true,
                    AllowUnsafeActionMove = allowUnsafeActionMove || isEliotropeEscape,
                    Reason = "mechanic movement intention",
                    IntentSource = source,
                    IntentPurpose = reason,
                    ExpectedPayoff = isEliotropeEscape ? 100d : 50d,
                    // Every movement-only proposal comes from a mechanic
                    // advisor that already checked the destination. Mark the
                    // payoff as evaluated so the common scorer keeps a real
                    // rebuild/escape move instead of dropping it as an
                    // unscored utility when the portal search timed out.
                    MechanicPayoffEvaluated = true,
                    MechanicPayoffScore = isEliotropeEscape ? 100d : 50d,
                    MechanicPayoffReason = isEliotropeEscape
                        ? "emergency portal escape is required"
                        : "mechanic movement has a declared board payoff",
                    MechanicPriority = isEliotropeEscape
                        ? AdventurerCandidatePriority.Emergency
                        : AdventurerCandidatePriority.None,
                    AbandonCondition = "runtime state no longer needs this movement"
                };
                m_proposedCandidates.Add(movement);
                Context?.Trace?.Info(
                    "Intent",
                    $"proposed movement-only intent cell={moveCell.Id} cost={movementCost} source={source}");
            }

            m_pendingIntentMoveCell = null;
            m_pendingIntentMovementCost = 0;
            m_pendingIntentMoveSource = null;
            m_pendingIntentMoveReason = null;
            m_pendingIntentAllowTeamPortalTraversal = false;
            m_pendingIntentAllowUnsafeActionMove = false;
        }

        internal IDisposable BeginExecution()
        {
            return new ExecutionScope(this);
        }

        private sealed class IntentCollectionScope : IDisposable
        {
            private AdventurerActions m_owner;

            public IntentCollectionScope(AdventurerActions owner)
            {
                m_owner = owner;
            }

            public void Dispose()
            {
                if (m_owner == null)
                    return;

                m_owner.m_proposalDepth = Math.Max(0, m_owner.m_proposalDepth - 1);
                m_owner = null;
            }
        }

        private sealed class ExecutionScope : IDisposable
        {
            private readonly AdventurerActions m_owner;
            private readonly bool m_previous;

            public ExecutionScope(AdventurerActions owner)
            {
                m_owner = owner;
                m_previous = owner.m_executionEnabled;
                owner.m_executionEnabled = true;
            }

            public void Dispose()
            {
                m_owner.m_executionEnabled = m_previous;
            }
        }

        private sealed class IntentSourceScope : IDisposable
        {
            private readonly AdventurerActions m_owner;
            private readonly string m_previous;

            public IntentSourceScope(AdventurerActions owner, string source)
            {
                m_owner = owner;
                m_previous = owner.m_intentSource;
                owner.m_intentSource = source;
            }

            public void Dispose()
            {
                m_owner.m_intentSource = m_previous;
            }
        }

        public static IEnumerable<FightActor> GetPreferredEnemyTargets(AdventurerContext ctx)
        {
            var enemies = (ctx?.Enemies ?? Enumerable.Empty<FightActor>())
                .Where(entry => entry != null && entry.IsAlive())
                .ToArray();
            var fighters = enemies.Where(entry => !entry.IsSummoned()).ToArray();
            return fighters.Length > 0 ? fighters : enemies;
        }

        internal static IReadOnlyList<T> SelectPreferredLegalEnemyTargets<T>(
            IEnumerable<T> targets,
            Func<T, bool> isSummoned,
            Func<T, bool> isLegal)
        {
            if (isSummoned == null || isLegal == null)
                return new T[0];

            var legalTargets = (targets ?? Enumerable.Empty<T>())
                .Where(isLegal)
                .ToArray();
            var normalTargets = legalTargets
                .Where(target => !isSummoned(target))
                .ToArray();

            return normalTargets.Length > 0
                ? normalTargets
                : legalTargets.Where(isSummoned).ToArray();
        }

        public static IEnumerable<FightActor> FilterSummonedEnemyTargets(
            AdventurerContext ctx,
            IEnumerable<FightActor> targets)
        {
            var candidates = (targets ?? Enumerable.Empty<FightActor>())
                .Where(target => target != null && target.IsAlive())
                .ToArray();
            if (ctx?.Fighter == null)
                return candidates;

            return candidates
                .OrderBy(target => target.IsEnnemyWith(ctx.Fighter) && target.IsSummoned() ? 1 : 0)
                .ToArray();
        }

        public FightActor SelectBestEnemy()
        {
            return SelectNearestEnemy() ?? SelectWeakestEnemy();
        }

        public FightActor SelectBestMovementTarget(out AdventurerSpellFacts movementSpell)
        {
            movementSpell = null;

            var facts = GetKnownSpellFacts()
                .Where(entry => entry != null && entry.Semantic != null)
                .ToList();
            var enemy = SelectBestEnemy();
            var hostileSpell = facts
                .Where(entry => enemy != null
                    && IsMovementHostileSpell(entry)
                    && !IsSteamerTurretSetupSpell(entry.SpellId)
                    && CanReachCastCell(entry.SpellId, enemy))
                .OrderBy(entry => IsOffDominantElementDamage(entry.SpellId, entry.Semantic) ? 1 : 0)
                .ThenByDescending(entry => MovementTargetPriority(entry.Semantic))
                .FirstOrDefault();
            FightActor ally = null;
            AdventurerSpellFacts supportSpell = null;
            foreach (var supportTarget in (Context?.Breed == PlayableBreedEnum.Steamer
                    ? Enumerable.Empty<FightActor>()
                    : Context?.Allies ?? Enumerable.Empty<FightActor>())
                .Where(entry => entry != null && entry.IsAlive())
                .OrderBy(entry => entry.LifePoints / Math.Max(1d, entry.MaxLifePoints)))
            {
                var candidateSpell = facts
                    .Where(entry => IsMovementSupportSpell(entry)
                        && NeedsMovementSupport(supportTarget, entry.Semantic)
                        && CanReachCastCell(entry.SpellId, supportTarget))
                    .OrderByDescending(entry => MovementTargetPriority(entry.Semantic))
                    .FirstOrDefault();
                if (candidateSpell == null)
                    continue;

                ally = supportTarget;
                supportSpell = candidateSpell;
                break;
            }

            if (enemy != null && hostileSpell != null)
            {
                movementSpell = hostileSpell;
                return enemy;
            }

            if (ally != null && supportSpell != null)
            {
                movementSpell = supportSpell;
                return ally;
            }

            return enemy;
        }

        private static bool IsSteamerTurretSetupSpell(int spellId)
        {
            return spellId == 3212
                || spellId == 3213
                || spellId == 3214
                || spellId == 3215
                || spellId == 9854
                || spellId == 9859
                || spellId == 9864;
        }

        private static bool NeedsMovementSupport(FightActor ally, SpellSemantic semantic)
        {
            if (ally == null || semantic == null)
                return false;

            if (semantic.IsHeal)
                return ally.LifePoints < ally.MaxLifePoints;

            return semantic.HasCapability(SpellCapability.BuffsShield)
                || semantic.HasCapability(SpellCapability.BuffsResistance)
                || semantic.HasCapability(SpellCapability.BuffsVitality);
        }

        private static bool IsMovementHostileSpell(AdventurerSpellFacts facts)
        {
            var semantic = facts?.Semantic;
            return semantic != null
                && semantic.TargetsEnemies
                && (semantic.IsOffensive
                    || IsDirectOffensiveSpell(facts.SpellId, semantic)
                    || semantic.IsControl
                    || semantic.IsDebuff);
        }

        private static bool IsMovementSupportSpell(AdventurerSpellFacts facts)
        {
            var semantic = facts?.Semantic;
            return semantic != null
                && !semantic.TargetsEnemies
                && (semantic.IsHeal || semantic.IsBuff
                    || semantic.HasCapability(SpellCapability.BuffsShield)
                    || semantic.HasCapability(SpellCapability.BuffsResistance)
                    || semantic.HasCapability(SpellCapability.BuffsVitality));
        }

        private static int MovementTargetPriority(SpellSemantic semantic)
        {
            if (semantic == null)
                return 0;

            var priority = 0;
            if (semantic.IsHeal)
                priority += 40;
            if (semantic.IsControl || semantic.IsDebuff)
                priority += 30;
            if (semantic.IsAttack || semantic.IsOffensive)
                priority += 20;
            if (semantic.IsBuff)
                priority += 10;
            return priority;
        }

        public FightActor SelectWeakestEnemy()
        {
            return GetPreferredEnemyTargets(Context)
                .OrderBy(entry => entry.LifePoints)
                .FirstOrDefault();
        }

        public FightActor SelectNearestEnemy()
        {
            if (Fighter == null)
                return GetPreferredEnemyTargets(Context).FirstOrDefault();

            return GetPreferredEnemyTargets(Context)
                .OrderBy(entry => entry.Position.Point.ManhattanDistanceTo(Fighter.Position.Point))
                .FirstOrDefault();
        }

        public FightActor SelectMostDangerousEnemy()
        {
            return GetPreferredEnemyTargets(Context)
                .OrderByDescending(entry => entry.AP + entry.MP + entry.Level)
                .FirstOrDefault();
        }

        public FightActor SelectMostDamagedAlly()
        {
            return Context?.Allies?
                .Where(entry => entry != null && entry.IsAlive() && entry.LifePoints < entry.MaxLifePoints)
                .OrderBy(entry => entry.LifePoints / Math.Max(1d, entry.MaxLifePoints))
                .FirstOrDefault();
        }

        public bool TryEscapeIfLocked()
        {
            if (Fighter == null)
            {
                Context?.Trace?.Info("Setup", "escape skipped in test context");
                return false;
            }

            if (Fighter.AP > 0 && HasCurrentCellDirectDamage())
            {
                Context?.Trace?.Info("Move", "escape locked melee skipped: AP remains");
                return false;
            }

            var locked = Fighter.GetTacklers(Fighter.Cell).Any();
            if (!locked)
                return false;

            var fleeCell = Fighter.Brain?.Environment?.GetCellToFlee();
            return fleeCell != null
                && RunMove(new AdventurerMoveAction(Fighter, fleeCell), "escape locked melee");
        }

        public bool TryCast(int spellId, FightActor target, string reason)
        {
            return TryCastCore(spellId, target, target?.Cell, reason, false, false);
        }

        public bool TryCastOnCell(int spellId, Cell cell, string reason)
        {
            return TryCastCore(spellId, null, cell, reason, false, false);
        }

        internal void PopulateCandidateFacts(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return;

            var facts = GetKnownSpellFacts()
                .FirstOrDefault(entry => entry != null && entry.SpellId == candidate.SpellId);
            if (facts != null)
            {
                candidate.Spell = facts.Spell;
                candidate.Semantic = facts.Semantic;
                if (candidate.ApCost <= 0 && facts.Spell?.CurrentSpellLevel != null)
                    candidate.ApCost = (int)facts.Spell.CurrentSpellLevel.ApCost;
                if (candidate.ApCost <= 0 && facts.Semantic != null)
                    candidate.ApCost = facts.Semantic.ApCost;
            }

            if (candidate.EstimatedDamage <= 0)
                candidate.EstimatedDamage = EstimateDirectDamage(candidate.Semantic, candidate.Target);
        }

        public bool Execute(AdventurerCandidate candidate)
        {
            LastExecutionResult = AdventurerActionExecutionResult.PolicyRejected;
            try
            {
            if (candidate == null)
                return false;

            // Spell-less movement is a first-class mechanic intention.  It is
            // executed by the common owner just like a spell candidate, but it
            // must not go through spell contract checks or try to cast spell 0.
            if (candidate.SpellId <= 0
                && candidate.IsMovement
                && candidate.MoveCell != null)
            {
                if (IsCollectingIntents)
                    return ProposeIntent(candidate);

                var moved = TryMoveToCell(
                    candidate.MoveCell,
                    candidate.Reason ?? "mechanic movement intention",
                    allowTackleRiskWithRemainingAp: candidate.AllowUnsafeActionMove,
                    allowTacticalDamageMove: false,
                    allowBoundAction: true,
                    allowTeamPortalTraversal: candidate.AllowTeamPortalTraversal);
                LastExecutionResult = moved
                    ? AdventurerActionExecutionResult.Executed
                    : AdventurerActionExecutionResult.RuntimeRejected;
                return moved;
            }

            if (Context?.Breed == PlayableBreedEnum.Zobal
                && !Mechanics.ZobalTacticalRules.IsAutomaticUtilityAllowed(candidate.SpellId))
            {
                TraceCastFailedOnce(
                    candidate.SpellId,
                    candidate.Target,
                    candidate.CastCell ?? candidate.Target?.Cell,
                    "zobal utility needs an explicit tactical payoff");
                return false;
            }

            if (!AllowsEliotropeDirectDamage(candidate) || !AllowsSramDirectDamage(candidate))
                return false;

            if (!AllowsSadidaSoothingBramble(candidate.SpellId, candidate.Target))
                return false;

            if (candidate.IsPortalRouted
                && candidate.PortalRoute != null
                && !AdventurerAlliedPortalCandidateSource.IsRouteCurrent(
                    Context,
                    candidate,
                    candidate.MoveCell ?? Fighter?.Cell))
            {
                TraceCastFailedOnce(
                    candidate.SpellId,
                    candidate.Target,
                    candidate.CastCell,
                    "ally portal route changed; replan");
                return false;
            }

            candidate.Semantic = candidate.Semantic ?? GetSemanticForSpell(candidate.SpellId);
            PopulateCandidateFacts(candidate);
            var contractCell = candidate.PortalRoute != null && Fighter?.Fight?.Map != null
                ? Fighter.Fight.Map.GetCell(candidate.PortalRoute.ProjectedTargetCellId)
                : candidate.CastCell ?? candidate.Target?.Cell;
            var contractTarget = candidate.Target;
            if (candidate.IsDamage
                && contractTarget == Fighter
                && contractCell != null)
            {
                contractTarget = GetDamageZoneEnemies(
                        candidate.SpellId,
                        contractCell,
                        candidate.MoveCell)
                    .FirstOrDefault()
                    ?? contractTarget;
            }
            AdventurerContractOutcomeEvaluator.Instance.Evaluate(
                candidate,
                Context != null ? Context.Breed : PlayableBreedEnum.UNDEFINED,
                Fighter,
                contractTarget,
                contractCell);
            if (candidate.ContractOutcome != null && !candidate.ContractOutcome.HasMeaningfulOutcome)
            {
                TraceCastFailedOnce(
                    candidate.SpellId,
                    candidate.Target,
                    candidate.CastCell ?? candidate.Target?.Cell,
                    "spell contract: " + candidate.ContractOutcome.Reason);
                return false;
            }

            if (ShouldRejectOffDominantDamage(candidate))
            {
                TraceCastFailedOnce(
                    candidate.SpellId,
                    candidate.Target,
                    candidate.CastCell ?? candidate.Target?.Cell,
                    "off-element damage rejected");
                return false;
            }

            if (!SpecialSpellRuleRegistry.Instance.Allows(Context, candidate))
            {
                TraceCastFailedOnce(
                    candidate.SpellId,
                    candidate.Target,
                    candidate.CastCell ?? candidate.Target?.Cell,
                    "special rule rejected");
                return false;
            }

            if (IsCollectingIntents)
                return ProposeIntent(candidate);

            if (candidate.MoveCell != null
                && Fighter != null
                && (Fighter.Cell == null || Fighter.Cell.Id != candidate.MoveCell.Id))
            {
                var allowTacticalDamageMove = ShouldAllowTacticalDamageMove(
                    candidate.IsDamage,
                    candidate.IsPortalRouted,
                    HasLowProgressionSpellbook(),
                    HasCurrentCellDirectDamage());

                if (candidate.ApCost > 0
                    && !CanCompleteSpellAfterMovement(candidate.MoveCell, candidate.ApCost))
                {
                    TraceRejectedMoveOnce(candidate, "path risks losing AP before cast");
                    return false;
                }

                if (!candidate.AllowLowPayoffMove
                    && Fighter.AP > candidate.ApCost
                    && IsLowPayoffMove(candidate)
                    && !IsUsefulLowPayoffMove(candidate))
                {
                    TraceRejectedMoveOnce(candidate, "low-payoff move would leave AP");
                    return false;
                }

                if (Context?.Breed == PlayableBreedEnum.Osamodas
                    && candidate.IsDamage
                    && Fighter.MP > 0
                    && candidate.MovementCost >= Fighter.MP
                    && Fighter.AP > candidate.ApCost
                    && !allowTacticalDamageMove)
                {
                    TraceRejectedMoveOnce(candidate, "Osamodas full-move damage would risk AP work");
                    return false;
                }

                string plannedMoveRejection;
                if (!CanExecutePlannedCandidate(candidate, out plannedMoveRejection))
                {
                    TraceRejectedMoveOnce(candidate, plannedMoveRejection);
                    return false;
                }

                if (IsTeamActivePortalCell(candidate.MoveCell))
                {
                    TraceRejectedMoveOnce(candidate, "destination is team portal");
                    return false;
                }

                if (MovePathUsesTeamActivePortal(candidate.MoveCell))
                {
                    TraceRejectedMoveOnce(candidate, "path uses team portal before cast");
                    return false;
                }

                if (HasTackleRiskWithRemainingAp())
                {
                    TraceRejectedMoveOnce(candidate, "locked with AP remaining");
                    return false;
                }

                if (!candidate.AllowUnsafeActionMove && RejectsUnsafeFullMoveDamage(candidate))
                    return false;

                if (candidate.AllowUnsafeActionMove && candidate.MoveCell != null)
                {
                    Context?.Trace?.Info(
                        "Move",
                        $"immediate damage move accepted despite final cell safety spell#{candidate.SpellId} cell={candidate.MoveCell.Id}");
                }

                if (Fighter.AP > candidate.ApCost
                    && (candidate.IsSummon || candidate.IsSetup)
                    && !candidate.AllowLowPayoffMove)
                {
                    TraceRejectedMoveOnce(candidate, "setup move would leave AP");
                    return false;
                }

                if (Fighter.AP > 0
                    && MovePathRisksTackle(candidate.MoveCell)
                    && !IsSramAvoidEmptyTurnCandidate(candidate))
                {
                    TraceRejectedMoveOnce(candidate, "path risks tackle with AP remaining");
                    return false;
                }

                var moveReason = candidate.IsSetup
                    && Context?.Breed == PlayableBreedEnum.Eliotrope
                    && EliotropePortalController.IsPortalSpell(candidate.SpellId)
                    ? "advisor: portal setup move"
                    : $"planner move for spell#{candidate.SpellId}";

                var moved = RunMove(
                    new AdventurerMoveAction(Fighter, candidate.MoveCell),
                    moveReason,
                    allowTacticalDamageMove,
                    allowTackleRiskWithRemainingAp: false);
                if (!moved)
                {
                    Context?.Trace?.CastFailed(candidate.SpellId, GetSpellName(candidate.SpellId), "planned movement failed");
                    return false;
                }
            }

            var castCell = ResolveLiveActorCastCell(candidate);
            // Entourloupe exchanges the Roublard with the selected bomb. Its
            // cast cell must stay on that bomb even after the movement plan is
            // rebuilt; otherwise the spell is silently fired on a free cell.
            if (candidate.SpellId == 13439 && candidate.Target is SummonedBomb)
                castCell = candidate.Target.Cell;
            if (candidate.Target != null && Fighter != null && candidate.Target.Id == Fighter.Id)
                castCell = Fighter.Cell;

            if (candidate.IsPortalRouted
                && candidate.PortalRoute != null
                && !AdventurerAlliedPortalCandidateSource.IsRouteCurrent(Context, candidate, Fighter?.Cell))
            {
                TraceCastFailedOnce(
                    candidate.SpellId,
                    candidate.Target,
                    candidate.CastCell,
                    "ally portal route changed after movement; replan");
                return false;
            }

            var succeeded = TryCastCore(
                candidate.SpellId,
                candidate.Target,
                castCell,
                candidate.Reason ?? "planner action",
                candidate.IsDamage,
                false,
                candidate.AllowOffDominantElement || candidate.IsPortalRouted,
                   candidate.IsPortalRouted,
                   candidate.IntentSource,
                   candidate.IntentPurpose,
                   observeTeamOutcome: false,
                   verifiedCandidate: candidate);
            if (succeeded)
                ObserveSuccessfulTeamCast(candidate);

            return succeeded;
            }
            finally
            {
                if (LastExecutionResult == AdventurerActionExecutionResult.PolicyRejected
                    || LastExecutionResult == AdventurerActionExecutionResult.RuntimeRejected)
                {
                    ObserveRejectedTeamAction(candidate, LastExecutionResult);
                }

                if (LastExecutionResult == AdventurerActionExecutionResult.RuntimeRejected)
                    EliotropePortalController.MarkDirectFallbackAfterRuntimeRefusal(Context, candidate);
            }
        }

        private bool ProposeIntent(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            if (candidate.MoveCell == null && m_pendingIntentMoveCell != null)
            {
                candidate.MoveCell = m_pendingIntentMoveCell;
                candidate.MovementCost = Math.Max(candidate.MovementCost, m_pendingIntentMovementCost);
                candidate.AllowTeamPortalTraversal |= m_pendingIntentAllowTeamPortalTraversal;
                candidate.AllowUnsafeActionMove |= m_pendingIntentAllowUnsafeActionMove;
            }

            candidate.TargetId = candidate.Target != null ? candidate.Target.Id : candidate.TargetId;
            candidate.TargetsCaster = candidate.Target != null && candidate.Target == Fighter;
            if (candidate.Semantic != null)
            {
                candidate.IsHeal |= candidate.Semantic.TotalAverageHeal > 0;
                candidate.IsBuff |= candidate.Semantic.IsBuff;
                candidate.IsDebuff |= candidate.Semantic.IsDebuff;
                candidate.IsControl |= candidate.Semantic.IsControl;
                candidate.IsSummon |= candidate.Semantic.IsSummon;
                candidate.IsMovement |= candidate.Semantic.IsMovement;
                candidate.IsSetup |= !candidate.IsDamage
                    && (candidate.IsSummon || candidate.IsMovement || candidate.IsBuff);
                if (candidate.EstimatedDamage <= 0)
                    candidate.EstimatedDamage = EstimateDirectDamage(candidate.Semantic, candidate.Target);
                if (candidate.EstimatedHeal <= 0)
                    candidate.EstimatedHeal = candidate.Semantic.TotalAverageHeal;
            }

            // A module proposal may be a deliberate setup whose payoff was
            // proved by the module's own state search. Preserve that proposal
            // through the common planner; generated candidates still need the
            // normal follow-up check in AdventurerPlanner.
            if (candidate.IsSetup && candidate.FollowUpScore <= 0d
                && candidate.MechanicPayoffScore > 0d)
            {
                candidate.FollowUpScore = candidate.MechanicPayoffScore;
            }

            candidate.IntentSource = candidate.IntentSource ?? m_intentSource ?? "unknown";
            candidate.IntentPurpose = candidate.IntentPurpose ?? candidate.Reason ?? "mechanic intention";
            candidate.ExpectedPayoff = candidate.ExpectedPayoff > 0d
                ? candidate.ExpectedPayoff
                : Math.Max(candidate.EstimatedDamage, candidate.EstimatedHeal);
            candidate.AbandonCondition = candidate.AbandonCondition
                ?? "runtime state or resources no longer satisfy the candidate";

            var duplicate = m_proposedCandidates.Any(existing => existing != null
                && existing.SpellId == candidate.SpellId
                && existing.TargetId == candidate.TargetId
                && existing.CastCellId == candidate.CastCellId
                && (existing.MoveCell?.Id ?? (short)-1) == (candidate.MoveCell?.Id ?? (short)-1));
            if (!duplicate)
                m_proposedCandidates.Add(candidate);

            LastExecutionResult = AdventurerActionExecutionResult.None;
            Context?.Trace?.Info(
                "Intent",
                $"proposed spell#{candidate.SpellId} target={candidate.TargetId} "
                + $"cell={candidate.CastCellId} move={candidate.MoveCell?.Id ?? (short)-1} "
                + $"reason={candidate.Reason ?? "mechanic"}");
            return true;
        }

        internal static bool ShouldAllowTacticalDamageMove(
            bool isDamage,
            bool isPortalRouted,
            bool hasLowProgressionSpellbook,
            bool hasCurrentCellDirectDamage)
        {
            return isDamage
                && (isPortalRouted
                    || hasLowProgressionSpellbook
                    || !hasCurrentCellDirectDamage);
        }

        private static bool IsLowPayoffMove(AdventurerCandidate candidate)
        {
            return candidate != null
                && (!candidate.IsDamage || candidate.EstimatedDamage <= 0);
        }

        internal void RebaseCandidateAfterPlannedMovement(AdventurerCandidate candidate)
        {
            if (candidate?.MoveCell == null || Fighter?.Cell == null)
                return;

            var plannedCellId = candidate.MoveCell.Id;
            var actualCell = Fighter.Cell;
            candidate.MoveCell = actualCell;
            candidate.MovementCost = 0;

            if (plannedCellId != actualCell.Id)
            {
                Context?.Trace?.Info(
                    "Move",
                    $"planned candidate rebased after partial movement spell#{candidate.SpellId} planned={plannedCellId} actual={actualCell.Id}");
            }
        }

        public bool CanExecutePlannedCandidate(AdventurerCandidate candidate, out string reason)
        {
            reason = null;
            var spell = candidate?.Spell ?? Fighter?.GetSpell(candidate?.SpellId ?? 0);
            var castCell = ResolveLiveActorCastCell(candidate);
            var sourceCell = candidate?.MoveCell ?? Fighter?.Cell;
            if (!HasUsefulRuntimeHealTarget(candidate))
            {
                reason = "heal target is already full hp";
                return false;
            }

            var spellRequiresFreeCell = spell?.CurrentSpellLevel?.NeedFreeCell == true
                || spell?.ForceNeedFreeCell == true;
            if (ShouldRejectOccupiedSummonCell(
                    candidate?.IsSummon == true,
                    spellRequiresFreeCell,
                    castCell != null
                        && Fighter?.Fight != null
                        && Fighter.Fight.IsCellFree(castCell)))
            {
                reason = "summon cell is occupied";
                return false;
            }

            if (spell != null
                && castCell != null
                && !CanCastFromCell(spell, sourceCell, castCell))
            {
                reason = "spell is no longer legal from the runtime state";
                return false;
            }

            if (RejectsUnsafeAttackMove(candidate))
            {
                reason = "attack move has no safe final cell";
                return false;
            }

            if (IsUnsafeContactMoveWithoutKill(candidate))
            {
                reason = "contact move without lethal or retreat MP";
                return false;
            }

            if (WouldDamageSelfAfterMove(candidate))
            {
                reason = "move would enter own damage zone";
                return false;
            }

            return true;
        }

        internal static bool ShouldRejectOccupiedSummonCell(
            bool isSummon,
            bool spellRequiresFreeCell,
            bool castCellIsFree)
        {
            // Hybrid damage+summon spells can legally be cast on an occupied
            // target when NeedFreeCell is false; only their summon rider is
            // conditional on the cell becoming free. Mirror the canonical
            // FightActor cast constraint instead of rejecting every semantic
            // IsSummon candidate up front.
            return isSummon && spellRequiresFreeCell && !castCellIsFree;
        }

        internal static bool HasUsefulRuntimeHealTarget(AdventurerCandidate candidate)
        {
            if (candidate == null
                || !candidate.IsHeal
                || candidate.IsDamage
                || candidate.IsBuff
                || candidate.IsDebuff
                || candidate.IsControl
                || candidate.IsMovement
                || candidate.IsSummon)
            {
                return true;
            }

            var lifePoints = candidate.Target != null
                ? candidate.Target.LifePoints
                : candidate.TargetLifePoints;
            var maxLifePoints = candidate.Target != null
                ? candidate.Target.MaxLifePoints
                : candidate.TargetMaxLifePoints;
            return maxLifePoints <= 0 || lifePoints < maxLifePoints;
        }

        private Cell ResolveLiveActorCastCell(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return null;

            var spell = candidate.Spell ?? Fighter?.GetSpell(candidate.SpellId);
            var semantic = candidate.Semantic ?? (spell != null ? SpellSemanticCache.Get(spell) : null);
            if (ShouldUseLiveActorTargetCell(
                    candidate.IsPortalRouted,
                    candidate.Target?.Cell != null,
                    AdventurerPlanner.UsesAreaCastCellSearch(semantic)))
            {
                return candidate.Target.Cell;
            }

            return candidate.CastCell ?? candidate.Target?.Cell;
        }

        internal static bool ShouldUseLiveActorTargetCell(
            bool isPortalRouted,
            bool hasLiveTargetCell,
            bool usesAreaCastCellSearch)
        {
            return hasLiveTargetCell
                && !isPortalRouted
                && !usesAreaCastCellSearch;
        }

        internal static bool CanKeepActorTargetAfterMove(
            double fighterId,
            double targetId,
            bool hasMove)
        {
            // A self-target follows the caster. A plan cannot walk away and
            // still cast on the old cell where the caster used to stand.
            return !hasMove || fighterId != targetId;
        }

        private bool RejectsUnsafeAttackMove(AdventurerCandidate candidate)
        {
            if (candidate == null
                || !candidate.IsDamage
                || candidate.MoveCell == null
                || Fighter == null
                || Fighter.Cell == null
                || candidate.AllowUnsafeActionMove
                || IsFightEndingLethal(candidate))
            {
                return false;
            }

            if (IsRequiredAttackMove(candidate))
                return false;

            var movementPolicy = Context != null
                ? AdventurerBreedPolicyRegistry.Instance.Resolve(Context.Breed)?.MovementPolicy
                : null;
            if (movementPolicy == null
                || movementPolicy.AllowsEnemyContact
                || movementPolicy.IsCurrentCellThreatened(Context))
            {
                return false;
            }

            double candidateScore;
            string candidateReason;
            if (!movementPolicy.IsUnsafeFinalCell(Context, candidate.MoveCell, out candidateScore, out candidateReason))
                return false;

            double currentScore;
            string currentReason;
            if (movementPolicy.IsUnsafeFinalCell(Context, Fighter.Cell, out currentScore, out currentReason))
                return false;

            TraceRejectedMoveOnce(
                candidate,
                $"attack move has no safe final cell candidate={candidate.MoveCell.Id} score={candidateScore:0.0} reason={candidateReason}");
            return true;
        }

        private bool IsUnsafeContactMoveWithoutKill(AdventurerCandidate candidate)
        {
            if (candidate == null
                || candidate.MoveCell == null
                || Fighter == null
                || Fighter.MP <= 0
                || candidate.AllowUnsafeActionMove)
            {
                return false;
            }

            if (IsRequiredAttackMove(candidate))
                return false;

            var movementCost = candidate.MovementCost;
            if (movementCost <= 0 && Fighter.Cell != null)
                movementCost = (int)Fighter.Position.Point.ManhattanDistanceTo(new MapPoint(candidate.MoveCell));
            if (movementCost <= 0 || IsFightEndingLethal(candidate))
                return false;

            if (Context?.Breed == PlayableBreedEnum.Huppermage
                && candidate.IsDamage
                && candidate.EstimatedDamage > 0)
            {
                return false;
            }

            var point = new MapPoint(candidate.MoveCell);
            return (Context?.Enemies ?? Enumerable.Empty<FightActor>())
                .Any(enemy => enemy != null
                    && enemy.IsAlive()
                    && enemy.Cell != null
                    && point.ManhattanDistanceTo(enemy.Position.Point) <= 1);
        }

        private bool WouldDamageSelfAfterMove(AdventurerCandidate candidate)
        {
            if (candidate == null
                || !candidate.IsDamage
                || candidate.MoveCell == null
                || candidate.CastCell == null
                || Fighter == null
                || IsFightEndingLethal(candidate))
            {
                return false;
            }

            // A required attack move is the only way to reach a legal direct
            // attack from the current cell.  The spell's own trigger zone must
            // not make us skip that attack and finish the turn with AP left.
            var requiredAttackMove = IsRequiredAttackMove(candidate);

            var spell = candidate.Spell ?? Fighter.GetSpell(candidate.SpellId);
            if (spell == null)
                return false;

            var explicitTriggerRisk = s_movedSelfZoneTriggerDamageSpells.Contains(spell.Id);
            var damageCanTargetCaster = SpellManager.Instance.HasCustomCastHandler(spell.Id)
                || AdventurerContractOutcomeEvaluator.Instance.GetApplicableDamageElements(
                    spell,
                    Context != null ? Context.Breed : PlayableBreedEnum.UNDEFINED,
                    Fighter,
                    Fighter,
                    candidate.CastCell).Count > 0;
            var casterInDirectZone = ExpandSpellZone(spell, candidate.CastCell, true)
                .Any(cell => cell != null && cell.Id == candidate.MoveCell.Id);
            var casterInTriggeredZone = HasCastSpellTriggerZone(spell)
                && ExpandSpellZone(spell, candidate.CastCell, false)
                    .Any(cell => cell != null && cell.Id == candidate.MoveCell.Id);

            return ShouldRejectMovedDamageZone(
                explicitTriggerRisk,
                damageCanTargetCaster,
                casterInDirectZone,
                casterInTriggeredZone,
                requiredAttackMove);
        }

        internal static bool ShouldRejectMovedDamageZone(
            bool explicitTriggerRisk,
            bool damageCanTargetCaster,
            bool casterInDirectZone,
            bool casterInTriggeredZone,
            bool requiredAttackMove = false)
        {
            if (requiredAttackMove)
                return false;

            return explicitTriggerRisk
                || damageCanTargetCaster && (casterInDirectZone || casterInTriggeredZone);
        }

        private static bool HasCastSpellTriggerZone(Spell spell)
        {
            return spell?.CurrentSpellLevel?.Effects != null
                && spell.CurrentSpellLevel.Effects.Any(effect =>
                    effect.EffectId == EffectsEnum.Effect_CastSpell_1017
                    || effect.EffectId == EffectsEnum.Effect_CastSpell_1160
                    || effect.EffectId == EffectsEnum.Effect_CastSpell_1175
                    || effect.EffectId == EffectsEnum.Effect_CastSpell_2160);
        }

        private static bool IsSramAvoidEmptyTurnCandidate(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.Reason != null
                && candidate.Reason.IndexOf("avoid_empty_turn", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static bool CanCompleteSpellAfterTackle(int availableAp, int spellApCost, int tackledApLoss)
        {
            if (spellApCost <= 0)
                return true;

            return Math.Max(0, availableAp) - Math.Max(0, tackledApLoss) >= spellApCost;
        }

        internal static bool HasEnoughApForCastPlanning(int availableAp, int spellApCost)
        {
            return Math.Max(0, availableAp) >= Math.Max(0, spellApCost);
        }

        private static bool IsUsefulLowPayoffMove(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            if (candidate.IsControl || candidate.IsDebuff || candidate.IsMovement)
                return true;

            if (candidate.UtilityPayoffScore > 0d || candidate.FollowUpScore > 0d)
                return true;

            if (!string.IsNullOrWhiteSpace(candidate.UtilityPayoffReason))
                return true;

            return candidate.IsDamage
                && candidate.Target != null
                && candidate.MovementScore >= -160d;
        }

        public bool MovePathRisksTackle(Cell destination)
        {
            if (Fighter == null || destination == null || Fighter.Cell == null || Fighter.Fight == null)
                return false;

            if (destination.Id == Fighter.Cell.Id)
                return false;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter));
            var path = pathfinder.FindPath(Fighter.Position.Cell.Id, destination.Id, false, Fighter.MP);
            if (path == null || path.IsEmpty())
                return false;

            return PathRisksTackle(path.GetPath());
        }

        private bool PathRisksTackle(IEnumerable<Cell> path)
        {
            if (path == null || Fighter == null || Fighter.Fight == null)
                return false;

            var cells = path.ToArray();
            if (cells.Length <= 1)
                return false;

            var fightPath = new FightPath(Fighter, Fighter.Fight, new Path(Fighter.Fight.Map, cells));
            return fightPath.Tackles != null
                && fightPath.Tackles.Any(tackle => tackle != null && tackle.TackledAP > 0);
        }

        private bool CanCompleteSpellAfterMovement(Cell destination, int spellApCost)
        {
            if (spellApCost <= 0)
                return true;

            if (Fighter == null || Fighter.Fight == null || Fighter.Cell == null || destination == null)
                return false;

            if (destination.Id == Fighter.Cell.Id)
                return Fighter.AP >= spellApCost;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter));
            var path = pathfinder.FindPath(Fighter.Position.Point, destination, false, Fighter.MP);
            return path != null
                && !path.IsEmpty()
                && path.MPCost <= Fighter.MP
                && path.EndCell != null
                && path.EndCell.Id == destination.Id
                && CanCompleteSpellAfterPath(path, spellApCost);
        }

        private bool CanCompleteSpellAfterPath(Path path, int spellApCost)
        {
            if (path == null || Fighter == null || Fighter.Fight == null)
                return false;

            if (spellApCost <= 0)
                return true;

            var fightPath = new FightPath(Fighter, Fighter.Fight, path);
            if (fightPath.EndCell == null
                || path.EndCell == null
                || fightPath.EndCell.Id != path.EndCell.Id)
            {
                return false;
            }

            var tackledApLoss = fightPath.Tackles == null
                ? 0
                : fightPath.Tackles.Sum(tackle => tackle.TackledAP);
            return CanCompleteSpellAfterTackle(Fighter.AP, spellApCost, tackledApLoss);
        }

        public bool MovePathUsesTeamActivePortal(Cell destination)
        {
            if (Fighter == null || destination == null || Fighter.Cell == null || Fighter.Fight == null)
                return false;

            if (destination.Id == Fighter.Cell.Id)
                return false;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter));
            var path = pathfinder.FindPath(Fighter.Position.Cell.Id, destination.Id, false, Fighter.MP);
            if (path == null || path.IsEmpty())
                return false;

            return PathUsesTeamActivePortal(path.GetPath());
        }

        private bool PathUsesTeamActivePortal(IEnumerable<Cell> path)
        {
            if (path == null)
                return false;

            return EliotropePortalRules.PathUsesAlliedActivePortal(
                path.Where(cell => cell != null).Select(cell => cell.Id),
                GetTeamActivePortalCellIds());
        }

        public bool TryCastDamage(int spellId, FightActor target, string reason)
        {
            var candidate = new AdventurerCandidate
            {
                SpellId = spellId,
                Target = target,
                TargetId = target != null ? target.Id : 0,
                CastCell = target?.Cell,
                IsDamage = true,
                AllowLowPayoffMove = true,
                Reason = reason
            };

            PopulateCandidateFacts(candidate);
            return Execute(candidate);
        }

        public bool TryCastFirstLegalDamage(
            string reason,
            bool allowOffDominantFallback = false,
            bool lethalOnly = false,
            bool allowUnsafeActionMove = false)
        {
            if (Fighter?.Spells == null)
                return false;

            var enemies = GetPreferredEnemyTargets(Context)
                .Where(enemy => enemy.Cell != null)
                .ToList();
            if (enemies == null || enemies.Count == 0)
                return false;

            if (TryExecuteFallbackDamageChoices(
                FindFallbackDamageChoices(enemies, allowOffDominantFallback, lethalOnly),
                allowOffDominantFallback,
                reason,
                allowUnsafeActionMove))
                return true;

            return false;
        }

        public bool TryCastBestLegalDamage(
            string reason,
            bool allowUnsafeActionMove = false)
        {
            if (Fighter?.Spells == null)
                return false;

            // This is the normal planner's last executable seam. It must not
            // bypass the breed policy by spending PA on non-lethal damage from
            // another element.
            var refusedChoices = new HashSet<string>();
            while (true)
            {
                // Rebuild from the live fight state after every refusal. A
                // movement, tackle or cooldown check may have changed while
                // Execute was trying the previous choice.
                var enemies = GetPreferredEnemyTargets(Context)
                    .Where(enemy => enemy.Cell != null)
                    .ToList();
                if (enemies.Count == 0)
                    return false;

                var best = FindFallbackDamageChoices(
                        enemies,
                        allowOffDominantElement: false,
                        lethalOnly: false,
                        preferDominantElement: true)
                    .FirstOrDefault(choice => !refusedChoices.Contains(FallbackChoiceKey(choice)));
                if (best == null)
                    return false;

                Context?.Trace?.Info(
                    "TurnPlan",
                    $"phase=normal_plan fallback spell#{best.Spell.Id} estimatedDamage={best.EstimatedDamage} score={best.Score:0.0}");

                if (TryExecuteFallbackDamageChoices(
                    new[] { best },
                    allowOffDominantElement: false,
                    reason: reason + " phase=normal_plan",
                    allowUnsafeActionMove: allowUnsafeActionMove))
                {
                    return true;
                }

                refusedChoices.Add(FallbackChoiceKey(best));
                Context?.Refresh();
                Context?.Trace?.Info(
                    "TurnPlan",
                    $"phase=runtime_replan rebuilding fallback choices after spell#{best.Spell.Id} refusal");
            }
        }

        public bool TrySpendRemainingLegalDamage(
            string reason,
            bool allowOffDominantFallback = false,
            bool allowUnsafeActionMove = false)
        {
            var castAnyDamage = false;
            for (var attempt = 0; attempt < 10 && Fighter != null && Fighter.AP > 0; attempt++)
            {
                var startAp = Fighter.AP;
                if (!TryCastFirstLegalDamage(
                    reason,
                    allowOffDominantFallback,
                    lethalOnly: false,
                    allowUnsafeActionMove: allowUnsafeActionMove))
                    break;

                Context.Refresh();
                castAnyDamage = true;
                if (Fighter == null || Fighter.AP >= startAp)
                    break;
            }

            return castAnyDamage;
        }

        /// <summary>
        /// Returns the same dominant-element damage choice that the fallback
        /// executor would really accept at this exact runtime state.  The
        /// combat harness uses this instead of reimplementing geometry and
        /// class-specific spell rules a second time.
        /// </summary>
        internal FallbackDamageChoice FindBestLegalDirectDamageOpportunity(int maxApCost = int.MaxValue)
        {
            if (Fighter?.Spells == null)
                return null;

            var enemies = GetPreferredEnemyTargets(Context)
                .Where(enemy => enemy != null && enemy.Cell != null)
                .ToList();
            if (enemies.Count == 0)
                return null;

            foreach (var choice in FindFallbackDamageChoices(
                         enemies,
                         allowOffDominantElement: false,
                         lethalOnly: false,
                         preferDominantElement: true))
            {
                var spellApCost = choice.Spell?.CurrentSpellLevel != null
                    ? (int)choice.Spell.CurrentSpellLevel.ApCost
                    : 0;
                if (spellApCost > Math.Max(0, maxApCost))
                    continue;

                // The choice builder checks spell rules and contracts. These
                // final read-only checks also mirror move safety and the
                // breed-specific veto used by real execution.
                var candidate = BuildFallbackDamageCandidate(
                    choice,
                    allowOffDominantElement: false,
                    allowUnsafeActionMove: false,
                    reason: "harness direct opportunity");
                string rejection;
                var passesRuntimeChecks = CanExecutePlannedCandidate(candidate, out rejection);
                if (IsExecutableDirectDamageOpportunity(
                        Context != null ? Context.Breed : 0,
                        candidate.IsPortalRouted,
                        IsEstimatedLethal(choice.EstimatedDamage, choice.Target),
                        passesRuntimeChecks,
                        AllowsEliotropeDirectFallback()))
                {
                    return choice;
                }
            }

            return null;
        }

        private FallbackDamageChoice FindBestFallbackDamage(IReadOnlyList<FightActor> enemies, bool allowOffDominantElement, bool lethalOnly)
        {
            return FindFallbackDamageChoices(enemies, allowOffDominantElement, lethalOnly).FirstOrDefault();
        }

        private bool TryExecuteFallbackDamageChoices(
            IEnumerable<FallbackDamageChoice> choices,
            bool allowOffDominantElement,
            string reason,
            bool allowUnsafeActionMove)
        {
            foreach (var choice in choices ?? Enumerable.Empty<FallbackDamageChoice>())
            {
                var executionReason = Context?.Breed == PlayableBreedEnum.Eliotrope
                    && (reason == null
                        || reason.IndexOf("direct_non_lethal_fallback", StringComparison.OrdinalIgnoreCase) < 0)
                    ? reason + " direct_non_lethal_fallback"
                    : reason;

                if (Context?.Breed == PlayableBreedEnum.Eliotrope)
                    TraceEliotropeDirectDamageDecision(choice.Spell.Id, choice.Target, choice.EstimatedDamage, true, executionReason);

                var candidate = BuildFallbackDamageCandidate(
                    choice,
                    allowOffDominantElement,
                    allowUnsafeActionMove,
                    executionReason);

                if (Execute(candidate))
                {
                    return true;
                }

                Context?.Trace?.Info(
                    "TurnPlan",
                    $"phase=runtime_replan fallback spell#{choice.Spell.Id} refused; trying next live choice");
            }

            return false;
        }

        private static string FallbackChoiceKey(FallbackDamageChoice choice)
        {
            return string.Format(
                "{0}:{1}:{2}:{3}",
                choice?.Spell?.Id ?? 0,
                choice?.Target?.Id ?? 0,
                choice?.Plan?.CastCell?.Id ?? -1,
                choice?.Plan?.MoveCell?.Id ?? -1);
        }

        private static AdventurerCandidate BuildFallbackDamageCandidate(
            FallbackDamageChoice choice,
            bool allowOffDominantElement,
            bool allowUnsafeActionMove,
            string reason)
        {
            return new AdventurerCandidate
            {
                Spell = choice.Spell,
                SpellId = choice.Spell.Id,
                Semantic = choice.Semantic,
                Target = choice.Target,
                CastCell = choice.Plan.CastCell,
                MoveCell = choice.Plan.MoveCell,
                MovementCost = choice.Plan.MovementCost,
                IsDamage = true,
                AllowOffDominantElement = allowOffDominantElement,
                AllowUnsafeActionMove = allowUnsafeActionMove,
                EstimatedDamage = choice.EstimatedDamage,
                TargetLifePoints = choice.Target != null ? choice.Target.LifePoints : 0,
                TargetMaxLifePoints = choice.Target != null ? choice.Target.MaxLifePoints : 0,
                Reason = reason,
                ApCost = choice.Spell.CurrentSpellLevel != null ? (int)choice.Spell.CurrentSpellLevel.ApCost : 0
            };
        }

        private IEnumerable<FallbackDamageChoice> FindFallbackDamageChoices(
            IReadOnlyList<FightActor> enemies,
            bool allowOffDominantElement,
            bool lethalOnly,
            bool preferDominantElement = true)
        {
            if (Fighter?.Spells == null || enemies == null || enemies.Count == 0)
                return Enumerable.Empty<FallbackDamageChoice>();

            var choices = new List<FallbackDamageChoice>();
            foreach (var spell in OrderFallbackDamageSpells(Fighter.Spells.Values.Where(spell => spell != null)))
            {
                var semantic = spell.Semantic ?? SpellSemanticCache.Get(spell);
                if (!IsDirectOffensiveSpell(spell.Id, semantic))
                    continue;

                if (spell.CurrentSpellLevel != null && spell.CurrentSpellLevel.ApCost > Fighter.AP)
                    continue;

                if (IsSelfCenteredDamageSpell(semantic))
                {
                    foreach (var plan in FindSelfCenteredDamagePlans(spell))
                    {
                        var target = enemies.FirstOrDefault(enemy =>
                            WouldDamageHitTarget(spell.Id, enemy, plan.CastCell));
                        if (target == null
                            || WouldHitAlly(spell.Id, plan.CastCell)
                            || !CanCastByHistory(spell, plan.CastCell)
                            || !CanUseFallbackPlan(spell, target, plan))
                        {
                            continue;
                        }

                        var estimatedDamage = EstimateDirectDamage(semantic, target);
                        var lethal = IsEstimatedLethal(estimatedDamage, target);
                        if (lethalOnly && !lethal)
                            continue;

                        var choice = new FallbackDamageChoice(
                            spell,
                            semantic,
                            target,
                            plan,
                            estimatedDamage,
                            ScoreFallbackDamage(
                                semantic,
                                target,
                                plan,
                                spell,
                                estimatedDamage,
                                allowOffDominantElement));
                        if (IsFallbackChoiceAllowed(choice, allowOffDominantElement))
                            choices.Add(choice);
                    }

                    continue;
                }

                foreach (var enemy in enemies)
                {
                    var plan = FindCastPlan(spell.Id, enemy);
                    if (plan == null)
                        continue;
                    if (!WouldDamageHitTarget(
                        spell.Id,
                        enemy,
                        plan.CastCell,
                        plan.MoveCell ?? Fighter.Cell))
                    {
                        continue;
                    }
                    if (WouldHitAlly(spell.Id, plan.CastCell))
                        continue;
                    if (!CanCastByHistory(spell, plan.CastCell))
                        continue;
                    if (!CanUseFallbackPlan(spell, enemy, plan))
                        continue;

                    var estimatedDamage = EstimateDirectDamage(semantic, enemy);
                    var lethal = IsEstimatedLethal(estimatedDamage, enemy);
                    if (!AllowsSramDirectDamage(spell.Id, enemy, estimatedDamage, "fallback_damage"))
                        continue;

                    if (!lethal && lethalOnly)
                    {
                        TraceEliotropeDirectDamageDecision(spell.Id, enemy, estimatedDamage, false, "direct_non_lethal_rejected");
                        continue;
                    }

                    var choice = new FallbackDamageChoice(
                        spell,
                        semantic,
                        enemy,
                        plan,
                        estimatedDamage,
                        ScoreFallbackDamage(
                            semantic,
                            enemy,
                            plan,
                            spell,
                            estimatedDamage,
                            allowOffDominantElement));
                    if (IsFallbackChoiceAllowed(choice, allowOffDominantElement))
                        choices.Add(choice);
                }
            }

            var ordered = choices
                .OrderByDescending(choice => choice.Score)
                .ThenBy(choice => choice.Spell.Id)
                .ToList();
            if (!allowOffDominantElement)
            {
                ordered = ordered
                    .Where(choice => !IsOffDominantElementDamage(choice))
                    .ToList();
            }

            if (!preferDominantElement)
                return ordered;

            return PreferDominantElementFallbackChoices(
                ordered,
                choice => IsOffDominantElementDamage(choice))
                .ToList();
        }

        private bool IsFallbackChoiceAllowed(
            FallbackDamageChoice choice,
            bool allowOffDominantElement)
        {
            if (choice == null)
                return false;

            var candidate = BuildFallbackDamageCandidate(
                choice,
                allowOffDominantElement,
                allowUnsafeActionMove: false,
                reason: "fallback_damage");
            if (!SpecialSpellRuleRegistry.Instance.Allows(Context, candidate))
            {
                Context?.Trace?.Info(
                    "TurnPlan",
                    $"fallback spell#{choice.Spell.Id} skipped: special rule rejected");
                return false;
            }

            if (!AdventurerBreedPolicyRegistry.Instance
                .Resolve(Context != null ? Context.Breed : 0)
                .AllowsFallbackDamageChoice(Context, this, candidate))
            {
                Context?.Trace?.Info(
                    "TurnPlan",
                    $"fallback spell#{choice.Spell.Id} skipped: breed policy rejected");
                return false;
            }

            return true;
        }

        private bool IsOffDominantElementDamage(FallbackDamageChoice choice)
        {
            if (choice == null || Context == null)
                return false;

            var candidate = BuildFallbackDamageCandidate(
                choice,
                allowOffDominantElement: false,
                allowUnsafeActionMove: false,
                reason: "dominant element fallback filter");
            return DominantElementOffensePolicy.IsOffDominantElementDamage(
                Context,
                candidate,
                Context.AnalysisCache?.GetDominantElementSpellIds(
                    () => BreedElementPriorityRegistry.GetDominantElementSpells(Context))
                    ?? new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(Context)));
        }

        internal bool CanUseFallbackPlan(Spell spell, FightActor target, AdventurerCastPlan plan)
        {
            if (spell == null || plan == null)
                return false;

            if (plan.MoveCell != null
                && Context?.TurnCoordinator != null
                && !Context.TurnCoordinator.CanPlanMovement)
            {
                return false;
            }

            var candidate = new AdventurerCandidate
            {
                Spell = spell,
                SpellId = spell.Id,
                Target = target,
                CastCell = plan.CastCell
            };
            AdventurerContractOutcomeEvaluator.Instance.Evaluate(
                candidate,
                Context != null ? Context.Breed : PlayableBreedEnum.UNDEFINED,
                Fighter,
                target,
                plan.CastCell);
            return candidate.ContractOutcome == null || candidate.ContractOutcome.HasMeaningfulOutcome;
        }

        internal static IEnumerable<T> PreferDominantElementFallbackChoices<T>(
            IEnumerable<T> choices,
            Func<T, bool> isOffDominantElement)
        {
            var pool = (choices ?? Enumerable.Empty<T>()).ToList();
            if (isOffDominantElement == null
                || !pool.Any(choice => !isOffDominantElement(choice)))
            {
                return pool;
            }

            return pool.Where(choice => !isOffDominantElement(choice)).ToList();
        }

        internal static IEnumerable<T> SelectOffDominantFallbackChoices<T>(
            IEnumerable<T> choices,
            Func<T, bool> isOffDominantElement)
        {
            if (isOffDominantElement == null)
                return Enumerable.Empty<T>();

            return (choices ?? Enumerable.Empty<T>())
                .Where(choice => isOffDominantElement(choice))
                .ToList();
        }

        public bool TryCastFirstKnownDamage(
            IEnumerable<int> spellIds,
            string reason,
            bool allowOffDominantElement = false,
            bool lethalOnly = false,
            bool includeSelfCenteredDamage = false)
        {
            if (Fighter?.Spells == null || spellIds == null)
                return false;

            var enemies = GetPreferredEnemyTargets(Context)
                .Where(enemy => enemy.Cell != null)
                .ToList();
            if (enemies == null || enemies.Count == 0)
                return false;

            foreach (var spellId in spellIds)
            {
                var spell = Fighter.GetSpell(spellId);
                if (spell == null)
                    continue;

                var semantic = spell.Semantic ?? SpellSemanticCache.Get(spell);
                if (!IsDirectOffensiveSpell(spell.Id, semantic))
                    continue;
                if (spell.CurrentSpellLevel != null && spell.CurrentSpellLevel.ApCost > Fighter.AP)
                    continue;

                if (includeSelfCenteredDamage && IsSelfCenteredDamageSpell(semantic))
                {
                    if (TryExecuteSelfCenteredDamageSpell(
                        spell,
                        semantic,
                        enemies,
                        reason,
                        allowOffDominantElement,
                        lethalOnly,
                        allowMove: false,
                        allowUnsafeActionMove: false))
                    {
                        return true;
                    }

                    continue;
                }

                foreach (var enemy in enemies)
                {
                    var plan = FindCastPlan(spell.Id, enemy);
                    if (plan == null || plan.MovementCost != 0 || WouldHitAlly(spell.Id, plan.CastCell))
                        continue;

                    var estimatedDamage = EstimateDirectDamage(semantic, enemy);
                    var lethal = IsEstimatedLethal(estimatedDamage, enemy);
                    TraceEliotropeDirectDamageDecision(spell.Id, enemy, estimatedDamage, lethal, reason);
                    if (!AllowsSramDirectDamage(spell.Id, enemy, estimatedDamage, reason))
                        continue;

                    if (lethalOnly && !lethal && !AllowsEliotropeDirectFallback())
                        continue;

                    var apCost = spell.CurrentSpellLevel != null ? (int)spell.CurrentSpellLevel.ApCost : 0;
                    if ((Context?.Breed == PlayableBreedEnum.Feca
                            || Context?.Breed == PlayableBreedEnum.Roublard
                            || Context?.Breed == PlayableBreedEnum.Ouginak)
                        && plan.MoveCell != null
                        && Fighter.AP > apCost
                        && !lethal
                        && MovePathRisksTackle(plan.MoveCell))
                    {
                        continue;
                    }

                    if (Execute(new AdventurerCandidate
                    {
                        Spell = spell,
                        SpellId = spell.Id,
                        Semantic = semantic,
                        Target = enemy,
                        CastCell = plan.CastCell,
                        IsDamage = true,
                        AllowOffDominantElement = allowOffDominantElement,
                        AllowLowPayoffMove = true,
                        EstimatedDamage = estimatedDamage,
                        TargetLifePoints = enemy.LifePoints,
                        TargetMaxLifePoints = enemy.MaxLifePoints,
                        Reason = reason,
                        ApCost = apCost
                    }))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool TryExecuteSelfCenteredDamageSpell(
            Spell spell,
            SpellSemantic semantic,
            IReadOnlyList<FightActor> enemies,
            string reason,
            bool allowOffDominantElement,
            bool lethalOnly,
            bool allowMove,
            bool allowUnsafeActionMove)
        {
            foreach (var plan in FindSelfCenteredDamagePlans(spell))
            {
                if (!allowMove && plan.MovementCost != 0)
                    continue;

                var target = enemies.FirstOrDefault(enemy =>
                    WouldDamageHitTarget(spell.Id, enemy, plan.CastCell));
                if (target == null
                    || WouldHitAlly(spell.Id, plan.CastCell)
                    || !CanCastByHistory(spell, plan.CastCell)
                    || !CanUseFallbackPlan(spell, target, plan))
                {
                    continue;
                }

                var estimatedDamage = EstimateDirectDamage(semantic, target);
                var lethal = IsEstimatedLethal(estimatedDamage, target);
                if (lethalOnly && !lethal)
                    continue;

                if (Execute(new AdventurerCandidate
                {
                    Spell = spell,
                    SpellId = spell.Id,
                    Semantic = semantic,
                    Target = target,
                    CastCell = plan.CastCell,
                    MoveCell = plan.MoveCell,
                    MovementCost = plan.MovementCost,
                    IsDamage = true,
                    AllowOffDominantElement = allowOffDominantElement,
                    AllowLowPayoffMove = true,
                    AllowUnsafeActionMove = allowUnsafeActionMove,
                    EstimatedDamage = estimatedDamage,
                    TargetLifePoints = target.LifePoints,
                    TargetMaxLifePoints = target.MaxLifePoints,
                    Reason = reason,
                    ApCost = spell.CurrentSpellLevel != null ? (int)spell.CurrentSpellLevel.ApCost : 0
                }))
                {
                    return true;
                }
            }

            return false;
        }

        public bool HasDirectLethalDamage(bool allowOffDominantElement = true)
        {
            if (Fighter?.Spells == null)
                return false;

            var enemies = GetPreferredEnemyTargets(Context)
                .Where(enemy => enemy.Cell != null)
                .ToList();
            if (enemies == null || enemies.Count == 0)
                return false;

            return FindBestFallbackDamage(enemies, allowOffDominantElement, true) != null;
        }

        public bool TryCastFirstKnownDamageFromCurrentCell(
            IEnumerable<int> spellIds,
            string reason,
            bool allowOffDominantElement = false)
        {
            if (Fighter?.Spells == null || Fighter.Cell == null || spellIds == null)
                return false;

            var enemies = GetPreferredEnemyTargets(Context)
                .Where(enemy => enemy.Cell != null)
                .ToList();
            if (enemies == null || enemies.Count == 0)
                return false;

            foreach (var spellId in spellIds)
            {
                var spell = Fighter.GetSpell(spellId);
                if (spell == null)
                    continue;

                var semantic = spell.Semantic ?? SpellSemanticCache.Get(spell);
                if (!IsDirectOffensiveSpell(spell.Id, semantic)
                    || spell.CurrentSpellLevel == null
                    || spell.CurrentSpellLevel.ApCost > Fighter.AP)
                    continue;
                if (!allowOffDominantElement
                    && IsOffDominantElementDamage(spell.Id, semantic))
                    continue;

                foreach (var enemy in enemies)
                {
                    if (!CanCastOnCellFromCell(spellId, Fighter.Cell, enemy.Cell)
                        || WouldHitAlly(spellId, enemy.Cell))
                        continue;

                    // This is a direct-damage opportunity.  Going through
                    // TryCast() marks the proposal as a neutral utility cast
                    // (IsDamage=false), so the common planner can leave it
                    // unscored even though the hit is legal.  Keep the same
                    // damage flag and contract checks as the other damage
                    // helpers.
                    if (TryCastCore(
                            spellId,
                            enemy,
                            enemy.Cell,
                            reason,
                            damage: true,
                            allowFriendlyFire: false,
                            allowOffDominantElement: allowOffDominantElement))
                        return true;
                }
            }

            return false;
        }

        public bool TryCastFirstKnownDamageAfterMove(
            IEnumerable<int> spellIds,
            string reason,
            bool allowOffDominantElement = false,
            bool lethalOnly = false,
            bool allowUnsafeActionMove = false,
            bool includeSelfCenteredDamage = false)
        {
            if (Fighter?.Spells == null || spellIds == null)
                return false;

            var enemies = GetPreferredEnemyTargets(Context)
                .Where(enemy => enemy.Cell != null)
                .ToList();
            if (enemies == null || enemies.Count == 0)
                return false;

            foreach (var spellId in spellIds)
            {
                var spell = Fighter.GetSpell(spellId);
                if (spell == null)
                    continue;

                var semantic = spell.Semantic ?? SpellSemanticCache.Get(spell);
                if (!IsDirectOffensiveSpell(spell.Id, semantic))
                    continue;
                if (spell.CurrentSpellLevel != null && spell.CurrentSpellLevel.ApCost > Fighter.AP)
                    continue;

                if (includeSelfCenteredDamage && IsSelfCenteredDamageSpell(semantic))
                {
                    if (TryExecuteSelfCenteredDamageSpell(
                        spell,
                        semantic,
                        enemies,
                        reason,
                        allowOffDominantElement,
                        lethalOnly,
                        allowMove: true,
                        allowUnsafeActionMove: allowUnsafeActionMove))
                    {
                        return true;
                    }

                    continue;
                }

                foreach (var enemy in enemies)
                {
                    var plan = FindCastPlan(spell.Id, enemy);
                    if (plan == null)
                        continue;
                    if (WouldHitAlly(spell.Id, plan.CastCell))
                        continue;

                    var estimatedDamage = EstimateDirectDamage(semantic, enemy);
                    var lethal = IsEstimatedLethal(estimatedDamage, enemy);
                    TraceEliotropeDirectDamageDecision(spell.Id, enemy, estimatedDamage, lethal, reason);
                    if (!AllowsSramDirectDamage(spell.Id, enemy, estimatedDamage, reason))
                        continue;

                    if (lethalOnly && !lethal && !AllowsEliotropeDirectFallback())
                        continue;

                    if (Execute(new AdventurerCandidate
                    {
                        Spell = spell,
                        SpellId = spell.Id,
                        Semantic = semantic,
                        Target = enemy,
                        CastCell = plan.CastCell,
                        MoveCell = plan.MoveCell,
                        MovementCost = plan.MovementCost,
                        IsDamage = true,
                        AllowOffDominantElement = allowOffDominantElement,
                        AllowLowPayoffMove = true,
                        AllowUnsafeActionMove = allowUnsafeActionMove,
                        EstimatedDamage = estimatedDamage,
                        TargetLifePoints = enemy.LifePoints,
                        TargetMaxLifePoints = enemy.MaxLifePoints,
                        Reason = reason,
                        ApCost = spell.CurrentSpellLevel != null ? (int)spell.CurrentSpellLevel.ApCost : 0
                    }))
                    {
                        return true;
                    }

                }
            }

            return false;
        }

        public bool HasCurrentCellDirectDamage()
        {
            // Spell rules can ask this same question again. Stop that loop and
            // let the outer decision continue without this optional hint.
            if (s_currentCellDamageDepth > 0)
                return false;

            s_currentCellDamageDepth++;
            try
            {
                return HasCurrentCellDirectDamageCore();
            }
            finally
            {
                s_currentCellDamageDepth--;
            }
        }

        private bool HasCurrentCellDirectDamageCore()
        {
            if (Fighter?.Spells == null || Fighter.AP <= 0)
                return false;

            var enemies = GetPreferredEnemyTargets(Context)
                .Where(enemy => enemy.Cell != null)
                .ToList();
            if (enemies == null || enemies.Count == 0)
                return false;

            foreach (var spell in OrderFallbackDamageSpells(Fighter.Spells.Values.Where(spell => spell != null)))
            {
                var semantic = spell.Semantic ?? SpellSemanticCache.Get(spell);
                if (!IsDirectOffensiveSpell(spell.Id, semantic))
                    continue;
                if (spell.CurrentSpellLevel != null && spell.CurrentSpellLevel.ApCost > Fighter.AP)
                    continue;

                if (IsSelfCenteredDamageSpell(semantic))
                {
                    var selfPlan = FindCastPlanOnCell(spell.Id, Fighter.Cell);
                    var hitEnemy = enemies.FirstOrDefault(enemy =>
                        WouldDamageHitTarget(spell.Id, enemy, Fighter.Cell));
                    if (selfPlan == null
                        || selfPlan.MovementCost != 0
                        || hitEnemy == null
                        || !CanUseFallbackPlan(spell, hitEnemy, selfPlan)
                        || WouldHitAlly(spell.Id, Fighter.Cell))
                    {
                        continue;
                    }

                    var selfCandidate = new AdventurerCandidate
                    {
                        Spell = spell,
                        SpellId = spell.Id,
                        Semantic = semantic,
                        CastCell = Fighter.Cell,
                        IsDamage = true,
                        ApCost = spell.CurrentSpellLevel != null ? (int)spell.CurrentSpellLevel.ApCost : 0,
                        EstimatedDamage = EstimateDirectDamage(semantic)
                    };

                    var dominantSpells = BreedElementPriorityRegistry.GetDominantElementSpells(Context);
                    if (!DominantElementOffensePolicy.IsOffDominantElementDamage(
                            Context,
                            selfCandidate,
                            dominantSpells)
                        && SpecialSpellRuleRegistry.Instance.Allows(Context, selfCandidate))
                        return true;

                    continue;
                }

                foreach (var enemy in enemies)
                {
                    var plan = FindCastPlan(spell.Id, enemy);
                    if (plan == null
                        || plan.MovementCost != 0
                        || WouldHitAlly(spell.Id, plan.CastCell))
                        continue;

                    // This check is used before the rotation decides whether it
                    // must move. It must use the same spell rules as execution;
                    // otherwise conditional spells such as Huppermage's 5835
                    // look like direct damage and block LOS repositioning.
                    var candidate = new AdventurerCandidate
                    {
                        Spell = spell,
                        SpellId = spell.Id,
                        Semantic = semantic,
                        Target = enemy,
                        CastCell = plan.CastCell,
                        IsDamage = true,
                        ApCost = spell.CurrentSpellLevel != null ? (int)spell.CurrentSpellLevel.ApCost : 0,
                        EstimatedDamage = EstimateDirectDamage(semantic)
                    };

                    if (!ShouldTreatCurrentCellDamageAsAvailable(
                            WouldDamageHitTarget(spell.Id, enemy, plan.CastCell),
                            CanUseFallbackPlan(spell, enemy, plan),
                            AllowsEliotropeDirectDamage(candidate))
                        || !AllowsSramDirectDamage(
                            spell.Id,
                            enemy,
                            candidate.EstimatedDamage,
                            "stay_invisible"))
                    {
                        continue;
                    }

                    var dominantSpells = BreedElementPriorityRegistry.GetDominantElementSpells(Context);
                    if (!DominantElementOffensePolicy.IsOffDominantElementDamage(
                            Context,
                            candidate,
                            dominantSpells)
                        && SpecialSpellRuleRegistry.Instance.Allows(Context, candidate))
                        return true;
                }
            }

            return false;
        }

        internal static bool ShouldTreatCurrentCellDamageAsAvailable(
            bool zoneHitsTarget,
            bool contractHasMeaningfulOutcome,
            bool executionAllowsDamage = true)
        {
            return zoneHitsTarget
                && contractHasMeaningfulOutcome
                && executionAllowsDamage;
        }

        public bool HasLowProgressionSpellbook()
        {
            if (Fighter == null)
                return false;

            if (Fighter.Level <= 30)
                return true;

            return GetKnownSpellFacts().Count(entry => entry?.Semantic != null) <= 12;
        }

        private double ScoreFallbackDamage(
            SpellSemantic semantic,
            FightActor target,
            AdventurerCastPlan plan,
            Spell spell,
            int estimatedDamage,
            bool allowFullOffDominantScore)
        {
            if (semantic == null || target == null || plan == null)
                return double.MinValue;

            var damage = Math.Max(0, estimatedDamage);
            var usefulDamage = Math.Min(damage, target.LifePoints > 0 ? target.LifePoints : damage);
            var overkill = Math.Max(0d, damage - Math.Max(0, target.LifePoints));
            var score = usefulDamage - overkill * 0.35d;

            if (target.LifePoints > 0 && damage >= target.LifePoints)
                score += 85d;

            score -= plan.MovementCost * 35d;
            if (plan.MovementCost == 0)
                score += 25d;

            // Align the fallback with the breed rotation order and penalize
            // expensive spells at equal damage, so it stops landing on the
            // same self-centered spell every time (e.g. Iop Epée Divine).
            if (spell != null)
            {
                score -= (spell.CurrentSpellLevel != null ? (int)spell.CurrentSpellLevel.ApCost : 1) * 6d;
            }

            if (semantic.IsControl)
                score += Math.Min(18d, 5d + target.AP + target.MP);

            return AdjustFallbackDamageScoreForElement(
                score,
                IsOffDominantElementDamage(spell != null ? spell.Id : 0, semantic),
                allowFullOffDominantScore);
        }

        internal static double AdjustFallbackDamageScoreForElement(
            double score,
            bool isOffDominantElement,
            bool allowFullOffDominantScore)
        {
            if (!isOffDominantElement || allowFullOffDominantScore || score <= 0d)
                return score;

            return score * 0.25d;
        }

        private bool CanCastByHistory(Spell spell, Cell castCell)
        {
            // Skip spells that already hit their per-turn / per-target / cooldown
            // limit this turn: the runtime would refuse them and burn a replan.
            if (spell?.CurrentSpellLevel == null || Fighter?.SpellHistory == null)
                return true;

            return Fighter.SpellHistory.CanCastSpell(spell.CurrentSpellLevel, castCell ?? Fighter.Cell);
        }

        internal bool CanCastByHistory(int spellId, Cell castCell)
        {
            return CanCastByHistory(Fighter?.GetSpell(spellId), castCell);
        }

        private int EstimateDirectDamage(SpellSemantic semantic, FightActor target = null)
        {
            return semantic != null
                ? Math.Max(0, AdventurerDamageEstimator.Estimate(semantic, Fighter, target))
                : 0;
        }

        private static bool IsEstimatedLethal(int estimatedDamage, FightActor target)
        {
            return target != null && target.LifePoints > 0 && estimatedDamage >= target.LifePoints;
        }

        private static bool IsCandidateLethal(AdventurerCandidate candidate)
        {
            if (candidate == null)
                return false;

            var targetLife = candidate.Target != null
                ? candidate.Target.LifePoints
                : candidate.TargetLifePoints;
            return targetLife > 0 && candidate.EstimatedDamage >= targetLife;
        }

        private bool IsFightEndingLethal(AdventurerCandidate candidate)
        {
            if (!IsCandidateLethal(candidate))
                return false;

            var aliveEnemies = Context?.Enemies?
                .Count(enemy => enemy != null && enemy.IsAlive());
            return aliveEnemies.GetValueOrDefault() <= 1;
        }

        private bool RejectsUnsafeFullMoveDamage(AdventurerCandidate candidate)
        {
            var semantic = candidate?.Semantic ?? GetSemanticForSpell(candidate?.SpellId ?? 0);
            var affectsEnemy = candidate != null
                && (candidate.IsDamage
                    || candidate.IsControl
                    || candidate.IsDebuff
                    || candidate.EstimatedDamage > 0
                    || Context?.Breed == PlayableBreedEnum.Ouginak
                        && candidate.SpellId == 8310
                        && Fighter != null
                        && candidate.MovementCost >= Fighter.MP
                    || semantic != null && (semantic.IsAttack || semantic.IsControl || semantic.IsDebuff));

            if (Context == null
                || candidate == null
                || !affectsEnemy
                || candidate.MoveCell == null
                || Fighter == null
                || Fighter.MP <= 0)
            {
                return false;
            }

            if (IsRequiredAttackMove(candidate))
                return false;

            var policy = AdventurerBreedPolicyRegistry.Instance.Resolve(Context.Breed);
            if (policy?.MovementPolicy == null)
                return false;

            policy.MovementPolicy.ScoreCandidate(Context, candidate);
            double finalCellScore;
            string finalCellReason;
            var unsafeFinalCell = policy.MovementPolicy.IsUnsafeFinalCell(
                Context,
                candidate.MoveCell,
                out finalCellScore,
                out finalCellReason);
            var rawUnsafeFinalCell = finalCellScore < 0d
                && (string.Equals(finalCellReason, "retreat", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(finalCellReason, "line_of_sight_break", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(finalCellReason, "avoid_portal_cell", StringComparison.OrdinalIgnoreCase));
            var finalEnemyDistance = DistanceToNearestEnemy(candidate.MoveCell);
            if (AllowsHuppermageWaterAttackMove(candidate, finalEnemyDistance))
                return false;

            var tolerableRangedBlockerCell = unsafeFinalCell
                && string.Equals(finalCellReason, "blocker", StringComparison.OrdinalIgnoreCase)
                && finalCellScore > -25d
                && finalEnemyDistance > 1;
            if (tolerableRangedBlockerCell)
                unsafeFinalCell = false;

            var movementPolicyRejectsFinalCell = string.Equals(candidate.MovementReason, "retreat", StringComparison.OrdinalIgnoreCase)
                && candidate.MovementCost >= Math.Max(1, Fighter.MP - 1)
                && finalEnemyDistance >= 0
                && finalEnemyDistance < policy.MovementPolicy.GetEffectiveMinDistance(Context);
            var postCastMovementRejectsFinalCell = candidate.MovementCost > 0
                && string.Equals(candidate.MovementReason, "retreat", StringComparison.OrdinalIgnoreCase)
                && !IsFightEndingLethal(candidate)
                && semantic != null
                && (semantic.HasCapability(SpellCapability.Pulls)
                    || semantic.HasCapability(SpellCapability.Attracts)
                    || semantic.Movements.Any(movement => movement.Type == MovementType.Advance));

            if (!unsafeFinalCell && !rawUnsafeFinalCell && !movementPolicyRejectsFinalCell && !postCastMovementRejectsFinalCell)
                return false;

            var key = string.Format(
                "{0}:{1}:{2}",
                candidate.SpellId,
                candidate.Target != null ? candidate.Target.Id : 0,
                candidate.MoveCell != null ? candidate.MoveCell.Id : 0);
            if (m_unsafeFullMoveTraceKeys.Add(key))
            {
                Context.Trace?.Info(
                    "Move",
                    $"planner move for spell#{candidate.SpellId} skipped: action move ends unsafe score={finalCellScore:0.0} reason={finalCellReason}");
            }

            return true;
        }

        private bool AllowsHuppermageWaterAttackMove(AdventurerCandidate candidate, int finalEnemyDistance)
        {
            return Context?.Breed == PlayableBreedEnum.Huppermage
                && Context.DominantElement == AdventurerElement.Water
                && candidate != null
                && candidate.IsDamage
                && candidate.EstimatedDamage > 0
                && finalEnemyDistance >= 1;
        }

        private int DistanceToNearestEnemy(Cell cell)
        {
            if (cell == null)
                return -1;

            var point = new MapPoint(cell);
            var nearest = long.MaxValue;
            foreach (var enemy in Context?.Enemies ?? Enumerable.Empty<FightActor>())
            {
                if (enemy == null || !enemy.IsAlive() || enemy.Cell == null)
                    continue;

                nearest = Math.Min(nearest, point.ManhattanDistanceTo(enemy.Position.Point));
            }

            return nearest == long.MaxValue ? -1 : (int)nearest;
        }

        private bool IsDefensiveRetreat(Cell destination)
        {
            // Retreating along the path just taken is not an oscillation when
            // the current cell is under enemy contact and the destination
            // steps away: that is plain kiting, not ping-pong.
            if (destination == null || Fighter?.Cell == null)
                return false;

            var nearestHere = DistanceToNearestEnemy(Fighter.Cell);
            if (nearestHere < 0 || nearestHere > 2)
                return false;

            return DistanceToNearestEnemy(destination) > nearestHere;
        }

        private bool CandidateRequiresMove(AdventurerCandidate candidate)
        {
            return candidate != null
                && candidate.MoveCell != null
                && Fighter?.Cell != null
                && candidate.MoveCell.Id != Fighter.Cell.Id;
        }

        private void TraceRejectedMoveOnce(AdventurerCandidate candidate, string reason)
        {
            if (candidate == null)
                return;

            var key = string.Format(
                "{0}:{1}:{2}:{3}",
                candidate.SpellId,
                candidate.Target != null ? candidate.Target.Id : 0,
                candidate.MoveCell != null ? candidate.MoveCell.Id : -1,
                reason ?? string.Empty);
            if (m_rejectedMoveTraceKeys.Add(key))
                Context?.Trace?.Info("Move", $"planner move for spell#{candidate.SpellId} skipped: {reason}");
        }

        private void TraceCastFailedOnce(int spellId, FightActor target, Cell cell, string reason)
        {
            var key = string.Format(
                "{0}:{1}:{2}:{3}",
                spellId,
                target != null ? target.Id : 0,
                cell != null ? cell.Id : -1,
                reason ?? string.Empty);
            if (m_rejectedCastTraceKeys.Add(key))
                Context?.Trace?.CastFailed(spellId, GetSpellName(spellId), reason);
        }

        private bool AllowsEliotropeDirectDamage(AdventurerCandidate candidate)
        {
            if (Context?.Breed != PlayableBreedEnum.Eliotrope
                || candidate == null
                || !candidate.IsDamage
                || candidate.IsPortalRouted)
            {
                return true;
            }

            var targetLife = candidate.Target != null
                ? candidate.Target.LifePoints
                : candidate.TargetLifePoints;
            var lethal = targetLife > 0 && candidate.EstimatedDamage >= targetLife;
            var allowed = CanUseEliotropeDamage(
                candidate.IsPortalRouted,
                lethal,
                AllowsEliotropeDirectFallback());

            // The combat-runtime oracle only accepts a direct Eliotrope hit
            // when the turn trace names the fallback. Opening the door through
            // AllowsEliotropeDirectFallback without labelling it left every
            // legitimate recovery cast reported as
            // ELIOTROPE_DIRECT_ATTACK_WITHOUT_PORTAL.
            var traceReason = allowed
                ? candidate.IsPortalRouted
                    ? "portal_routed"
                    : "direct_non_lethal_fallback recovery=direct_damage"
                : lethal
                    ? "direct_lethal_rejected_portal_only"
                    : "direct_non_lethal_rejected";

            TraceEliotropeDirectDamageDecision(
                candidate.SpellId,
                candidate.Target,
                candidate.EstimatedDamage,
                lethal,
                traceReason);
            return allowed;
        }

        internal static bool CanUseEliotropeDamage(
            bool isPortalRouted,
            bool isLethal,
            bool directFallbackAllowed = false)
        {
            // Routed damage remains the normal path. A direct hit is legal only
            // after the portal controller has proved that this turn has no safe
            // routed shot, setup, or neutralisation left to execute.
            return isPortalRouted || directFallbackAllowed;
        }

        internal static bool IsExecutableDirectDamageOpportunity(
            PlayableBreedEnum breed,
            bool isPortalRouted,
            bool isLethal,
            bool passesRuntimeChecks,
            bool directFallbackAllowed = false)
        {
            return passesRuntimeChecks
                && (breed != PlayableBreedEnum.Eliotrope
                    || CanUseEliotropeDamage(isPortalRouted, isLethal, directFallbackAllowed));
        }

        private bool AllowsSramDirectDamage(AdventurerCandidate candidate)
        {
            if (candidate == null || !candidate.IsDamage)
                return true;

            return AllowsSramDirectDamage(
                candidate.SpellId,
                candidate.Target,
                candidate.EstimatedDamage,
                candidate.Reason);
        }

        private bool AllowsSadidaSoothingBramble(int spellId, FightActor target)
        {
            if (Context?.Breed != PlayableBreedEnum.Sadida || spellId != 13525)
                return true;

            return target != null
                && Context.Fighter != null
                && target.Id != Context.Fighter.Id
                && Context.Enemies != null
                && !Context.Enemies.Contains(target)
                && target.LifePoints < target.MaxLifePoints
                && target.MaxLifePoints - target.LifePoints >= 120;
        }

        private bool AllowsSramDirectDamage(int spellId, FightActor target, int estimatedDamage, string requestedReason)
        {
            if (Context?.Breed != PlayableBreedEnum.Sram)
                return true;

            var phase = SramPhaseController.GetPhase(Context);
            if (IsSramPoisonSpell(spellId))
            {
                var allowed = SramAdventurerPolicy.IsPoisonAllowed(
                    Context.DominantElement,
                    phase);
                if (allowed)
                    Context?.Trace?.Info("Sram", $"spell={spellId} preserves_invisibility=true reason=poison");
                return allowed;
            }

            var targetLife = target != null ? target.LifePoints : 0;
            var lethal = targetLife > 0 && estimatedDamage >= targetLife;
            var phaseAllowsReveal = SramPhaseController.AllowsDirectDamage(
                phase,
                targetLife,
                estimatedDamage);
            if (phaseAllowsReveal && IsSramInvisible())
                TraceSramInvisibilityBreak(
                    spellId,
                    target,
                    estimatedDamage,
                    lethal ? "reveal_lethal" : "reveal_direct_phase");

            return phaseAllowsReveal;
        }

        private bool IsSramInvisible()
        {
            return Fighter != null
                && Fighter.VisibleState == GameActionFightInvisibilityStateEnum.INVISIBLE;
        }

        private static bool IsSramRevealBurst(int spellId, int targetLife, int estimatedDamage)
        {
            if (targetLife <= 0 || estimatedDamage <= 0)
                return false;

            return (spellId == 76 || spellId == 9813 || spellId == 9801 || spellId == 9807)
                && estimatedDamage >= Math.Max(120, targetLife * 0.60d);
        }

        private static bool IsSramPoisonSpell(int spellId)
        {
            return spellId == 66 || spellId == 9796 || spellId == 9803;
        }

        private void TraceSramInvisibilityBreak(int spellId, FightActor target, int estimatedDamage, string reason)
        {
            if (Context?.Breed != PlayableBreedEnum.Sram)
                return;

            var targetLife = target != null ? target.LifePoints : 0;
            var key = string.Format(
                "{0}:{1}:{2}:{3}:{4}",
                spellId,
                target != null ? target.Id : 0,
                targetLife,
                estimatedDamage,
                reason ?? string.Empty);
            if (!m_sramInvisibilityTraceKeys.Add(key))
                return;

            Context.Trace.Info(
                "Sram",
                string.Format(
                    "spell={0} spell#{1} breaks_invisibility=true targetLife={2} estimatedDamage={3} reason={4}",
                    GetSpellName(spellId) ?? "unknown",
                    spellId,
                    targetLife,
                    estimatedDamage,
                    reason));
        }

        private bool AllowsEliotropeDirectFallback()
        {
            return EliotropePortalController.AllowsDirectFallback(Context);
        }

        private int CountTeamActivePortals()
        {
            if (Fighter?.Fight == null)
                return 0;

            return Fighter.Fight.GetTriggers()
                .OfType<Portal>()
                .Count(portal => portal.Caster?.Team == Fighter.Team
                    && portal.IsActive
                    && portal.CenterCell != null
                    && Fighter.Fight.GetOneFighter(portal.CenterCell) == null);
        }

        private void TraceEliotropeDirectDamageDecision(int spellId, FightActor target, int estimatedDamage, bool directLethal, string reason)
        {
            if (Context?.Breed != PlayableBreedEnum.Eliotrope)
                return;

            var traceReason = directLethal ? "direct_lethal_only" : reason;
            if (!directLethal
                && traceReason != null
                && traceReason.IndexOf("rejected", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return;
            }

            var key = string.Format(
                "{0}:{1}:{2}:{3}",
                spellId,
                target != null ? target.Id : 0,
                directLethal ? 1 : 0,
                traceReason ?? string.Empty);
            if (!m_eliotropeDirectDamageTraceKeys.Add(key))
                return;

            Context.Trace.Info(
                "Eliotrope",
                string.Format(
                    "direct_lethal={0} spell#{1} targetLife={2} estimatedDamage={3} reason={4}",
                    directLethal ? "true" : "false",
                    spellId,
                    target != null ? target.LifePoints : 0,
                    estimatedDamage,
                    traceReason));
        }

        internal sealed class FallbackDamageChoice
        {
            public FallbackDamageChoice(Spell spell, SpellSemantic semantic, FightActor target, AdventurerCastPlan plan, int estimatedDamage, double score)
            {
                Spell = spell;
                Semantic = semantic;
                Target = target;
                Plan = plan;
                EstimatedDamage = estimatedDamage;
                Score = score;
            }

            public Spell Spell { get; private set; }

            public SpellSemantic Semantic { get; private set; }

            public FightActor Target { get; private set; }

            public AdventurerCastPlan Plan { get; private set; }

            public int EstimatedDamage { get; private set; }

            public double Score { get; private set; }
        }

        private sealed class CastMoveChoice
        {
            public CastMoveChoice(AdventurerCastPlan plan, bool unsafeCell, double safetyScore, string reason, long targetDistance)
            {
                Plan = plan;
                Unsafe = unsafeCell;
                SafetyScore = safetyScore;
                Reason = reason;
                TargetDistance = targetDistance;
            }

            public AdventurerCastPlan Plan { get; private set; }

            public bool Unsafe { get; private set; }

            public double SafetyScore { get; private set; }

            public string Reason { get; private set; }

            public long TargetDistance { get; private set; }
        }

        private IEnumerable<Spell> OrderFallbackDamageSpells(IEnumerable<Spell> spells)
        {
            var list = (spells ?? Enumerable.Empty<Spell>()).ToList();

            var ordered = BreedElementPriorityRegistry.GetOrderedSpells(Context).ToList();
            if (ordered.Count == 0)
                return list.OrderBy(spell => spell.Id);

            return list
                .OrderBy(spell =>
                {
                    var index = ordered.IndexOf(spell.Id);
                    return index < 0 ? int.MaxValue : index;
                })
                .ThenBy(spell => spell.Id);
        }

        private bool IsOffDominantElementDamage(int spellId, SpellSemantic semantic)
        {
            if (Context == null)
                return false;

            var dominantSpells = Context?.AnalysisCache?.GetDominantElementSpellIds(
                () => BreedElementPriorityRegistry.GetDominantElementSpells(Context))
                ?? new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(Context));
            return IsOffDominantElementDamage(
                Context.DominantElement,
                dominantSpells,
                spellId,
                semantic);
        }

        private bool ShouldRejectOffDominantDamage(AdventurerCandidate candidate)
        {
            if (candidate == null
                || !candidate.IsDamage
                || candidate.Semantic == null
                || !DominantElementOffensePolicy.IsOffDominantElementDamage(
                    Context,
                    candidate,
                    Context?.AnalysisCache?.GetDominantElementSpellIds(
                        () => BreedElementPriorityRegistry.GetDominantElementSpells(Context))
                        ?? new HashSet<int>(BreedElementPriorityRegistry.GetDominantElementSpells(Context))))
            {
                return false;
            }

            if (DominantElementOffensePolicy.AllowsException(Context, candidate))
                return false;

            return true;
        }

        internal static bool IsOffDominantElementDamage(
            AdventurerElement dominantElement,
            IEnumerable<int> dominantSpellIds,
            int spellId,
            SpellSemantic semantic)
        {
            return DominantElementOffensePolicy.IsOffDominantElementDamage(
                dominantElement,
                dominantSpellIds,
                spellId,
                semantic);
        }

        public bool TryCastBuff(int spellId, FightActor target, string reason)
        {
            return TryCastCore(spellId, target, target?.Cell, reason, false, false);
        }

        public bool TryCastSelfBuff(int spellId, string reason)
        {
            return TryCastSelfBuff(spellId, reason, 0d);
        }

        /// <summary>
        /// Lets a class module carry the payoff it already proved while
        /// simulating a state change (for example Pandawa's Bombance burst).
        /// The common planner still decides whether the setup beats a direct
        /// hit; it just no longer throws away the module's proof.
        /// </summary>
        public bool TryCastSelfBuff(int spellId, string reason, double followUpScore)
        {
            if (IsCollectingIntents && followUpScore > 0d)
            {
                var candidate = new AdventurerCandidate
                {
                    SpellId = spellId,
                    Target = Fighter,
                    CastCell = Fighter?.Cell,
                    Reason = reason,
                    IsBuff = true,
                    IsSetup = true,
                    FollowUpScore = followUpScore,
                    MechanicPayoffEvaluated = true,
                    MechanicPayoffScore = followUpScore,
                    MechanicPayoffReason = reason
                };
                PopulateCandidateFacts(candidate);
                return Execute(candidate);
            }

            return TryCastCore(spellId, Fighter, Fighter?.Cell, reason, false, false);
        }

        public bool TryCastHeal(int spellId, FightActor target, string reason)
        {
            return TryCastCore(spellId, target, target?.Cell, reason, false, false);
        }

        public bool TryMoveToCastRange(int spellId, FightActor target)
        {
            if (IsTestMode)
            {
                var moved = m_reachableTestSpells.Contains(spellId);
                Context?.Trace?.Info("Move", moved ? $"moved for spell#{spellId}" : $"failed move for spell#{spellId}");
                return moved;
            }

            if (Fighter == null || target == null || !Fighter.CanMove())
                return false;

            if (Context?.Breed == PlayableBreedEnum.Osamodas
                && Fighter.AP > 0
                && Fighter.MP >= 5
                && HasCurrentCellDirectDamage())
            {
                Context?.Trace?.Info("Move", $"move to cast spell#{spellId} skipped: Osamodas avoids full-AP approach with tackle risk");
                return false;
            }

            var movementPolicy = Context != null
                ? AdventurerBreedPolicyRegistry.Instance.Resolve(Context.Breed)?.MovementPolicy
                : null;
            var spellFacts = GetKnownSpellFacts()
                .FirstOrDefault(facts => facts != null && facts.SpellId == spellId);
            Cell moveCell;
            string moveReason;
            if (movementPolicy == null
                || spellFacts == null
                || !movementPolicy.TryFindTargetProgressCell(
                    Context,
                    this,
                    target,
                    spellFacts,
                    out moveCell,
                    out moveReason)
                || moveCell == null
                || moveCell.Id == Fighter.Cell?.Id)
            {
                Context?.Trace?.Info("MovePolicy", $"move to cast spell#{spellId} skipped: no policy cell");
                return false;
            }

            return TryMoveToCell(moveCell, moveReason ?? $"move to cast spell#{spellId}");
        }

        public bool TryMoveNear(FightActor target, int minDistance, int maxDistance)
        {
            if (Fighter == null || target == null)
                return false;

            var distance = Fighter.Position.Point.ManhattanDistanceTo(target.Position.Point);
            if (distance >= minDistance && distance <= maxDistance)
                return true;

            if (Context?.Breed == PlayableBreedEnum.Roublard && HasOwnedBombWall())
            {
                Context?.Trace?.Info("Move", $"keep distance {minDistance}-{maxDistance} skipped: owned bomb wall active");
                return false;
            }

            var movementPolicy = Context != null
                ? AdventurerBreedPolicyRegistry.Instance.Resolve(Context.Breed)?.MovementPolicy
                : null;
            Cell moveCell;
            string moveReason;
            if (movementPolicy == null
                || !movementPolicy.TryFindReengageCell(Context, out moveCell, out moveReason)
                || moveCell == null
                || moveCell.Id == Fighter.Cell?.Id)
            {
                Context?.Trace?.Info("MovePolicy", $"keep distance {minDistance}-{maxDistance} skipped: no policy cell");
                return false;
            }

            return TryMoveToCell(moveCell, moveReason ?? $"keep distance {minDistance}-{maxDistance}");
        }

        public bool TryMoveTowardEnemy(FightActor target)
        {
            if (Fighter == null || target == null || !Fighter.CanMove())
                return false;

            if (Context?.Breed == PlayableBreedEnum.Ouginak && Fighter.AP > 7 && HasCurrentCellDirectDamage())
            {
                Context?.Trace?.Info("Move", "engage fallback rejected: Ouginak avoids pure approach with AP remaining");
                return false;
            }

            if (Context?.Breed == PlayableBreedEnum.Osamodas
                && Fighter.AP > 0
                && Fighter.MP >= 5
                && HasCurrentCellDirectDamage())
            {
                Context?.Trace?.Info("Move", "engage move skipped: Osamodas avoids full-AP approach with tackle risk");
                return false;
            }

            if (Context?.Breed == PlayableBreedEnum.Roublard && HasOwnedBombWall())
            {
                Context?.Trace?.Info("Move", "engage move skipped: owned bomb wall active");
                return false;
            }

            var movementPolicy = Context != null
                ? AdventurerBreedPolicyRegistry.Instance.Resolve(Context.Breed)?.MovementPolicy
                : null;
            if (movementPolicy != null && movementPolicy.TryFindReengageCell(Context, out var reengageCell, out var reengageReason))
                return TryMoveToCell(reengageCell, reengageReason ?? "reengage", allowTackleRiskWithRemainingAp: false);

            if (movementPolicy != null
                && (Context?.Breed == PlayableBreedEnum.Feca
                    || Context?.Breed == PlayableBreedEnum.Huppermage
                    || Context?.Breed == PlayableBreedEnum.Sadida)
                && movementPolicy.TryFindProgressCell(Context, out var progressCell, out var progressReason))
            {
                return TryMoveToCell(progressCell, progressReason ?? "progress_reengage", allowTackleRiskWithRemainingAp: false);
            }

            if (movementPolicy != null)
            {
                Context?.Trace?.Info("Move", "engage move skipped: no safe reengage cell");
                return false;
            }

            Context?.Trace?.Info("MovePolicy", "engage move skipped: no policy cell");
            return false;
        }

        public bool EndTurnAtBestDistance(FightActor target, int minDistance, int maxDistance)
        {
            if (Fighter == null || target == null)
            {
                Context?.Trace?.Move(0, $"keep distance {minDistance}-{maxDistance}", true);
                return true;
            }

            if (HasTackleRiskWithRemainingAp())
            {
                Context?.Trace?.Info("MovePolicy", $"keep distance {minDistance}-{maxDistance} skipped: tackle risk with AP remaining");
                return false;
            }

            if (Fighter.AP > 0 && HasCurrentCellDirectDamage())
            {
                Context?.Trace?.Info("MovePolicy", $"keep distance {minDistance}-{maxDistance} skipped: current-cell damage with AP remaining");
                return false;
            }

            var reason = $"keep distance {minDistance}-{maxDistance}";
            var moved = RunMove(
                new AdventurerStayInRangeAction(Fighter, minDistance, maxDistance, true),
                reason);
            if (moved)
                Context?.Trace?.Move(Fighter.Cell.Id, reason, true);
            else
                Context?.Trace?.MoveFailed(Fighter.Cell.Id, reason);
            return moved;
        }

        public bool EndTurnAtBestDistanceAvoidingOwnedBombWalls(FightActor target, int minDistance, int maxDistance)
        {
            if (Fighter == null || target == null || Fighter.Fight == null || Fighter.Cell == null)
            {
                Context?.Trace?.Move(0, $"keep distance {minDistance}-{maxDistance} avoid bomb walls", true);
                return true;
            }

            if (!HasActiveOwnedBomb())
                return EndTurnAtBestDistance(target, minDistance, maxDistance);

            var currentDistance = Fighter.Position.Point.ManhattanDistanceTo(target.Position.Point);
            if (currentDistance >= minDistance
                && currentDistance <= maxDistance
                && !IsOwnedBombUnsafeCell(Fighter.Cell))
            {
                Context?.Trace?.Move(Fighter.Cell.Id, $"keep distance {minDistance}-{maxDistance} avoid bomb walls", true);
                return true;
            }

            if (!Fighter.CanMove())
                return false;

            if (Fighter.AP > 0 && HasCurrentCellDirectDamage())
            {
                Context?.Trace?.Info("MovePolicy", $"keep distance {minDistance}-{maxDistance} avoid bomb walls skipped: current-cell damage with AP remaining");
                return false;
            }

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter));
            var candidates = new LozengeSet(target.Position.Point, maxDistance, minDistance)
                .EnumerateValidPoints()
                .Where(point => point.CellId >= 0 && point.CellId < Fighter.Fight.Map.Cells.Length)
                .Select(point => Fighter.Fight.Map.Cells[point.CellId])
                .Where(cell => cell != null)
                .Where(cell => !IsOwnedBombUnsafeCell(cell))
                .OrderBy(cell => new MapPoint(cell).ManhattanDistanceTo(Fighter.Position.Point))
                .ThenBy(cell => cell.Id)
                .ToArray();

            foreach (var cell in candidates)
            {
                var path = pathfinder.FindPath(Fighter.Cell.Id, cell.Id, false, Fighter.MP);
                if (path == null || path.IsEmpty() || path.EndCell?.Id != cell.Id || path.MPCost > Fighter.MP)
                    continue;

                if (path.Cells.Skip(1).Any(IsOwnedBombUnsafeCell))
                    continue;

                var moved = RunMove(new AdventurerMoveAction(Fighter, cell), $"keep distance {minDistance}-{maxDistance} avoid bomb walls");
                if (moved)
                {
                    Context?.Trace?.Move(
                        Fighter.Cell.Id,
                        $"keep distance {minDistance}-{maxDistance} avoid bomb walls",
                        true);
                }
                else
                {
                    Context?.Trace?.MoveFailed(
                        Fighter.Cell.Id,
                        $"keep distance {minDistance}-{maxDistance} avoid bomb walls");
                }
                return moved;
            }

            Context?.Trace?.Info("MovePolicy", "no safe Roublard end move outside owned bomb hazards");
            return false;
        }

        public bool EndTurnSafe(bool allowTackleRiskWithRemainingAp = false)
        {
            if (IsCollectingIntents)
            {
                Context?.Trace?.Info("Intent", "safe end movement deferred to the common planner");
                return true;
            }

            if (Fighter == null)
            {
                Context?.Trace?.Move(0, "safe fallback", true);
                return true;
            }

            var fleeCell = Fighter.Brain?.Environment?.GetCellToFlee();
            if (fleeCell == null)
            {
                Context?.Trace?.Info("MovePolicy", "safe fallback skipped: no reachable cell");
                return false;
            }

            var moved = fleeCell.Id == Fighter.Cell.Id
                || TryMoveToCell(
                    fleeCell,
                    "safe fallback",
                    allowTackleRiskWithRemainingAp: allowTackleRiskWithRemainingAp,
                    traceFailedMove: false);
            if (moved)
                Context?.Trace?.Move(Fighter.Cell.Id, "safe fallback", true);
            else
                Context?.Trace?.Info("MovePolicy", "safe fallback skipped");
            return moved;
        }

        public bool TryMoveToCell(
            Cell cell,
            string reason,
            bool allowTackleRiskWithRemainingAp = false,
            bool traceFailedMove = true,
            bool allowTacticalDamageMove = false,
            bool allowBoundAction = false,
            bool allowTeamPortalTraversal = false,
            bool allowPartialMove = true)
        {
            if (Fighter == null || cell == null)
                return false;

            if (Fighter.Cell != null && Fighter.Cell.Id == cell.Id)
            {
                if (IsCollectingIntents)
                    Context?.Trace?.Info("Intent", $"movement already at cell={cell.Id} reason={reason}");
                else
                    Context?.Trace?.Move(cell.Id, reason, true);
                return true;
            }

            if (!allowTeamPortalTraversal && IsTeamActivePortalCell(cell))
            {
                Context?.Trace?.Info("Move", $"{reason ?? "scored end move"} skipped: destination is team portal");
                return false;
            }

            var moveAction = new AdventurerMoveAction(Fighter, cell)
            {
                AllowTeamPortalTraversal = allowTeamPortalTraversal
            };
            var moved = RunMove(
                moveAction,
                reason ?? "scored end move",
                allowTackleRiskWithRemainingAp: allowTackleRiskWithRemainingAp,
                allowTacticalDamageMove: allowTacticalDamageMove,
                allowBoundAction: allowBoundAction,
                allowTeamPortalTraversal: allowTeamPortalTraversal,
                allowPartialMove: allowPartialMove);
            if (moved)
            {
                if (IsCollectingIntents)
                {
                    Context?.Trace?.Info(
                        "Intent",
                        $"movement accepted cell={cell.Id} reason={reason ?? "scored end move"}");
                }
                else
                {
                    Context?.Trace?.Move(
                        Fighter.Cell != null ? Fighter.Cell.Id : cell.Id,
                        reason ?? "scored end move",
                        true);
                }
            }
            else if (traceFailedMove)
            {
                Context?.Trace?.MoveFailed(
                    Fighter.Cell != null ? Fighter.Cell.Id : cell.Id,
                    reason ?? "scored end move");
            }
            return moved;
        }

        internal static bool ShouldAcceptPartialMove(short sourceCellId, short currentCellId, short destinationCellId)
        {
            return sourceCellId >= 0
                && currentCellId >= 0
                && currentCellId != sourceCellId
                && currentCellId != destinationCellId;
        }

        internal static bool PathCrossesHazard(IEnumerable<Cell> path, ISet<short> hazardCellIds)
        {
            return path != null
                && hazardCellIds != null
                && path.Any(cell => cell != null && hazardCellIds.Contains(cell.Id));
        }

        public bool TryPrepareSelfCenteredProtectionPosition(int spellId, string reason)
        {
            var plan = FindSelfCenteredProtectionPlan(spellId);
            if (plan == null)
                return false;

            if (plan.MoveCell == null)
            {
                Context?.Trace?.Info(
                    "MovePolicy",
                    $"{reason} hold_position cell={Fighter.Cell.Id} allies={CountAlliesInSpellZone(Fighter.GetSpell(spellId), Fighter.Cell)}");
                return true;
            }

            if (!TryMoveToCell(plan.MoveCell, reason, allowTackleRiskWithRemainingAp: false))
                return false;

            Context?.Trace?.Info(
                "MovePolicy",
                $"{reason} moved_cell={plan.MoveCell.Id} allies={CountAlliesInSpellZone(Fighter.GetSpell(spellId), plan.MoveCell)}");
            return true;
        }

        public AdventurerCastPlan FindSelfCenteredProtectionPlan(int spellId)
        {
            if (IsTestMode
                || Fighter == null
                || Fighter.Fight == null
                || Fighter.Cell == null
                || !IsSpellKnown(spellId)
                || Fighter.GetSpell(spellId) == null)
            {
                return null;
            }

            var spell = Fighter.GetSpell(spellId);
            var currentAllyCount = CountAlliesInSpellZone(spell, Fighter.Cell);
            if (currentAllyCount > 0)
            {
                return new AdventurerCastPlan
                {
                    SpellId = spellId,
                    CastCell = Fighter.Cell,
                    MovementCost = 0
                };
            }

            if (!Fighter.CanMove() || Fighter.MP <= 0)
            {
                return null;
            }

            var movementPolicy = Context != null
                ? AdventurerBreedPolicyRegistry.Instance.Resolve(Context.Breed)?.MovementPolicy
                : null;
            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter));
            var bestCell = AdventurerMovementPolicy.GetCachedReachablePoints(Context, pathfinder, Fighter)
                .Where(point => point != null && point.CellId != Fighter.Cell.Id)
                .GroupBy(point => point.CellId)
                .Select(group => group.First())
                .Select(point => Fighter.Fight.Map.Cells[point.CellId])
                .Where(cell => cell != null
                    && cell.Walkable
                    && !cell.NonWalkableDuringFight
                    && Fighter.Fight.IsCellFree(cell))
                .Select(cell =>
                {
                    int movementCost;
                    if (!AdventurerMovementPolicy.TryGetCachedMovementCost(Context, pathfinder, Fighter, cell, out movementCost))
                        return null;

                    double safetyScore;
                    string safetyReason;
                    var unsafeCell = movementPolicy != null
                        && movementPolicy.IsUnsafeFinalCell(Context, cell, out safetyScore, out safetyReason);

                    return new
                    {
                        Cell = cell,
                        PathCost = movementCost,
                        AllyCount = CountAlliesInSpellZone(spell, cell),
                        Unsafe = unsafeCell
                    };
                })
                .Where(choice => choice != null
                    && !choice.Unsafe
                    && choice.AllyCount > currentAllyCount)
                .OrderByDescending(choice => choice.AllyCount)
                .ThenBy(choice => choice.PathCost)
                .ThenBy(choice => choice.Cell.Id)
                .FirstOrDefault();

            if (bestCell == null)
            {
                return null;
            }

            return new AdventurerCastPlan
            {
                SpellId = spellId,
                CastCell = bestCell.Cell,
                MoveCell = bestCell.Cell,
                MovementCost = bestCell.PathCost
            };
        }

        public bool HasState(FightActor actor, int stateId)
        {
            return actor != null && actor.HasState(stateId);
        }

        private int CountAlliesInSpellZone(Spell spell, Cell targetCell)
        {
            if (spell == null || targetCell == null || Context?.Allies == null)
                return 0;

            var affectedCellIds = new HashSet<short>(
                ExpandSpellZone(spell, targetCell, false, true)
                    .Where(cell => cell != null)
                    .Select(cell => cell.Id));

            return Context.Allies.Count(ally => ally != null
                && ally.Id != Fighter.Id
                && ally.IsAlive()
                && ally.Cell != null
                && affectedCellIds.Contains(ally.Cell.Id));
        }

        public bool HasBuffFromSpell(FightActor actor, int spellId)
        {
            return actor != null && actor.GetBuffs(entry => entry.Spell != null && entry.Spell.Id == spellId).Any();
        }

        public bool IsSpellKnown(int spellId)
        {
            if (IsTestMode)
                return m_knownTestSpells.Contains(spellId);

            return Fighter != null && Fighter.HasSpell(spellId);
        }

        public bool CanCast(int spellId, FightActor target)
        {
            return FindCastPlan(spellId, target)?.MovementCost == 0;
        }

        public bool CanCastFromCurrentCell(int spellId, FightActor target)
        {
            return CanCast(spellId, target);
        }

        public bool CanCastOnCell(int spellId, Cell cell)
        {
            return FindCastPlanOnCell(spellId, cell)?.MovementCost == 0;
        }

        public bool CanCastOnCellFromCurrentCell(int spellId, Cell cell)
        {
            if (!IsSpellKnown(spellId))
                return false;

            if (IsTestMode)
                return m_castableTestSpells.Contains(spellId);

            if (Fighter == null || Fighter.Cell == null || cell == null)
                return false;

            var spell = Fighter.GetSpell(spellId);
            return spell != null && CanCastFromCell(spell, Fighter.Cell, cell);
        }

        public bool CanCastOnCellFromCell(int spellId, Cell sourceCell, Cell targetCell)
        {
            return GetCastResultOnCellFromCell(
                spellId,
                sourceCell,
                targetCell,
                ignoreHistory: false) == SpellCastResult.OK;
        }

        public SpellCastResult GetCastResultOnCellFromCell(
            int spellId,
            Cell sourceCell,
            Cell targetCell,
            bool ignoreHistory)
        {
            if (!IsSpellKnown(spellId))
                return SpellCastResult.HAS_NOT_SPELL;

            if (IsTestMode)
                return m_castableTestSpells.Contains(spellId)
                    ? SpellCastResult.OK
                    : SpellCastResult.UNKNOWN;

            if (Fighter == null || sourceCell == null || targetCell == null)
                return SpellCastResult.CANNOT_PLAY;

            var spell = Fighter.GetSpell(spellId);
            return spell != null
                ? GetCastResultFromCell(spell, sourceCell, targetCell, ignoreHistory)
                : SpellCastResult.HAS_NOT_SPELL;
        }

        public bool CanCastOnCellFromCellAfterState(
            int spellId,
            Cell sourceCell,
            Cell targetCell,
            int stateId)
        {
            if (!IsSpellKnown(spellId))
                return false;

            if (IsTestMode)
                return m_castableTestSpells.Contains(spellId);

            if (Fighter == null || sourceCell == null || targetCell == null)
                return false;

            var spell = Fighter.GetSpell(spellId);
            var level = spell?.CurrentSpellLevel;
            if (level == null
                || level.StatesForbidden != null && level.StatesForbidden.Contains(stateId))
            {
                return false;
            }

            var ignoreStateConstraints = ShouldBypassRequiredStateAfterProjection(
                level.StatesRequired,
                level.StatesCriterion,
                stateId);
            return CanCastFromCell(
                spell,
                sourceCell,
                targetCell,
                ignoreStateConstraints);
        }

        internal static bool ShouldBypassRequiredStateAfterProjection(
            IEnumerable<int> statesRequired,
            string statesCriterion,
            int stateId)
        {
            return statesRequired != null && statesRequired.Contains(stateId)
                || SpellStateCriterion.ContainsRequiredState(statesCriterion, stateId);
        }

        public bool CanReachCastCell(int spellId, FightActor target)
        {
            return FindCastPlan(spellId, target) != null;
        }

        public AdventurerCastPlan FindCastPlan(int spellId, FightActor target)
        {
            return FindCastPlan(spellId, target, target != null ? target.Cell : null, Fighter != null ? Fighter.MP : 0, false);
        }

        public AdventurerCastPlan FindCastPlanAfterState(int spellId, FightActor target, int stateId)
        {
            if (Fighter == null || Fighter.GetSpell(spellId) == null)
                return null;

            var spell = Fighter.GetSpell(spellId);
            var level = spell.CurrentSpellLevel;
            if (level != null
                && level.StatesForbidden != null
                && level.StatesForbidden.Contains(stateId))
                return null;

            if (level == null || level.StatesRequired == null || !level.StatesRequired.Contains(stateId))
                return FindCastPlan(spellId, target);

            return FindCastPlan(
                spellId,
                target,
                target != null ? target.Cell : null,
                Fighter.MP,
                true);
        }

        public AdventurerCastPlan FindCastPlanWithAdditionalMovement(
            int spellId,
            FightActor target,
            int additionalMovement)
        {
            if (Fighter == null)
                return null;

            return FindCastPlan(
                spellId,
                target,
                target != null ? target.Cell : null,
                Math.Max(0, Fighter.MP + additionalMovement),
                false);
        }

        public AdventurerCastPlan FindCastPlanOnCell(int spellId, Cell targetCell)
        {
            return FindCastPlan(
                spellId,
                null,
                targetCell,
                Fighter != null ? Fighter.MP : 0,
                false);
        }

        public IEnumerable<AdventurerCastPlan> FindCastPlansOnCell(int spellId, Cell targetCell)
        {
            var preferred = FindCastPlanOnCell(spellId, targetCell);
            if (preferred != null
                && !(Context?.Breed == PlayableBreedEnum.Eliotrope
                    && preferred.MoveCell != null
                    && MovePathUsesTeamActivePortal(preferred.MoveCell)))
                yield return preferred;

            if (IsTestMode
                || Fighter == null
                || Fighter.Fight == null
                || Fighter.Cell == null
                || Fighter.MP <= 0
                || targetCell == null)
            {
                yield break;
            }

            var spell = Fighter.GetSpell(spellId);
            if (spell == null)
                yield break;

            var preferredMoveCellId = preferred?.MoveCell?.Id ?? -1;
            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter));
            foreach (var point in pathfinder.FindReachableCells(Fighter.Position.Point, Fighter.MP)
                .Where(point => point != null && point.CellId != Fighter.Cell.Id)
                .GroupBy(point => point.CellId)
                .Select(group => group.First()))
            {
                var path = pathfinder.FindPath(Fighter.Position.Point, point, false, Fighter.MP);
                if (path == null || path.IsEmpty() || path.EndCell?.Id != point.CellId || path.MPCost > Fighter.MP)
                    continue;

                var moveCell = path.EndCell;
                if (moveCell == null
                    || moveCell.Id == preferredMoveCellId
                    || (Context?.Breed == PlayableBreedEnum.Eliotrope && PathUsesTeamActivePortal(path.GetPath()))
                    || !CanCastFromCell(spell, moveCell, targetCell))
                {
                    continue;
                }

                var spellApCost = spell.CurrentSpellLevel != null
                    ? (int)spell.CurrentSpellLevel.ApCost
                    : 0;
                if (!CanCompleteSpellAfterPath(path, spellApCost))
                    continue;

                yield return CreateCastPlan(spellId, null, targetCell, moveCell, path.MPCost);
            }
        }

        private IEnumerable<AdventurerCastPlan> FindSelfCenteredDamagePlans(Spell spell)
        {
            if (spell == null || Fighter == null || Fighter.Cell == null)
                yield break;

            if (CanCastFromCell(spell, Fighter.Cell, Fighter.Cell))
                yield return CreateCastPlan(spell.Id, null, Fighter.Cell, null, 0);

            if (Fighter.Fight == null || Fighter.MP <= 0)
                yield break;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter));
            foreach (var point in pathfinder.FindReachableCells(Fighter.Position.Point, Fighter.MP)
                .Where(point => point != null && point.CellId != Fighter.Cell.Id)
                .GroupBy(point => point.CellId)
                .Select(group => group.First()))
            {
                var path = pathfinder.FindPath(Fighter.Position.Point, point, false, Fighter.MP);
                if (path == null || path.IsEmpty() || path.EndCell?.Id != point.CellId || path.MPCost > Fighter.MP)
                    continue;

                var moveCell = path.EndCell;
                if (moveCell == null
                    || !CanCastFromCell(spell, moveCell, moveCell)
                    || !CanCompleteSpellAfterPath(
                        path,
                        spell.CurrentSpellLevel != null ? (int)spell.CurrentSpellLevel.ApCost : 0))
                {
                    continue;
                }

                yield return CreateCastPlan(spell.Id, null, moveCell, moveCell, path.MPCost);
            }
        }

        private AdventurerCastPlan FindCastPlan(
            int spellId,
            FightActor target,
            Cell targetCell,
            int movementPoints,
            bool ignoreStateConstraints)
        {
            // The plan is a pure function of the board state: memoize it per
            // analysis-cache lifetime so candidate x rule x replan queries do
            // not each pay a full flood fill + A* sweep.
            var cache = !IsTestMode ? Context?.AnalysisCache : null;
            if (cache == null)
                return FindCastPlanCore(spellId, target, targetCell, movementPoints, ignoreStateConstraints);

            AdventurerCastPlan cached;
            if (cache.TryGetCastPlan(
                spellId,
                target,
                targetCell,
                Fighter?.Cell,
                Fighter?.AP ?? 0,
                movementPoints,
                ignoreStateConstraints,
                out cached))
            {
                return cached;
            }

            var plan = FindCastPlanCore(spellId, target, targetCell, movementPoints, ignoreStateConstraints);
            cache.SetCastPlan(
                spellId,
                target,
                targetCell,
                Fighter?.Cell,
                Fighter?.AP ?? 0,
                movementPoints,
                ignoreStateConstraints,
                plan);
            return plan;
        }

        private AdventurerCastPlan FindCastPlanCore(
            int spellId,
            FightActor target,
            Cell targetCell,
            int movementPoints,
            bool ignoreStateConstraints)
        {
            if (!IsSpellKnown(spellId))
                return null;

            // Neutral's useful outcome is portal deactivation in the 2.73
            // Eliotrope kit; without an active team portal it is not a legal
            // tactical candidate, even though its raw contract contains AP
            // recovery for the caster.
            if (Context?.Breed == PlayableBreedEnum.Eliotrope
                && EliotropePortalController.IsNeutralSpell(spellId)
                && !IsTeamActivePortalCell(targetCell))
            {
                return null;
            }

            if (IsTestMode)
            {
                if (m_castableTestSpells.Contains(spellId))
                    return CreateCastPlan(spellId, target, targetCell, null, 0);

                return m_reachableTestSpells.Contains(spellId)
                    ? CreateCastPlan(spellId, target, targetCell, null, 1)
                    : null;
            }

            if (Fighter == null || Fighter.Fight == null || targetCell == null)
                return null;

            var spell = Fighter.GetSpell(spellId);
            if (spell == null)
                return null;

            if (spell.CurrentSpellLevel != null
                && !HasEnoughApForCastPlanning(
                    Fighter.AP,
                    (int)spell.CurrentSpellLevel.ApCost))
            {
                return null;
            }

            var semantic = SpellSemanticCache.Get(spell);
            if (target == null
                && RequiresUnmarkedCell(semantic)
                // A self-centered direct attack deliberately uses the
                // caster's occupied cell as its center. Nested Lance/glyph
                // effects must not turn that center into a placement failure.
                && !IsSelfCenteredDamageSpell(semantic)
                && !IsFreeUnmarkedCell(targetCell)
                && !IsFecaTeleglyphTarget(spellId, targetCell)
                && !IsEliotropePortalSetupOnTeamPortal(spellId, targetCell)
                && !IsEliotropePortalNeutralization(spellId, targetCell))
            {
                return null;
            }

            if (CanCastFromCell(spell, Fighter.Cell, targetCell, ignoreStateConstraints)
                && (!IsDirectOffensiveSpell(spellId, semantic)
                    || !WouldHitAlly(spellId, targetCell, Fighter.Cell)))
                return CreateCastPlan(spellId, target, targetCell, null, 0);

            if (!Fighter.IsAlive() || movementPoints <= 0)
                return null;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter));
            var reachableCells = pathfinder.FindReachableCells(Fighter.Position.Point, movementPoints)
                .Where(point => point != null && point.CellId != Fighter.Cell.Id)
                .GroupBy(point => point.CellId)
                .Select(group => group.First())
                .OrderBy(point => Fighter.Position.Point.ManhattanDistanceTo(point))
                .ThenBy(point => targetCell != null ? point.ManhattanDistanceTo(new MapPoint(targetCell)) : 0);

            var moveChoices = new List<CastMoveChoice>();
            foreach (var reachablePoint in reachableCells)
            {
                var path = pathfinder.FindPath(Fighter.Position.Point, reachablePoint, false, movementPoints);
                if (path.IsEmpty() || path.EndCell?.Id != reachablePoint.CellId || path.MPCost > movementPoints)
                    continue;

                if (Context?.Breed == PlayableBreedEnum.Eliotrope
                    && PathUsesTeamActivePortal(path.GetPath()))
                    continue;

                var moveCell = path.EndCell;
                if (moveCell == null || !CanCastFromCell(spell, moveCell, targetCell, ignoreStateConstraints))
                    continue;

                if (IsDirectOffensiveSpell(spellId, semantic)
                    && WouldHitAlly(spellId, targetCell, moveCell))
                    continue;

                var spellApCost = spell.CurrentSpellLevel != null
                    ? (int)spell.CurrentSpellLevel.ApCost
                    : 0;
                if (!CanCompleteSpellAfterPath(path, spellApCost))
                    continue;

                moveChoices.Add(CreateCastMoveChoice(spellId, target, targetCell, moveCell, path.MPCost));
            }

            return moveChoices
                .OrderBy(choice => choice.Unsafe ? 1 : 0)
                .ThenByDescending(choice => choice.SafetyScore)
                .ThenBy(choice => choice.Plan.MovementCost)
                .ThenBy(choice => choice.TargetDistance)
                .ThenBy(choice => choice.Plan.MoveCell != null ? choice.Plan.MoveCell.Id : short.MaxValue)
                .Select(choice => choice.Plan)
                .FirstOrDefault();
        }

        private CastMoveChoice CreateCastMoveChoice(int spellId, FightActor target, Cell targetCell, Cell moveCell, int movementCost)
        {
            var plan = CreateCastPlan(spellId, target, targetCell, moveCell, movementCost);
            var safetyScore = 0d;
            var reason = "unknown";
            var unsafeCell = false;

            var policy = AdventurerBreedPolicyRegistry.Instance.Resolve(Context != null ? Context.Breed : 0);
            if (policy?.MovementPolicy != null)
            {
                unsafeCell = policy.MovementPolicy.IsUnsafeFinalCell(Context, moveCell, out safetyScore, out reason);
            }

            var targetDistance = targetCell != null && moveCell != null
                ? new MapPoint(moveCell).ManhattanDistanceTo(new MapPoint(targetCell))
                : long.MaxValue;

            return new CastMoveChoice(plan, unsafeCell, safetyScore, reason, targetDistance);
        }

        public IEnumerable<AdventurerSpellFacts> GetKnownSpellFacts()
        {
            if (IsTestMode && m_testSpellFacts != null)
                return m_testSpellFacts;

            if (Fighter == null)
                return Enumerable.Empty<AdventurerSpellFacts>();

            var cache = Context?.AnalysisCache;
            if (cache != null)
            {
                return cache.GetSpellFacts(() => Fighter.Spells.Values
                    .Where(spell => spell != null)
                    .Select(spell => new AdventurerSpellFacts(spell.Id, spell, SpellSemanticCache.Get(spell)))
                    .ToList());
            }

            return Fighter.Spells.Values
                .Where(spell => spell != null)
                .Select(spell => new AdventurerSpellFacts(spell.Id, spell, SpellSemanticCache.Get(spell)))
                .ToList();
        }

        public bool WouldHitAlly(int spellId, Cell targetCell, Cell orientationOriginCell = null)
        {
            if (IsTestMode)
                return m_testFriendlyFire;

            if (Fighter == null || targetCell == null || Fighter.Fight == null)
                return false;

            var spell = Fighter.GetSpell(spellId);
            if (spell == null)
                return false;

            var affectedCells = ExpandSpellZone(
                spell,
                targetCell,
                damageOnly: true,
                allyDamageOnly: true,
                orientationOriginCell: orientationOriginCell);
            foreach (var cell in affectedCells)
            {
                // A carried actor shares its cell with the carrier, so
                // Fight.GetOneFighter(cell) can return the owned summon and
                // hide the caster from the friendly-fire check.  The caster
                // is still an ally for an AoE that includes its own cell.
                if (Fighter.Cell != null && cell.Id == Fighter.Cell.Id)
                    return true;

                var actor = Fighter.Fight.GetOneFighter(cell);
                if (actor != null
                    && actor.Team == Fighter.Team
                    && !IsOwnedSetupCollateral(actor))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Tests the damage footprint independently of target masks.  Some
        /// Dofus area spells resolve their final orientation after movement;
        /// a breed policy can use this to reject a planned landing cell that
        /// would put the caster back inside its own damage zone.
        /// </summary>
        public bool WouldDamageZoneHitCell(
            int spellId,
            Cell targetCell,
            Cell affectedCell,
            Cell orientationOriginCell = null)
        {
            if (Fighter == null
                || Fighter.Fight == null
                || targetCell == null
                || affectedCell == null)
            {
                return false;
            }

            var spell = Fighter.GetSpell(spellId);
            return spell != null
                && ExpandSpellZone(
                    spell,
                    targetCell,
                    damageOnly: true,
                    orientationOriginCell: orientationOriginCell)
                    .Any(cell => cell != null && cell.Id == affectedCell.Id);
        }

        public bool WouldAffectAlly(int spellId, Cell targetCell)
        {
            if (IsTestMode)
                return m_testFriendlyFire;

            if (Fighter == null || targetCell == null || Fighter.Fight == null)
                return false;

            var spell = Fighter.GetSpell(spellId);
            if (spell == null)
                return false;

            foreach (var cell in ExpandSpellZone(spell, targetCell, false, true))
            {
                var actor = Fighter.Fight.GetOneFighter(cell);
                if (actor != null
                    && actor.Team == Fighter.Team
                    && !IsOwnedSetupCollateral(actor))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsOwnedSetupCollateral(FightActor actor)
        {
            return actor != null && actor.Summoner == Fighter;
        }

        private IEnumerable<Cell> ExpandSpellZone(
            Spell spell,
            Cell targetCell,
            bool damageOnly = false,
            bool allyDamageOnly = false,
            Cell orientationOriginCell = null)
        {
            var map = Fighter.Fight.Map;
            if (map == null)
                yield break;

            var centerPoint = new MapPoint(targetCell);
            var yielded = new HashSet<short>();
            foreach (var effect in spell.CurrentSpellLevel.Effects)
            {
                if (damageOnly && !IsDamageEffect(effect.EffectId))
                    continue;
                if (allyDamageOnly && !CanEffectTargetAllies(effect.TargetMask))
                    continue;

                if (effect.ZoneSize == 0)
                {
                    if ((!allyDamageOnly || CanEffectTargetSelf(effect.TargetMask))
                        && yielded.Add(targetCell.Id))
                        yield return targetCell;

                    continue;
                }

                if (damageOnly && effect.ZoneSize >= 10)
                    continue;

                var orientationOrigin = orientationOriginCell != null
                    ? new MapPoint(orientationOriginCell)
                    : Fighter.Position.Point;
                var orientation = orientationOrigin.OrientationTo(centerPoint);
                var zone = new Zone(
                    effect.ZoneShape,
                    (byte)effect.ZoneSize,
                    (byte)effect.ZoneMinSize,
                    orientation,
                    effect.ZoneEfficiencyPercent,
                    effect.ZoneMaxEfficiency);

                foreach (var cell in zone.GetCells(targetCell, map))
                {
                    if (cell != null
                        && (!allyDamageOnly
                            || Fighter.Cell == null
                            || cell.Id != Fighter.Cell.Id
                            || CanEffectTargetSelf(effect.TargetMask))
                        && yielded.Add(cell.Id))
                        yield return cell;
                }
            }
        }

        private static bool IsDamageEffect(EffectsEnum effectId)
        {
            var category = EffectCategoryMapper.GetCategory(effectId);
            return EffectCategoryMapper.IsDamage(category);
        }

        private static bool CanEffectTargetAllies(string targetMask)
        {
            if (string.IsNullOrEmpty(targetMask))
                return true;

            return targetMask.Any(token =>
                token == 'a'
                || token == 'g'
                || token == 's'
                || token == 'j'
                || token == 'i'
                || token == 'd'
                || token == 'm'
                || token == 'h'
                || token == 'l'
                || token == 'C'
                || token == 'c');
        }

        private static bool CanEffectTargetSelf(string targetMask)
        {
            if (string.IsNullOrEmpty(targetMask))
                return true;

            // `g` means allies except the caster. Do not treat the caster as
            // friendly-fire collateral for a spell that deliberately uses
            // that mask (for example Sacrieur's Douleur motivante).
            return targetMask.Any(token => token == 'a' || token == 'c' || token == 'C');
        }

        public bool WouldHitEnemy(int spellId, Cell targetCell)
        {
            if (Fighter == null || targetCell == null || Fighter.Fight == null)
                return false;

            foreach (var cell in ExpandSpellZone(Fighter.GetSpell(spellId), targetCell))
            {
                var target = Fighter.Fight.GetOneFighter(cell);
                if (target != null && target.Team != Fighter.Team && target.IsAlive())
                    return true;
            }

            return false;
        }

        public int CountDamageZoneEnemies(int spellId, Cell targetCell, Cell orientationOriginCell = null)
        {
            return GetDamageZoneEnemies(spellId, targetCell, orientationOriginCell).Count;
        }

        public IReadOnlyList<FightActor> GetDamageZoneEnemies(
            int spellId,
            Cell targetCell,
            Cell orientationOriginCell = null)
        {
            if (Fighter == null || targetCell == null || Fighter.Fight == null)
                return new FightActor[0];

            var enemies = new Dictionary<int, FightActor>();
            foreach (var cell in ExpandSpellZone(
                Fighter.GetSpell(spellId),
                targetCell,
                damageOnly: true,
                orientationOriginCell: orientationOriginCell))
            {
                var actor = Fighter.Fight.GetOneFighter(cell);
                if (actor != null && actor.Team != Fighter.Team && actor.IsAlive())
                    enemies[actor.Id] = actor;
            }

            return enemies.Values.ToArray();
        }

        public bool WouldDamageHitTarget(int spellId, FightActor target, Cell resolvedTargetCell)
        {
            return WouldDamageHitTarget(spellId, target, resolvedTargetCell, null);
        }

        public bool WouldDamageHitTarget(
            int spellId,
            FightActor target,
            Cell resolvedTargetCell,
            Cell orientationOriginCell)
        {
            if (IsTestMode)
                return target != null && target.Cell != null && resolvedTargetCell != null && target.Cell.Id == resolvedTargetCell.Id;

            if (Fighter == null || target == null || target.Cell == null || resolvedTargetCell == null || Fighter.Fight == null)
                return false;

            var spell = Fighter.GetSpell(spellId);
            if (spell == null)
                return false;

            return ExpandSpellZone(
                    spell,
                    resolvedTargetCell,
                    damageOnly: true,
                    orientationOriginCell: orientationOriginCell)
                .Any(cell => cell != null && cell.Id == target.Cell.Id);
        }

        public bool TryCastSequence(IEnumerable<int> spellIds, FightActor target, string reason)
        {
            var any = false;
            foreach (var spellId in spellIds ?? Enumerable.Empty<int>())
            {
                if (TryCastDamage(spellId, target, reason))
                {
                    any = true;
                    Context?.Refresh();
                }
            }

            return any;
        }

        internal static AdventurerCandidate SelectRuntimeRegistryCandidate(
            AdventurerCandidate verifiedCandidate,
            AdventurerCandidate generatedCandidate,
            Cell liveCastCell)
        {
            if (verifiedCandidate == null
                || generatedCandidate == null
                || verifiedCandidate.SpellId != generatedCandidate.SpellId
                || verifiedCandidate.CastCell == null
                || liveCastCell == null
                || verifiedCandidate.CastCell.Id != liveCastCell.Id)
            {
                return generatedCandidate;
            }

            return verifiedCandidate;
        }

        private bool TryCastCore(
            int spellId,
            FightActor target,
            Cell cell,
            string reason,
            bool damage,
            bool allowFriendlyFire,
            bool allowOffDominantElement = false,
            bool isPortalRouted = false,
            string intentSource = null,
            string intentPurpose = null,
            bool observeTeamOutcome = true,
            AdventurerCandidate verifiedCandidate = null)
        {
            LastExecutionResult = AdventurerActionExecutionResult.PolicyRejected;
            try
            {
            if (!IsSpellKnown(spellId))
            {
                Context?.Trace?.CastFailed(spellId, null, "unknown spell");
                return false;
            }

            // In 2.73 Neutral only disables an Eliotrope portal.  The spell
            // contract also exposes the caster's AP recovery effect, so the
            // generic buff planner can otherwise propose a misleading
            // self-cast when no portal occupies the target cell.  Keep that
            // server-side effect from becoming an AI-only AP exploit and let
            // the portal controller remain the sole owner of this action.
            if (Context?.Breed == PlayableBreedEnum.Eliotrope
                && EliotropePortalController.IsNeutralSpell(spellId)
                && !IsTeamActivePortalCell(cell))
            {
                Context?.Trace?.CastFailed(
                    spellId,
                    GetSpellName(spellId),
                    "eliotrope Neutral requires an active team portal target");
                return false;
            }

            // For a portal-routed cast, `cell` is the portal entry, not the
            // final damage cell. The portal controller validates the projected
            // exit cell before creating this candidate; checking the entry
            // here falsely rejects legal attacks when the entry zone touches
            // the Eliotrope itself.
            if (damage && !allowFriendlyFire && !isPortalRouted && WouldHitAlly(spellId, cell))
            {
                Context?.Trace?.CastFailed(spellId, GetSpellName(spellId), "friendly fire risk");
                return false;
            }

            if (IsTestMode)
            {
                if (!m_castableTestSpells.Contains(spellId))
                {
                    Context?.Trace?.CastFailed(spellId, GetSpellName(spellId), "not castable");
                    LastExecutionResult = AdventurerActionExecutionResult.RuntimeRejected;
                    return false;
                }

                if (IsCollectingIntents)
                {
                    var isEliotropePortalSetup = Context?.Breed == PlayableBreedEnum.Eliotrope
                        && EliotropePortalController.IsPortalSpell(spellId);
                    var isEliotropePortalNeutralization =
                        IsEliotropePortalNeutralization(spellId, cell);
                    return ProposeIntent(new AdventurerCandidate
                    {
                        SpellId = spellId,
                        Target = target,
                        CastCell = cell,
                        Semantic = GetSemanticForSpell(spellId),
                        IsDamage = damage,
                        IsSetup = isEliotropePortalSetup || isEliotropePortalNeutralization,
                        RequiresImmediateReplan = isEliotropePortalNeutralization,
                        FollowUpScore = isEliotropePortalSetup
                            ? 30d
                            : isEliotropePortalNeutralization ? 24d : 0d,
                        MechanicPayoffEvaluated = isEliotropePortalSetup
                            || isEliotropePortalNeutralization,
                        MechanicPayoffScore = isEliotropePortalSetup
                            ? 30d
                            : isEliotropePortalNeutralization ? 24d : 0d,
                        MechanicPayoffReason = isEliotropePortalNeutralization
                            ? "neutralise owned portal to free a route slot"
                            : null,
                        AllowOffDominantElement = allowOffDominantElement,
                        IsPortalRouted = isPortalRouted,
                        Reason = reason
                    });
                }

                Context?.Trace?.CastSucceeded(spellId, GetSpellName(spellId), DescribeTarget(target, cell), reason);
                if (damage)
                    Context?.Trace?.Mark(AdventurerDecisionMarker.DamageSucceeded);
                Context?.TurnCoordinator?.RecordAction(!s_delayedMovementProgressSpells.Contains(spellId));
                LastExecutionResult = AdventurerActionExecutionResult.Executed;
                if (observeTeamOutcome)
                    ObserveSuccessfulTeamCast(CreateObservedCastCandidate(
                        spellId,
                        target,
                        cell,
                        reason,
                        damage));
                return true;
            }

            if (Fighter == null || cell == null)
            {
                Context?.Trace?.CastFailed(spellId, GetSpellName(spellId), "missing target cell");
                return false;
            }

            var spell = Fighter.GetSpell(spellId);
            if (spell == null)
            {
                Context?.Trace?.CastFailed(spellId, null, "unknown spell");
                return false;
            }

            if (damage && !isPortalRouted && !IsDirectOffensiveSpell(spell))
            {
                Context?.Trace?.CastFailed(spellId, GetSpellName(spellId), "not offensive");
                return false;
            }

            var semantic = SpellSemanticCache.Get(spell);
            if (target != null
                && Context?.Breed == PlayableBreedEnum.Sram
                && IsDirectOffensiveSpell(spellId, semantic)
                && !AllowsSramDirectDamage(spellId, target, EstimateDirectDamage(semantic), reason))
            {
                return false;
            }

            if (damage && target != null && Context?.Breed == PlayableBreedEnum.Eliotrope && !isPortalRouted)
            {
                var estimatedDamage = EstimateDirectDamage(semantic);
                var lethal = IsEstimatedLethal(estimatedDamage, target);
                TraceEliotropeDirectDamageDecision(spellId, target, estimatedDamage, lethal, lethal ? "direct_lethal_only" : "direct_non_lethal_rejected");
                if (!CanUseEliotropeDamage(
                        isPortalRouted,
                        lethal,
                        AllowsEliotropeDirectFallback()))
                    return false;
            }

            if (!AllowsSadidaSoothingBramble(spellId, target))
            {
                Context?.Trace?.CastFailed(spellId, GetSpellName(spellId), "sadida soothing bramble needs real heal target");
                return false;
            }

            if (target == null
                && RequiresUnmarkedCell(semantic)
                // Muspel and other self-centered direct attacks target the
                // caster's occupied center by design; secondary setup effects
                // do not make that center an invalid unmarked-cell target.
                && !IsSelfCenteredDamageSpell(semantic)
                && !IsFreeUnmarkedCell(cell)
                && !IsFecaTeleglyphTarget(spellId, cell)
                && !IsEliotropePortalSetupOnTeamPortal(spellId, cell)
                && !IsEliotropePortalNeutralization(spellId, cell))
            {
                TraceCastFailedOnce(spellId, target, cell, "marked cell occupied");
                return false;
            }

            if (damage
                && Context?.Breed == PlayableBreedEnum.Eliotrope
                && spellId == 14606
                && IsSelfTarget(target)
                && !isPortalRouted)
            {
                Context?.Trace?.CastFailed(spellId, GetSpellName(spellId), "eliotrope portal damage requires advisor");
                return false;
            }

            if (damage && target != null && !isPortalRouted && !WouldDamageHitTarget(spellId, target, cell))
            {
                Context?.Trace?.CastFailed(spellId, GetSpellName(spellId), "damage zone misses target");
                return false;
            }

            if (damage && target == null && !isPortalRouted && !WouldHitEnemy(spellId, cell))
            {
                Context?.Trace?.CastFailed(spellId, GetSpellName(spellId), "damage zone misses enemy");
                return false;
            }

            var generatedRegistryCandidate = new AdventurerCandidate
            {
                Spell = spell,
                SpellId = spellId,
                Semantic = semantic,
                Target = target,
                CastCell = cell,
                IsDamage = damage,
                IsSetup = Context?.Breed == PlayableBreedEnum.Eliotrope
                    && (EliotropePortalController.IsPortalSpell(spellId)
                        || IsEliotropePortalNeutralization(spellId, cell)),
                RequiresImmediateReplan = Context?.Breed == PlayableBreedEnum.Eliotrope
                    && IsEliotropePortalNeutralization(spellId, cell),
                FollowUpScore = IsEliotropePortalNeutralization(spellId, cell) ? 24d : 0d,
                MechanicPayoffEvaluated = Context?.Breed == PlayableBreedEnum.Eliotrope
                    && IsEliotropePortalNeutralization(spellId, cell),
                MechanicPayoffScore = IsEliotropePortalNeutralization(spellId, cell) ? 24d : 0d,
                MechanicPayoffReason = IsEliotropePortalNeutralization(spellId, cell)
                    ? "neutralise owned portal to free a route slot"
                    : null,
                AllowOffDominantElement = allowOffDominantElement,
                IsPortalRouted = isPortalRouted,
                IntentSource = intentSource,
                IntentPurpose = intentPurpose,
                Reason = reason,
                ApCost = spell.CurrentSpellLevel != null ? (int)spell.CurrentSpellLevel.ApCost : 0,
                EstimatedDamage = semantic != null ? semantic.TotalAverageDamage : 0,
                EstimatedHeal = semantic != null ? semantic.TotalAverageHeal : 0
            };
            var registryCandidate = SelectRuntimeRegistryCandidate(
                verifiedCandidate,
                generatedRegistryCandidate,
                cell);

            if (!SpecialSpellRuleRegistry.Instance.Allows(Context, registryCandidate))
            {
                TraceCastFailedOnce(spellId, target, cell, "special rule rejected");
                return false;
            }

            if (IsCollectingIntents)
                return ProposeIntent(registryCandidate);

            // CanCastSpell is not a pure read for portal-routed casts: the
            // portal manager projects the cast and stores the live cast cell,
            // targeted cell and portal flag on SpellCastInformations.  The
            // old code validated one instance and then executed a fresh one,
            // which discarded that projection and made the runtime reject a
            // candidate that had just passed validation (especially in
            // multi-adventurer fights sharing a portal network).
            var cast = CreateRuntimeCast(spell, cell);
            var result = Fighter.CanCastSpell(cast);
            if (result != SpellCastResult.OK)
            {
                TraceCastFailedOnce(spellId, target, cell, result.ToString().ToLowerInvariant());
                LastExecutionResult = AdventurerActionExecutionResult.RuntimeRejected;
                return false;
            }

            var beforeAp = Fighter.AP;
            var apCost = spell.CurrentSpellLevel != null ? (int)spell.CurrentSpellLevel.ApCost : 0;
            if (!Fighter.CastSpell(cast))
            {
                var refusal = string.IsNullOrWhiteSpace(cast.HandlerInitializationFailureReason)
                    ? "runtime cast refused"
                    : "runtime cast refused: " + cast.HandlerInitializationFailureReason;
                if (!string.IsNullOrWhiteSpace(cast.CastFailureReason))
                    refusal += "; failure=" + cast.CastFailureReason;
                // CastSpell performs a second legality check internally. A
                // failed re-check is materially different from a handler
                // initialization failure, so keep both facts in the trace.
                var recheck = Fighter.CanCastSpell(cast);
                refusal += $"; recheck={recheck}";
                Context?.Trace?.CastFailed(spellId, GetSpellName(spellId), refusal);
                LastExecutionResult = AdventurerActionExecutionResult.RuntimeRejected;
                return false;
            }

            if (apCost > 0 && Fighter.AP >= beforeAp)
            {
                // The cast succeeded: some spells refund AP or have their cost
                // reduced at runtime. A landed cast is never reported as a failure.
                Context?.Trace?.Info("Cast", $"runtime cast succeeded without spending ap (spell {spellId})");
            }

            // AP/MP, summons, glyphs and traps may all have changed the board:
            // drop every memoized analysis for the following decisions.
            Context?.InvalidateAnalysisCache();

            Context?.Trace?.CastSucceeded(spellId, GetSpellName(spellId), DescribeTarget(target, cell), reason);
            if (damage)
                Context?.Trace?.Mark(AdventurerDecisionMarker.DamageSucceeded);
            var immediateProgress = !s_delayedMovementProgressSpells.Contains(spellId);
            Context?.TurnCoordinator?.RecordAction(immediateProgress);
            if (apCost > 0 && immediateProgress)
            {
                Context?.Brain?.GetOrCreateFightState(
                    AdventurerMovementHistory.FightStateKey,
                    () => new AdventurerMovementHistory())?.MarkProgress();
            }
            LastExecutionResult = AdventurerActionExecutionResult.Executed;
            if (observeTeamOutcome)
                ObserveSuccessfulTeamCast(registryCandidate);
            return true;
            }
            finally
            {
                if (observeTeamOutcome
                    && (LastExecutionResult == AdventurerActionExecutionResult.PolicyRejected
                        || LastExecutionResult == AdventurerActionExecutionResult.RuntimeRejected))
                {
                    ObserveRejectedTeamAction(
                        CreateObservedCastCandidate(spellId, target, cell, reason, damage),
                        LastExecutionResult);
                }
            }
        }

        private AdventurerCandidate CreateObservedCastCandidate(
            int spellId,
            FightActor target,
            Cell cell,
            string reason,
            bool damage)
        {
            var semantic = GetSemanticForSpell(spellId);
            return new AdventurerCandidate
            {
                SpellId = spellId,
                Target = target,
                TargetId = target != null ? target.Id : 0d,
                CastCell = cell,
                Semantic = semantic,
                IsDamage = damage,
                IsHeal = semantic?.IsHeal == true,
                IsBuff = semantic?.IsBuff == true,
                EstimatedDamage = semantic?.TotalAverageDamage ?? 0,
                EstimatedHeal = semantic?.TotalAverageHeal ?? 0,
                Reason = reason
            };
        }

        private void ObserveSuccessfulTeamCast(AdventurerCandidate candidate)
        {
            if (Context?.TeamCoordinator == null || candidate == null)
                return;

            Context.RefreshTeamSnapshot();
            Context.TeamCoordinator.Observe(new AdventurerTeamObservation(
                AdventurerTeamObservationKind.CastSucceeded,
                Fighter != null ? Fighter.Id : 0d,
                candidate.SpellId,
                candidate.Target != null ? candidate.Target.Id : candidate.TargetId,
                candidate.Target?.Cell?.Id ?? candidate.CastCell?.Id ?? (short)0,
                sourceCellId: -1,
                destinationCellId: -1,
                candidate.Reason ?? "cast succeeded"));
            s_teamOutcomePublisher.PublishSuccessfulCandidate(
                Context,
                Fighter != null ? Fighter.Id : 0d,
                candidate);
            Context.RefreshTeamSnapshot();
        }

        private void ObserveRejectedTeamAction(
            AdventurerCandidate candidate,
            AdventurerActionExecutionResult result)
        {
            if (Context?.TeamCoordinator == null || candidate == null)
                return;

            var kind = result == AdventurerActionExecutionResult.RuntimeRejected
                ? AdventurerTeamObservationKind.RuntimeRejected
                : AdventurerTeamObservationKind.PolicyRejected;
            Context.TeamCoordinator.Observe(new AdventurerTeamObservation(
                kind,
                Fighter != null ? Fighter.Id : 0d,
                candidate.SpellId,
                candidate.Target != null ? candidate.Target.Id : candidate.TargetId,
                candidate.Target?.Cell?.Id ?? candidate.CastCell?.Id ?? (short)0,
                sourceCellId: -1,
                destinationCellId: -1,
                reason: candidate.Reason ?? result.ToString()));
            Context.RefreshTeamSnapshot();
        }

        private SpellSemantic GetSemanticForSpell(int spellId)
        {
            if (IsTestMode && m_testSpellFacts != null)
            {
                var facts = m_testSpellFacts.FirstOrDefault(entry => entry.SpellId == spellId);
                if (facts != null)
                    return facts.Semantic;
            }

            var spell = Fighter?.GetSpell(spellId);
            return spell != null ? SpellSemanticCache.Get(spell) : null;
        }

        private bool RunMove(
            AIAction action,
            string reason,
            bool allowTacticalDamageMove = false,
            bool allowTackleRiskWithRemainingAp = false,
            bool allowBoundAction = false,
            bool allowTeamPortalTraversal = false,
            bool allowPartialMove = true)
        {
            if (action == null || Fighter == null)
                return false;

            var sourceCellId = Fighter.Cell?.Id ?? (short)-1;

            if (Context?.TurnCoordinator != null
                && !IsLockedMeleeEscape(reason)
                && !Context.TurnCoordinator.CanRequestMovement(Context.Trace, reason))
            {
                return false;
            }

            if (Context?.TurnCoordinator == null
                && Context?.Trace?.HasMovementAwaitingAction == true
                && !IsLockedMeleeEscape(reason))
            {
                Context.Trace.Info(
                    "MovePolicy",
                    $"{reason} skipped: keep current movement objective until an action succeeds");
                return false;
            }

            var moveAction = action as MoveAction;
            var moveDestination = moveAction != null ? GetMoveDestination(moveAction) : null;
            if (IsCollectingIntents)
            {
                m_pendingIntentMoveCell = moveDestination;
                m_pendingIntentMovementCost = moveDestination != null && Fighter.Cell != null
                    ? (int)Fighter.Position.Point.ManhattanDistanceTo(new MapPoint(moveDestination))
                    : 0;
                m_pendingIntentMoveSource = m_intentSource;
                m_pendingIntentMoveReason = reason;
                m_pendingIntentAllowTeamPortalTraversal = allowTeamPortalTraversal;
                m_pendingIntentAllowUnsafeActionMove = allowTackleRiskWithRemainingAp;
                Context?.Trace?.Info(
                    "Intent",
                    $"proposed movement cell={moveDestination?.Id ?? (short)-1} cost={m_pendingIntentMovementCost} reason={reason}");
                return true;
            }
            var sramTrapPayoffMove = IsSramTrapPayoffMove(reason);
            var adventurerMoveAction = action as AdventurerMoveAction;
            if (adventurerMoveAction != null && sramTrapPayoffMove)
                adventurerMoveAction.AllowOwnedTrapBuffer = true;
            if (Context?.Breed == PlayableBreedEnum.Roublard)
                Context.Trace?.Info("Move", $"roublard_run_move action={action.GetType().Name} reason={reason}");

            if (BlocksWalkWhileLockedWithRemainingAp(
                Fighter.AP,
                HasTackleRiskAt(Fighter.Cell),
                allowTackleRiskWithRemainingAp))
            {
                Context?.Trace?.Info("Move", $"{reason} skipped: tackle risk with AP remaining");
                return false;
            }

            if (moveAction != null
                && Context?.Breed == PlayableBreedEnum.Roublard
                && HasActiveOwnedBomb()
                && MovePathUsesOwnedBombHazard(moveDestination))
            {
                Context?.Trace?.Info("Move", $"{reason} skipped: path crosses owned bomb hazard");
                return false;
            }

            if (moveAction != null
                && Context?.Breed == PlayableBreedEnum.Sram
                && HasOwnedTrapOnBoard()
                && MovePathUsesOwnedTrap(moveDestination)
                && (!sramTrapPayoffMove || MovePathUsesOwnedTrapCenter(moveDestination)))
            {
                Context?.Trace?.Info("Move", $"{reason} skipped: path crosses owned trap");
                return false;
            }

            var movementHistory = Context?.Brain?.GetOrCreateFightState(
                AdventurerMovementHistory.FightStateKey,
                () => new AdventurerMovementHistory());
            var boundEliotropePortalDamage = Context?.Breed == PlayableBreedEnum.Eliotrope
                && allowTacticalDamageMove;
            var provenApproachMove = IsProvenApproachMove(moveDestination, reason);
            // A tactical damage move ends in an actual cast, so it is real progress
            // rather than a pure movement oscillation: let it reuse/reverse the
            // previous path to reach its cast cell. Without this, a ranged/summon
            // class that committed to a cell can never make the corrective step to
            // cast and loops in place.
            var allowBoundPathReuse = allowBoundAction
                || boundEliotropePortalDamage
                || provenApproachMove
                || allowTacticalDamageMove;
            var allowImmediatePathReverse = allowBoundAction
                || boundEliotropePortalDamage
                || allowTacticalDamageMove;

            // The path to the requested destination is needed by several
            // guards below (loop detection, portals, tackle). Compute it once:
            // FindPath is deterministic for a given board state.
            Path sharedMovePath = null;
            var sharedMovePathComputed = false;
            Path GetSharedMovePath(Cell destination)
            {
                if (!sharedMovePathComputed)
                {
                    sharedMovePathComputed = true;
                    if (destination != null
                        && Fighter?.Fight != null
                        && Fighter.Cell != null
                        && destination.Id != Fighter.Cell.Id)
                    {
                        sharedMovePath = new Pathfinder(new AdventurerFightCellsInformationProvider(
                                Fighter.Fight,
                                Fighter,
                                allowTeamPortalTraversal: allowTeamPortalTraversal))
                            .FindPath(Fighter.Position.Cell.Id, destination.Id, false, Fighter.MP);
                    }
                }

                return sharedMovePath;
            }

            var sharedPath = GetSharedMovePath(moveDestination);
            var plannedPathCellIds = moveDestination == null
                || sharedPath == null
                || sharedPath.IsEmpty()
                || sharedPath.EndCell?.Id != moveDestination.Id
                ? null
                : (IReadOnlyList<short>)sharedPath.GetPath()
                    .Where(cell => cell != null)
                    .Select(cell => cell.Id)
                    .ToList();
            if (movementHistory != null
                && !movementHistory.CanRequestMovement(reason, allowBoundAction))
            {
                Context?.Trace?.Info(
                    "Move",
                    $"{reason} skipped: previous offensive movement still requires an action");
                return false;
            }

            if (moveDestination != null
                && movementHistory != null
                && !IsLockedMeleeEscape(reason)
                && !movementHistory.CanVisitForProgress(
                    moveDestination.Id,
                    reason,
                    allowBoundPathReuse))
            {
                Context?.Trace?.Info("Move", $"{reason} skipped: movement loop cell={moveDestination.Id}");
                return false;
            }
            if (moveDestination != null
                && movementHistory != null
                && !IsLockedMeleeEscape(reason)
                && !movementHistory.CanFollowImmediateMove(
                    sourceCellId,
                    moveDestination.Id,
                    reason,
                    allowImmediatePathReverse))
            {
                Context?.Trace?.Info("Move", $"{reason} skipped: immediate movement reversal {sourceCellId}->{moveDestination.Id}");
                return false;
            }
            if (plannedPathCellIds != null
                && movementHistory != null
                && !IsLockedMeleeEscape(reason)
                && !allowBoundPathReuse
                && !IsDefensiveRetreat(moveDestination)
                && !movementHistory.CanFollowPath(plannedPathCellIds, reason))
            {
                Context?.Trace?.Info("Move", $"{reason} skipped: path reverses the previous movement");
                return false;
            }
            if (moveAction != null
                && Context?.Breed == PlayableBreedEnum.Eliotrope
                && HasEndTurnMoveAlreadyThisTurn()
                && !IsLockedMeleeEscape(reason))
            {
                Context?.Trace?.Info("Move", $"{reason} skipped: eliotrope already moved this turn");
                return false;
            }

            if (!allowTeamPortalTraversal
                && moveAction != null
                && PathUsesTeamActivePortal(GetSharedMovePath(moveDestination)?.GetPath()))
            {
                Context?.Trace?.Info("Move", $"{reason} skipped: path uses team portal");
                return false;
            }

            if (!allowTeamPortalTraversal
                && moveAction != null
                && IsTeamActivePortalCell(moveDestination))
            {
                Context?.Trace?.Info("Move", $"{reason} skipped: destination is team portal");
                return false;
            }

            if (moveAction != null
                && Fighter.AP > 0
                && !allowTackleRiskWithRemainingAp
                && PathRisksTackle(GetSharedMovePath(moveDestination)?.GetPath()))
            {
                Context?.Trace?.Info("Move", $"{reason} skipped: path risks tackle with AP remaining");
                return false;
            }

            var nearestEnemyBeforeMove = moveDestination != null && Fighter?.Cell != null
                ? DistanceToNearestEnemy(Fighter.Cell)
                : -1;

                       foreach (var result in action.Execute(Context?.Brain ?? Fighter.Brain))
                       {
                           if (result == RunStatus.Success)
                           {
                    Context?.InvalidateAnalysisCache();
                    var reachedDestination = moveDestination == null
                        || Fighter?.Cell != null && Fighter.Cell.Id == moveDestination.Id;
                    if (!reachedDestination)
                    {
                        Context?.Trace?.Info(
                            "Move",
                            $"{reason} failed: movement stopped at cell={Fighter?.Cell?.Id ?? (short)-1} before destination={moveDestination.Id}");

                        if (!allowPartialMove)
                        {
                            Context?.Trace?.Info(
                                "Move",
                                $"{reason} partial movement rejected for an exact destination");
                            return false;
                        }

                        if (!ShouldAcceptPartialMove(
                            sourceCellId,
                            Fighter?.Cell?.Id ?? (short)-1,
                            moveDestination.Id))
                        {
                            return false;
                        }

                        Context?.Trace?.Info(
                            "Move",
                            $"{reason} partial movement accepted: kept cell={Fighter.Cell.Id} instead of restarting the route");
                    }

                    if (sourceCellId >= 0
                        && Fighter.Cell != null
                        && Fighter.Cell.Id != sourceCellId)
                    {
                        var destinationCellId = Fighter.Cell.Id;
                        var recordedPathCellIds = plannedPathCellIds;
                        if (!reachedDestination && sharedPath != null)
                        {
                            recordedPathCellIds = sharedPath.GetPath()
                                .Where(cell => cell != null)
                                .TakeWhile(cell => cell.Id != destinationCellId)
                                .Select(cell => cell.Id)
                                .Concat(new[] { destinationCellId })
                                .ToList();
                        }
                        if (movementHistory != null)
                        {
                            movementHistory.RecordMove(sourceCellId, destinationCellId);
                            movementHistory.RecordPath(recordedPathCellIds);
                            var nearestEnemyAfterMove = DistanceToNearestEnemy(Fighter.Cell);
                            if (nearestEnemyBeforeMove >= 0 && nearestEnemyAfterMove >= 0)
                            {
                                movementHistory.RecordMoveDirection(
                                    nearestEnemyAfterMove < nearestEnemyBeforeMove
                                        ? AdventurerMoveDirection.Approach
                                        : nearestEnemyAfterMove > nearestEnemyBeforeMove
                                            ? AdventurerMoveDirection.Retreat
                                            : AdventurerMoveDirection.Lateral,
                                nearestEnemyAfterMove);
                            }
                        }
                        ObserveUsefulTeamMovement(sourceCellId, destinationCellId, reason);
                        Context?.TurnCoordinator?.RecordMovement(reason);
                        Context?.Trace?.RecordMovementExecuted();
                    }
                    Context?.Trace?.Info("Move", reason);
                    return true;
                }

                if (result == RunStatus.Failure)
                    return false;
            }

            return false;
        }

        private void ObserveUsefulTeamMovement(
            short sourceCellId,
            short destinationCellId,
            string reason)
        {
            if (Context?.TeamCoordinator == null || sourceCellId == destinationCellId)
                return;

            Context.RefreshTeamSnapshot();
            Context.TeamCoordinator.Observe(new AdventurerTeamObservation(
                AdventurerTeamObservationKind.UsefulMovement,
                Fighter != null ? Fighter.Id : 0d,
                spellId: 0,
                targetId: 0d,
                targetCellId: 0,
                sourceCellId: sourceCellId,
                destinationCellId: destinationCellId,
                reason: reason ?? "movement succeeded"));
            Context.RefreshTeamSnapshot();
        }

        private IReadOnlyList<short> GetPlannedPathCellIds(Cell moveDestination)
        {
            if (moveDestination == null
                || Fighter?.Fight == null
                || Fighter.Cell == null
                || moveDestination.Id == Fighter.Cell.Id)
            {
                return null;
            }

            var path = new Pathfinder(new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter))
                .FindPath(Fighter.Position.Cell.Id, moveDestination.Id, false, Fighter.MP);
            if (path == null || path.IsEmpty() || path.EndCell?.Id != moveDestination.Id)
                return null;

            return path.GetPath()
                .Where(cell => cell != null)
                .Select(cell => cell.Id)
                .ToList();
        }

        private bool IsRequiredAttackMove(AdventurerCandidate candidate)
        {
            if (candidate == null
                || !candidate.IsDamage
                || candidate.MoveCell == null
                || candidate.MovementCost <= 0
                || Fighter == null
                || Fighter.Cell == null
                || HasCurrentCellDirectDamage())
            {
                return false;
            }

            var spell = candidate.Spell ?? Fighter.GetSpell(candidate.SpellId);
            var targetCell = candidate.CastCell ?? candidate.Target?.Cell;
            return spell != null
                && targetCell != null
                && CanCastFromCell(spell, candidate.MoveCell, targetCell);
        }

        private bool IsProvenApproachMove(Cell destination, string reason)
        {
            if (destination == null
                || Fighter?.Cell == null
                || Context?.Enemies == null
                || string.IsNullOrWhiteSpace(reason))
            {
                return false;
            }

            var normalizedReason = reason.ToLowerInvariant();
            if (!normalizedReason.Contains("direct_approach")
                && !normalizedReason.Contains("progress_reengage")
                && !normalizedReason.Contains("target_progress"))
            {
                return false;
            }

            var currentPoint = Fighter.Position.Point;
            var destinationPoint = new MapPoint(destination);
            var enemies = Context.Enemies.Where(enemy => enemy != null && enemy.IsAlive() && enemy.Cell != null).ToList();
            if (enemies.Count == 0)
                return false;

            var currentDistance = enemies.Min(enemy => (int)currentPoint.ManhattanDistanceTo(enemy.Position.Point));
            var destinationDistance = enemies.Min(enemy => (int)destinationPoint.ManhattanDistanceTo(enemy.Position.Point));
            return destinationDistance < currentDistance;
        }

        private bool HasEndTurnMoveAlreadyThisTurn()
        {
            return Context?.Trace?.HasMarker(AdventurerDecisionMarker.EndTurnMove) == true;
        }

        private Cell GetMoveDestination(MoveAction action)
        {
            if (action == null || Fighter?.Fight?.Map?.Cells == null)
                return null;

            if (action.DestinationCell != null)
                return action.DestinationCell;

            var id = action.Destination?.CellId ?? -1;
            return id >= 0 && id < Fighter.Fight.Map.Cells.Length
                ? Fighter.Fight.Map.Cells[id]
                : null;
        }

        private bool IsLockedMeleeEscape(string reason)
        {
            if (string.Equals(reason, "leave_enemy_contact", StringComparison.OrdinalIgnoreCase))
                return true;

            return string.Equals(reason, "escape locked melee", StringComparison.OrdinalIgnoreCase)
                && Fighter != null
                && Fighter.Cell != null
                && Fighter.GetTacklers(Fighter.Cell).Any();
        }

        internal bool HasTackleRiskWithRemainingAp()
        {
            if (Fighter == null || Fighter.AP <= 0 || Fighter.Cell == null)
                return false;

            return HasTackleRiskAt(Fighter.Cell);
        }

        internal static bool BlocksWalkWhileLockedWithRemainingAp(
            int remainingAp,
            bool currentCellHasTackleRisk,
            bool allowTackleRiskWithRemainingAp = false)
        {
            return !allowTackleRiskWithRemainingAp
                && remainingAp > 0
                && currentCellHasTackleRisk;
        }

        private bool HasTackleRiskAt(Cell cell)
        {
            if (Fighter == null || cell == null)
                return false;

            return Fighter.GetTackledAP(Fighter.AP, cell) > 0;
        }

        private bool HasActiveOwnedBomb()
        {
            return Fighter?.Bombs != null
                && Fighter.Bombs.Any(bomb => bomb != null && bomb.IsAlive());
        }

        private bool HasOwnedBombWall()
        {
            return Fighter?.Bombs != null
                && Fighter.Bombs.Any(bomb => bomb != null && bomb.IsAlive() && bomb.Walls.Count > 0);
        }

        private bool IsOwnedBombWallCell(Cell cell)
        {
            if (Fighter?.Bombs == null || cell == null)
                return false;

            return Fighter.Bombs
                .Where(bomb => bomb != null && bomb.IsAlive())
                .SelectMany(bomb => bomb.Walls)
                .Distinct()
                .Any(wall => wall.Contains(cell));
        }

        internal static bool IsWithinBombExplosionZone(short cellId, short bombCellId)
        {
            return new MapPoint(cellId).ManhattanDistanceTo(new MapPoint(bombCellId))
                <= SummonedBomb.ExplosionZone;
        }

        private bool IsOwnedBombBlastCell(Cell cell)
        {
            if (Fighter?.Bombs == null || cell == null)
                return false;

            return Fighter.Bombs
                .Where(bomb => bomb != null && bomb.IsAlive() && bomb.Cell != null)
                .Any(bomb => IsWithinBombExplosionZone(cell.Id, bomb.Cell.Id));
        }

        private bool IsOwnedBombUnsafeCell(Cell cell)
        {
            return IsOwnedBombWallCell(cell) || IsOwnedBombBlastCell(cell);
        }

        private bool MovePathUsesOwnedBombHazard(Cell destination)
        {
            if (destination == null || Fighter?.Fight?.Map?.Cells == null || Fighter.Cell == null)
                return false;

            if (IsOwnedBombUnsafeCell(destination))
                return true;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter));
            var path = pathfinder.FindPath(Fighter.Cell.Id, destination.Id, false, Fighter.MP);
            return path != null
                && !path.IsEmpty()
                && path.GetPath().Skip(1).Any(IsOwnedBombUnsafeCell);
        }

        private bool MovePathUsesOwnedTrap(Cell destination)
        {
            if (destination == null || Fighter?.Fight?.Map?.Cells == null || Fighter.Cell == null)
                return false;

            var ownedTraps = Fighter.Fight.GetTriggers()
                .OfType<Trap>()
                .Where(trap => trap != null && trap.Caster?.Id == Fighter.Id)
                .ToList();
            if (ownedTraps.Count == 0)
                return false;

            var pathfinder = new Pathfinder(new AdventurerFightCellsInformationProvider(Fighter.Fight, Fighter));
            var path = pathfinder.FindPath(Fighter.Cell.Id, destination.Id, false, Fighter.MP);
            var hazardCells = new HashSet<short>(
                Fighter.Fight.Map.Cells
                    .Where(cell => cell != null && ownedTraps.Any(trap =>
                        trap.CenterCell != null
                        && new MapPoint(cell).ManhattanDistanceTo(new MapPoint(trap.CenterCell))
                            <= SramAdventurerPolicy.GetTrapSafetyRadius(trap.Shape.Size)))
                    .Select(cell => cell.Id));
            return path != null
                && !path.IsEmpty()
                && PathCrossesHazard(path.GetPath().Skip(1), hazardCells);
        }

        private bool MovePathUsesOwnedTrapCenter(Cell destination)
        {
            if (destination == null || Fighter?.Fight == null || Fighter.Cell == null)
                return false;

            var centers = new HashSet<short>(Fighter.Fight.GetTriggers()
                .OfType<Trap>()
                .Where(trap => trap?.Caster?.Id == Fighter.Id && trap.CenterCell != null)
                .Select(trap => trap.CenterCell.Id));
            var path = new Pathfinder(new AdventurerFightCellsInformationProvider(
                    Fighter.Fight,
                    Fighter,
                    allowOwnedTrapBuffer: true))
                .FindPath(Fighter.Cell.Id, destination.Id, false, Fighter.MP);
            return path != null
                && !path.IsEmpty()
                && path.GetPath().Skip(1).Any(cell => cell != null && centers.Contains(cell.Id));
        }

        private static bool IsSramTrapPayoffMove(string reason)
        {
            return !string.IsNullOrWhiteSpace(reason)
                && reason.IndexOf("opposite target for peur trap payoff", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool IsTeamActivePortalCell(Cell cell)
        {
            if (Fighter?.Fight == null || cell == null)
                return false;

            return EliotropePortalRules.IsAlliedActivePortalCell(
                GetTeamActivePortalCellIds(),
                cell.Id);
        }

        private IEnumerable<short> GetTeamActivePortalCellIds()
        {
            if (Fighter?.Fight == null)
                return Enumerable.Empty<short>();

            return Fighter.Fight.GetTriggers()
                .OfType<Portal>()
                .Where(portal => portal.Caster?.Team == Fighter.Team
                    && portal.IsActive
                    && portal.CenterCell != null)
                .Select(portal => portal.CenterCell.Id);
        }

        private bool IsEliotropePortalSetupOnTeamPortal(int spellId, Cell cell)
        {
            return Context?.Breed == PlayableBreedEnum.Eliotrope
                && EliotropePortalController.IsPortalSpell(spellId)
                && IsTeamActivePortalCell(cell);
        }

        private bool IsEliotropePortalNeutralization(int spellId, Cell cell)
        {
            return Context?.Breed == PlayableBreedEnum.Eliotrope
                && EliotropePortalController.IsNeutralSpell(spellId)
                && IsTeamActivePortalCell(cell);
        }

        public bool HasOwnedTrapOnBoard()
        {
            return Fighter?.Fight != null
                && Fighter.Fight.GetTriggers()
                    .OfType<Trap>()
                    .Any(trigger => trigger.Caster?.Id == Fighter.Id);
        }

        private bool IsSelfTarget(FightActor target)
        {
            return Fighter != null
                && target != null
                && target.Id == Fighter.Id;
        }

        public bool IsFreeUnmarkedCell(Cell cell)
        {
            return Fighter?.Fight != null
                && cell != null
                && Fighter.Fight.IsCellFree(cell)
                && !Fighter.Fight.GetTriggers()
                    .Any(trigger => trigger.CenterCell != null && trigger.CenterCell.Id == cell.Id);
        }

        private bool IsFecaTeleglyphTarget(int spellId, Cell cell)
        {
            return Context?.Breed == PlayableBreedEnum.Feca
                && spellId == FecaTeleglyph
                && Fighter?.Fight != null
                && cell != null
                && Fighter.Fight.IsCellFree(cell)
                && Fighter.Fight.GetTriggers()
                    .OfType<Glyph>()
                    .Any(glyph => glyph != null
                        && glyph.CanBeForced
                        && glyph.Caster?.Id == Fighter.Id
                        && glyph.ContainsCell(cell));
        }

        private string GetSpellName(int spellId)
        {
            if (Fighter == null)
                return null;

            var spell = Fighter.GetSpell(spellId);
            return spell?.Name;
        }

        public static bool IsDirectOffensiveSpell(int spellId, SpellSemantic semantic)
        {
            if (semantic == null)
                return false;

            if (s_nonDirectAutoDamageSpells.Contains(spellId))
                return false;

            if (s_directDamageWithSecondarySetupSpells.Contains(spellId))
                return semantic.TargetsEnemies && semantic.TotalAverageDamage > 0;

            // A spell can deal damage itself and also execute technical
            // setup sub-spells (Telefrag, lance cleanup, glyph bookkeeping,
            // ...). Capabilities are recursive, so those child capabilities
            // must not turn the parent's own damage into a non-offensive cast.
            if (semantic.Damages.Any() && semantic.TargetsEnemies)
                return true;

            if (semantic.HasCapability(SpellCapability.SummonsCreature)
                || semantic.HasCapability(SpellCapability.CreatesDouble)
                || semantic.HasCapability(SpellCapability.PlacesGlyph)
                || semantic.HasCapability(SpellCapability.PlacesTrap))
            {
                return false;
            }

            return semantic.TargetsEnemies && semantic.TotalAverageDamage > 0;
        }

        public static bool IsDirectOffensiveSpell(Spell spell)
        {
            if (spell == null)
                return false;

            var semantic = SpellSemanticBuilder.Build(spell);
            return IsDirectOffensiveSpell(spell.Id, semantic);
        }

        public static bool IsSelfCenteredDamageSpell(SpellSemantic semantic)
        {
            return semantic != null
                && semantic.TotalAverageDamage > 0
                && semantic.TargetsSelf
                && semantic.TargetsEnemies
                && semantic.Range == 0
                && semantic.ZoneSize > 0;
        }

        private static bool RequiresUnmarkedCell(SpellSemantic semantic)
        {
            return semantic != null
                && (semantic.HasCapability(SpellCapability.PlacesTrap)
                    || semantic.HasCapability(SpellCapability.PlacesGlyph));
        }

        private string DescribeTarget(FightActor target)
        {
            if (target == null)
                return "cell";

            if (Fighter != null && target.Id == Fighter.Id)
                return "self";

            var side = Fighter != null && target.Team == Fighter.Team ? "ally#" : "enemy#";
            return side + target.Id;
        }

        private string DescribeTarget(FightActor target, Cell cell)
        {
            if (target == null)
                return cell != null ? "cell#" + cell.Id : "cell";

            return DescribeTarget(target);
        }

        private bool CanCastFromCell(Spell spell, Cell sourceCell, Cell targetCell)
        {
            return CanCastFromCell(spell, sourceCell, targetCell, false);
        }

        private bool CanCastFromCell(
            Spell spell,
            Cell sourceCell,
            Cell targetCell,
            bool ignoreStateConstraints)
        {
            return GetCastResultFromCell(
                spell,
                sourceCell,
                targetCell,
                ignoreHistory: false,
                ignoreStateConstraints: ignoreStateConstraints) == SpellCastResult.OK;
        }

        private SpellCastResult GetCastResultFromCell(
            Spell spell,
            Cell sourceCell,
            Cell targetCell,
            bool ignoreHistory,
            bool ignoreStateConstraints = false)
        {
            if (spell == null || sourceCell == null || targetCell == null || Fighter == null)
                return SpellCastResult.CANNOT_PLAY;

            var cast = CreateRuntimeCast(spell, targetCell, ignoreStateConstraints);
            cast.CastCell = sourceCell;
            if (ignoreHistory)
            {
                cast.BypassedConditions = (cast.BypassedConditions ?? new SpellCastResult[0])
                    .Concat(new[] { SpellCastResult.HISTORY_ERROR })
                    .Distinct()
                    .ToArray();
            }

            return Fighter.CanCastSpell(cast);
        }

        private SpellCastInformations CreateRuntimeCast(Spell spell, Cell targetCell)
        {
            return CreateRuntimeCast(spell, targetCell, false);
        }

        private SpellCastInformations CreateRuntimeCast(
            Spell spell,
            Cell targetCell,
            bool ignoreStateConstraints)
        {
            var bypassed = new List<SpellCastResult> { SpellCastResult.CANNOT_PLAY };
            if (targetCell != null && Fighter?.Fight?.GetOneFighter(targetCell) != null)
                bypassed.Add(SpellCastResult.UNWALKABLE_CELL);
            if (spell != null && IsFecaTeleglyphTarget(spell.Id, targetCell))
                bypassed.Add(SpellCastResult.CELL_NOT_FREE);
            if (ignoreStateConstraints)
                bypassed.Add(SpellCastResult.STATE_REQUIRED);

            return new SpellCastInformations(Fighter, spell, targetCell)
            {
                BypassedConditions = bypassed.ToArray(),
                Silent = true
            };
        }

        private static AdventurerCastPlan CreateCastPlan(int spellId, FightActor target, Cell castCell, Cell moveCell, int movementCost)
        {
            return new AdventurerCastPlan
            {
                SpellId = spellId,
                Target = target,
                CastCell = castCell,
                MoveCell = moveCell,
                MovementCost = movementCost
            };
        }

        private bool IsTestMode => m_knownTestSpells != null;
    }
}
