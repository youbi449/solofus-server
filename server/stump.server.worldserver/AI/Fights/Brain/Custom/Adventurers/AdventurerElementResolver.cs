using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Stats;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public static class AdventurerElementResolver
    {
        public static AdventurerElement Resolve(StatsFields stats, ElementType? forcedElement = null)
        {
            if (forcedElement.HasValue)
                return FromElementType(forcedElement.Value);

            if (stats == null)
                return AdventurerElement.Unknown;

            return Resolve(
                stats[PlayerFields.Strength].TotalSafe,
                stats[PlayerFields.Intelligence].TotalSafe,
                stats[PlayerFields.Chance].TotalSafe,
                stats[PlayerFields.Agility].TotalSafe);
        }

        public static AdventurerElement Resolve(int strength, int intelligence, int chance, int agility)
        {
            var values = new Dictionary<AdventurerElement, int>
            {
                { AdventurerElement.Earth, strength },
                { AdventurerElement.Fire, intelligence },
                { AdventurerElement.Water, chance },
                { AdventurerElement.Air, agility }
            };

            var best = values.OrderByDescending(entry => entry.Value).First();
            if (values.Count(entry => entry.Value == best.Value) > 1)
                return AdventurerElement.Unknown;

            return best.Value > 0 ? best.Key : AdventurerElement.Unknown;
        }

        public static AdventurerElement FromElementType(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire:
                    return AdventurerElement.Fire;
                case ElementType.Water:
                    return AdventurerElement.Water;
                case ElementType.Air:
                    return AdventurerElement.Air;
                case ElementType.Earth:
                    return AdventurerElement.Earth;
                case ElementType.Neutral:
                    return AdventurerElement.Neutral;
                default:
                    return AdventurerElement.Unknown;
            }
        }
    }
}
