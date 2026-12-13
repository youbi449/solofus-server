using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class SpellCastConstraintContract
    {
        public uint ApCost { get; set; }
        public uint MinRange { get; set; }
        public uint MaxRange { get; set; }
        public bool LineOfSight { get; set; }
        public bool CastInLine { get; set; }
        public bool CastInDiagonal { get; set; }
        public bool RangeCanBeBoosted { get; set; }
        public bool NeedFreeCell { get; set; }
        public bool NeedTakenCell { get; set; }
        public bool NeedVisibleEntity { get; set; }
        public bool NeedCellWithoutPortal { get; set; }
        public bool PortalProjectionForbidden { get; set; }
        public bool NeedFreeTrapCell { get; set; }
        public uint MaxCastPerTurn { get; set; }
        public uint MaxCastPerTarget { get; set; }
        public uint InitialCooldown { get; set; }
        public int GlobalCooldown { get; set; }
        public uint MinCastInterval { get; set; }
        // These values are part of the raw SpellLevel row. Keeping them here
        // prevents the contract from silently losing critical/failure and
        // visibility rules used by the client and the server.
        public uint CriticalHitProbability { get; set; }
        public uint CriticalFailureProbability { get; set; }
        public int MaxStack { get; set; }
        public uint MinPlayerLevel { get; set; }
        public bool CriticalFailureEndsTurn { get; set; }
        public bool HideEffects { get; set; }
        public bool Hidden { get; set; }
        public string StatesCriterion { get; set; }
        public List<int> StatesRequired { get; } = new List<int>();
        public List<int> StatesAuthorized { get; } = new List<int>();
        public List<int> StatesForbidden { get; } = new List<int>();
        public List<string> AdditionalEffectsZones { get; } = new List<string>();
    }
}
