using System;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.AI.Fights.Planning
{
    public sealed class KitingRequest
    {
        public FightActor Actor { get; set; }
        public IFight Fight { get; set; }
        public EnvironmentAnalyser Environment { get; set; }
        public KitingSpellCandidate Candidate { get; set; }
        public KitingSettings Settings { get; set; }
        public Func<Cell, bool> IsUsableMoveDestination { get; set; }
        public Func<Path, bool> IsAllowedMovePath { get; set; }
        public Func<SpellCastInformations, SpellCastResult> CanCastSpell { get; set; }
        public Func<Cell, bool> WouldCauseFriendlyFireFromCastCell { get; set; }
        public Func<Cell, bool> PreservesDamageActionRange { get; set; }
        public Func<Cell, bool> IsHostileTriggerCell { get; set; }
        public Func<Cell, bool> IsImmediateMeleeThreatCell { get; set; }
        public Func<Cell, Path, bool> WouldLeaveNoReliableEndTurnEscape { get; set; }
        public Func<Cell, Path, bool> HasPostCastFleeBudget { get; set; }
        public bool AllowNonIdealPlannedDamageCast { get; set; }
        public Func<Path, Cell, bool> CanCompleteMoveAfterTackle { get; set; }
        public Func<Spell, Cell, Path, bool> CanCastAfterTackle { get; set; }

        public bool IsValid
        {
            get
            {
                return Actor != null
                    && Fight != null
                    && Environment != null
                    && Candidate != null
                    && Candidate.Spell != null
                    && Candidate.TargetCell != null
                    && Settings != null;
            }
        }
    }
}
