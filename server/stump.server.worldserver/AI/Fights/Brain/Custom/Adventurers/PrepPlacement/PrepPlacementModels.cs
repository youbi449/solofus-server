using System;
using System.Collections.Generic;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.PrepPlacement
{
    public sealed class PrepPlacementFighterSnapshot
    {
        public int Id { get; set; }
        public short CellId { get; set; }
        public AdventurerPrepRole Role { get; set; }
        public int PreferredMinRange { get; set; }
        public int PreferredMaxRange { get; set; }
        public int MaxOffensiveRange { get; set; }
        public int MP { get; set; }
        public bool IsPlayer { get; set; }
        public bool IsCompanion { get; set; }
        public bool IsLocked { get; set; }
    }

    public sealed class PrepPlacementSnapshot
    {
        public IReadOnlyList<short> PlacementCellIds { get; set; } = Array.Empty<short>();
        public IReadOnlyList<short> EnemyCellIds { get; set; } = Array.Empty<short>();
        public IReadOnlyList<PrepPlacementFighterSnapshot> Fighters { get; set; } =
            Array.Empty<PrepPlacementFighterSnapshot>();
        public short PlayerCellId { get; set; }
        public bool SuggestionAlreadySent { get; set; }
        public Func<short, short, bool> CanSee { get; set; }
    }

    public sealed class PrepPlacementAssignment
    {
        public int FighterId { get; set; }
        public short CellId { get; set; }
        public bool UsedFallback { get; set; }
    }

    public sealed class PrepPlacementPlan
    {
        public IReadOnlyList<PrepPlacementAssignment> CompanionAssignments { get; set; } =
            Array.Empty<PrepPlacementAssignment>();
        public short? PlayerSuggestionCellId { get; set; }
        public int? SpeakerId { get; set; }
    }
}
