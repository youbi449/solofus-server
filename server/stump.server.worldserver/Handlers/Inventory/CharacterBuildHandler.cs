using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Characters.Builds;

namespace Stump.Server.WorldServer.Handlers.Inventory
{
    /// <summary>Builds de personnage (presets 2.73) : sauvegarde, application et suppression.</summary>
    public class CharacterBuildHandler : WorldHandlerContainer
    {
        [WorldHandler(IconNamedPresetSaveRequestMessage.Id)]
        public static void HandleIconNamedPresetSaveRequestMessage(WorldClient client, IconNamedPresetSaveRequestMessage message)
        {
            CharacterBuildManager.Instance.Save(client, message);
        }

        [WorldHandler(PresetUseRequestMessage.Id)]
        public static void HandlePresetUseRequestMessage(WorldClient client, PresetUseRequestMessage message)
        {
            CharacterBuildManager.Instance.Use(client, message.PresetId);
        }

        [WorldHandler(PresetDeleteRequestMessage.Id)]
        public static void HandlePresetDeleteRequestMessage(WorldClient client, PresetDeleteRequestMessage message)
        {
            CharacterBuildManager.Instance.Delete(client, message.PresetId);
        }
    }
}
