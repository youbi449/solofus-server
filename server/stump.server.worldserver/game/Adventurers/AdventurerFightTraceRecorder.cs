using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NLog;
using Newtonsoft.Json;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Game.Actors;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells.Casts;

namespace Stump.Server.WorldServer.Game.Adventurers
{
    /// <summary>
    ///     Records live companion fight traces (decision trace + observed board state)
    ///     to one JSONL file per fight, for offline behavior diagnosis.
    ///     Enabled by AdventurerAISettings.EnableDecisionLogging.
    /// </summary>
    public static class AdventurerFightTraceRecorder
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public static void TryAttach(IFight fight)
        {
            if (fight == null || !AdventurerAISettings.EnableDecisionLogging)
                return;

            try
            {
                if (!fight.GetAllFighters<CompanionActor>().Any())
                    return;

                var session = new FightTraceSession(fight);
                session.Attach();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[AdventurerTrace] attach failed fight={0}", fight.Id);
            }
        }

        internal static string ResolveDecisionLogRoot()
        {
            var root = AdventurerAISettings.DecisionLogDirectory;
            if (string.IsNullOrWhiteSpace(root))
                root = "AIDecisionLogs";

            return Path.IsPathRooted(root) ? root : Path.GetFullPath(root);
        }

        internal static string BuildFileName(int fightId, Guid uniqueId, DateTime utcNow)
        {
            var stamp = utcNow.ToString("yyyyMMdd-HHmmss");
            var token = uniqueId == Guid.Empty
                ? "no-uid"
                : uniqueId.ToString("N").Substring(0, 8);
            return string.Format("fight-{0}-{1}-{2}.jsonl", fightId, token, stamp);
        }

