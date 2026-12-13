using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Fights.Buffs;
using Stump.Server.WorldServer.Game.Fights.Buffs.Customs;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Casts;

namespace Stump.Server.WorldServer.Game.Fights.Behavior
{
    public sealed class WorldServerBehaviorMonitor
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        private readonly IFight m_fight;
        private readonly Dictionary<int, LiveTurnCapture> m_openTurns = new Dictionary<int, LiveTurnCapture>();
        private readonly Dictionary<int, LiveCastCapture> m_lastNoEffectCastByActor = new Dictionary<int, LiveCastCapture>();
        private readonly HashSet<int> m_boundFighters = new HashSet<int>();
        private int m_writtenRepros;
        private int m_turnSequence;

        private WorldServerBehaviorMonitor(IFight fight)
        {
            m_fight = fight;
        }

        public static void TryAttach(IFight fight)
        {
            if (!Settings.EnableWorldServerBehaviorMonitor || fight == null)
                return;

            if (!fight.GetAllFighters<CompanionActor>().Any())
                return;

            var monitor = new WorldServerBehaviorMonitor(fight);
            monitor.Attach();
        }

        private void Attach()
        {
            m_fight.TurnStarted += OnTurnStarted;
            m_fight.BeforeTurnStopped += OnBeforeTurnStopped;
            m_fight.FightEnded += OnFightEnded;

            BindCurrentFighters();

            Logger.Info("[WorldServerBehaviorMonitor] Attached fight={0} map={1}", m_fight.Id, m_fight.Map?.Id);
        }

        private void Detach()
        {
            m_fight.TurnStarted -= OnTurnStarted;
            m_fight.BeforeTurnStopped -= OnBeforeTurnStopped;
            m_fight.FightEnded -= OnFightEnded;

            foreach (var fighter in m_fight.Fighters)
                UnbindFighter(fighter);
        }

        private void BindCurrentFighters()
        {
            foreach (var fighter in m_fight.Fighters)
                BindFighter(fighter);
        }

        private void BindFighter(FightActor fighter)
        {
            if (fighter == null)
                return;

            if (!m_boundFighters.Add(fighter.Id))
                return;

            fighter.SpellCasting += OnSpellCasting;
            fighter.SpellCasted += OnSpellCasted;
            fighter.FightPointsVariation += OnFightPointsVariation;
            fighter.LifePointsChanged += OnLifePointsChanged;
            fighter.BuffAdded += OnBuffAdded;
            fighter.PositionChanged += OnPositionChanged;
            fighter.TurnPassed += OnTurnPassed;
        }

        private void UnbindFighter(FightActor fighter)
        {
            if (fighter == null)
                return;

            if (!m_boundFighters.Remove(fighter.Id))
                return;

            fighter.SpellCasting -= OnSpellCasting;
            fighter.SpellCasted -= OnSpellCasted;
            fighter.FightPointsVariation -= OnFightPointsVariation;
            fighter.LifePointsChanged -= OnLifePointsChanged;
            fighter.BuffAdded -= OnBuffAdded;
            fighter.PositionChanged -= OnPositionChanged;
            fighter.TurnPassed -= OnTurnPassed;
        }

        private void OnFightEnded(IFight fight)
        {
            Detach();
        }

        private void OnTurnStarted(IFight fight, FightActor actor)
        {
            BindCurrentFighters();

            var adventurer = actor as CompanionActor;
            if (adventurer == null)
                return;

            m_openTurns[adventurer.Id] = new LiveTurnCapture
            {
                FightId = m_fight.Id,
                FightUniqueId = m_fight.UniqueId.ToString(),
                MapId = m_fight.Map?.Id ?? 0,
                Round = m_fight.TimeLine.RoundNumber,
                Turn = m_turnSequence++,
                AdventurerId = adventurer.Id,
                AdventurerName = adventurer.Name,
                Breed = adventurer.Breed.ToString(),
                MasterId = adventurer.Master?.Id ?? 0,
                MasterName = adventurer.Master?.Name,
                Start = CaptureState()
            };
        }

        private void OnBeforeTurnStopped(IFight fight, FightActor actor)
        {
            var adventurer = actor as CompanionActor;
            if (adventurer == null)
                return;

            LiveTurnCapture turn;
            if (!m_openTurns.TryGetValue(adventurer.Id, out turn))
                return;

            turn.End = CaptureState();

            var violation = Evaluate(adventurer, turn);
            if (violation != null)
                WriteRepro(turn, violation);

            m_openTurns.Remove(adventurer.Id);
        }

