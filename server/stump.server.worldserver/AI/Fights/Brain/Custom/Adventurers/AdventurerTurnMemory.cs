using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Fights.Triggers;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Per-fight intention memory shared across turns: which hostile zones
    /// (damaging glyphs, traps) the adventurer has armed on the board, and
    /// which target it committed to last turn. Consumed as scoring bonuses
    /// only — memory biases decisions, it never forces them.
    /// </summary>
    public sealed class AdventurerTurnMemory
    {
        public const string FightStateKey = "adventurer-turn-memory";

        private readonly HashSet<short> m_hostileZoneCells = new HashSet<short>();
        private double? m_currentTargetId;

        public double? PreviousTargetId { get; private set; }

        public IReadOnlyCollection<short> HostileZoneCells => m_hostileZoneCells;

        public void BeginTurn(double? tacticalTargetId)
        {
            PreviousTargetId = m_currentTargetId;
            m_currentTargetId = tacticalTargetId;
        }

        public void RefreshZonesFromBoard(AdventurerContext ctx)
        {
            m_hostileZoneCells.Clear();
            var fight = ctx?.Fighter?.Fight;
            if (fight == null)
                return;

            // Only zones where displacing an enemy into them is a payoff:
            // damaging glyphs and traps of any breed. Portals, runes, walls
            // and friendly auras have their own advisors and must not attract
            // enemies through this scoring.
            foreach (var trigger in fight.GetTriggers()
                .ToArray()
                .Where(trigger => trigger != null
                    && trigger.Caster == ctx.Fighter
                    && (trigger is Glyph || trigger is Trap)))
            {
                foreach (var cell in trigger.GetCells().Where(cell => cell != null))
                    m_hostileZoneCells.Add(cell.Id);
            }
        }
    }
}
