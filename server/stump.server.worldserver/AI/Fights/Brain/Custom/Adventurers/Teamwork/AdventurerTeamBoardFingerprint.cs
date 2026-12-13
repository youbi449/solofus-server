using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights.Triggers;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork
{
    internal sealed class AdventurerTeamBoardActorStateSnapshot
    {
        public AdventurerTeamBoardActorStateSnapshot(int stateId, bool disabled)
        {
            StateId = stateId;
            Disabled = disabled;
        }

        public int StateId { get; }

        public bool Disabled { get; }
    }

    internal sealed class AdventurerTeamBoardActorSnapshot
    {
        public AdventurerTeamBoardActorSnapshot(
            int id,
            string kind,
            int teamId,
            bool alive,
            int lifePoints,
            short cellId,
            int actionPoints,
            int movementPoints,
            int visibleState,
            int summonerId,
            IEnumerable<AdventurerTeamBoardActorStateSnapshot> states)
        {
            Id = id;
            Kind = kind ?? string.Empty;
            TeamId = teamId;
            Alive = alive;
            LifePoints = lifePoints;
            CellId = cellId;
            ActionPoints = actionPoints;
            MovementPoints = movementPoints;
            VisibleState = visibleState;
            SummonerId = summonerId;
            States = (states ?? Enumerable.Empty<AdventurerTeamBoardActorStateSnapshot>())
                .Where(state => state != null)
                .ToArray();
        }

        public int Id { get; }

        public string Kind { get; }

        public int TeamId { get; }

        public bool Alive { get; }

        public int LifePoints { get; }

        public short CellId { get; }

        public int ActionPoints { get; }

        public int MovementPoints { get; }

        public int VisibleState { get; }

        public int SummonerId { get; }

        public IReadOnlyList<AdventurerTeamBoardActorStateSnapshot> States { get; }
    }

    internal sealed class AdventurerTeamBoardObjectSnapshot
    {
        public AdventurerTeamBoardObjectSnapshot(
            string kind,
            int id,
            int ownerId,
            int teamId,
            short cellId,
            int spellOrTemplateId,
            bool active,
            int status,
            IEnumerable<short> cells)
        {
            Kind = kind ?? string.Empty;
            Id = id;
            OwnerId = ownerId;
            TeamId = teamId;
            CellId = cellId;
            SpellOrTemplateId = spellOrTemplateId;
            Active = active;
            Status = status;
            Cells = (cells ?? Enumerable.Empty<short>()).Distinct().OrderBy(cell => cell).ToArray();
        }

        public string Kind { get; }

        public int Id { get; }

        public int OwnerId { get; }

        public int TeamId { get; }

        public short CellId { get; }

        public int SpellOrTemplateId { get; }

        public bool Active { get; }

        public int Status { get; }

        public IReadOnlyList<short> Cells { get; }
    }

    internal static class AdventurerTeamBoardFingerprint
    {
        public static string Capture(AdventurerContext context)
        {
            var fight = context?.Fighter?.Fight;
            if (fight == null)
                return string.Empty;

            // The fight can update summons and marks while a complex turn is
            // being prepared. Read each live collection once, then fingerprint
            // the stable snapshots.
            var fighters = fight.GetAllFighters().ToArray();
            var triggers = fight.GetTriggers().ToArray();

            var actors = fighters
                .Where(actor => actor != null)
                .Select(CreateActorSnapshot)
                .ToArray();
            var boardObjects = triggers
                .Where(trigger => trigger is Portal || trigger is Trap || trigger is Glyph)
                .Select(CreateTriggerSnapshot)
                .Concat(fighters
                    .OfType<SummonedBomb>()
                    .Select(CreateBombSnapshot))
                .ToArray();

            return Capture(actors, boardObjects);
        }

        internal static string Capture(
            IEnumerable<AdventurerTeamBoardActorSnapshot> actors,
            IEnumerable<AdventurerTeamBoardObjectSnapshot> boardObjects)
        {
            var builder = new StringBuilder();
            foreach (var actor in (actors ?? Enumerable.Empty<AdventurerTeamBoardActorSnapshot>())
                .Where(actor => actor != null)
                .OrderBy(actor => actor.Id)
                .ThenBy(actor => actor.Kind, StringComparer.Ordinal))
            {
                builder.Append("actor:")
                    .Append(actor.Id)
                    .Append(':').Append(actor.Kind)
                    .Append(':').Append(actor.TeamId)
                    .Append(':').Append(actor.Alive ? 1 : 0)
                    .Append(':').Append(actor.LifePoints)
                    .Append(':').Append(actor.CellId)
                    .Append(':').Append(actor.VisibleState)
                    .Append(':').Append(actor.SummonerId)
                    .Append(':');

                foreach (var state in actor.States
                    .OrderBy(state => state.StateId)
                    .ThenBy(state => state.Disabled))
                {
                    builder.Append(state.StateId)
                        .Append(state.Disabled ? 'd' : 'a')
                        .Append(',');
                }

                builder.Append('|');
            }

            foreach (var boardObject in (boardObjects ?? Enumerable.Empty<AdventurerTeamBoardObjectSnapshot>())
                .Where(boardObject => boardObject != null)
                .OrderBy(boardObject => boardObject.Kind, StringComparer.Ordinal)
                .ThenBy(boardObject => boardObject.Id)
                .ThenBy(boardObject => boardObject.OwnerId)
                .ThenBy(boardObject => boardObject.CellId))
            {
                builder.Append("object:")
                    .Append(boardObject.Kind)
                    .Append(':').Append(boardObject.Id)
                    .Append(':').Append(boardObject.OwnerId)
                    .Append(':').Append(boardObject.TeamId)
                    .Append(':').Append(boardObject.CellId)
                    .Append(':').Append(boardObject.SpellOrTemplateId)
                    .Append(':').Append(boardObject.Active ? 1 : 0)
                    .Append(':').Append(boardObject.Status)
                    .Append(':');

                foreach (var cell in boardObject.Cells)
                    builder.Append(cell).Append(',');

                builder.Append('|');
            }

            return builder.ToString();
        }

        private static AdventurerTeamBoardActorSnapshot CreateActorSnapshot(FightActor actor)
        {
            return new AdventurerTeamBoardActorSnapshot(
                actor.Id,
                actor.GetType().Name,
                actor.Team != null ? (int)actor.Team.Id : -1,
                actor.IsAlive(),
                actor.LifePoints,
                actor.Cell != null ? actor.Cell.Id : (short)-1,
                actor.AP,
                actor.MP,
                (int)actor.VisibleState,
                actor.Summoner != null ? actor.Summoner.Id : 0,
                (actor.GetStates() ?? Enumerable.Empty<Stump.Server.WorldServer.Game.Fights.Buffs.StateBuff>())
                    .Where(state => state?.State != null)
                    .Select(state => new AdventurerTeamBoardActorStateSnapshot(
                        state.State.Id,
                        state.IsDisabled)));
        }

        private static AdventurerTeamBoardObjectSnapshot CreateTriggerSnapshot(MarkTrigger trigger)
        {
            var active = true;
            var status = 0;
            var portal = trigger as Portal;
            if (portal != null)
            {
                active = portal.IsActive;
                status = (portal.IsInGameActive ? 1 : 0) | (portal.IsNeutral ? 2 : 0);
            }

            var trap = trigger as Trap;
            if (trap != null)
            {
                active = !trap.HasBeenTriggered;
                status = (int)trap.VisibleState | (trap.WillBeTriggered ? 1 << 16 : 0);
            }

            var glyph = trigger as Glyph;
            if (glyph != null)
                status = glyph.Duration;

            return new AdventurerTeamBoardObjectSnapshot(
                trigger.GetType().Name,
                trigger.Id,
                trigger.Caster != null ? trigger.Caster.Id : 0,
                trigger.Caster?.Team != null ? (int)trigger.Caster.Team.Id : -1,
                trigger.CenterCell != null ? trigger.CenterCell.Id : (short)-1,
                trigger.CastedSpell != null ? trigger.CastedSpell.Id : 0,
                active,
                status,
                trigger.GetCells()
                    .Where(cell => cell != null)
                    .Select(cell => cell.Id));
        }

        private static AdventurerTeamBoardObjectSnapshot CreateBombSnapshot(SummonedBomb bomb)
        {
            return new AdventurerTeamBoardObjectSnapshot(
                "Bomb",
                bomb.Id,
                bomb.Summoner != null ? bomb.Summoner.Id : 0,
                bomb.Team != null ? (int)bomb.Team.Id : -1,
                bomb.Cell != null ? bomb.Cell.Id : (short)-1,
                bomb.SpellBombTemplate != null ? bomb.SpellBombTemplate.Id : 0,
                bomb.IsAlive() && !bomb.Exploded,
                bomb.Walls != null ? bomb.Walls.Count : 0,
                bomb.Cell != null ? new[] { bomb.Cell.Id } : Enumerable.Empty<short>());
        }
    }
}
