namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public enum AdventurerCandidatePriority
    {
        None = 0,
        Positioning = 1,
        Setup = 2,
        StrongImmediate = 3,
        StrategicSetup = 4,
        BombWall = 5,
        // A lethal cast is the only priority that is allowed to outrank an
        // urgent shield/heal/flee action.
        Emergency = 7,
        Kill = 8
    }
}
