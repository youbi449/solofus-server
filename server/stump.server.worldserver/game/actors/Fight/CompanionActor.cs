using Stump.Server.WorldServer.Game.Adventurers;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Items;
using Stump.Core.Attributes;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Interfaces;
using Stump.Server.WorldServer.Game.Actors.Look;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Companions;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Summon;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Targets;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Fights.Results;
using Stump.Server.WorldServer.Game.Fights.Results.Data;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Cells.Shapes;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Casts;
using Stump.Server.WorldServer.Game.Spells.Semantics;
using Stump.Server.WorldServer.Handlers.Basic;
using Stump.Server.WorldServer.Handlers.Characters;
using Stump.Server.WorldServer.Handlers.Inventory;
using Stump.Server.WorldServer.AI.Fights.Spells;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Core.Threading;

namespace Stump.Server.WorldServer.Game.Actors.Fight
{
    public sealed class CompanionActor : NamedFighter
    {
        // SpellState.preventsFight blocks the close-combat weapon action in
        // the client; it does not delete the fighter's whole turn. Character
        // fighters already ignore it in CanPlay(). Adventurers must do the
        // same, otherwise Pandawa drunk states make their AI skip every turn.
        public override bool CanPlay()
        {
            return true;
        }

        // FIELDS

        int m_damageTakenBeforeFight;
        int m_criticalWeaponBonus;
        int m_weaponUses;
        bool m_left;
        private bool m_isInManualMode;
        private bool m_debugMode;
        private bool m_stepMode;
        private bool m_stepWaiting;
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        public const byte DefaultSolofusCompanionGenericId = 1;
        private const int ForgelanceArmedBootstrapSpellId = 23385;
        private const int ForgelanceArmedStateId = 3360;
        private const int ForgelanceDisarmedStateId = 3361;
        private const int ForgelanceAlternateArmedStateId = 3589;
        private const int OsamodasFightInitializationSpellId = 13991;
        private const int OsamodasNeutralChargeStateId = 1212;
        public event Action<CompanionActor> TurnAboutToStart;
        public event Action<CompanionActor, bool> TurnExecutionFinished;

        public string LastTurnExecutionStatus { get; private set; }
        public string LastTurnExecutionError { get; private set; }

        // CONSTRUCTORS
        public CompanionActor(Character character, FightTeam team, ActorLook look, List<Spell> spell, byte companionId,
           int id) : base(team)
        {
            FighterId = id;
            Master = character;
            Look = look;
            Look.RemoveAuras();
            Cell cell;
            CompanionId = ResolveClientCompanionGenericId(character, companionId);
            ForcedElement = (character as BotCharacter)?.ForcedElement;
            CompanionStats = new StatsFields(this);
            CompanionStats.InitializeFromStats(character.Stats);
            CompanionSpell = EnsureDocumentedCompanionSpells(character, spell);
            if (!Fight.FindRandomFreeCell(this, out cell)) return;
            Position = new ObjectPosition(character.Map, cell, character.Direction);
            InitializeCharacterFighter();
            Brain = new AdventurerBrain(this);

            // Register to turn start event to execute the script
            Fight.TurnStarted += OnTurnStarted;

            Fight.FightStarted += OnFightStarted;
            Fight.FightEnded   += OnFightEnded;
        }



        private static List<Spell> EnsureDocumentedCompanionSpells(Character character, List<Spell> spells)
        {
            var result = spells ?? new List<Spell>();
            if (character == null)
                return result;

            foreach (var spellId in GetDocumentedCompanionSpellIds(character.BreedId))
            {
                var template = SpellManager.Instance.GetSpellTemplate(spellId);
                if (template == null)
                    continue;

                var level = ResolveDocumentedAdventurerSpellLevel(
                    character.BreedId,
                    spellId,
                    SpellManager.Instance.GetSpellLevels(spellId)
                        .Select(entry => (int)entry.MinPlayerLevel),
                    character.Level);
                result.RemoveAll(spell => spell != null && spell.Id == spellId);
                if (level == 0)
                    continue;

                result.Add(new Spell(template, level));
            }

            // BotCharacter already owns the real breed spell progression from breeds_spells.
            // Do not filter it through the legacy item-companion allowlist: that list is not
            // the source of truth for AI breed spells and used to remove Sram Sournoiserie (61).
            if (character is BotCharacter)
                return result;

            return FilterLegacyItemCompanionSpellIds(character.BreedId, result);
        }