        private void OnSpellCasting(FightActor caster, SpellCastHandler handler)
        {
            var adventurer = caster as CompanionActor;
            if (adventurer == null || handler == null)
                return;

            LiveTurnCapture turn;
            if (!m_openTurns.TryGetValue(adventurer.Id, out turn))
                return;

            var target = m_fight.GetOneFighter(handler.TargetedCell);
            turn.Casts.Add(new LiveCastCapture
            {
                Order = turn.Casts.Count,
                SpellId = handler.Spell?.Id ?? 0,
                SpellName = handler.Spell?.Name,
                TargetId = target?.Id,
                TargetCell = handler.TargetedCell?.Id,
                CastCell = handler.CastCell?.Id,
                ApCost = handler.Spell?.APCost ?? 0,
                ActorCellBefore = caster.Cell?.Id,
                HpSumBefore = SumHp(),
                BuffKeyCountBefore = CountBuffKeys(),
                CellChecksumBefore = CellChecksum(),
                PortalTopologyChecksumBefore = PortalTopologyChecksum(),
                TriggerCountBefore = m_fight.GetTriggers().Count(),
                SummonCountBefore = CountSummons(adventurer)
            });
        }

        private void OnSpellCasted(FightActor caster, SpellCastHandler handler)
        {
            var adventurer = caster as CompanionActor;
            if (adventurer == null || handler == null)
                return;

            LiveTurnCapture turn;
            if (!m_openTurns.TryGetValue(adventurer.Id, out turn))
                return;

            var cast = turn.Casts.LastOrDefault(entry => entry.SpellId == (handler.Spell?.Id ?? 0) && !entry.Completed);
            if (cast == null)
                return;

            cast.Completed = true;
            cast.ActorCellAfter = caster.Cell?.Id;
            cast.HpSumAfter = SumHp();
            cast.BuffKeyCountAfter = CountBuffKeys();
            cast.CellChecksumAfter = CellChecksum();
            cast.PortalTopologyChecksumAfter = PortalTopologyChecksum();
            cast.TriggerCountAfter = m_fight.GetTriggers().Count();
            cast.SummonCountAfter = CountSummons(adventurer);
        }

        private void OnFightPointsVariation(FightActor actor, ActionsEnum action, FightActor source, FightActor target, short delta)
        {
            var adventurer = actor as CompanionActor;
            if (adventurer == null)
                return;

            LiveTurnCapture turn;
            if (!m_openTurns.TryGetValue(adventurer.Id, out turn))
                return;

            if (action == ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_USE && delta < 0)
            {
                turn.ApSpent += -delta;
                var cast = turn.Casts.LastOrDefault(entry => !entry.ApSpent.HasValue);
                if (cast != null)
                    cast.ApSpent = -delta;
            }
            else if (action == ActionsEnum.ACTION_CHARACTER_MOVEMENT_POINTS_USE && delta < 0)
            {
                turn.MpSpent += -delta;
            }
        }

        private void OnLifePointsChanged(FightActor target, int delta, int shieldDamages, int permanentDamages, FightActor source, EffectSchoolEnum school, Damage damage)
        {
            var adventurerSource = source as CompanionActor;
            if (adventurerSource == null)
                return;

            LiveTurnCapture turn;
            if (!m_openTurns.TryGetValue(adventurerSource.Id, out turn))
                return;

            if (delta < 0)
            {
                turn.DamageDone += -delta;
                var cast = GetOpenCast(turn);
                if (cast != null)
                    cast.DamageDone += -delta;
            }
            else if (delta > 0)
            {
                turn.HealingDone += delta;
                var cast = GetOpenCast(turn);
                if (cast != null)
                    cast.HealingDone += delta;
            }

            turn.ShieldDamageDone += Math.Max(0, shieldDamages);
            var openCast = GetOpenCast(turn);
            if (openCast != null)
                openCast.ShieldDamageDone += Math.Max(0, shieldDamages);
        }

