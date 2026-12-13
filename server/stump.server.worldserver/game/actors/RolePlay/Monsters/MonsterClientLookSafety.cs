using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Game.Actors.Look;

namespace Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters
{
    public static class MonsterClientLookSafety
    {
        private const int UnsafeMonsterId = 971;
        private const short UnsafeBonesId = 3245;
        private const string FallbackLookAsString = "{3238|||105}";

        private static readonly ActorLook FallbackLook = ActorLook.Parse(FallbackLookAsString);

        public static bool RequiresFallback(MonsterTemplate template)
        {
            return template != null &&
                   template.Id == UnsafeMonsterId &&
                   template.EntityLook != null &&
                   template.EntityLook.BonesID == UnsafeBonesId;
        }

        public static ActorLook GetSafeLook(MonsterTemplate template)
        {
            if (RequiresFallback(template))
                return FallbackLook;

            return template?.EntityLook;
        }

        public static string GetSafeLookAsString(MonsterTemplate template)
        {
            if (RequiresFallback(template))
                return FallbackLookAsString;

            return template?.LookAsString ?? string.Empty;
        }
    }
}
