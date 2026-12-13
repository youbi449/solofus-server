using NLog;
using Stump.Server.BaseServer.IPC.Objects;
using Stump.Server.WorldServer.Database.Accounts;
using Stump.Server.WorldServer.Game.Accounts;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Headless;

namespace Stump.Server.WorldServer.Core.Network
{
    public class HeadlessWorldClient : WorldClient
    {
        static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public HeadlessWorldClient(AccountData account, WorldAccount worldAccount)
            : base("headless:" + account.Login)
        {
            Account = account;
            WorldAccount = worldAccount;
            UserGroup = AccountManager.Instance.GetGroupOrDefault(account.UserGroupId);
            Characters = CharacterManager.Instance.GetCharactersByAccount(account);
        }

        protected override void OnDisconnect()
        {
            IsHeadlessAlive = false;

            if (Character != null)
                Character.LogOut();

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
            {
                if (WorldAccount == null)
                    return;
                WorldAccount.ConnectedCharacter = null;
                WorldServer.Instance.DBAccessor.Database.Update(WorldAccount);
            });

            HeadlessSessionTracker.Instance.Unregister(this);
        }

        public override string ToString() => "<headless:" + (Account?.Login ?? "?") + ">";
    }
}
