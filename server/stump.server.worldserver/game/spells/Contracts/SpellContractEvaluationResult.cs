using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class SpellContractEvaluationResult
    {
        public bool IsLegal { get; set; }
        public bool WouldHaveMeaningfulOutcome { get; set; }
        public bool WouldBeRedundant { get; set; }
        public int UtilityFloor { get; set; }
        public List<OutcomeContractKind> PredictedOutcomes { get; } = new List<OutcomeContractKind>();
        public List<SpellActorOutcome> ActorOutcomes { get; } = new List<SpellActorOutcome>();
        public List<string> RejectionReasons { get; } = new List<string>();
        public List<string> RedundancyKeys { get; } = new List<string>();

        public static SpellContractEvaluationResult Reject(string reason)
        {
            var result = new SpellContractEvaluationResult { IsLegal = false };
            if (!string.IsNullOrWhiteSpace(reason))
                result.RejectionReasons.Add(reason);
            return result;
        }
    }

    public sealed class SpellActorOutcome
    {
        public int ActorId { get; set; }
        public bool IsCaster { get; set; }
        public bool IsAlly { get; set; }
        public bool IsEnemy { get; set; }
        public bool IsAllyDanger { get; set; }
        public int EffectId { get; set; }
        public OutcomeContractKind Kind { get; set; }
        public int EffectElement { get; set; }
        public int AmountMin { get; set; }
        public int AmountMax { get; set; }
        public string Detail { get; set; }
    }
}
