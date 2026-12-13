using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork
{
    public enum AdventurerTeamIntentKind
    {
        FocusDamage,
        SupportReservation,
        PortalAttack,
        MoveIntoTacticalZone,
        PreserveTacticalZone
    }

    public enum AdventurerTeamObservationKind
    {
        CastSucceeded,
        UsefulMovement,
        PolicyRejected,
        RuntimeRejected
    }

    public sealed class AdventurerTeamObservation
    {
        public AdventurerTeamObservation(
            AdventurerTeamObservationKind kind,
            double actorId,
            int spellId,
            double targetId,
            short targetCellId,
            short sourceCellId,
            short destinationCellId,
            string reason)
        {
            Kind = kind;
            ActorId = actorId;
            SpellId = spellId;
            TargetId = targetId;
            TargetCellId = targetCellId;
            SourceCellId = sourceCellId;
            DestinationCellId = destinationCellId;
            Reason = reason ?? string.Empty;
        }

        public AdventurerTeamObservationKind Kind { get; }

        public double ActorId { get; }

        public int SpellId { get; }

        public double TargetId { get; }

        public short TargetCellId { get; }

        public short SourceCellId { get; }

        public short DestinationCellId { get; }

        public string Reason { get; }
    }

    public sealed class AdventurerTeamIntent
    {
        public AdventurerTeamIntent(
            AdventurerTeamIntentKind kind,
            double producerId,
            double consumerId,
            double targetId,
            short targetCellId,
            double expectedValue,
            string reason,
            string purposeKey = null,
            bool isEmergency = false)
        {
            Kind = kind;
            ProducerId = producerId;
            ConsumerId = consumerId;
            TargetId = targetId;
            TargetCellId = targetCellId;
            ExpectedValue = expectedValue;
            Reason = reason ?? string.Empty;
            PurposeKey = purposeKey ?? string.Empty;
            IsEmergency = isEmergency;
        }

        public AdventurerTeamIntentKind Kind { get; }

        public double ProducerId { get; }

        public double ConsumerId { get; }

        public double TargetId { get; }

        public short TargetCellId { get; }

        public double ExpectedValue { get; }

        public string Reason { get; }

        public string PurposeKey { get; }

        public bool IsEmergency { get; }

        internal string BoardFingerprint { get; set; }
    }

    public sealed class AdventurerTeamSynergyEvaluation
    {
        public AdventurerTeamSynergyEvaluation(double score, string reason)
        {
            Score = score;
            Reason = reason ?? string.Empty;
        }

        public double Score { get; }

        public string Reason { get; }
    }

    public sealed class AdventurerTeamTacticalSnapshot
    {
        internal AdventurerTeamTacticalSnapshot(
            string boardFingerprint,
            IEnumerable<AdventurerTeamIntent> intents,
            IEnumerable<AdventurerTeamObservation> observations)
        {
            BoardFingerprint = boardFingerprint ?? string.Empty;
            Intents = new ReadOnlyCollection<AdventurerTeamIntent>(
                (intents ?? Enumerable.Empty<AdventurerTeamIntent>()).ToList());
            Observations = new ReadOnlyCollection<AdventurerTeamObservation>(
                (observations ?? Enumerable.Empty<AdventurerTeamObservation>()).ToList());
        }

        public string BoardFingerprint { get; }

        public IReadOnlyList<AdventurerTeamIntent> Intents { get; }

        public IReadOnlyList<AdventurerTeamObservation> Observations { get; }
    }

    public sealed class AdventurerTeamCoordinator
    {
        private const int MaximumObservations = 32;
        private readonly object m_sync = new object();
        private readonly List<AdventurerTeamIntent> m_intents = new List<AdventurerTeamIntent>();
        private readonly List<AdventurerTeamObservation> m_observations =
            new List<AdventurerTeamObservation>();
        private string m_boardFingerprint = string.Empty;

        public AdventurerTeamTacticalSnapshot Snapshot
        {
            get
            {
                lock (m_sync)
                    return CreateSnapshot();
            }
        }

        public AdventurerTeamTacticalSnapshot RefreshBoard(string boardFingerprint)
        {
            if (string.IsNullOrWhiteSpace(boardFingerprint))
                throw new ArgumentException("A board fingerprint is required.", nameof(boardFingerprint));

            lock (m_sync)
            {
                if (!string.Equals(m_boardFingerprint, boardFingerprint, StringComparison.Ordinal))
                {
                    m_boardFingerprint = boardFingerprint;
                    m_intents.RemoveAll(intent => !RemainsValidOnBoard(intent, boardFingerprint));
                }

                return CreateSnapshot();
            }
        }

        public void Publish(AdventurerTeamIntent intent)
        {
            if (intent == null)
                throw new ArgumentNullException(nameof(intent));

            lock (m_sync)
            {
                if (string.IsNullOrWhiteSpace(m_boardFingerprint))
                    throw new InvalidOperationException("Refresh the board before publishing a team intent.");

                intent.BoardFingerprint = m_boardFingerprint;
                m_intents.Add(intent);
            }
        }

        public void Observe(AdventurerTeamObservation observation)
        {
            if (observation == null)
                throw new ArgumentNullException(nameof(observation));
            if (observation.Kind == AdventurerTeamObservationKind.UsefulMovement
                && (observation.SourceCellId < 0
                    || observation.DestinationCellId < 0
                    || observation.SourceCellId == observation.DestinationCellId))
                return;

            lock (m_sync)
            {
                m_observations.Add(observation);
                if (m_observations.Count > MaximumObservations)
                    m_observations.RemoveRange(0, m_observations.Count - MaximumObservations);

                if (observation.Kind == AdventurerTeamObservationKind.RuntimeRejected)
                {
                    m_intents.RemoveAll(intent =>
                        intent.ConsumerId == observation.ActorId
                        && intent.TargetId == observation.TargetId
                        && intent.TargetCellId == observation.TargetCellId);
                }
            }
        }

        public AdventurerTeamSynergyEvaluation Evaluate(AdventurerTeamIntent proposal)
        {
            if (proposal == null)
                throw new ArgumentNullException(nameof(proposal));

            lock (m_sync)
                return Evaluate(CreateSnapshot(), proposal);
        }

        public AdventurerTeamSynergyEvaluation Evaluate(
            AdventurerTeamTacticalSnapshot snapshot,
            AdventurerTeamIntent proposal)
        {
            if (snapshot == null)
                throw new ArgumentNullException(nameof(snapshot));
            if (proposal == null)
                throw new ArgumentNullException(nameof(proposal));

            if (proposal.Kind == AdventurerTeamIntentKind.SupportReservation
                && proposal.IsEmergency)
            {
                return new AdventurerTeamSynergyEvaluation(
                    0d,
                    "emergency bypasses support reservation");
            }

            var sharedFocus = snapshot.Intents.FirstOrDefault(intent =>
                intent.Kind == AdventurerTeamIntentKind.FocusDamage
                && proposal.Kind == AdventurerTeamIntentKind.FocusDamage
                && intent.TargetId == proposal.TargetId
                && (intent.ConsumerId <= 0d || intent.ConsumerId == proposal.ProducerId));
            if (sharedFocus != null)
            {
                return new AdventurerTeamSynergyEvaluation(
                    Math.Max(25d, Math.Min(200d, sharedFocus.ExpectedValue * 0.5d)),
                    "supports shared focus target");
            }

            var equivalentSupport = snapshot.Intents.FirstOrDefault(intent =>
                intent.Kind == AdventurerTeamIntentKind.SupportReservation
                && proposal.Kind == AdventurerTeamIntentKind.SupportReservation
                && intent.ProducerId != proposal.ProducerId
                && intent.TargetId == proposal.TargetId
                && !string.IsNullOrWhiteSpace(intent.PurposeKey)
                && string.Equals(intent.PurposeKey, proposal.PurposeKey, StringComparison.Ordinal));
            if (equivalentSupport != null)
            {
                return new AdventurerTeamSynergyEvaluation(
                    -Math.Max(100d, equivalentSupport.ExpectedValue),
                    "equivalent support already reserved");
            }

            return new AdventurerTeamSynergyEvaluation(0d, "no team adjustment");
        }

        private AdventurerTeamTacticalSnapshot CreateSnapshot()
        {
            return new AdventurerTeamTacticalSnapshot(
                m_boardFingerprint,
                m_intents,
                m_observations);
        }

        private static bool RemainsValidOnBoard(
            AdventurerTeamIntent intent,
            string boardFingerprint)
        {
            if (intent == null)
                return false;

            bool targetAlive;
            short targetCellId;
            if (!TryReadActorState(
                    boardFingerprint,
                    intent.TargetId,
                    out targetAlive,
                    out targetCellId)
                || !targetAlive
                || targetCellId != intent.TargetCellId)
                return false;

            if (intent.Kind == AdventurerTeamIntentKind.FocusDamage
                || intent.Kind == AdventurerTeamIntentKind.SupportReservation)
                return true;

            return string.Equals(
                ReadTerrainFingerprint(intent.BoardFingerprint),
                ReadTerrainFingerprint(boardFingerprint),
                StringComparison.Ordinal);
        }

        private static string ReadTerrainFingerprint(string boardFingerprint)
        {
            return string.Join(
                "|",
                (boardFingerprint ?? string.Empty)
                    .Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)
                    .Where(entry => entry.StartsWith("object:", StringComparison.Ordinal)));
        }

        private static bool TryReadActorState(
            string boardFingerprint,
            double targetId,
            out bool alive,
            out short cellId)
        {
            alive = false;
            cellId = -1;
            // Adventurers and their summons fight with negative actor ids, so
            // the read must accept any non-zero id: rejecting negatives here
            // invalidated every FocusDamage intent on the very first board
            // refresh and silently disabled the team focus consensus.
            var actorId = (int)targetId;
            if (actorId == 0 || Math.Abs(targetId - actorId) > double.Epsilon)
                return false;

            foreach (var entry in (boardFingerprint ?? string.Empty)
                .Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = entry.Split(':');
                if (fields.Length < 7
                    || !string.Equals(fields[0], "actor", StringComparison.Ordinal))
                    continue;

                int currentActorId;
                int aliveValue;
                short currentCellId;
                if (!int.TryParse(fields[1], out currentActorId)
                    || currentActorId != actorId
                    || !int.TryParse(fields[4], out aliveValue)
                    || !short.TryParse(fields[6], out currentCellId))
                    continue;

                alive = aliveValue != 0;
                cellId = currentCellId;
                return true;
            }

            return false;
        }
    }
}