        private void OnBuffAdded(FightActor target, Buff buff)
        {
            if (target == null || buff == null)
                return;

            foreach (var entry in m_openTurns.Values)
            {
                var adventurer = m_fight.GetOneFighter(entry.AdventurerId) as CompanionActor;
                if (adventurer == null)
                    continue;

                if (buff.Caster != adventurer && target != adventurer)
                    continue;

                var key = BuildBuffKey(target, buff);
                var cast = GetOpenCast(entry);
                if (entry.Start.Fighters.Any(fighter => fighter.BuffKeys.Contains(key)))
                {
                    entry.RedundantBuffKeys.Add(key);
                    if (cast != null)
                        cast.RedundantBuffKeys.Add(key);
                }
                else
                {
                    entry.BuffsAdded++;
                    if (cast != null)
                        cast.BuffsAdded++;
                }
            }
        }

        private void OnPositionChanged(ContextActor actor, ObjectPosition position)
        {
            var fighter = actor as FightActor;
            if (fighter == null)
                return;

            var adventurer = fighter as CompanionActor;
            if (adventurer == null)
                return;

            LiveTurnCapture turn;
            if (!m_openTurns.TryGetValue(adventurer.Id, out turn))
                return;

            turn.MovementDone++;
        }

        private void OnTurnPassed(FightActor actor)
        {
            var adventurer = actor as CompanionActor;
            if (adventurer == null)
                return;

            LiveTurnCapture turn;
            if (m_openTurns.TryGetValue(adventurer.Id, out turn))
                turn.Passed = true;
        }

        private LiveBehaviorViolation Evaluate(CompanionActor adventurer, LiveTurnCapture turn)
        {
            var noEffect = turn.Casts
                .Where(cast => IsActionPointSpendingCast(cast?.ApSpent))
                .Where(cast => !CastHasObservedEffect(cast, turn))
                .ToList();

            var redundant = turn.Casts
                .Where(cast => IsActionPointSpendingCast(cast?.ApSpent))
                .FirstOrDefault(cast => cast.RedundantBuffKeys.Count > 0 && !CastHasObservedUsefulEffect(cast));
            if (redundant != null)
                return BuildViolation("REDUNDANT_BUFF", adventurer, turn, redundant, "Live adventurer cast reapplied a buff/state key already present at turn start.");

            var firstNoEffect = noEffect.FirstOrDefault();
            if (firstNoEffect != null)
            {
                LiveCastCapture previous;
                if (m_lastNoEffectCastByActor.TryGetValue(adventurer.Id, out previous)
                    && previous.SpellId == firstNoEffect.SpellId)
                {
                    m_lastNoEffectCastByActor[adventurer.Id] = firstNoEffect;
                    return BuildViolation("REPEATED_NO_EFFECT", adventurer, turn, firstNoEffect, "Live adventurer repeated the same AP-spending no-effect spell on consecutive own turns.");
                }

                m_lastNoEffectCastByActor[adventurer.Id] = firstNoEffect;
                return BuildViolation("CAST_NO_EFFECT", adventurer, turn, firstNoEffect, "Live adventurer cast spent AP and produced no observable runtime delta.");
            }

            m_lastNoEffectCastByActor.Remove(adventurer.Id);

            if (turn.Passed
                && turn.Casts.Count == 0
                && turn.MovementDone == 0
                && HasDirectLegalDamageCast(adventurer))
            {
                return BuildViolation("UNJUSTIFIED_PASS", adventurer, turn, null, "Live adventurer passed while a direct legal damage cast existed from the current cell.");
            }

            return null;
        }

        private static bool CastHasObservedEffect(LiveCastCapture cast, LiveTurnCapture turn)
        {
            return CastHasObservedUsefulEffect(cast) || cast.RedundantBuffKeys.Count > 0;
        }

        internal static bool IsActionPointSpendingCast(int? apSpent)
        {
            return apSpent.GetValueOrDefault() > 0;
        }

        private static bool CastHasObservedUsefulEffect(LiveCastCapture cast)
        {
            return cast.HpSumBefore != cast.HpSumAfter
                || cast.BuffKeyCountBefore != cast.BuffKeyCountAfter
                || cast.TriggerCountBefore != cast.TriggerCountAfter
                || cast.PortalTopologyChecksumBefore != cast.PortalTopologyChecksumAfter
                || cast.SummonCountBefore != cast.SummonCountAfter
                || cast.ActorCellBefore != cast.ActorCellAfter
                || cast.CellChecksumBefore != cast.CellChecksumAfter
                || cast.DamageDone > 0
                || cast.HealingDone > 0
                || cast.ShieldDamageDone > 0
                || cast.BuffsAdded > 0;
        }

