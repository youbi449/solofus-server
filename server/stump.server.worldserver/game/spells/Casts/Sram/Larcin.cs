using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Fights;

namespace Stump.Server.WorldServer.Game.Spells.Casts.Sram
{
    [SpellCastHandler(SpellIdEnum.LARCENY_9800)]
    public class Larcin : DefaultSpellCastHandler
    {
        public Larcin(SpellCastInformations cast)
            : base(cast)
        {
        }

        public override bool Initialize()
        {
            if (!base.Initialize())
                return false;

            var adjacentEnemies = Fight.GetAllFighters()
                .Where(actor => actor != null
                    && actor.IsAlive()
                    && actor.Team != Caster.Team
                    && actor.Cell != null
                    && actor.Position.Point.ManhattanDistanceTo(Caster.Position.Point) == 1)
                .ToArray();

            if (adjacentEnemies.Length == 0)
                return true;

            foreach (var handler in Handlers)
                handler.SetAffectedActors(adjacentEnemies);

            return true;
        }
    }
}
