using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    /// <summary>
    /// Small, deterministic view of the live board used to decide whether a
    /// turn plan is stale. It deliberately includes actors, cells, resources
    /// and states, not only PA/PM.
    /// </summary>
    internal static class AdventurerStateFingerprint
    {
        public static string Capture(AdventurerContext ctx)
        {
            if (ctx == null)
                return string.Empty;

            var actors = (ctx.Enemies ?? Enumerable.Empty<FightActor>())
                .Concat(ctx.Allies ?? Enumerable.Empty<FightActor>())
                .Concat(ctx.Fighter != null ? new[] { (FightActor)ctx.Fighter } : Enumerable.Empty<FightActor>())
                .Where(actor => actor != null)
                .GroupBy(actor => actor.Id)
                .Select(group => group.First())
                .OrderBy(actor => actor.Id);

            var builder = new StringBuilder();
            foreach (var actor in actors)
            {
                builder.Append(actor.Id)
                    .Append(':').Append(actor.IsAlive() ? 1 : 0)
                    .Append(':').Append(actor.AP)
                    .Append(':').Append(actor.MP)
                    .Append(':').Append(actor.LifePoints)
                    .Append(':').Append(actor.Cell != null ? actor.Cell.Id : (short)-1)
                    .Append(':').Append((int)actor.VisibleState)
                    .Append(':').Append(actor.Summoner != null ? actor.Summoner.Id : 0)
                    .Append(':');

                foreach (var state in (actor.GetStates() ?? Enumerable.Empty<Stump.Server.WorldServer.Game.Fights.Buffs.StateBuff>())
                    .Where(entry => entry != null && entry.State != null)
                    .OrderBy(entry => entry.State.Id))
                {
                    builder.Append(state.State.Id)
                        .Append(state.IsDisabled ? 'd' : 'a')
                        .Append(',');
                }

                builder.Append('|');
            }

            return builder.ToString();
        }
    }
}
