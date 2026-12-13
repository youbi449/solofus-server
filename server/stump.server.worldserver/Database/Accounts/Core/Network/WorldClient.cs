using System;
using System.Collections.Generic;
using System.Net.Sockets;
using NLog;
using Stump.Core.IO;
using Stump.DofusProtocol.Messages;
using Stump.Server.BaseServer.IPC.Objects;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Database.Accounts;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Game.Accounts;
using Stump.Server.WorldServer.Game.Accounts.Startup;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Handlers.Approach;
using Stump.Server.WorldServer.Handlers.Basic;
using Stump.Server.WorldServer.Game.Exchanges.BidHouse;

namespace Stump.Server.WorldServer.Core.Network
{
    public class WorldClient : BaseClient
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public int PocLogRemainingSends;

        public WorldClient(Socket socket)
            : base(socket)
        {
            Send(new ProtocolRequired(VersionExtension.ProtocolBuild));
            Send(new HelloGameMessage());

            CanReceive = true;
            StartupActions = new List<StartupAction>();

            lock (ApproachHandler.ConnectionQueue.SyncRoot)
                ApproachHandler.ConnectionQueue.Add(this);

            InQueueUntil = DateTime.Now;
        }

        protected WorldClient(string headlessIp)
            : base(headlessIp)
        {
            StartupActions = new List<StartupAction>();
        }

        public bool AutoConnect
        {
            get;
            set;
        }

        public AccountData Account
        {
            get;
            protected set;
        }

        public DateTime InQueueUntil
        {
            get;
            set;
        }

        public bool QueueShowed
        {
            get;
            set;
        }

        public BountyAchievementProgressSnapshot BountyAchievementProgressSnapshot { get; private set; } =
            BountyAchievementProgressSnapshot.Empty;

        public void RefreshBountyAchievementProgressSnapshot()
        {
            BountyAchievementProgressSnapshot = Character != null
                ? BountyAchievementProgressSnapshot.Load(Character.Id)
                : BountyAchievementProgressSnapshot.Empty;
        }

        /// <summary>
        /// Tracks the last sent state of quest overlays (questId -> fingerprint).
        /// Fingerprint format: "stepId|obj1Id:completion:status,obj2Id:completion:status,..."
        /// Used to avoid resending overlay data when quest state hasn't changed.
        /// </summary>
        public Dictionary<int, string> QuestOverlayFingerprints { get; } = new Dictionary<int, string>();

        /// <summary>
        /// Session-local mapping for dynamic bounty pseudo-quests.
        /// Prevents different bounty slots from reusing the same quest/step/objective overlay ids while the client cache is alive.
        /// </summary>
        public Dictionary<int, int> BountyQuestSlotIds { get; } = new Dictionary<int, int>();

        public Dictionary<int, int> BountySlotQuestIds { get; } = new Dictionary<int, int>();

        public HashSet<int> RetiredBountyQuestIds { get; } = new HashSet<int>();

        /// <summary>
        /// Session-local compact ids for bounty objectives/rewards.
        /// The 2.x client reads VarUhShort through a signed short path, so ids shown in the
        /// grimoire must stay <= short.MaxValue to match overlay data reliably.
        /// </summary>
        public Dictionary<int, int> BountyObjectiveGroupSlotIds { get; } = new Dictionary<int, int>();

        public Dictionary<int, int> BountySlotObjectiveGroupIds { get; } = new Dictionary<int, int>();

        public HashSet<int> RetiredBountyObjectiveGroupIds { get; } = new HashSet<int>();

        /// <summary>
        /// Harvest map overlay is static for the session; send it once on first map load.
        /// </summary>
        public bool HarvestMapsOverlaySent { get; set; }

        private DateTime _ignoreNextNpcDialogLeaveRequestUntilUtc;

        public void IgnoreNextNpcDialogLeaveRequest(TimeSpan window)
        {
            var until = DateTime.UtcNow.Add(window);
            if (until > _ignoreNextNpcDialogLeaveRequestUntilUtc)
                _ignoreNextNpcDialogLeaveRequestUntilUtc = until;
        }

        public bool TryConsumeIgnoredNpcDialogLeaveRequest()
        {
            if (_ignoreNextNpcDialogLeaveRequestUntilUtc == default(DateTime))
                return false;

            if (DateTime.UtcNow <= _ignoreNextNpcDialogLeaveRequestUntilUtc)
            {
                _ignoreNextNpcDialogLeaveRequestUntilUtc = default(DateTime);
                return true;
            }

            _ignoreNextNpcDialogLeaveRequestUntilUtc = default(DateTime);
            return false;
        }

