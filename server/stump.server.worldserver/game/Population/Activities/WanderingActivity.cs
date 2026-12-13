using System;

namespace Stump.Server.WorldServer.Game.Population.Activities
{
    [Obsolete("Use IdleActivity instead.")]
    public class WanderingActivity : IPopulationActivity
    {
        public string Name => "Wandering";

        public bool IsComplete => false;

        public void Start(PopulationCharacter character)
        {
        }

        public void Tick(PopulationCharacter character)
        {
        }

        public void Stop(PopulationCharacter character)
        {
        }
    }
}