        internal static byte ResolveDocumentedCompanionSpellLevel(
            IEnumerable<int> minimumPlayerLevels,
            int characterLevel)
        {
            if (minimumPlayerLevels == null)
                return 0;

            var level = minimumPlayerLevels.Count(minimumLevel => minimumLevel <= characterLevel);
            return (byte)Math.Min(byte.MaxValue, Math.Max(0, level));
        }

        internal static byte ResolveDocumentedAdventurerSpellLevel(
            PlayableBreedEnum breed,
            int spellId,
            IEnumerable<int> minimumPlayerLevels,
            int characterLevel)
        {
            var levels = minimumPlayerLevels?.ToArray() ?? new int[0];
            var level = ResolveDocumentedCompanionSpellLevel(levels, characterLevel);
            if (level == 0 && levels.Length > 0 && RequiresEarlyDocumentedUtilitySpell(breed, spellId))
                return 1;

            return level;
        }

        internal static bool RequiresEarlyDocumentedUtilitySpell(PlayableBreedEnum breed, int spellId)
        {
            // Roublabot is required by the Roublard Adventurer to push or pull
            // enemies into bomb walls. Without it, low-level Roublards reserve
            // wall setups that their normal progression cannot finish.
            return breed == PlayableBreedEnum.Roublard && spellId == 13429;
        }

        // Legacy item companions do not use the BotCharacter breed spell path.
        // Keep their old compatibility filter isolated from the IA breed path above.
        private static List<Spell> FilterLegacyItemCompanionSpellIds(PlayableBreedEnum breed, List<Spell> spells)
        {
            if (spells == null)
                return new List<Spell>();

            var allowed = GetLegacyItemCompanionAllowedSpellIds(breed);
            if (allowed == null)
                return spells;

            return spells
                .Where(spell => spell != null && allowed.Contains(spell.Id))
                .GroupBy(spell => spell.Id)
                .Select(group => group.OrderByDescending(spell => spell.CurrentLevel).First())
                .OrderBy(spell => spell.Id)
                .ToList();
        }

        private static HashSet<int> GetLegacyItemCompanionAllowedSpellIds(PlayableBreedEnum breed)
        {
            switch (breed)
            {
                case PlayableBreedEnum.Sram:
                    return new HashSet<int>
                    {
                        62, 63, 64, 65, 66, 67, 68, 69, 70, 71,
                        72, 73, 74, 75, 76, 77, 78, 79, 80,
                        9794, 9795, 9796, 9800, 9801, 9803, 9807, 9808, 9812, 9813
                    };
                default:
                    return null;
            }
        }

        private static IEnumerable<int> GetDocumentedCompanionSpellIds(PlayableBreedEnum breed)
        {
            switch (breed)
            {
                case PlayableBreedEnum.Sram:
                    return new[] { 9800, 9803 };
                case PlayableBreedEnum.Ouginak:
                    return new[] { 8311, 8331, 8333 };
                case PlayableBreedEnum.Roublard:
                    return new[] { 13429 };
                default:
                    return Enumerable.Empty<int>();
            }
        }



        // PROPERTIES
        public Character Master { get; }
        public byte CompanionId { get; set; }

        public ReadyChecker PersonalReadyChecker { get; set; }
        public List<Spell> CompanionSpell { get; set; }

        public int FighterId { get; set; }

        public override int Id => FighterId;

        public override string Name => Master.Name;

        public override ActorLook Look { get; set; }

        public override ObjectPosition MapPosition => Position;

        public override ushort Level => Master.Level;

        public StatsFields CompanionStats { get; set; }

        public override StatsFields Stats => CompanionStats;

        public bool IsDisconnected { get; private set; }

        public int? RemainingRounds { get; private set; }

        public bool IsInManualMode
        {
            get => m_isInManualMode;
            set => m_isInManualMode = value;
        }

        public bool DebugMode
        {
            get => m_debugMode;
            set => m_debugMode = value;
        }

        public bool StepMode
        {
            get => m_stepMode;
            set
            {
                m_stepMode = value;
                if (!value) m_stepWaiting = false;
            }
        }

        public bool StepWaiting
        {
            get => m_stepWaiting;
            set => m_stepWaiting = value;
        }

        public ElementType? ForcedElement { get; set; }

        public PlayableBreedEnum Breed => Master.BreedId;