        private static LiveCastCapture GetOpenCast(LiveTurnCapture turn)
        {
            return turn?.Casts.LastOrDefault(cast => !cast.Completed);
        }

        private bool HasDirectLegalDamageCast(CompanionActor adventurer)
        {
            if (adventurer?.Spells == null)
                return false;

            var enemies = m_fight.Fighters
                .Where(target => target != null && target.IsAlive() && target.Team != adventurer.Team && target.Cell != null)
                .Take(8)
                .ToList();

            foreach (var spell in adventurer.Spells.Values.Where(spell => spell?.Semantic != null && (spell.Semantic.IsAttack || spell.Semantic.TotalAverageDamage > 0)))
            {
                foreach (var enemy in enemies)
                {
                    if (adventurer.CanCastSpell(spell, enemy.Cell) == SpellCastResult.OK)
                        return true;
                }
            }

            return false;
        }

        private void WriteRepro(LiveTurnCapture turn, LiveBehaviorViolation violation)
        {
            if (m_writtenRepros >= Math.Max(1, Settings.WorldServerBehaviorMonitorMaxReprosPerFight))
                return;

            m_writtenRepros++;

            var root = ResolveOutputRoot();
            Directory.CreateDirectory(root);

            var id = string.Format(
                "{0}-{1}-fight-{2}-round-{3}-turn-{4}-{5}",
                Sanitize(turn.Breed),
                violation.Type,
                turn.FightId,
                turn.Round,
                turn.Turn,
                m_writtenRepros - 1);
            var jsonPath = Path.Combine(root, id + ".json");
            var mdPath = Path.Combine(root, id + ".md");
            var repro = new LiveBehaviorRepro
            {
                ReproId = id,
                CreatedAtUtc = DateTime.UtcNow,
                Violation = violation,
                Turn = turn
            };

            File.WriteAllText(jsonPath, JsonConvert.SerializeObject(repro, Formatting.Indented));
            File.WriteAllText(mdPath, RenderMarkdown(repro, jsonPath));
            Logger.Warn("[WorldServerBehaviorMonitor] {0} breed={1} spell={2} repro={3}", violation.Type, turn.Breed, violation.SpellId, jsonPath);
        }

        private static string RenderMarkdown(LiveBehaviorRepro repro, string jsonPath)
        {
            return string.Join(Environment.NewLine, new[]
            {
                "# Live Behavior Repro",
                "",
                "- ReproId: " + repro.ReproId,
                "- CreatedAtUtc: " + repro.CreatedAtUtc.ToString("O"),
                "- Type: " + repro.Violation.Type,
                "- Breed: " + repro.Turn.Breed,
                "- FightId: " + repro.Turn.FightId,
                "- MapId: " + repro.Turn.MapId,
                "- Round/Turn: " + repro.Turn.Round + "/" + repro.Turn.Turn,
                "- SpellId: " + (repro.Violation.SpellId.HasValue ? repro.Violation.SpellId.Value.ToString() : "none"),
                "- Message: " + repro.Violation.Message,
                "- JSON: " + jsonPath,
                "",
                "This live repro captures the beginning of the offending turn: positions, HP/AP/MP, buffs, states, cooldown-visible spell history, summons, traps/glyphs/portals and timeline."
            });
        }

        private LiveBehaviorViolation BuildViolation(string type, CompanionActor adventurer, LiveTurnCapture turn, LiveCastCapture cast, string message)
        {
            return new LiveBehaviorViolation
            {
                Type = type,
                Severity = type == "SETUP_WITHOUT_PAYOFF" ? "candidate/warning" : "error",
                Breed = turn.Breed,
                Round = turn.Round,
                Turn = turn.Turn,
                ActorId = adventurer.Id,
                SpellId = cast?.SpellId,
                TargetId = cast?.TargetId,
                Message = message
            };
        }

        private LiveFightState CaptureState()
        {
            return new LiveFightState
            {
                Timeline = m_fight.TimeLine.Fighters.Select(fighter => fighter.Id).ToList(),
                FighterPlayingId = m_fight.FighterPlaying?.Id,
                Fighters = m_fight.Fighters.Select(CaptureFighter).ToList(),
                Triggers = m_fight.GetTriggers().Select(CaptureTrigger).ToList()
            };
        }

