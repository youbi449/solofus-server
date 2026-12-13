using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;

namespace Stump.Server.WorldServer.Commands.Commands
{
	public sealed class BountyCycleCommand : SubCommandContainer
	{
		public BountyCycleCommand()
		{
			base.Aliases = new string[2] { "bountycycle", "bcycle" };
			base.RequiredRole = RoleEnum.Administrator;
			base.Description = "Inspecte ou prépare un palier de cycle de prime.";
		}
	}
}
