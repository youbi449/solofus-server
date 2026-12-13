namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    public sealed class NpcDialogReply
    {
        public NpcDialogReply(int id, int runtimeId, byte order, int replyLangId, DialogReplyAction action)
        {
            Id = id;
            RuntimeId = runtimeId;
            Order = order;
            ReplyLangId = replyLangId;
            Action = action;
        }

        public int Id { get; }

        public int RuntimeId { get; }

        public byte Order { get; }

        public int ReplyLangId { get; }

        public DialogReplyAction Action { get; }
    }
}