        private static LiveFighterState CaptureFighter(FightActor fighter)
        {
            return new LiveFighterState
            {
                Id = fighter.Id,
                Name = (fighter as NamedFighter)?.Name ?? fighter.GetType().Name,
                Type = fighter.GetType().Name,
                TeamId = (int)fighter.Team.Id,
                Alive = fighter.IsAlive(),
                Cell = fighter.Cell?.Id ?? -1,
                HP = fighter.Stats.Health.Total,
                MaxHP = fighter.Stats.Health.TotalMax,
                AP = fighter.AP,
                MP = fighter.MP,
                IsAdventurer = fighter is CompanionActor,
                OwnerId = (fighter as CompanionActor)?.Master?.Id,
                States = fighter.GetStates().Where(state => !state.IsDisabled).Select(state => state.State.Id).Distinct().OrderBy(id => id).ToList(),
                BuffKeys = fighter.GetBuffs().Select(buff => BuildBuffKey(fighter, buff)).OrderBy(key => key).ToList(),
                SpellHistory = fighter.SpellHistory.GetEntries().Select(entry => string.Format("{0}@{1}", entry.Spell.SpellId, entry.CastRound)).ToList(),
                Cooldowns = fighter.SpellHistory.GetCooldowns().Select(cooldown => string.Format("{0}:{1}", cooldown.SpellId, cooldown.Cooldown)).ToList()
            };
        }

        private static LiveTriggerState CaptureTrigger(MarkTrigger trigger)
        {
            var portal = trigger as Portal;
            return new LiveTriggerState
            {
                Id = trigger.Id,
                Type = trigger.Type.ToString(),
                SpellId = trigger.CastedSpell?.Id ?? 0,
                OwnerId = trigger.Caster?.Id ?? 0,
                Cell = trigger.CenterCell?.Id ?? -1,
                Cells = trigger.GetCells().Select(cell => cell.Id).ToList(),
                IsPortalActive = portal?.IsActive,
                IsPortalNeutral = portal?.IsNeutral,
                IsPortalInGameActive = portal?.IsInGameActive
            };
        }

        private int SumHp()
        {
            return m_fight.Fighters.Where(fighter => fighter.IsAlive()).Sum(fighter => fighter.Stats.Health.Total);
        }

        private int CountBuffKeys()
        {
            return m_fight.Fighters.Sum(fighter => fighter.GetBuffs().Count());
        }

        private int CountSummons(CompanionActor adventurer)
        {
            return m_fight.Fighters.Count(fighter => fighter.IsAlive() && fighter.IsSummoned() && fighter.Team == adventurer.Team);
        }

        private int CellChecksum()
        {
            unchecked
            {
                var hash = 17;
                foreach (var fighter in m_fight.Fighters.OrderBy(fighter => fighter.Id))
                    hash = (hash * 31) + fighter.Id.GetHashCode() ^ (fighter.Cell?.Id ?? -1);
                return hash;
            }
        }

        private int PortalTopologyChecksum()
        {
            unchecked
            {
                var hash = 17;
                foreach (var trigger in m_fight.GetTriggers()
                    .OfType<Portal>()
                    .OrderBy(trigger => trigger.CenterCell?.Id ?? -1)
                    .ThenBy(trigger => trigger.Caster?.Id ?? 0))
                {
                    hash = hash * 31 + (trigger.CenterCell?.Id ?? -1);
                    hash = hash * 31 + (trigger.Caster?.Id ?? 0);
                    hash = hash * 31 + (trigger.CastedSpell?.Id ?? 0);
                    hash = hash * 31 + (trigger.IsActive ? 1 : 0);
                    hash = hash * 31 + (trigger.IsNeutral ? 1 : 0);
                }
                return hash;
            }
        }

        private static string BuildBuffKey(FightActor target, Buff buff)
        {
            var state = buff as StateBuff;
            return string.Format(
                "target={0}:spell={1}:effect={2}:state={3}:source={4}",
                target?.Id ?? 0,
                buff.Spell?.Id ?? 0,
                buff.Effect?.Id ?? 0,
                state?.State?.Id ?? 0,
                buff.Caster?.Id ?? 0);
        }