        public override Dictionary<int, Spell> Spells
        {
            get => CompanionSpell?.ToDictionary(s => s.Id) ?? new Dictionary<int, Spell>();
            set { /* ignored — companion spells are managed via CompanionSpell */ }
        }

        public int MaxAP => Stats[PlayerFields.AP].Total;

        public int MaxMP => Stats[PlayerFields.MP].Total;

        // METHODS

        public void LeaveFight(bool force = false)
        {
            if (HasLeft())
                return;

            m_left = !force;

            OnLeft();
        }

        public override bool HasLeft() => m_left;
        private void InitializeCharacterFighter()
        {
            m_damageTakenBeforeFight = Stats.Health.DamageTaken;


            // Suppression de la réinitialisation des dégâts pour tous les types de combat
            // Les compagnons doivent garder leurs vraies statistiques en combat
            // if (Fight.FightType == FightTypeEnum.FIGHT_TYPE_CHALLENGE)
            // {
            //     Stats.Health.DamageTaken = 0;
            // }
        }

        public CharacterCharacteristicsInformations GetAdventurerStatsMessage()
        {
            return CharacterCharacteristics273.Build(
                (ulong)Master.Experience,
                (ulong)Master.LowerBoundExperience,
                (ulong)Master.UpperBoundExperience,
                0,
                0,
                Master.GetActorAlignmentExtendInformations(),
                0,
                Master.Energy,
                Master.EnergyMax,
                0,
                0,
                Stats);
        }
        public List<SpellItem> GetSpellsItem()
        {
            return CompanionSpell.Select(spell => new SpellItem(spell.Id, (sbyte)spell.CurrentLevel)).ToList();
        }

        public ShortcutSpell[] GetShortcut()
        {
            var shortcutSpell = new ShortcutSpell[CompanionSpell.Count];
            for (var i = 0; i < CompanionSpell.Count; i++)
            {
                shortcutSpell[i] = new ShortcutSpell((sbyte)i, (ushort)CompanionSpell[i].Id);
            }

            return shortcutSpell;
        }
        public override ObjectPosition GetLeaderBladePosition()
        {
            return GetPositionBeforeMove();
        }

        public override bool CastSpell(SpellCastInformations spell)
        {
            if (!IsFighterTurn() && !spell.Force)
            {
                spell.CastFailureReason =
                    "companion fighter turn changed current="
                    + (Fight?.TimeLine?.Current?.Id.ToString() ?? "-1")
                    + " turnTime=" + TurnTime
                    + " leftMs=" + (Fight != null ? (int)Fight.GetTurnTimeLeft().TotalMilliseconds : -1);
                return false;
            }

            if (spell.Spell.Id != 0)
                return base.CastSpell(spell);

            var weapon = Master.Inventory.TryGetItem(CharacterInventoryPositionEnum.ACCESSORY_POSITION_WEAPON);
            if (weapon == null)
                return false;

            var weaponTemplate = weapon.Template as WeaponTemplate;
            if (weaponTemplate == null || !CanUseWeapon(spell.TargetedCell, weaponTemplate))
            {
                OnSpellCastFailed(spell);
                return false;
            }

            using (Fight.StartSequence(SequenceTypeEnum.SEQUENCE_WEAPON))
            {
                var random = new AsyncRandom();
                var critical = RollCriticalDice(weaponTemplate);
                if (critical == FightSpellCastCriticalEnum.CRITICAL_FAIL)
                {
                    OnWeaponUsed(weaponTemplate, spell.TargetedCell, critical, false);
                    if (!spell.ApFree)
                        UseAP((short)weaponTemplate.ApCost);

                    PassTurn();
                    return false;
                }

                if (critical == FightSpellCastCriticalEnum.CRITICAL_HIT)
                    m_criticalWeaponBonus = weaponTemplate.CriticalHitBonus;

                m_isUsingWeapon = true;
                var effects = weapon.Effects
                    .Where(entry => EffectManager.Instance.IsUnRandomableWeaponEffect(entry.EffectId))
                    .OfType<EffectDice>();
                var handlers = new List<SpellEffectHandler>();
                foreach (var effect in effects)
                {
                    if (effect.Random > 0 && random.NextDouble() > effect.Random / 100d)
                        continue;

                    var handler = EffectManager.Instance.GetSpellEffectHandler(
                        effect,
                        this,
                        new DefaultSpellCastHandler(spell),
                        spell.TargetedCell,
                        critical == FightSpellCastCriticalEnum.CRITICAL_HIT);
                    handler.EffectZone = new Zone(
                        weaponTemplate.Type.ZoneShape,
                        (byte)weaponTemplate.Type.ZoneSize,
                        (byte)weaponTemplate.Type.ZoneMinSize,
                        handler.CastPoint.OrientationTo(handler.TargetedPoint),
                        (int)weaponTemplate.Type.ZoneEfficiencyPercent,
                        (int)weaponTemplate.Type.ZoneMaxEfficiency);
                    handler.Targets = new TargetCriterion[]
                    {
                        new TargetTypeCriterion(SpellTargetType.ALLY_ALL_EXCEPT_SELF, false),
                        new TargetTypeCriterion(SpellTargetType.ENEMY_ALL, false)
                    };
                    handlers.Add(handler);
                }

                OnWeaponUsed(weaponTemplate, spell.TargetedCell, critical, handlers.Any(entry => entry.RequireSilentCast()));
                if (!spell.ApFree)
                    UseAP((short)weaponTemplate.ApCost);

                foreach (var handler in handlers)
                    handler.Apply();
            }

            m_isUsingWeapon = false;
            m_criticalWeaponBonus = 0;
            Fight.CheckFightEnd();
            return true;
        }

