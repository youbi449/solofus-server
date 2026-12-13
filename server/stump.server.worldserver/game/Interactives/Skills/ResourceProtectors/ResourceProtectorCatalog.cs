using System;
using System.Collections.Generic;
using Stump.Core.Mathematics;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;

namespace Stump.Server.WorldServer.Game.Interactives.Skills.ResourceProtectors
{
    public sealed class ResourceProtectorDefinition
    {
        public ResourceProtectorDefinition(int resourceItemId, int protectorMonsterId, int bagItemId)
        {
            ResourceItemId = resourceItemId;
            ProtectorMonsterId = protectorMonsterId;
            BagItemId = bagItemId;
        }

        public int ResourceItemId { get; }
        public int ProtectorMonsterId { get; }
        public int BagItemId { get; }
    }

    public static class ResourceProtectorCatalog
    {
        public const int AppearanceOneIn = 20;
        public const int BagResourceAmount = 50;
        public const int JobExperienceReward = 100;

        private static readonly Dictionary<int, ResourceProtectorDefinition> Definitions = CreateDefinitions();
        private static readonly Dictionary<int, int> ResourceByBagItemId = CreateResourceByBagItemId();

        public static int Count => Definitions.Count;

        public static ResourceProtectorDefinition Get(int resourceItemId)
        {
            ResourceProtectorDefinition definition;
            return Definitions.TryGetValue(resourceItemId, out definition) ? definition : null;
        }

        public static int GetAppearanceOneIn(int resourceItemId)
        {
            return AppearanceOneIn;
        }

        public static int GetGrade(int jobLevel)
        {
            if (jobLevel <= 20)
                return 1;

            return Math.Min(5, ((jobLevel - 1) / 20) + 1);
        }

        public static bool TryGetResourceForBag(int bagItemId, out int resourceItemId)
        {
            return ResourceByBagItemId.TryGetValue(bagItemId, out resourceItemId);
        }