        /// <summary>
        /// Clears quest overlay cache. Called when quest state changes significantly
        /// (new quest started, quest completed, step changed).
        /// </summary>
        public void InvalidateQuestOverlayCache(int questId = 0)
        {
            if (questId > 0)
            {
                QuestOverlayFingerprints.Remove(questId);
            }
            else
            {
                QuestOverlayFingerprints.Clear();
            }
        }

        public WorldAccount WorldAccount
        {
            get;
            internal set;
        }

        public List<StartupAction> StartupActions
        {
            get;
            protected set;
        }

        public List<CharacterRecord> Characters
        {
            get;
            internal set;
        }

        public CharacterRecord ForceCharacterSelection
        {
            get;
            set;
        }

        public Character Character
        {
            get;
            internal set;
        }

        public UserGroup UserGroup
        {
            get;
            protected set;
        }

        public void SetCurrentAccount(AccountData account)
        {
            if (Account != null)
                throw new Exception("Account already set");

            Account = account;
            Characters = CharacterManager.Instance.GetCharactersByAccount(this);
            UserGroup = AccountManager.Instance.GetGroupOrDefault(account.UserGroupId);

            if (UserGroup == AccountManager.DefaultUserGroup)
                logger.Error("Group {0} not found. Use default group instead !", account.UserGroupId);
        }

        public override void OnMessageSent(Message message)
        {
            base.OnMessageSent(message);
        }

        protected override bool ShouldIgnoreFloodCheck(Message message)
        {
            if (base.ShouldIgnoreFloodCheck(message))
                return true;

            var bidHouse = Character != null ? Character.Exchange as BidHouseExchange : null;
            if (bidHouse == null)
                return false;

            if (bidHouse.Buy)
                return message is ExchangeBidHouseTypeMessage;

            return message is ExchangeBidHouseSearchMessage ||
                   message is ExchangeBidHousePriceMessage ||
                   message is ExchangeObjectMovePricedMessage;
        }

        protected override void OnMessageReceived(Message message)
        {
            WorldPacketHandler.Instance.Dispatch(this, message);

            base.OnMessageReceived(message);
        }

        public override void Send(Message message)
        {
            if (message != null)
            {
                var id = message.MessageId;
                if (id > 16383)
                {
                    logger.Warn(
                        "[SEND-273] skip oversized id={0} {1} (header is 14-bit, max 16383)",
                        id,
                        message.GetType().Name);
                    return;
                }
                if (PocLogRemainingSends > 0)
                {
                    PocLogRemainingSends--;
                    logger.Info("[SEND-273-ALL] {0} id={1}", message.GetType().Name, id);
                }
                if (id == GameContextDestroyMessage.Id
                    || id == GameContextCreateMessage.Id
                    || id == CharacterStatsListMessage.Id
                    || id == CurrentMapMessage.Id
                    || id == QuestListMessage.Id
                    || id == FollowedQuestsMessage.Id
                    || message is RawDataMessage)
                {
                    try
                    {
                        using (var dump = new BigEndianWriter())
                        {
                            message.Pack(dump);
                            var bytes = dump.Data;
                            var n = bytes.Length < 32 ? bytes.Length : 32;
                            logger.Info(
                                "[SEND-273] {0} id={1} len={2} hex={3}",
                                message.GetType().Name,
                                id,
                                bytes.Length,
                                BitConverter.ToString(bytes, 0, n));
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.Info("[SEND-273] {0} id={1} pack-fail={2}", message.GetType().Name, id, ex.Message);
                    }
                }
            }

            base.Send(message);
        }

        public void DisconnectAfk()
        {
            BasicHandler.SendSystemMessageDisplayMessage(this, true, 1);

            Disconnect();
        }

        protected override void OnDisconnect()
        {
            if (Character != null)
            {
                Character.LogOut();
            }

            WorldServer.Instance.IOTaskPool.AddMessage(() =>
            {
                if (WorldAccount == null)
                    return;

                WorldAccount.ConnectedCharacter = null;
                WorldServer.Instance.DBAccessor.Database.Update(WorldAccount);
            });

            base.OnDisconnect();
        }

        public override string ToString() => base.ToString() + (Account != null ? " (" + Account.Login + ")" : "");
    }
}
