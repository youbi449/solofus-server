namespace Stump.Server.WorldServer.Game.Bounties
{
	public sealed class BountyCycleContractPlan
	{
		public BountyObjectiveType ObjectiveType { get; }

		public int TargetCount { get; }

		public int QuantityPerTarget { get; }

		public string DisplayName { get; }

		public BountyCycleContractPlan(BountyObjectiveType objectiveType, int targetCount, int quantityPerTarget, string displayName)
		{
			ObjectiveType = objectiveType;
			TargetCount = targetCount;
			QuantityPerTarget = quantityPerTarget;
			DisplayName = displayName;
		}
	}
}
