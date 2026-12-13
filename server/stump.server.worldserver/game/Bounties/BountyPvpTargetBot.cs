using System;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;

namespace Stump.Server.WorldServer.Game.Bounties
{
    public class BountyPvpTargetBot : BotCharacter
    {
        private new static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public bool IsBountyPvpTarget { get; set; } = true;
        public int BountySlotId { get; set; }
        public int BountyOwnerId { get; set; }

        public BountyPvpTargetBot(Character owner, PlayableBreedEnum breed, ushort level,
            AlignmentSideEnum alignmentSide, int bountySlotId)
            : this(owner, breed, level, null, alignmentSide, bountySlotId)
        {
        }

        public BountyPvpTargetBot(Character owner, PlayableBreedEnum breed, ushort level, string targetName,
            AlignmentSideEnum alignmentSide, int bountySlotId)
            : base(owner, breed, level)
        {
            if (!string.IsNullOrWhiteSpace(targetName))
                Name = targetName;

            BountySlotId = bountySlotId;
            BountyOwnerId = owner.Id;

            UnregisterOwnerEvents();

            typeof(Character).GetProperty("AlignmentSide", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                ?.SetValue(this, alignmentSide);
            typeof(Character).GetProperty("PvPEnabled", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                ?.SetValue(this, true);

            Record.Honor = CalculateHonorForLevel(level);
            var grade = ExperienceManager.Instance.GetAlignementGrade(Record.Honor);
            typeof(Character).GetProperty("AlignmentGrade", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                ?.SetValue(this, (sbyte)grade);
            typeof(Character).GetProperty("LowerBoundHonor", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                ?.SetValue(this, ExperienceManager.Instance.GetAlignementGradeHonor((byte)grade));
            typeof(Character).GetProperty("UpperBoundHonor", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                ?.SetValue(this, ExperienceManager.Instance.GetAlignementNextGradeHonor((byte)grade));

            logger.Info("[BountyPvpTargetBot] Created bot {0} (ID:{1}) breed={2} level={3} align={4} slot={5} owner={6}",
                Name, Id, breed, level, alignmentSide, bountySlotId, owner.Name);
        }

        private static ushort CalculateHonorForLevel(ushort level)
        {
            if (level <= 50) return 500;
            if (level <= 100) return 3000;
            if (level <= 150) return 8000;
            return 15000;
        }

        public override bool CanBeSee(WorldObject byObj)
        {
            return !IsDisposed && !Invisible && !IsFighting() && byObj is Character;
        }

        public override void OnEnterMap(Map map)
        {
            if (LastMap == null || LastMap.SubArea != map.SubArea)
                OnChangeSubArea(map.SubArea);
        }

        public new void TeleportToOwner(bool instantTeleport = false)
        {
        }

        private void OnOwnerStartMoving(ContextActor actor, Path path)
        {
        }
    }
}
