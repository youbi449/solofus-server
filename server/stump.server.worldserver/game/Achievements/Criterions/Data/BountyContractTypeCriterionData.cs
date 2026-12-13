using System;
using System.Linq;
using Stump.Server.WorldServer.Game.Conditions;

namespace Stump.Server.WorldServer.Game.Achievements.Criterions.Data
{
    public sealed class BountyContractTypeCriterionData : CriterionData
    {
        public BountyContractTypeCriterionData(ComparaisonOperatorEnum @operator, params string[] parameters)
            : base(@operator, parameters)
        {
            int threshold;
            Threshold = parameters.Length > 0 && int.TryParse(parameters[0], out threshold)
                ? Math.Max(0, threshold)
                : 0;

            ObjectiveTypes = parameters
                .Skip(1)
                .Select(value =>
                {
                    int objectiveType;
                    return int.TryParse(value, out objectiveType) ? objectiveType : -1;
                })
                .Where(objectiveType => objectiveType >= 0)
                .Distinct()
                .ToArray();
        }

        public int Threshold { get; }

        public int[] ObjectiveTypes { get; }
    }
}
