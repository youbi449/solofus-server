using Stump.Server.WorldServer.Game.Conditions;
using System;

namespace Stump.Server.WorldServer.Game.Achievements.Criterions.Data
{
    public class DefaultCriterionData : CriterionData
    {
        // FIELDS
        private int[] m_params;

        // PROPERTIES
        public new int this[int offset]
        {
            get
            {
                return this.m_params[offset];
            }
        }

        // CONSTRUCTORS
        public DefaultCriterionData(ComparaisonOperatorEnum @operator, params string[] parameters)
            : base(@operator, parameters)
        {
            this.m_params = new int[parameters.Length];

            for (int i = 0; i < parameters.Length; i++)
            {
                if (int.TryParse(base[i], out this.m_params[i]))
                { }
                else if (base[i] == "d") { }
                else
                {
                    // Log warning instead of crashing - some achievement criteria may have invalid data
                    System.Console.WriteLine($"[DefaultCriterionData] Warning: Cannot parse parameter '{base[i]}' at index {i}, defaulting to 0");
                    this.m_params[i] = 0;
                }
            }
        }

        // METHODS
    }
}
