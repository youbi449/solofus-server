using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class SpellMechanicalContract
    {
        public int SpellId { get; set; }
        public string SpellName { get; set; }
        public int TypeId { get; set; }
        public bool HasCustomCastHandler { get; set; }
        public string CustomCastHandlerType { get; set; }
        public CustomHandlerContract CustomHandlerContract { get; set; }
        public List<SpellLevelMechanicalContract> Levels { get; } = new List<SpellLevelMechanicalContract>();
    }
}