        private static Dictionary<int, ResourceProtectorDefinition> CreateDefinitions()
        {
            var definitions = new[]
            {
                // Cereales
                new ResourceProtectorDefinition(289, 684, 7941), new ResourceProtectorDefinition(400, 685, 7942),
                new ResourceProtectorDefinition(533, 686, 7943), new ResourceProtectorDefinition(401, 687, 7944),
                new ResourceProtectorDefinition(423, 688, 7945), new ResourceProtectorDefinition(532, 689, 7946),
                new ResourceProtectorDefinition(7018, 690, 7947), new ResourceProtectorDefinition(405, 691, 7948),
                new ResourceProtectorDefinition(425, 692, 7949), new ResourceProtectorDefinition(11109, 2843, 11113),
                new ResourceProtectorDefinition(16454, 4119, 16532), new ResourceProtectorDefinition(16456, 4120, 16533),
                new ResourceProtectorDefinition(17993, 4484, 18060),

                // Minerais
                new ResourceProtectorDefinition(312, 693, 7971), new ResourceProtectorDefinition(441, 694, 7972),
                new ResourceProtectorDefinition(442, 695, 7973), new ResourceProtectorDefinition(443, 696, 7974),
                new ResourceProtectorDefinition(445, 697, 7975), new ResourceProtectorDefinition(444, 698, 7976),
                new ResourceProtectorDefinition(7032, 699, 7977), new ResourceProtectorDefinition(350, 700, 7978),
                new ResourceProtectorDefinition(446, 701, 7979), new ResourceProtectorDefinition(313, 702, 7980),
                new ResourceProtectorDefinition(7033, 703, 7981), new ResourceProtectorDefinition(11110, 2844, 11114),
                new ResourceProtectorDefinition(17995, 4485, 18062),

                // Plantes
                new ResourceProtectorDefinition(421, 704, 7964), new ResourceProtectorDefinition(428, 705, 7965),
                new ResourceProtectorDefinition(395, 706, 7966), new ResourceProtectorDefinition(380, 707, 7967),
                new ResourceProtectorDefinition(593, 708, 7968), new ResourceProtectorDefinition(594, 709, 7969),
                new ResourceProtectorDefinition(7059, 710, 7970), new ResourceProtectorDefinition(11102, 2839, 11103),
                new ResourceProtectorDefinition(16385, 4115, 16528), new ResourceProtectorDefinition(16387, 4116, 16529),
                new ResourceProtectorDefinition(16389, 4117, 16530), new ResourceProtectorDefinition(17992, 4488, 18059),

                // Bois
                new ResourceProtectorDefinition(303, 711, 7950), new ResourceProtectorDefinition(473, 712, 7951),
                new ResourceProtectorDefinition(476, 713, 7952), new ResourceProtectorDefinition(460, 714, 7953),
                new ResourceProtectorDefinition(2358, 715, 7954), new ResourceProtectorDefinition(2357, 716, 7955),
                new ResourceProtectorDefinition(471, 717, 7956), new ResourceProtectorDefinition(461, 718, 7957),
                new ResourceProtectorDefinition(7013, 719, 7958), new ResourceProtectorDefinition(474, 721, 7959),
                new ResourceProtectorDefinition(16488, 4118, 16531), new ResourceProtectorDefinition(449, 722, 7960),
                new ResourceProtectorDefinition(7925, 720, 7996), new ResourceProtectorDefinition(472, 782, 8081),
                new ResourceProtectorDefinition(7016, 723, 7961), new ResourceProtectorDefinition(470, 724, 7962),
                new ResourceProtectorDefinition(7014, 725, 7963), new ResourceProtectorDefinition(11107, 2842, 11112),
                new ResourceProtectorDefinition(17991, 4483, 18058),

                // Poissons
                new ResourceProtectorDefinition(1782, 726, 7982), new ResourceProtectorDefinition(598, 729, 7985),
                new ResourceProtectorDefinition(1844, 727, 7983), new ResourceProtectorDefinition(1757, 730, 7986),
                new ResourceProtectorDefinition(603, 728, 7984), new ResourceProtectorDefinition(1750, 731, 7987),
                new ResourceProtectorDefinition(1794, 733, 7989), new ResourceProtectorDefinition(1805, 734, 7990),
                new ResourceProtectorDefinition(1847, 732, 7988), new ResourceProtectorDefinition(600, 735, 7991),
                new ResourceProtectorDefinition(16461, 4183, 16534), new ResourceProtectorDefinition(16463, 4184, 16535),
                new ResourceProtectorDefinition(1801, 738, 7994), new ResourceProtectorDefinition(1784, 737, 7993),
                new ResourceProtectorDefinition(16465, 4185, 16536), new ResourceProtectorDefinition(602, 739, 7995),
                new ResourceProtectorDefinition(1779, 736, 7992), new ResourceProtectorDefinition(16467, 4186, 16537),
                new ResourceProtectorDefinition(16469, 4187, 16538), new ResourceProtectorDefinition(16471, 4188, 16539),
                new ResourceProtectorDefinition(11106, 2841, 11111), new ResourceProtectorDefinition(17994, 4486, 18061)
            };

            var result = new Dictionary<int, ResourceProtectorDefinition>();
            foreach (var definition in definitions)
                result.Add(definition.ResourceItemId, definition);

            return result;
        }

        private static Dictionary<int, int> CreateResourceByBagItemId()
        {
            var result = new Dictionary<int, int>();
            foreach (var definition in Definitions.Values)
                result.Add(definition.BagItemId, definition.ResourceItemId);

            return result;
        }
    }

    public static class ResourceProtectorService
    {
        public static void TryStartFight(Character character, int resourceItemId, int jobId, int jobLevel)
        {
            var definition = ResourceProtectorCatalog.Get(resourceItemId);
            if (definition == null || character?.Map == null)
                return;

            if (new CryptoRandom().Next(0, ResourceProtectorCatalog.GetAppearanceOneIn(resourceItemId)) != 0)
                return;

            var monster = MonsterManager.Instance.GetTemplate(definition.ProtectorMonsterId);
            var grade = monster?.Grades.Count >= ResourceProtectorCatalog.GetGrade(jobLevel)
                ? monster.Grades[ResourceProtectorCatalog.GetGrade(jobLevel) - 1]
                : null;
            if (grade == null || character.Map.GetRedFightPlacement().Length < 1 || character.Map.GetBlueFightPlacement().Length < 1)
                return;

            var group = new ResourceProtectorMonsterGroup(
                character.Map.GetNextContextualId(), character.Position.Clone(), definition, jobId);
            group.AddMonster(new Monster(grade, group));
            group.AuthorizedAgressor = character;
            character.Map.Enter(group);
            group.FightWith(character);
        }
    }
}