        private static string ResolveOutputRoot()
        {
            var root = Settings.WorldServerBehaviorMonitorDirectory;
            if (string.IsNullOrWhiteSpace(root))
                root = @".workflow\behavior-feedback\live";

            return Path.IsPathRooted(root) ? root : Path.GetFullPath(root);
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "none";

            foreach (var invalid in Path.GetInvalidFileNameChars())
                value = value.Replace(invalid, '_');
            return value;
        }
    }

    public sealed class LiveBehaviorRepro
    {
        public string ReproId { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public LiveBehaviorViolation Violation { get; set; }
        public LiveTurnCapture Turn { get; set; }
    }

    public sealed class LiveBehaviorViolation
    {
        public string Type { get; set; }
        public string Severity { get; set; }
        public string Breed { get; set; }
        public int Round { get; set; }
        public int Turn { get; set; }
        public int ActorId { get; set; }
        public int? SpellId { get; set; }
        public int? TargetId { get; set; }
        public string Message { get; set; }
    }

    public sealed class LiveTurnCapture
    {
        public int FightId { get; set; }
        public string FightUniqueId { get; set; }
        public int MapId { get; set; }
        public int Round { get; set; }
        public int Turn { get; set; }
        public int AdventurerId { get; set; }
        public string AdventurerName { get; set; }
        public string Breed { get; set; }
        public int MasterId { get; set; }
        public string MasterName { get; set; }
        public int ApSpent { get; set; }
        public int MpSpent { get; set; }
        public int DamageDone { get; set; }
        public int HealingDone { get; set; }
        public int ShieldDamageDone { get; set; }
        public int BuffsAdded { get; set; }
        public int MovementDone { get; set; }
        public bool Passed { get; set; }
        public LiveFightState Start { get; set; }
        public LiveFightState End { get; set; }
        public List<LiveCastCapture> Casts { get; } = new List<LiveCastCapture>();
        public List<string> RedundantBuffKeys { get; } = new List<string>();
    }

    public sealed class LiveCastCapture
    {
        public int Order { get; set; }
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public int? TargetId { get; set; }
        public short? TargetCell { get; set; }
        public short? CastCell { get; set; }
        public int ApCost { get; set; }
        public int? ApSpent { get; set; }
        public short? ActorCellBefore { get; set; }
        public short? ActorCellAfter { get; set; }
        public int HpSumBefore { get; set; }
        public int HpSumAfter { get; set; }
        public int BuffKeyCountBefore { get; set; }
        public int BuffKeyCountAfter { get; set; }
        public int CellChecksumBefore { get; set; }
        public int CellChecksumAfter { get; set; }
        public int TriggerCountBefore { get; set; }
        public int TriggerCountAfter { get; set; }
        public int PortalTopologyChecksumBefore { get; set; }
        public int PortalTopologyChecksumAfter { get; set; }
        public int SummonCountBefore { get; set; }
        public int SummonCountAfter { get; set; }
        public int DamageDone { get; set; }
        public int HealingDone { get; set; }
        public int ShieldDamageDone { get; set; }
        public int BuffsAdded { get; set; }
        public List<string> RedundantBuffKeys { get; } = new List<string>();
        public bool Completed { get; set; }
    }

    public sealed class LiveFightState
    {
        public List<int> Timeline { get; set; } = new List<int>();
        public int? FighterPlayingId { get; set; }
        public List<LiveFighterState> Fighters { get; set; } = new List<LiveFighterState>();
        public List<LiveTriggerState> Triggers { get; set; } = new List<LiveTriggerState>();
    }

    public sealed class LiveFighterState
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public int TeamId { get; set; }
        public bool Alive { get; set; }
        public short Cell { get; set; }
        public int HP { get; set; }
        public int MaxHP { get; set; }
        public int AP { get; set; }
        public int MP { get; set; }
        public bool IsAdventurer { get; set; }
        public int? OwnerId { get; set; }
        public List<int> States { get; set; } = new List<int>();
        public List<string> BuffKeys { get; set; } = new List<string>();
        public List<string> SpellHistory { get; set; } = new List<string>();
        public List<string> Cooldowns { get; set; } = new List<string>();
    }

    public sealed class LiveTriggerState
    {
        public short Id { get; set; }
        public string Type { get; set; }
        public int SpellId { get; set; }
        public int OwnerId { get; set; }
        public short Cell { get; set; }
        public List<short> Cells { get; set; } = new List<short>();
        public bool? IsPortalActive { get; set; }
        public bool? IsPortalNeutral { get; set; }
        public bool? IsPortalInGameActive { get; set; }
    }
}