        public bool TryUseEquippedWeapon(Cell targetCell)
        {
            if (targetCell == null)
                return false;

            return CastSpell(new SpellCastInformations(this, new Spell(0, 1), targetCell));
        }

        public override SpellCastResult CanCastSpell(SpellCastInformations cast)
        {
            var result = base.CanCastSpell(cast);

            if (result == SpellCastResult.OK || cast.IsConditionBypassed(result))
                return result;

            if (cast.Silent)
                return result;

            if (!IsInManualMode)
                return result;

            switch (result)
            {
                case SpellCastResult.NO_LOS:
                    // Impossible de lancer ce sort : un obstacle gène votre vue !
                    Master.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 174);
                    break;
                case SpellCastResult.HAS_NOT_SPELL:
                    // Impossible de lancer ce sort : vous ne le possédez pas !
                    Master.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 169);
                    break;
                case SpellCastResult.NOT_ENOUGH_AP:
                    // Impossible de lancer ce sort : Vous avez %1 PA disponible(s) et il vous en faut %2 pour ce sort !
                    Master.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 170, AP, cast.SpellLevel.ApCost);
                    break;
                case SpellCastResult.UNWALKABLE_CELL:
                    // Impossible de lancer ce sort : la cellule visée n'est pas disponible !
                    Master.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 172);
                    break;
                case SpellCastResult.CELL_NOT_FREE:
                    //Impossible de lancer ce sort : la cellule visée n'est pas valide !
                    Master.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 193);
                    break;
                default:
                    //Impossible de lancer ce sort actuellement.
                    Master.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 175);
                    break;
            }

            return result;
        }

        public override FightSpellCastCriticalEnum RollCriticalDice(SpellLevelTemplate spell)
            => Master.CriticalMode ? FightSpellCastCriticalEnum.CRITICAL_HIT : base.RollCriticalDice(spell);

        public override FightSpellCastCriticalEnum RollCriticalDice(WeaponTemplate weapon)
            => Master.CriticalMode ? FightSpellCastCriticalEnum.CRITICAL_HIT : base.RollCriticalDice(weapon);

        public override void ResetUsedPoints()
        {
            base.ResetUsedPoints();
            m_weaponUses = 0;
        }

        /*public override Damage CalculateDamageBonuses(Damage damage)
        {
            if (Master.GodMode)
                damage.Amount = short.MaxValue;

            if (m_isUsingWeapon)
                damage.Amount += m_criticalWeaponBonus;

            return base.CalculateDamageBonuses(damage);
        }*/

        public bool CanUseWeapon(Cell cell, WeaponTemplate weapon)
        {
            if (!IsFighterTurn())
                return false;

            if (HasState((int)SpellStatesEnum.AFFAIBLI_42))
                return false;

            var point = new MapPoint(cell);

            if ((weapon.CastInDiagonal && (point.EuclideanDistanceTo(Position.Point) > weapon.WeaponRange || point.EuclideanDistanceTo(Position.Point) < weapon.MinRange)) ||
                (!weapon.CastInDiagonal && point.ManhattanDistanceTo(Position.Point) > weapon.WeaponRange || point.ManhattanDistanceTo(Position.Point) < weapon.MinRange))
                return false;

            if (m_weaponUses >= weapon.MaxCastPerTurn)
                return false;

            return AP >= weapon.ApCost && Fight.CanBeSeen(cell, Position.Cell);
        }

        protected override void OnWeaponUsed(WeaponTemplate weapon, Cell cell, FightSpellCastCriticalEnum critical, bool silentCast)
        {
            m_weaponUses++;
            base.OnWeaponUsed(weapon, cell, critical, silentCast);
        }

        public override Spell GetSpell(int id) => CompanionSpell.FirstOrDefault(x => x.Template.Id == id);

        public override bool HasSpell(int id) => CompanionSpell.Exists(x => x.Template.Id == id);


        public override void ResetFightProperties()
        {
            base.ResetFightProperties();

            if (Fight.IsDeathTemporarily)
                Stats.Health.DamageTaken = m_damageTakenBeforeFight;
            else if (Stats.Health.Total <= 0)
                Stats.Health.DamageTaken = (Stats.Health.TotalMax - 1);
        }

        public override bool MustSkipTurn()
            => base.MustSkipTurn() || (IsDisconnected && Team.GetAllFighters<CharacterFighter>().Any(x => x.IsAlive() && !x.IsDisconnected));

        private void OnTurnStarted(IFight fight, FightActor current)
        {
            if (current == null || current.Id != Id)
                return;

            LastTurnExecutionStatus = "started";
            LastTurnExecutionError = null;

            if (fight is FightDuel runtimeDuel && runtimeDuel.IsCombatRuntimeDuel)
                ResetUsedPoints();

            (Brain as AdventurerBrain)?.BeginTurn();
            try
            {
                TurnAboutToStart?.Invoke(this);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[CompanionActor] Turn start observer failed for {0}/{1}", Name, Breed);
            }
            var aiExecuted = false;

            if (IsInManualMode)
            {
                LastTurnExecutionStatus = "manual_mode";
                Logger.Warn("[Companion {0}/{1}] IsInManualMode=true - adventurer AI is disabled, waiting for player commands", Name, Breed);
                return;
            }

            Logger.Info("[CompanionActor] {0}/{1} AI turn start | AP={2} MP={3} HP={4}/{5} Cell={6} Spells={7}",
                Name, Breed, AP, MP, LifePoints, MaxLifePoints, Cell?.Id,
                string.Join(",", CompanionSpell?.Select(s => $"{s.Id}:{s.Name}") ?? Enumerable.Empty<string>()));

            try
            {
                if (CanPlay())
                {
                    if (Brain == null)
                        Brain = new AdventurerBrain(this);

                    Brain.Play();
                    aiExecuted = true;
                    LastTurnExecutionStatus = "ai_completed";
                }
                else
                    LastTurnExecutionStatus = "cannot_play";
            }
            catch (Exception ex)
            {
                LastTurnExecutionStatus = "ai_exception:" + ex.GetType().Name + ":" + ex.Message;
                LastTurnExecutionError = ex.ToString();
                Logger.Error(ex, "[CompanionActor] Adventurer AI failed for {0}/{1}", Name, Breed);

                if (DebugMode && Master != null)
                    Master.SendServerMessage($"[Companion Debug] {Name} AI failed: {ex.Message}", System.Drawing.Color.Cyan);
            }
            finally
            {
                try
                {
                    TurnExecutionFinished?.Invoke(this, aiExecuted);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "[CompanionActor] Turn trace callback failed for {0}/{1}", Name, Breed);
                }

                fight.StopTurn();
            }
        }

        public void OnFightStarted(IFight fight)
        {
            // Initialize combat logging for movement analysis
            InitializeCombatLogging(fight);

            // 2.73 Osamodas: the charge machine (13992) only grants rank 1 while
            // the Depleted state (1212) is active, and CharacterFighter
            // bootstraps that state at fight start. A companion that skipped it
            // could never charge, so every invocation resolved to the Informo
            // placeholder (5813) and the summon slot was wasted.
            if (Breed == PlayableBreedEnum.Osamodas && !HasState(OsamodasNeutralChargeStateId))
            {
                OsamodasSummonCharges.ApplyStateBuff(
                    this,
                    OsamodasNeutralChargeStateId,
                    new Spell(OsamodasFightInitializationSpellId, 1));
            }

            // BotCharacter Adventurers do not use the legacy equipped-item
            // companion record below, so they never receive a StartingSpellLevelId.
            // Forgelance 2.73 nevertheless starts its combat loop armed: several
            // elemental Lance setup spells are canonically gated by state 3360
            // (or the alternate armed state 3589). Bootstrap that real class state
            // through the canonical 0-AP Armé sub-spell instead of bypassing spell
            // state criteria in the AI/runtime harness.
            var adventurerStartSpellId = Master is BotCharacter
                ? ResolveAdventurerFightStartSpellId(
                    Breed,
                    HasState(ForgelanceArmedStateId),
                    HasState(ForgelanceDisarmedStateId),
                    HasState(ForgelanceAlternateArmedStateId))
                : 0;
            if (adventurerStartSpellId != 0)
            {
                CastAutoSpell(new Spell(adventurerStartSpellId, 1), Cell);
            }

            var item = Master.Inventory.GetItems(CharacterInventoryPositionEnum.INVENTORY_POSITION_ENTITY).FirstOrDefault();
            if (item == null)
                return;

            var companion =
           Singleton<CompanionsManager>.Instance.GetCompanionById(
               item.Template.Id).FirstOrDefault();

            if (companion != null && companion.StartingSpellLevelId != 0)
            {
                var spelltemp = SpellManager.Instance.GetSpellLevel(companion.StartingSpellLevelId).Spell;
                short level = 1;

                if (spelltemp == null)
                    return;

                foreach (var spellLevel in spelltemp.SpellLevelsIds)
                {
                    if (spellLevel == companion.StartingSpellLevelId)
                        break;

                    level++;
                }

                var spell = new Spell(spelltemp.Id, level);

                CastAutoSpell(spell, Cell);
            }

            return;
        }

        internal static int ResolveAdventurerFightStartSpellId(
            PlayableBreedEnum breed,
            bool hasForgelanceArmedState,
            bool hasForgelanceDisarmedState,
            bool hasForgelanceAlternateArmedState)
        {
            if (breed != PlayableBreedEnum.Forgelance
                || hasForgelanceArmedState
                || hasForgelanceDisarmedState
                || hasForgelanceAlternateArmedState)
            {
                return 0;
            }

            return ForgelanceArmedBootstrapSpellId;
        }

        private void OnFightEnded(IFight fight)
        {
        }

        private void InitializeCombatLogging(IFight fight)
        {
            if (string.Equals(Environment.GetEnvironmentVariable("SOLOFUS_WORLD_SERVER_TEST_PROFILE"), "1", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(Environment.GetEnvironmentVariable("SOLOFUS_TEST_VERBOSE_LOGS"), "1", StringComparison.OrdinalIgnoreCase))
                return;

            try
            {
                Console.WriteLine($"[CompanionActor] InitializeCombatLogging called for {Name} (Master.Id: {Master.Id}, Fight.Id: {fight.Id})");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CompanionActor] Error initializing combat logging for {Name}: {ex.Message}");
            }
        }

        public override IFightResult GetFightResult(FightOutcomeEnum outcome) => new CompanionFightResult(this, outcome, Loot);

        public override FightTeamMemberInformations GetFightTeamMemberInformations()
        {
            if (IsSolofusBotCharacter)
                return new FightTeamMemberCharacterInformations(Id, Name, (ushort)Level);

            return new FightTeamMemberEntityInformation(Id, (sbyte)CompanionId, (ushort)Level, GetProtocolMasterId());
        }

        public override GameFightFighterInformations GetGameFightFighterInformations(WorldClient client = null)
        {
            if (IsSolofusBotCharacter)
            {
                return new GameFightCharacterInformations(
                    Id,
                    Look.GetEntityLook(),
                    GetEntityDispositionInformations(client),
                    (sbyte)Team.Id,
                    0,
                    IsAlive(),
                    GetGameFightMinimalStats(client),
                    new ushort[0],
                    Name,
                    Master.Status,
                    0,
                    0,
                    false,
                    Master.Level,
                    Master.GetActorAlignmentInformations(),
                    (sbyte)Master.Breed.Id,
                    Master.Sex != SexTypeEnum.SEX_MALE);
            }

            return new GameFightEntityInformation(
                Id,
                Look.GetEntityLook(),
                GetEntityDispositionInformations(client),
                (sbyte)Team.Id,
                0,
                IsAlive(),
                GetGameFightMinimalStats(client),
                new ushort[0],
                (sbyte)CompanionId,
                (ushort)Level,
                GetProtocolMasterId());
        }

        public override GameFightFighterLightInformations GetGameFightFighterLightInformations(WorldClient client = null)
        {
            if (IsSolofusBotCharacter)
                return new GameFightFighterNamedLightInformations(
                    Id,
                    0,
                    Level,
                    (sbyte)Master.Breed.Id,
                    Master.Sex == SexTypeEnum.SEX_FEMALE,
                    IsAlive(),
                    Name);

            return new GameFightFighterEntityLightInformation(
                Master.Sex == SexTypeEnum.SEX_FEMALE,
                IsAlive(),
                Id,
                0,
                Level,
                (sbyte)Master.Breed.Id,
                (sbyte)CompanionId,
                GetProtocolMasterId());
        }

        private bool IsSolofusBotCharacter => Master is BotCharacter;

        private double GetProtocolMasterId()
        {
            var bot = Master as BotCharacter;
            return bot?.Owner != null ? bot.Owner.Id : Master.Id;
        }

        private static byte ResolveClientCompanionGenericId(Character character, byte companionId)
        {
            return character is BotCharacter ? DefaultSolofusCompanionGenericId : companionId;
        }

        public override string ToString()
        {
            return Master.ToString();
        }

        #region God state
        public override bool UseAP(short amount)
        {
            if (!Master.GodMode)
                return base.UseAP(amount);

            base.UseAP(amount);
            RegainAP(amount);

            return true;
        }

        public override bool UseMP(short amount)
        {
            return Master.GodMode || base.UseMP(amount);
        }

        public override bool LostAP(short amount, FightActor source)
        {
            if (!Master.GodMode)
                return base.LostAP(amount, source);

            base.LostAP(amount, source);
            RegainAP(amount);

            return true;
        }

        public override bool LostMP(short amount, FightActor source)
        {
            return Master.GodMode || base.LostMP(amount, source);
        }


        public override int InflictDamage(Damage damage)
        {
            if (!Master.GodMode)
                return base.InflictDamage(damage);

            damage.GenerateDamages();
            OnBeforeDamageInflicted(damage);

            damage.Source.TriggerBuffs(damage.Source, BuffTriggerType.BeforeAttack, damage);
            TriggerBuffs(damage.Source, BuffTriggerType.BeforeDamaged, damage);
            TriggerBuffs(damage.Source, BuffTriggerType.OnDamaged, damage);

            OnDamageReducted(damage.Source, damage.Amount);

            damage.Source.TriggerBuffs(damage.Source, BuffTriggerType.AfterAttack, damage);
            TriggerBuffs(damage.Source, BuffTriggerType.AfterDamaged, damage);

            OnDamageInflicted(damage);

            return 0;
        }
        public PartyEntityMemberInformation GetPartyCompanionMemberInformations()
        {
            return new PartyEntityMemberInformation(GetPartyCompanionIndexId(), (sbyte)CompanionId, Look.GetEntityLook(),
                (ushort)Stats[PlayerFields.Initiative].Total, (uint)LifePoints, (uint)MaxLifePoints,
                (ushort)Stats[PlayerFields.Prospecting].Total, (byte)Master.RegenSpeed);
        }

        private sbyte GetPartyCompanionIndexId()
        {
            var bot = Master as BotCharacter;
            if (bot?.Owner != null)
            {
                var index = AdventurerManager.Instance?.GetAdventurerIndex(bot.Owner, bot) ?? -1;
                if (index >= 0 && index <= sbyte.MaxValue)
                    return (sbyte)index;
            }

            return Id >= 0 && Id <= sbyte.MaxValue ? (sbyte)Id : (sbyte)0;
        }
        #endregion

        private class CompanionFightResult : FightResult<CompanionActor>, IExperienceResult
        {
            public FightExperienceData ExperienceData { get; private set; }

            public CompanionFightResult(CompanionActor fighter, FightOutcomeEnum outcome, Stump.Server.WorldServer.Game.Fights.Results.FightLoot loot)
                : base(fighter, outcome, loot)
            {
            }

            public new ushort Level => Fighter.Level;

            public override bool CanLoot(FightTeam team)
            {
                // Companions can loot if they are on the winning team and haven't left voluntarily
                bool canLoot = Fighter.Team == team && !Fighter.HasLeft();
                System.Console.WriteLine($"[DEBUG] CompanionFightResult.CanLoot() for {Fighter.Name}: Team match={Fighter.Team == team}, HasLeft={Fighter.HasLeft()}, CanLoot={canLoot}");
                return canLoot;
            }

            public void AddEarnedExperience(long experience)
            {
                if (Fighter.HasLeft() && !Fighter.IsDisconnected)
                    return;

                if (ExperienceData == null && Fighter.Master is BotCharacter botCharacter)
                    ExperienceData = new FightExperienceData(botCharacter);

                if (ExperienceData != null)
                {
                    ExperienceData.ShowExperienceFightDelta = true;
                    ExperienceData.ShowExperience = true;
                    ExperienceData.ShowExperienceLevelFloor = true;
                    ExperienceData.ShowExperienceNextLevelFloor = true;
                    ExperienceData.ExperienceFightDelta += experience;
                    
                    System.Console.WriteLine($"[DEBUG] CompanionFightResult.AddEarnedExperience() for {Fighter.Name}: Added {experience} XP, total delta = {ExperienceData.ExperienceFightDelta}");
                }
            }

            public override FightResultListEntry GetFightResultListEntry()
            {
                if (Fighter.IsSolofusBotCharacter)
                {
                    var additionalDatas = new List<DofusProtocol.Types.FightResultAdditionalData>();

                    if (ExperienceData != null)
                        additionalDatas.Add(ExperienceData.GetFightResultAdditionalData());

                    return new FightResultPlayerListEntry(
                        (ushort)Outcome,
                        0,
                        Loot.GetFightLoot(),
                        Id,
                        Alive,
                        (ushort)Level,
                        additionalDatas.ToArray());
                }

                // Client FightResultEntryWrapper only accepts GameFightEntityInformation
                // companions when the result entry is a fighter entry. Solofus bot
                // companions are named fighters, so they use the player result branch.
                return new FightResultFighterListEntry(
                    (ushort)Outcome,
                    0,
                    Loot.GetFightLoot(),
                    Id,
                    Alive
                );
            }

            public override void Apply()
            {
                // Apply experience to the companion (BotCharacter) FIRST
                if (ExperienceData != null && Fighter.Master is BotCharacter botCharacter)
                {
                    try
                    {
                        // Apply experience directly to the companion
                        botCharacter.AddExperience(ExperienceData.ExperienceFightDelta);
                        System.Console.WriteLine($"[DEBUG] CompanionFightResult.Apply() - Applied {ExperienceData.ExperienceFightDelta} XP to companion {Fighter.Name}, new XP: {botCharacter.Experience}");
                    }
                    catch (Exception ex)
                    {
                        System.Console.WriteLine($"[ERROR] CompanionFightResult.Apply() - Failed to apply XP to companion {Fighter.Name}: {ex.Message}");
                    }
                }

                // Transfer loot to the companion owner - get the real owner from BotCharacter
                Character realOwner = null;
                if (Fighter.Master is BotCharacter botCharacter2)
                {
                    realOwner = botCharacter2.Owner;
                }
                else
                {
                    realOwner = Fighter.Master;
                }

                if (realOwner == null || realOwner.IsDisposed)
                {
                    return;
                }

                var owner = realOwner;

                bool hasTransferredAnything = false;

                // Transfer kamas
                if (Loot.Kamas > 0)
                {
                    var originalKamas = owner.Inventory.Kamas;
                    owner.Inventory.AddKamas((ulong)Loot.Kamas);
                    hasTransferredAnything = true;
                }

                // Transfer items
                foreach (var drop in Loot.Items.Values)
                {
                    if (drop.IgnoreGeneration)
                    {
                        continue;
                    }

                    var template = ItemManager.Instance.TryGetTemplate(drop.ItemId);
                    if (template == null)
                    {
                        continue;
                    }

                    if (template.Effects.Count > 0)
                    {
                        for (var i = 0; i < drop.Amount; i++)
                        {
                            var item = ItemManager.Instance.CreatePlayerItem(owner, drop.ItemId, 1);
                            owner.Inventory.AddItem(item, true);
                        }
                    }
                    else
                    {
                        var item = ItemManager.Instance.CreatePlayerItem(owner, drop.ItemId, (int)drop.Amount);
                        owner.Inventory.AddItem(item, true);
                    }
                    hasTransferredAnything = true;
                }

                // Refresh owner's interface
                if (owner.Client != null && hasTransferredAnything)
                {
                    CharacterHandler.SendCharacterStatsListMessage(owner.Client);
                    InventoryHandler.SendInventoryContentMessage(owner.Client);

                    // Companion loot transfer notification removed per user request
                }
            }
        }
    }

}
