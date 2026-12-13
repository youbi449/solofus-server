using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.AI.Fights.Planning
{
    public sealed class KitingSpellCandidate
    {
        public KitingSpellCandidate(Spell spell, FightActor target, Cell targetCell, double damageScore)
        {
            Spell = spell;
            Target = target;
            TargetCell = targetCell;
            DamageScore = damageScore;
        }

        public Spell Spell { get; }
        public FightActor Target { get; }
        public Cell TargetCell { get; }
        public double DamageScore { get; }
    }
}
