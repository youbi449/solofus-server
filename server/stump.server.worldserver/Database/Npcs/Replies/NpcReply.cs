using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Conditions;
using NLog;

namespace Stump.Server.WorldServer.Database.Npcs.Replies
{
    public abstract class NpcReply
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        protected NpcReply()
        {
            Record = new NpcReplyRecord();
        }

        protected NpcReply(NpcReplyRecord record)
        {
            Record = record;
        }

        public int Id
        {
            get { return Record.Id; }
            set { Record.Id = value; }
        }


        public int ReplyId
        {
            get { return Record.ReplyId; }
            set { Record.ReplyId = value; }
        }

        public int MessageId
        {
            get { return Record.MessageId; }
            set { Record.MessageId = value; }
        }

        public ConditionExpression CriteriaExpression
        {
            get { return Record.CriteriaExpression; }
            set { Record.CriteriaExpression = value; }
        }

        public NpcMessage Message
        {
            get { return Record.Message; }
            set { Record.Message = value; }
        }

        public NpcReplyRecord Record
        {
            get;
            private set;
        }

        public virtual bool CanShow(Npc npc, Character character) => true;

        public virtual bool CanExecute(Npc npc, Character character)
        {
            if (Record.CriteriaExpression == null)
            {
                logger.Debug($"[NpcReply] CanExecute: no criteria set (ReplyId={ReplyId}, MessageId={MessageId}, ReplyType={GetType().Name}, Character={character?.Name}, NpcTemplate={npc?.Template?.Id}) → PASS");
                return true;
            }

            try
            {
                var ok = Record.CriteriaExpression.Eval(character);
                logger.Debug($"[NpcReply] CanExecute: criteria evaluated (ReplyId={ReplyId}, MessageId={MessageId}, ReplyType={GetType().Name}, Character={character?.Name}, NpcTemplate={npc?.Template?.Id}) → {(ok ? "PASS" : "FAIL")}");
                return ok;
            }
            catch (System.Exception ex)
            {
                logger.Error(ex, $"[NpcReply] CanExecute: criteria evaluation error (ReplyId={ReplyId}, MessageId={MessageId}, ReplyType={GetType().Name}, Character={character?.Name}, NpcTemplate={npc?.Template?.Id}). Blocking execution.");
                return false;
            }
        }

        public virtual bool Execute(Npc npc, Character character)
        {
            if (CanExecute(npc, character))
                return true;

            logger.Warn($"[NpcReply] Execute blocked: CanExecute returned false (ReplyId={ReplyId}, MessageId={MessageId}, ReplyType={GetType().Name}, Character={character?.Name}, NpcTemplate={npc?.Template?.Id}). Sending error 34.");
            character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 34);
            return false;
        }
    }
}