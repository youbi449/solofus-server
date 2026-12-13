using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class AdventurerCastPlan
    {
        public int SpellId { get; set; }

        public FightActor Target { get; set; }

        public Cell CastCell { get; set; }

        public Cell MoveCell { get; set; }

        public int MovementCost { get; set; }
    }
}
