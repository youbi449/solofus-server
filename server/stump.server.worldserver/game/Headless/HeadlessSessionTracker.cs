using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.Server.WorldServer.Core.Network;

namespace Stump.Server.WorldServer.Game.Headless
{
    public sealed class HeadlessSessionTracker
    {
        static readonly Logger logger = LogManager.GetCurrentClassLogger();

        static HeadlessSessionTracker m_instance;
        public static HeadlessSessionTracker Instance => m_instance ?? (m_instance = new HeadlessSessionTracker());

        readonly ConcurrentDictionary<int, HeadlessWorldClient> m_byAccountId =
            new ConcurrentDictionary<int, HeadlessWorldClient>();

        HeadlessSessionTracker() { }

        public void Register(HeadlessWorldClient client)
        {
            m_byAccountId[client.Account.Id] = client;
            logger.Info("[Headless] Registered session for account {0}", client.Account.Id);
        }

        public void Unregister(HeadlessWorldClient client)
        {
            HeadlessWorldClient removed;
            m_byAccountId.TryRemove(client.Account.Id, out removed);
            logger.Info("[Headless] Unregistered session for account {0}", client.Account.Id);
        }

        public HeadlessWorldClient FindByAccountId(int accountId)
        {
            HeadlessWorldClient client;
            m_byAccountId.TryGetValue(accountId, out client);
            return client;
        }

        public bool DisconnectByAccountId(int accountId)
        {
            var client = FindByAccountId(accountId);
            if (client == null)
                return false;
            client.Disconnect();
            return true;
        }

        public IEnumerable<HeadlessWorldClient> GetAll() => m_byAccountId.Values.ToArray();
    }
}
