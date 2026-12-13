using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public static class SteamerTurretSnapshot
    {
        public const int Harponneuse = 13829;
        public const int Gardienne = 13830;
        public const int Tactirelle = 13831;
        public const int Chalutier = 13859;
        public const int Evolution = 13832;

        public sealed class Snapshot
        {
            public SummonedTurret[] Turrets { get; private set; }
            public int Total { get; private set; }
            public int Offensive { get; private set; }
            public SummonedTurret EvolutionTarget { get; private set; }

            public static Snapshot Create(AdventurerContext ctx, FightActor target)
            {
                var turrets = ctx.Fighter?.Summons
                    .OfType<SummonedTurret>()
                    .Where(entry => entry.IsAlive())
                    .ToArray() ?? new SummonedTurret[0];

                return new Snapshot
                {
                    Turrets = turrets,
                    Total = turrets.Length,
                    Offensive = turrets.Count(entry => GetRole(entry) == "offensive"),
                    EvolutionTarget = SelectEvolutionTarget(turrets, target)
                };
            }

            private static SummonedTurret SelectEvolutionTarget(SummonedTurret[] turrets, FightActor target)
            {
                return turrets
                    .Where(CanEvolve)
                    .OrderByDescending(entry => IsHarponneuse(entry) ? 2 : 1)
                    .ThenBy(entry => target == null ? 0 : entry.Position.Point.ManhattanDistanceTo(target.Position.Point))
                    .FirstOrDefault();
            }

            public static bool CanEvolve(SummonedTurret turret)
            {
                if (turret == null || !turret.IsAlive())
                    return false;

                return (IsHarponneuse(turret)
                        || IsGardienne(turret)
                        || IsTactirelle(turret))
                    && GetEvolutionLevel(turret) < 3;
            }

            public static bool IsHarponneuse(SummonedTurret turret)
            {
                return HasMonster(turret, MonsterIdEnum.HARPONNEUSE, MonsterIdEnum.FOREUSE);
            }

            public static bool IsGardienne(SummonedTurret turret)
            {
                return HasMonster(turret, MonsterIdEnum.GARDIENNE, MonsterIdEnum.BATHYSCAPHE);
            }

            public static bool IsTactirelle(SummonedTurret turret)
            {
                return HasMonster(turret, MonsterIdEnum.TACTIRELLE, MonsterIdEnum.CHALUTIER);
            }

            private static bool HasMonster(SummonedTurret turret, params MonsterIdEnum[] monsterIds)
            {
                if (turret?.Monster?.Template == null || monsterIds == null)
                    return false;

                var monsterId = (MonsterIdEnum)SummonedTurret.NormalizeMonsterId(turret.Monster.Template.Id);
                return monsterIds.Contains(monsterId);
            }

            private static string GetRole(SummonedTurret turret)
            {
                if (turret == null)
                    return "none";

                switch ((MonsterIdEnum)SummonedTurret.NormalizeMonsterId(turret.Monster.Template.Id))
                {
                    case MonsterIdEnum.HARPONNEUSE:
                    case MonsterIdEnum.FOREUSE:
                        return "offensive";
                    case MonsterIdEnum.GARDIENNE:
                    case MonsterIdEnum.BATHYSCAPHE:
                        return "defensive";
                    case MonsterIdEnum.TACTIRELLE:
                    case MonsterIdEnum.CHALUTIER:
                        return "control";
                    default:
                        return "unknown";
                }
            }

            public static int GetEvolutionLevel(SummonedTurret turret)
            {
                if (turret == null)
                    return 0;

                if (turret.HasState((int)SpellStatesEnum.EVOLUTION_III_135))
                    return 3;

                if (turret.HasState((int)SpellStatesEnum.EVOLUTION_II_134))
                    return 2;

                return 1;
            }
        }
    }
}
