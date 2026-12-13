using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using NLog;
using Stump.Core.Attributes;
using Stump.Core.Extensions;
using Stump.Core.IO;
using Stump.Core.Pool;
using Stump.DofusProtocol.Messages;
using Stump.Core.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.BaseServer.Network
{
    public abstract class BaseClient : IPacketReceiver, IDisposable, IClient
    {
        [Variable(DefinableRunning = true)]
        public static bool LogPackets = false;

        [Variable(DefinableRunning = true)]
        public static int MessagesEntriesLimit = 20;

        [Variable(DefinableRunning = true)]
        public static bool FloodCheck = true;

        [Variable(DefinableRunning = true)]
        public static double FloodMinTime = 3.0;

        [Variable(DefinableRunning = true)]
        public readonly static List<string> MessagesWhitelist = new List<string>
            {
                "GameActionAcknowledgementMessage",
                "GameFightTurnReadyMessage",
                "BasicPingMessage",
                "FriendsGetListMessage",
                "AcquaintancesGetListMessage",
                "IgnoredGetListMessage",
                "SpouseGetInformationsMessage",
                "SequenceNumberMessage",
                "ClientKeyMessage",
                "GameContextCreateRequestMessage",
                "QuestListRequestMessage",
                "ChannelEnablingMessage",
                "ObjectAveragePricesGetMessage",
                "MapInformationsRequestMessage",
                "HaapiApiKeyRequestMessage",
                "CharacterNameSuggestionRequestMessage",
                "CharacterCreationRequestMessage",
                "CharacterSelectionMessage"
            };

        // Kept in code because production XML is not replaced on deploy.
        private static readonly string[] LoginHandshakeFloodIgnoredMessages =
            {
                "BasicPingMessage",
                "FriendsGetListMessage",
                "AcquaintancesGetListMessage",
                "IgnoredGetListMessage",
                "SpouseGetInformationsMessage",
                "SequenceNumberMessage",
                "ClientKeyMessage",
                "GameContextCreateRequestMessage",
                "QuestListRequestMessage",
                "ChannelEnablingMessage",
                "ObjectAveragePricesGetMessage",
                "MapInformationsRequestMessage",
                "HaapiApiKeyRequestMessage",
                "CharacterNameSuggestionRequestMessage",
                "CharacterCreationRequestMessage",
                "CharacterSelectionMessage"
            };

        private readonly Logger logger = LogManager.GetCurrentClassLogger();

        private MessagePart m_currentMessage;
        private bool m_disconnecting;

        private bool m_onDisconnectCalled;
        // sub offset until where we can write in the segment
        private int m_writeOffset;
        // sub offset until where we can read in the segment
        private int m_readOffset;
        private int m_remainingLength;
        private BufferSegment m_bufferSegment;
        private long m_totalBytesReceived;
        private readonly DateTime m_connectedAt = DateTime.Now;
        private Socket m_socket;

        private readonly LimitedStack<Pair<DateTime, Message>> m_messagesHistory = new LimitedStack<Pair<DateTime, Message>>(MessagesEntriesLimit);

        protected BaseClient(Socket socket)
        {
            m_socket = socket;
            IP = ((IPEndPoint)socket.RemoteEndPoint).Address.ToString();
            m_bufferSegment = BufferManager.GetSegment(ClientManager.BufferSize);
#if DEBUG
            m_bufferSegment.Token = this;
#endif
        }

        protected BaseClient(string headlessIp)
        {
            m_socket = null;
            IP = headlessIp ?? "headless";
            IsHeadless = true;
            IsHeadlessAlive = true;
        }

        public bool IsHeadless { get; }

        public bool IsHeadlessAlive { get; protected set; }

        public Socket Socket
        {
            get { return m_socket; }
        }

        public bool CanReceive
        {
            get;
            protected set;
        }

        public bool Connected
        {
            get
            {
                if (IsHeadless)
                    return IsHeadlessAlive && !m_disconnecting;
                // Socket.Connected only reflects the last I/O operation, not the live state
                // (it can report false on a freshly accepted socket). Gating Send/Receive
                // on it drops the Auth handshake (HelloConnect never sent). Gate on the
                // owned socket + disconnect flag instead and let I/O failures disconnect.
                return m_socket != null && !m_disconnecting;
            }
        }

        public string IP
        {
            get;
            private set;
        }

        public Message LastMessage { get; set; }

        /// <summary>
        /// Last activity as a socket client (last received packets)
        /// </summary>
        public DateTime LastActivity
        {
            get { return m_messagesHistory.Count > 0 ? m_messagesHistory.Peek().First : m_connectedAt; }
        }

        #region IPacketReceiver Members

        public virtual void Send(Message message)
        {
            if (IsHeadless)
                return;

            var stream = BufferManager.GetSegmentStream(ClientManager.BufferSize);

            var writer = new BigEndianWriter(stream);
            try
            {
                message.Pack(writer);
            }
            catch (Exception ex)
            {
                stream.Dispose();
                throw new Exception(ex.Message + "(" + message + ")", ex);
            }

            Send(stream);

            OnMessageSent(message);
        }

        public void Send(SegmentStream stream)
        {
            // Never gate on Socket.Connected here: it is stale right after Accept and
            // would silently drop ProtocolRequired/HelloConnect. Attempt the send and
            // disconnect on real I/O failure instead.
            var socket = m_socket;
            if (socket == null || m_disconnecting)
            {
                stream.Dispose();
                return;
            }

            var args = ObjectPoolMgr.ObtainObject<PoolableSocketArgs>();

            try
            {
                args.Completed += OnSendCompleted;
                args.SetBuffer(stream.Segment.Buffer.Array, stream.Segment.Offset, (int)(stream.Position));
                args.UserToken = stream;

                if (!socket.SendAsync(args))
                {
                    args.Completed -= OnSendCompleted;
                    stream.Dispose();
                    ObjectPoolMgr.ReleaseObject(args);
                }
            }
            catch (SocketException ex)
            {
                args.Dispose();
                stream.Dispose();
                logger.Error("Send failed for {0} : {1}", ToString(), ex.SocketErrorCode);
                Disconnect();
            }
            catch (ObjectDisposedException)
            {
                args.Dispose();
                stream.Dispose();
                Disconnect();
            }
        }

        private static void OnSendCompleted(object sender, SocketAsyncEventArgs args)
        {
            args.Completed -= OnSendCompleted;
            var stream = args.UserToken as SegmentStream;
            if (stream != null)
                stream.Dispose();

            ObjectPoolMgr.ReleaseObject((PoolableSocketArgs)args);
        }

        #endregion

        public event Action<BaseClient, Message> MessageReceived;
        public event Action<BaseClient, Message> MessageSent;

        protected virtual void OnMessageReceived(Message message)
        {
            if (MessageReceived != null)
                MessageReceived(this, message);
        }

        public virtual void OnMessageSent(Message message)
        {
            if (LogPackets)
                Console.WriteLine("(SEND) {0} : {1}", this, message);

            if (MessageSent != null)
                MessageSent(this, message);
        }

        public void BeginReceive()
        {
            if (!CanReceive)
                throw new Exception("Cannot receive packet : CanReceive is false");

            ResumeReceive();
        }

        private void ResumeReceive()
        {
            var socket = m_socket;
            if (socket == null || m_disconnecting)
                return;

            var socketArgs = ClientManager.Instance.PopSocketArg();

            try
            {
                socketArgs.SetBuffer(m_bufferSegment.Buffer.Array, m_bufferSegment.Offset + m_writeOffset, m_bufferSegment.Length - m_writeOffset);
                socketArgs.UserToken = this;
                socketArgs.Completed += ProcessReceive;

                var willRaiseEvent = socket.ReceiveAsync(socketArgs);
                if (!willRaiseEvent)
                {
                    ProcessReceive(this, socketArgs);
                }
            }
            catch (SocketException)
            {
                socketArgs.Completed -= ProcessReceive;
                ClientManager.Instance.PushSocketArg(socketArgs);
                Disconnect();
            }
            catch (ObjectDisposedException)
            {
                socketArgs.Completed -= ProcessReceive;
                ClientManager.Instance.PushSocketArg(socketArgs);
                Disconnect();
            }
        }

        private void ProcessReceive(object sender, SocketAsyncEventArgs args)
        {
            try
            {
                args.Completed -= ProcessReceive;
                var bytesReceived = args.BytesTransferred;

                if (args.LastOperation != SocketAsyncOperation.Receive || bytesReceived == 0)
                {
                    Disconnect();
                }
                else
                {
                    Interlocked.Add(ref m_totalBytesReceived, bytesReceived);

                    m_remainingLength += bytesReceived;
                    if (BuildMessage(m_bufferSegment))
                    {
                        m_writeOffset = m_readOffset = 0;
                        if (m_bufferSegment.Length != ClientManager.BufferSize)
                        {
                            m_bufferSegment.DecrementUsage();
                            m_bufferSegment = BufferManager.GetSegment(ClientManager.BufferSize);
                        }
                    }

                    ResumeReceive();
                }
            }
            catch (Exception ex)
            {
                logger.Error("Forced disconnection " + ToString() + " : " + ex);

                Disconnect();
            }
            finally
            {
                ClientManager.Instance.PushSocketArg((PoolableSocketArgs)args);
            }
        }

        protected virtual bool BuildMessage(BufferSegment buffer)
        {
            if (m_currentMessage == null)
                m_currentMessage = new MessagePart(false);

            var reader = new FastBigEndianReader(buffer)
            {
                Position = buffer.Offset + m_readOffset,
                MaxPosition = buffer.Offset + m_readOffset + m_remainingLength,
            };
            // if message is complete
            if (m_currentMessage.Build(reader))
            {
                var dataPos = reader.Position;
                // prevent to read above
                reader.MaxPosition = dataPos + m_currentMessage.Length.Value;

                // Módulo Anti-DDoS

                //if (m_currentMessage.MessageId == 4561)
                //{
                //    Type typeFwPolicy2 = Type.GetTypeFromProgID("HNetCfg.FwPolicy2", false);
                //    INetFwPolicy2 fwPolicy2 = (INetFwPolicy2)Activator.CreateInstance(typeFwPolicy2);

                //    Type typeFWRule = Type.GetTypeFromProgID("HNetCfg.FwRule", false);
                //    INetFwRule newRule = (INetFwRule)Activator.CreateInstance(typeFWRule);

                //    var dicip = IP.ToString();
                //    var nombreregla = "IP Bloqueada: " + dicip;

                //    INetFwPolicy2 firewallPolicy = (INetFwPolicy2)Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));

                //    INetFwRule firewallRule = firewallPolicy.Rules.OfType<INetFwRule>().Where(x => x.Name == nombreregla).FirstOrDefault();

                //    if (firewallRule == null)
                //    {
                //        newRule.Name = nombreregla;
                //        newRule.Description = "AntiDDoS Stump by Incarnate";
                //        newRule.Protocol = (int)NET_FW_IP_PROTOCOL_.NET_FW_IP_PROTOCOL_ANY;
                //        newRule.RemoteAddresses = dicip;
                //        newRule.Direction = NET_FW_RULE_DIRECTION_.NET_FW_RULE_DIR_IN;
                //        newRule.Enabled = true;
                //        newRule.Profiles = fwPolicy2.CurrentProfileTypes;
                //        newRule.Action = NET_FW_ACTION_.NET_FW_ACTION_BLOCK;

                //        fwPolicy2.Rules.Add(newRule);
                //    }
                //}

                Message message = null;
                try
                {
                    message = MessageReceiver.BuildMessage((uint)m_currentMessage.MessageId.Value, reader);
                }
                catch (MessageReceiver.MessageNotFoundException)
                {
                    logger.Warn(
                        "Skipped unknown client message id={0} length={1}",
                        m_currentMessage.MessageId,
                        m_currentMessage.Length);
                }
                catch (Exception ex)
                {
                    logger.Warn(
                        "Skipped unreadable client message id={0} length={1}: {2}",
                        m_currentMessage.MessageId,
                        m_currentMessage.Length,
                        ex.Message);
                }

                // Always consume the framed body. Extra unread bytes must not
                // become the next header (2.73 fields the C# class does not read).
                reader.Seek(dataPos + m_currentMessage.Length.Value, SeekOrigin.Begin);

                if (message != null)
                {
                    if (RecordIncomingAndDetectFlood(message, DateTime.Now))
                    {
                        logger.Error($"Forced disconnection {this}: Flood: {m_messagesHistory.Count} messages in {m_messagesHistory.Last.Value.First.Subtract(m_messagesHistory.First.Value.First).TotalSeconds} seconds ! - LastMessages: {m_messagesHistory.Select(x => x.Second).ToCSV(",")}");
                        Disconnect();

                        return false;
                    }

                    if (LogPackets)
                        Console.WriteLine($"(RECV) {this} : {message}");

                    OnMessageReceived(message);
                }

                m_remainingLength -= (int)(reader.Position - (buffer.Offset + m_readOffset));
                m_writeOffset = m_readOffset = (int)reader.Position - buffer.Offset;
                m_currentMessage = null;

                return m_remainingLength <= 0 || BuildMessage(buffer);
            }

            logger.Debug("Message truncated, ensure buffer is big enough ...");

            m_remainingLength -= (int)(reader.Position - (buffer.Offset + m_readOffset));
            m_readOffset = (int)reader.Position - buffer.Offset;
            m_writeOffset = m_readOffset + m_remainingLength;

            EnsureBuffer(m_currentMessage.Length.HasValue ? m_currentMessage.Length.Value : 5); // 5 is the max header size

            return false;
        }

        protected virtual bool ShouldIgnoreFloodCheck(Message message)
        {
            var name = message.ToString();
            return MessagesWhitelist.Contains(name) ||
                   Array.IndexOf(LoginHandshakeFloodIgnoredMessages, name) >= 0;
        }

        /// <summary>
        /// Records an incoming message and returns true when the anti-flood window is full too quickly.
        /// </summary>
        protected bool RecordIncomingAndDetectFlood(Message message, DateTime receivedAt)
        {
            if (!ShouldIgnoreFloodCheck(message))
                m_messagesHistory.Push(new Pair<DateTime, Message>(receivedAt, message));

            if (!FloodCheck || m_messagesHistory.Count == 0 || m_messagesHistory.Count != m_messagesHistory.MaxItems)
                return false;

            var time = m_messagesHistory.Last.Value.First.Subtract(m_messagesHistory.First.Value.First);
            return time.TotalSeconds < FloodMinTime;
        }

        /// <summary>
        ///     Makes sure the underlying buffer is big enough
        /// </summary>
        protected bool EnsureBuffer(int length)
        {
            if (m_bufferSegment.Length - m_writeOffset < length + m_remainingLength)
            {
                var newSegment = BufferManager.GetSegment(Math.Max(length + m_remainingLength, ClientManager.BufferSize));

                // the data before m_readOffset are deprecated, we don't need them anymore
                Array.Copy(m_bufferSegment.Buffer.Array,
                           m_bufferSegment.Offset + m_readOffset,
                           newSegment.Buffer.Array,
                           newSegment.Offset,
                           m_remainingLength);

                m_bufferSegment.DecrementUsage();
                m_bufferSegment = newSegment;
                m_writeOffset = m_remainingLength;
                m_readOffset = 0;

                return true;
            }

            return false;
        }

        /// <summary>
        ///   Disconnect the Client. Cannot reuse the socket.
        /// </summary>
        public void Disconnect()
        {
            if (m_onDisconnectCalled)
                return;

            m_onDisconnectCalled = true;
            m_disconnecting = true;

            try
            {
                OnDisconnect();
            }
            catch (Exception ex)
            {
                logger.Error("Exception occurs while disconnecting client {0} : {1}", ToString(), ex);
            }
            finally
            {
                if (!IsHeadless)
                    ClientManager.Instance.OnClientDisconnected(this);
                Dispose();
            }
        }

        /// <summary>
        ///   Disconnect the Client after a time
        /// </summary>
        /// <param name = "timeToWait"></param>
        public void DisconnectLater(int timeToWait = 0)
        {
            if (timeToWait == 0)
                ServerBase.InstanceAsBase.IOTaskPool.AddMessage(Disconnect);
            else
                ServerBase.InstanceAsBase.IOTaskPool.CallDelayed(timeToWait, Disconnect);
        }

        protected virtual void OnDisconnect()
        {
        }

        ~BaseClient()
        {
            Dispose(false);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!IsHeadless)
            {
                OwnedSocketLifetime.Close(ref m_socket);
                if (m_bufferSegment != null)
                {
                    m_bufferSegment.DecrementUsage();
                }
            }
        }

        public override string ToString()
        {
            return string.Concat("<", IP, ">");
        }
    }
}
