using System;
using System.Threading;
using NLog;
using Stump.Server.BaseServer.IPC.Messages;
using Stump.Server.BaseServer.IPC.Objects;
using Stump.Server.WorldServer.Core.IPC;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Accounts;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Game.Accounts;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Headless
{
    public sealed class HeadlessActivationService
    {
        static readonly Logger logger = LogManager.GetCurrentClassLogger();

        static HeadlessActivationService m_instance;
        public static HeadlessActivationService Instance => m_instance ?? (m_instance = new HeadlessActivationService());

        HeadlessActivationService() { }

        public void ActivateCharacter(
            string login,
            string passwordCleartext,
            string characterName,
            Action<Character> onSuccess,
            Action<string> onError)
        {
            IPCAccessor.Instance.SendRequest<HeadlessAuthAnswerMessage>(
                new HeadlessAuthRequestMessage(login, passwordCleartext),
                answer => WorldServer.Instance.IOTaskPool.ExecuteInContext(() =>
                    ActivateInContext(answer.Account, characterName, onSuccess, onError)),
                error => onError(error?.Message ?? "IPC auth failed")
            );
        }

        void ActivateInContext(
            AccountData account,
            string characterName,
            Action<Character> onSuccess,
            Action<string> onError)
        {
            if (account == null)
            {
                onError("Invalid credentials");
                return;
            }

            var existingHeadless = HeadlessSessionTracker.Instance.FindByAccountId(account.Id);
            if (existingHeadless != null && existingHeadless.Connected)
            {
                onError("Account already has an active headless session");
                return;
            }

            var existing = WorldServer.Instance.FindClients(c => c.Account != null && c.Account.Id == account.Id);
            if (existing.Length > 0)
            {
                onError("Account already connected via regular session");
                return;
            }

            var worldAccount = AccountManager.Instance.FindById(account.Id);

            if (worldAccount == null)
            {
                worldAccount = new WorldAccount
                {
                    Id = account.Id,
                    Nickname = account.Nickname,
                    Tokens = 0,
                    Email = account.Email,
                    VipRank = account.VipRank,
                    NewTokens = 0
                };
                WorldServer.Instance.DBAccessor.Database.Insert(worldAccount);
            }

            if (worldAccount.Tokens + worldAccount.NewTokens <= 0)
                worldAccount.Tokens = 0;
            else
                worldAccount.Tokens += worldAccount.NewTokens;
            worldAccount.NewTokens = 0;

            if (worldAccount.Email == null)
                worldAccount.Email = account.Email;
            if (worldAccount.VipRank == 0)
                worldAccount.VipRank = account.VipRank;

            var client = new HeadlessWorldClient(account, worldAccount);
            HeadlessSessionTracker.Instance.Register(client);

            var record = FindCharacterRecord(client, characterName);
            if (record == null)
            {
                HeadlessSessionTracker.Instance.Unregister(client);
                onError("Character not found: " + characterName);
                return;
            }

            if (record.IsDeleted)
            {
                HeadlessSessionTracker.Instance.Unregister(client);
                onError("Character is deleted: " + characterName);
                return;
            }

            if (record.MandatoryChanges != 0)
            {
                HeadlessSessionTracker.Instance.Unregister(client);
                onError("Character requires cosmetic remodel: " + characterName);
                return;
            }

            client.Character = new Character(record, client);
            client.Character.LoadRecord();

            worldAccount.ConnectedCharacter = record.Id;
            WorldServer.Instance.DBAccessor.Database.Update(worldAccount);

            client.Character.LogIn();

            logger.Info("[Headless] Character {0} (account {1}) activated", record.Name, account.Id);
            onSuccess(client.Character);
        }

        static CharacterRecord FindCharacterRecord(HeadlessWorldClient client, string characterName)
        {
            if (client.Characters == null)
                return null;
            foreach (var r in client.Characters)
                if (string.Equals(r.Name, characterName, StringComparison.OrdinalIgnoreCase))
                    return r;
            return null;
        }

        public bool DeactivateByAccountId(int accountId)
        {
            return HeadlessSessionTracker.Instance.DisconnectByAccountId(accountId);
        }
    }
}
