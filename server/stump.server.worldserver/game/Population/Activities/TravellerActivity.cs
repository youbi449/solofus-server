namespace Stump.Server.WorldServer.Game.Population.Activities
{
    public class TravellerActivity : IPopulationActivity
    {
        public string Name => "Traveller";

        public bool IsComplete => false;

        public void Start(PopulationCharacter character)
        {
            character.IsSpecialized = false;
        }

        public void Tick(PopulationCharacter character)
        {
            if (character.IsMapChangePending)
                return;

            PopulationManager.Instance.ScheduleMapChange(character);
        }

        public void Stop(PopulationCharacter character)
        {
        }
    }
}