        /// <summary>
        ///     Deletes the oldest fight-*.jsonl files beyond keepFiles. Returns deleted count.
        /// </summary>
        internal static int PruneFightTraceFiles(string directory, int keepFiles)
        {
            if (keepFiles <= 0 || !Directory.Exists(directory))
                return 0;

            var deleted = 0;
            var files = Directory
                .GetFiles(directory, "fight-*.jsonl", SearchOption.TopDirectoryOnly)
                .Select(path => new FileInfo(path))
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .Skip(Math.Max(0, keepFiles));

            foreach (var file in files)
            {
                try
                {
                    file.Delete();
                    deleted++;
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            return deleted;
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value))
                return null;

            return value.Length <= maxLength ? value : value.Substring(0, maxLength);
        }
    }

    internal sealed class FightTraceSession
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Ignore
        };

        private const int ExecutionErrorMaxLength = 4000;

        private readonly IFight m_fight;
        private readonly HashSet<CompanionActor> m_boundCompanions = new HashSet<CompanionActor>();
        // Damage attribution: LifePointsChanged fires on the TARGET fighter,
        // so it must be tracked on every fighter, not only on the companion.
        private readonly HashSet<FightActor> m_boundLifeFighters = new HashSet<FightActor>();
        private readonly object m_sync = new object();

        private OpenTurn m_open;
        private string m_path;
        private int m_turnCount;
        private int m_skippedTurns;
        private bool m_broken;

        internal FightTraceSession(IFight fight)
        {
            m_fight = fight;
        }

        private int MaxTurns
        {
            get { return Math.Max(1, AdventurerAISettings.DecisionLogMaxTurnsPerFight); }
        }

        internal void Attach()
        {
            var root = AdventurerFightTraceRecorder.ResolveDecisionLogRoot();
            Directory.CreateDirectory(root);

            var utcNow = DateTime.UtcNow;
            m_path = Path.Combine(
                root,
                AdventurerFightTraceRecorder.BuildFileName(m_fight.Id, m_fight.UniqueId, utcNow));

            AdventurerFightTraceRecorder.PruneFightTraceFiles(root, AdventurerAISettings.DecisionLogRetentionFiles);

            foreach (var companion in m_fight.GetAllFighters<CompanionActor>())
                BindCompanion(companion);

            foreach (var fighter in m_fight.Fighters)
                BindLifeTracking(fighter);

            m_fight.FighterAdded += OnFighterAdded;
            m_fight.FightEnded += OnFightEnded;

            WriteLine(new FightStartRecord
            {
                Utc = utcNow,
                FightId = m_fight.Id,
                UniqueId = m_fight.UniqueId.ToString(),
                MapId = m_fight.Map != null ? m_fight.Map.Id : 0,
                FightType = m_fight.GetType().Name,
                Companions = m_boundCompanions.Select(DescribeCompanion).ToList()
            });

            Logger.Info("[AdventurerTrace] attached fight={0} file={1}", m_fight.Id, m_path);
        }

        private void BindCompanion(CompanionActor companion)
        {
            if (companion == null || !m_boundCompanions.Add(companion))
                return;

            companion.TurnAboutToStart += OnTurnAboutToStart;
            companion.TurnExecutionFinished += OnTurnExecutionFinished;
        }

        private void UnbindCompanion(CompanionActor companion)
        {
            if (companion == null || !m_boundCompanions.Remove(companion))
                return;

            companion.TurnAboutToStart -= OnTurnAboutToStart;
            companion.TurnExecutionFinished -= OnTurnExecutionFinished;
        }

        private void BindFighterEvents(FightActor fighter)
        {
            fighter.SpellCasting += OnSpellCasting;
            fighter.SpellCasted += OnSpellCasted;
            fighter.FightPointsVariation += OnFightPointsVariation;
            fighter.PositionChanged += OnPositionChanged;
            fighter.TurnPassed += OnTurnPassed;
        }

        private void UnbindFighterEvents(FightActor fighter)
        {
            fighter.SpellCasting -= OnSpellCasting;
            fighter.SpellCasted -= OnSpellCasted;
            fighter.FightPointsVariation -= OnFightPointsVariation;
            fighter.PositionChanged -= OnPositionChanged;
            fighter.TurnPassed -= OnTurnPassed;
        }

        private void BindLifeTracking(FightActor fighter)
        {
            if (fighter == null || !m_boundLifeFighters.Add(fighter))
                return;

            fighter.LifePointsChanged += OnLifePointsChanged;
        }

        private void UnbindLifeTracking()
        {
            foreach (var fighter in m_boundLifeFighters)
                fighter.LifePointsChanged -= OnLifePointsChanged;

            m_boundLifeFighters.Clear();
        }

        private void OnFighterAdded(IFight fight, FightTeam team, FightActor fighter)
        {
            if (m_broken)
                return;

            try
            {
                var companion = fighter as CompanionActor;
                if (companion == null)
                {
                    BindLifeTracking(fighter);
                    return;
                }

                BindCompanion(companion);
                BindLifeTracking(companion);
                WriteLine(new CompanionJoinedRecord
                {
                    Utc = DateTime.UtcNow,
                    FightId = m_fight.Id,
                    Companion = DescribeCompanion(companion)
                });
            }
            catch (Exception ex)
            {
                Break(ex, "fighter-added");
            }
        }

        private void OnTurnAboutToStart(CompanionActor actor)
        {
            if (m_broken)
                return;

            try
            {
                CloseStaleTurn();

                if (m_turnCount >= MaxTurns)
                {
                    m_skippedTurns++;
                    return;
                }

                m_open = new OpenTurn
                {
                    Actor = actor,
                    Round = m_fight.TimeLine.RoundNumber,
                    Record = new TurnRecord
                    {
                        Type = "turn",
                        Utc = DateTime.UtcNow,
                        FightId = m_fight.Id,
                        MapId = m_fight.Map != null ? m_fight.Map.Id : 0,
                        Round = m_fight.TimeLine.RoundNumber,
                        Breed = actor.Breed.ToString(),
                        CompanionId = actor.CompanionId,
                        MasterId = actor.Master != null ? actor.Master.Id : 0,
                        MasterName = actor.Master != null ? actor.Master.Name : null,
                        Start = CaptureBoard(actor)
                    }
                };

                BindFighterEvents(actor);
            }
            catch (Exception ex)
            {
                Break(ex, "turn-open");
            }
        }

        private void OnTurnExecutionFinished(CompanionActor actor, bool aiExecuted)
        {
            if (m_broken)
                return;

            var open = m_open;
            m_open = null;

            try
            {
                if (open == null || open.Actor != actor)
                    return;

                UnbindFighterEvents(actor);

                open.Record.End = CaptureBoard(actor);
                open.Record.AiExecuted = aiExecuted;
                open.Record.Status = actor.LastTurnExecutionStatus;
                open.Record.ExecutionError = TruncateError(actor.LastTurnExecutionError);

                var brain = actor.Brain as AdventurerBrain;
                var trace = brain != null ? brain.LastTrace : null;
                if (trace != null)
                {
                    open.Record.Element = trace.Element.ToString();
                    open.Record.Trace = trace.Entries.ToList();
                    open.Record.Rejections = trace.SpellRejections.Select(rejection => new SpellRejectionRecord
                    {
                        PlannerPass = rejection.PlannerPass,
                        SpellId = rejection.SpellId,
                        CandidateCount = rejection.CandidateCount,
                        Reasons = rejection.Reasons.ToList()
                    }).ToList();
                    open.Record.MovementPolicy = trace.MovementPolicyEvents.Select(evidence => new MovementPolicyRecord
                    {
                        ActorId = evidence.ActorId,
                        Policy = evidence.PolicyName,
                        Operation = evidence.Operation
                    }).ToList();
                    open.Record.Markers = Enum
                        .GetValues(typeof(AdventurerDecisionMarker))
                        .Cast<AdventurerDecisionMarker>()
                        .Where(marker => trace.HasMarker(marker))
                        .Select(marker => marker.ToString())
                        .ToList();
                }

                if (brain != null && brain.TurnDurationsMs.Count > 0)
                    open.Record.TurnDurationMs = brain.TurnDurationsMs[brain.TurnDurationsMs.Count - 1];

                m_turnCount++;
                WriteLine(open.Record);
            }
            catch (Exception ex)
            {
                Break(ex, "turn-close");
            }
        }

        private void OnFightEnded(IFight fight)
        {
            if (m_broken)
                return;

            try
            {
                CloseStaleTurn();

                foreach (var companion in m_boundCompanions.ToList())
                    UnbindCompanion(companion);

                UnbindLifeTracking();

                m_fight.FighterAdded -= OnFighterAdded;
                m_fight.FightEnded -= OnFightEnded;

                WriteLine(new FightEndRecord
                {
                    Utc = DateTime.UtcNow,
                    FightId = m_fight.Id,
                    MapId = m_fight.Map != null ? m_fight.Map.Id : 0,
                    Rounds = m_fight.TimeLine.RoundNumber,
                    Turns = m_turnCount,
                    SkippedTurns = m_skippedTurns
                });
            }
            catch (Exception ex)
            {
                Break(ex, "fight-end");
            }
        }

        private void CloseStaleTurn()
        {
            var open = m_open;
            if (open == null)
                return;

            m_open = null;
            try
            {
                UnbindFighterEvents(open.Actor);
                open.Record.End = CaptureBoard(open.Actor);
                open.Record.Status = "abandoned_open_turn";
                m_turnCount++;
                WriteLine(open.Record);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[AdventurerTrace] stale turn close failed fight={0}", m_fight.Id);
            }
        }

        private void OnSpellCasting(FightActor caster, SpellCastHandler handler)
        {
            if (m_broken || m_open == null || caster != m_open.Actor || handler == null)
                return;

            try
            {
                // Fight.GetOneFighter(Cell) dereferences null cells; resolve
                // the target defensively so a diagnostic cannot break a fight.
                var targetCell = handler.TargetedCell;
                var target = targetCell != null
                    ? m_fight.Fighters.FirstOrDefault(entry => entry.IsAlive() && entry.Cell != null && entry.Cell.Id == targetCell.Id)
                    : null;

                m_open.Record.Casts.Add(new CastRecord
                {
                    Order = m_open.Record.Casts.Count,
                    SpellId = handler.Spell != null ? handler.Spell.Id : 0,
                    SpellName = handler.Spell != null ? handler.Spell.Name : null,
                    TargetId = target != null ? target.Id : 0,
                    TargetCell = handler.TargetedCell != null ? handler.TargetedCell.Id : (short)-1,
                    CastCell = handler.CastCell != null ? handler.CastCell.Id : (short)-1,
                    ApCost = handler.Spell != null ? handler.Spell.APCost : 0
                });
            }
            catch (Exception ex)
            {
                Break(ex, "spell-casting");
            }
        }

        private void OnSpellCasted(FightActor caster, SpellCastHandler handler)
        {
            if (m_broken || m_open == null || caster != m_open.Actor || handler == null)
                return;

            try
            {
                var cast = m_open.Record.Casts.LastOrDefault(
                    entry => entry.SpellId == (handler.Spell != null ? handler.Spell.Id : 0) && !entry.Completed);
                if (cast != null)
                    cast.Completed = true;
            }
            catch (Exception ex)
            {
                Break(ex, "spell-casted");
            }
        }

        private void OnFightPointsVariation(FightActor actor, ActionsEnum action, FightActor source, FightActor target, short delta)
        {
            if (m_broken || m_open == null || actor != m_open.Actor || delta >= 0)
                return;

            try
            {
                if (action == ActionsEnum.ACTION_CHARACTER_ACTION_POINTS_USE)
                {
                    m_open.Record.ApSpent += -delta;
                    var cast = GetOpenCast();
                    if (cast != null)
                        cast.ApSpent = -delta;
                }
                else if (action == ActionsEnum.ACTION_CHARACTER_MOVEMENT_POINTS_USE)
                {
                    m_open.Record.MpSpent += -delta;
                }
            }
            catch (Exception ex)
            {
                Break(ex, "fight-points");
            }
        }

        private void OnLifePointsChanged(FightActor target, int delta, int shieldDamages, int permanentDamages, FightActor source, EffectSchoolEnum school, Damage damage)
        {
            if (m_broken || m_open == null || source != m_open.Actor)
                return;

            try
            {
                var cast = GetOpenCast();
                if (delta < 0)
                {
                    m_open.Record.DamageDone += -delta;
                    if (cast != null)
                        cast.DamageDone += -delta;
                }
                else if (delta > 0)
                {
                    m_open.Record.HealingDone += delta;
                    if (cast != null)
                        cast.HealingDone += delta;
                }

                if (shieldDamages > 0)
                {
                    m_open.Record.ShieldDamageDone += shieldDamages;
                    if (cast != null)
                        cast.ShieldDamageDone += shieldDamages;
                }
            }
            catch (Exception ex)
            {
                Break(ex, "life-points");
            }
        }

        private void OnPositionChanged(ContextActor actor, ObjectPosition position)
        {
            if (m_broken || m_open == null || actor != m_open.Actor)
                return;

            m_open.Record.Moves++;
        }

        private void OnTurnPassed(FightActor actor)
        {
            if (m_broken || m_open == null || actor != m_open.Actor)
                return;

            m_open.Record.Passed = true;
        }

        private CastRecord GetOpenCast()
        {
            var open = m_open;
            if (open == null)
                return null;

            return open.Record.Casts.LastOrDefault(entry => !entry.Completed);
        }

        private List<FighterSnapshot> CaptureBoard(CompanionActor actor)
        {
            var fighters = m_fight.Fighters;
            var snapshots = new List<FighterSnapshot>(fighters.Count);
            foreach (var fighter in fighters)
            {
                if (fighter == null)
                    continue;

                snapshots.Add(CaptureFighter(fighter));
            }

            return snapshots;
        }

        private static FighterSnapshot CaptureFighter(FightActor fighter)
        {
            var companion = fighter as CompanionActor;
            var named = fighter as NamedFighter;
            var snapshot = new FighterSnapshot
            {
                Id = fighter.Id,
                Type = fighter.GetType().Name,
                Name = named != null ? named.Name : fighter.GetType().Name,
                TeamId = (int)fighter.Team.Id,
                Alive = fighter.IsAlive(),
                Cell = fighter.Cell != null ? fighter.Cell.Id : (short)-1,
                Hp = fighter.Stats.Health.Total,
                MaxHp = fighter.Stats.Health.TotalMax,
                Ap = fighter.AP,
                Mp = fighter.MP,
                States = fighter.GetStates()
                    .Where(state => !state.IsDisabled)
                    .Select(state => state.State.Id)
                    .Distinct()
                    .OrderBy(id => id)
                    .ToList(),
                BuffCount = fighter.GetBuffs().Count()
            };

            if (companion != null)
            {
                snapshot.IsCompanion = true;
                snapshot.SpellHistory = companion.SpellHistory.GetEntries()
                    .Select(entry => string.Format("{0}@{1}", entry.Spell.SpellId, entry.CastRound))
                    .ToList();
                snapshot.Cooldowns = companion.SpellHistory.GetCooldowns()
                    .Select(cooldown => string.Format("{0}:{1}", cooldown.SpellId, cooldown.Cooldown))
                    .ToList();
            }
            else if (fighter.IsSummoned())
            {
                snapshot.Summon = true;
            }

            return snapshot;
        }

        private static CompanionSummary DescribeCompanion(CompanionActor companion)
        {
            return new CompanionSummary
            {
                Id = companion.Id,
                Name = companion.Name,
                Breed = companion.Breed.ToString(),
                MasterId = companion.Master != null ? companion.Master.Id : 0,
                MasterName = companion.Master != null ? companion.Master.Name : null
            };
        }

        private static string TruncateError(string error)
        {
            if (string.IsNullOrEmpty(error))
                return null;

            return error.Length <= FightTraceSession.ExecutionErrorMaxLength
                ? error
                : error.Substring(0, FightTraceSession.ExecutionErrorMaxLength);
        }

        private void Break(Exception ex, string phase)
        {
            if (m_broken)
                return;

            m_broken = true;
            Logger.Error(ex, "[AdventurerTrace] session stopped (phase={0}) fight={1} file={2}", phase, m_fight.Id, m_path);
        }

        private void WriteLine(object record)
        {
            if (m_broken || string.IsNullOrEmpty(m_path))
                return;

            try
            {
                File.AppendAllText(
                    m_path,
                    JsonConvert.SerializeObject(record, Formatting.None, JsonSettings) + Environment.NewLine,
                    Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Break(ex, "write");
            }
        }

        private sealed class OpenTurn
        {
            public CompanionActor Actor;
            public int Round;
            public TurnRecord Record;
        }
    }

    internal sealed class CompanionSummary
    {
        public CompanionSummary()
        {
        }

        public string Type { get; set; }
        public int Id { get; set; }
        public string Name { get; set; }
        public string Breed { get; set; }
        public int MasterId { get; set; }
        public string MasterName { get; set; }
    }

    internal sealed class FightStartRecord
    {
        public FightStartRecord()
        {
            Type = "fight-start";
        }

        public string Type { get; set; }
        public DateTime Utc { get; set; }
        public int FightId { get; set; }
        public string UniqueId { get; set; }
        public int MapId { get; set; }
        public string FightType { get; set; }
        public List<CompanionSummary> Companions { get; set; }
    }

    internal sealed class CompanionJoinedRecord
    {
        public CompanionJoinedRecord()
        {
            Type = "companion-joined";
        }

        public string Type { get; set; }
        public DateTime Utc { get; set; }
        public int FightId { get; set; }
        public CompanionSummary Companion { get; set; }
    }

    internal sealed class FightEndRecord
    {
        public FightEndRecord()
        {
            Type = "fight-end";
        }

        public string Type { get; set; }
        public DateTime Utc { get; set; }
        public int FightId { get; set; }
        public int MapId { get; set; }
        public int Rounds { get; set; }
        public int Turns { get; set; }
        public int SkippedTurns { get; set; }
    }

    internal sealed class TurnRecord
    {
        public TurnRecord()
        {
            Type = "turn";
        }

        public string Type { get; set; }
        public DateTime Utc { get; set; }
        public int FightId { get; set; }
        public int MapId { get; set; }
        public int Round { get; set; }
        public string Breed { get; set; }
        public byte CompanionId { get; set; }
        public int MasterId { get; set; }
        public string MasterName { get; set; }
        public string Element { get; set; }
        public string Status { get; set; }
        public bool AiExecuted { get; set; }
        public long? TurnDurationMs { get; set; }
        public int ApSpent { get; set; }
        public int MpSpent { get; set; }
        public int Moves { get; set; }
        public bool Passed { get; set; }
        public int DamageDone { get; set; }
        public int HealingDone { get; set; }
        public int ShieldDamageDone { get; set; }
        public List<FighterSnapshot> Start { get; set; }
        public List<FighterSnapshot> End { get; set; }
        public List<CastRecord> Casts { get; } = new List<CastRecord>();
        public List<string> Trace { get; set; }
        public List<SpellRejectionRecord> Rejections { get; set; }
        public List<MovementPolicyRecord> MovementPolicy { get; set; }
        public List<string> Markers { get; set; }
        public string ExecutionError { get; set; }
    }

    internal sealed class CastRecord
    {
        public int Order { get; set; }
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public int TargetId { get; set; }
        public short TargetCell { get; set; }
        public short CastCell { get; set; }
        public int ApCost { get; set; }
        public int? ApSpent { get; set; }
        public int DamageDone { get; set; }
        public int HealingDone { get; set; }
        public int ShieldDamageDone { get; set; }
        public bool Completed { get; set; }
    }

    internal sealed class SpellRejectionRecord
    {
        public int PlannerPass { get; set; }
        public int SpellId { get; set; }
        public int CandidateCount { get; set; }
        public List<string> Reasons { get; set; }
    }

    internal sealed class MovementPolicyRecord
    {
        public double ActorId { get; set; }
        public string Policy { get; set; }
        public string Operation { get; set; }
    }

    internal sealed class FighterSnapshot
    {
        public int Id { get; set; }
        public string Type { get; set; }
        public string Name { get; set; }
        public int TeamId { get; set; }
        public bool Alive { get; set; }
        public short Cell { get; set; }
        public int Hp { get; set; }
        public int MaxHp { get; set; }
        public int Ap { get; set; }
        public int Mp { get; set; }
        public bool? IsCompanion { get; set; }
        public bool? Summon { get; set; }
        public List<int> States { get; set; }
        public int BuffCount { get; set; }
        public List<string> SpellHistory { get; set; }
        public List<string> Cooldowns { get; set; }
    }
}
