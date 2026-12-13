namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public enum EliotropeTurnDecisionKind
    {
        HoldPosition,
        TraversePortalEscape,
        MoveForImmediateRoute,
        MoveForVerifiedNextRoute
    }

    public sealed class EliotropeTurnSnapshot
    {
        public short? EmergencyPortalEntryCellId { get; set; }
        public short? MovementDestinationCellId { get; set; }
        public bool HasRoutedShot { get; set; }
        public bool HasVerifiedRebuild { get; set; }
        public int CurrentTargetDistance { get; set; }
        public int DestinationTargetDistance { get; set; }
    }

    public sealed class EliotropeTurnDecision
    {
        public EliotropeTurnDecision(
            EliotropeTurnDecisionKind kind,
            short? destinationCellId = null,
            bool allowTeamPortalTraversal = false)
        {
            Kind = kind;
            DestinationCellId = destinationCellId;
            AllowTeamPortalTraversal = allowTeamPortalTraversal;
        }

        public EliotropeTurnDecisionKind Kind { get; private set; }
        public short? DestinationCellId { get; private set; }
        public bool AllowTeamPortalTraversal { get; private set; }
    }

    public sealed class EliotropePortalDecisionModule
    {
        public EliotropeTurnDecision Plan(EliotropeTurnSnapshot snapshot)
        {
            if (snapshot == null)
                return HoldPosition();

            if (snapshot.EmergencyPortalEntryCellId.HasValue)
            {
                return new EliotropeTurnDecision(
                    EliotropeTurnDecisionKind.TraversePortalEscape,
                    snapshot.EmergencyPortalEntryCellId.Value,
                    allowTeamPortalTraversal: true);
            }

            if (!snapshot.MovementDestinationCellId.HasValue)
                return HoldPosition();

            if (snapshot.HasRoutedShot)
            {
                return new EliotropeTurnDecision(
                    EliotropeTurnDecisionKind.MoveForImmediateRoute,
                    snapshot.MovementDestinationCellId.Value);
            }

            if (snapshot.HasVerifiedRebuild
                && snapshot.DestinationTargetDistance >= snapshot.CurrentTargetDistance)
            {
                return new EliotropeTurnDecision(
                    EliotropeTurnDecisionKind.MoveForVerifiedNextRoute,
                    snapshot.MovementDestinationCellId.Value);
            }

            return HoldPosition();
        }

        private static EliotropeTurnDecision HoldPosition()
        {
            return new EliotropeTurnDecision(EliotropeTurnDecisionKind.HoldPosition);
        }
    }
}
