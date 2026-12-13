namespace Stump.Server.WorldServer.AI.Fights.Planning
{
    public sealed class PendingKitingEndMove
    {
        public PendingKitingEndMove(
            int targetId,
            int spellId,
            short targetCellId,
            int desiredRange,
            KitingSafetyPolicy safetyPolicy)
        {
            TargetId = targetId;
            SpellId = spellId;
            TargetCellId = targetCellId;
            DesiredRange = desiredRange;
            SafetyPolicy = safetyPolicy;
        }

        public int TargetId { get; }
        public int SpellId { get; }
        public short TargetCellId { get; }
        public int DesiredRange { get; }
        public KitingSafetyPolicy SafetyPolicy { get; }

        public static PendingKitingEndMove FromPlan(KitingPlan plan)
        {
            if (plan == null || plan.TargetCell == null || plan.Spell == null)
                return null;

            return new PendingKitingEndMove(
                plan.Target != null ? plan.Target.Id : 0,
                plan.Spell.Id,
                plan.TargetCell.Id,
                plan.DesiredEndRange,
                plan.SafetyPolicy);
        }
    }
}
