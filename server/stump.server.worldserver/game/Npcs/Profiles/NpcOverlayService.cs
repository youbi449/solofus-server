namespace Stump.Server.WorldServer.Game.Npcs.Profiles
{
    public static class NpcOverlayService
    {
        private static readonly NpcDialogOverlayComposer ComposerInstance =
            new NpcDialogOverlayComposer(NpcProfileCache.Instance);

        public static NpcDialogOverlayComposer Composer => ComposerInstance;
    }
}
