namespace Stump.Server.WorldServer.Game.Population.Activities
{
    /// <summary>
    /// Interface for population AI activities. Designed for scalability:
    /// implement new activities (emotes, gathering, chatting, etc.) by adding new classes.
    /// </summary>
    public interface IPopulationActivity
    {
        string Name { get; }

        /// <summary>
        /// Called when the activity starts on a character.
        /// </summary>
        void Start(PopulationCharacter character);

        /// <summary>
        /// Called periodically by the map's auto-move timer.
        /// This is where the activity logic runs (move, emote, etc.).
        /// </summary>
        void Tick(PopulationCharacter character);

        /// <summary>
        /// Called when the activity ends or is replaced.
        /// </summary>
        void Stop(PopulationCharacter character);

        /// <summary>
        /// Whether the activity has completed and should be replaced.
        /// </summary>
        bool IsComplete { get; }
    }
}
