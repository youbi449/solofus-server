using System;
using System.Linq;
using Stump.Server.WorldServer.Game.Conditions;

namespace Stump.Server.WorldServer.Game.Achievements.Criterions.Data
{
    public sealed class BountyContractRegionCriterionData : CriterionData
    {
        public BountyContractRegionCriterionData(ComparaisonOperatorEnum @operator, params string[] parameters)
            : base(@operator, parameters)
        {
            int threshold;
            Threshold = parameters.Length > 0 && int.TryParse(parameters[0], out threshold)
                ? Math.Max(0, threshold)
                : 0;

            AreaIds = parameters
                .Skip(1)
                .Select(value =>
                {
                    int areaId;
                    return int.TryParse(value, out areaId) ? areaId : -1;
                })
                .Where(areaId => areaId >= 0)
                .Distinct()
                .ToArray();
        }

        public int Threshold { get; }

        public int[] AreaIds { get; }
    }
}
