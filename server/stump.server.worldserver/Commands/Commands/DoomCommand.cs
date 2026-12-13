using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Commands.Commands.Patterns;
using Stump.Server.WorldServer.Commands.Trigger;

namespace Stump.Server.WorldServer.Commands.Commands
{
    public class DoomCommand : InGameCommand
    {
        public DoomCommand()
        {
            Aliases = new[] { "doom" };
            Description = "Instantly kills all enemies in your current fight (testing only)";
            RequiredRole = RoleEnum.GameMaster_Padawan;
        }

        public override void Execute(GameTrigger trigger)
        {
            var caster = trigger.Character.Fighter;
            if (caster == null)
            {
                trigger.ReplyError("You must be in a fight to use this command");
                return;
            }

            var enemies = caster.OpposedTeam.GetAllFighters(x => !x.IsDead()).ToArray();
            if (enemies.Length == 0)
            {
                trigger.Reply("No living enemies found");
                return;
            }

            foreach (var enemy in enemies)
            {
                enemy.Die(caster);
            }

            trigger.ReplyBold("Doom executed: {0} enemies killed", enemies.Length);
        }
    }
}
