using System.Collections.Generic;
using Stump.DofusProtocol.Enums.Custom;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Challenges;
using System.Linq;

namespace Stump.Server.WorldServer.Handlers.Context
{
    public partial class ContextHandler : WorldHandlerContainer
    {
        [WorldHandler(ChallengeTargetsRequestMessage.Id)]
        public static void HandleChallengeTargetsRequestMessage(WorldClient client, ChallengeTargetsRequestMessage message)
        {
            if (!FightConfiguration.EnableFightChallenges)
                return;

            if (!client.Character.IsFighting())
                return;

            var challenge = client.Character.Fight.Challenges.FirstOrDefault(x => x.Id == (int)message.ChallengeId);

            if (challenge?.Target == null)
                return;

            if (!challenge.Target.IsVisibleFor(client.Character))
                return;

            SendChallengeTargetsMessage(challenge.Fight.Clients, challenge);
        }

        public static void SendChallengeInfoMessage(IPacketReceiver client, DefaultChallenge challenge)
        {
            if (!FightConfiguration.EnableFightChallenges)
                return;

            client.Send(new ChallengeAddMessage(BuildChallengeInformation(challenge)));
        }

        public static void SendChallengeResultMessage(IPacketReceiver client, DefaultChallenge challenge)
        {
            if (!FightConfiguration.EnableFightChallenges)
                return;

            client.Send(new ChallengeResultMessage((uint)challenge.Id, challenge.Status == ChallengeStatusEnum.SUCCESS));
        }

        public static void SendChallengeTargetsListMessage(IPacketReceiver client, IEnumerable<double> targetIds, IEnumerable<short> targetCells)
        {
            // Kept for older call sites; 2.73 uses ChallengeTargetsMessage.
        }

        public static void SendChallengeTargetsMessage(IPacketReceiver client, DefaultChallenge challenge)
        {
            if (!FightConfiguration.EnableFightChallenges)
                return;

            client.Send(new ChallengeTargetsMessage(BuildChallengeInformation(challenge)));
        }

        private static ChallengeInformation BuildChallengeInformation(DefaultChallenge challenge)
        {
            var targets = challenge.Target == null
                ? new ChallengeTargetInformation[0]
                : new[] { new ChallengeTargetInformation(challenge.Target.Id, challenge.Target.Cell.Id) };

            return new ChallengeInformation(
                (uint)challenge.Id,
                targets,
                (uint)challenge.Bonus,
                (uint)challenge.Bonus,
                To273ChallengeState(challenge.Status));
        }

        private static byte To273ChallengeState(ChallengeStatusEnum status)
        {
            switch (status)
            {
                case ChallengeStatusEnum.SUCCESS:
                    return 0;
                case ChallengeStatusEnum.FAILED:
                    return 1;
                default:
                    return 2;
            }
        }
    }
}
