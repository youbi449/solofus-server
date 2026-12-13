using System;

namespace Stump.Server.WorldServer.Game.Bounties
{
	public sealed class BountyCycleState
	{
		public int CharacterId { get; }

		public int AreaId { get; }

		public BountyCycleCategory Category { get; }

		public int Step { get; }

		public BountyCycleRoute? Route { get; }

		public BountyCycleCheckpoint PendingCheckpoint { get; }

		public int MasteryStars { get; }

		public int DeferredCompletions { get; }

		public DateTime UpdatedAt { get; }

		public BountyCycleState(int characterId, int areaId, BountyCycleCategory category, int step,
			BountyCycleRoute? route, BountyCycleCheckpoint pendingCheckpoint, int masteryStars,
			DateTime? updatedAt = null, int deferredCompletions = 0)
		{
			CharacterId = characterId;
			AreaId = areaId;
			Category = category;
			Step = Math.Max(0, Math.Min(9, step));
			Route = route;
			PendingCheckpoint = pendingCheckpoint;
			MasteryStars = Math.Max(0, masteryStars);
			DeferredCompletions = Math.Max(0, deferredCompletions);
			UpdatedAt = updatedAt ?? DateTime.UtcNow;
		}

		public BountyCycleState With(int? step = null, BountyCycleRoute? route = null, bool clearRoute = false,
			BountyCycleCheckpoint? pendingCheckpoint = null, int? masteryStars = null,
			int? deferredCompletions = null)
		{
			return new BountyCycleState(CharacterId, AreaId, Category, step ?? Step,
				clearRoute ? ((BountyCycleRoute?)null) : (route ?? Route),
				pendingCheckpoint ?? PendingCheckpoint, masteryStars ?? MasteryStars,
				deferredCompletions: deferredCompletions ?? DeferredCompletions);
		}
	}
}
