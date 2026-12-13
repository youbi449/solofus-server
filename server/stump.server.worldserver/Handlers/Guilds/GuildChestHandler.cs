using Stump.DofusProtocol.Messages;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game.Guilds.Chest;

namespace Stump.Server.WorldServer.Handlers.Guilds
{
    /// <summary>Coffre de guilde 2.73 : choix d'onglet, deblocage par contributions, personnalisation et deplacement entre onglets.</summary>
    public class GuildChestHandler : WorldHandlerContainer
    {
        static GuildChest ChestOf(WorldClient client, out GuildChestDialog dialog)
        {
            dialog = client.Character.Dialog as GuildChestDialog;
            return dialog?.Chest ?? client.Character.Guild?.Chest;
        }

        [WorldHandler(GuildLogbookInformationRequestMessage.Id)]
        public static void HandleGuildLogbookInformationRequestMessage(WorldClient client, GuildLogbookInformationRequestMessage message)
        {
            var guild = client.Character.Guild;
            if (guild == null)
                return;

            // le journal du coffre n'est montre qu'aux rangs qui peuvent ouvrir le premier onglet
            client.Send(guild.Logbook.GetNetworkMessage(guild.Chest.CanOpen(client.Character, 1)));
        }

        [WorldHandler(GuildSelectChestTabRequestMessage.Id)]
        public static void HandleGuildSelectChestTabRequestMessage(WorldClient client, GuildSelectChestTabRequestMessage message)
        {
            var chest = ChestOf(client, out var dialog);
            if (dialog != null)
                chest.SelectTab(client.Character, message.TabNumber);
        }

        [WorldHandler(StartGuildChestContributionMessage.Id)]
        public static void HandleStartGuildChestContributionMessage(WorldClient client, StartGuildChestContributionMessage message)
        {
            var chest = ChestOf(client, out var dialog);
            if (dialog != null)
                chest.StartContribution(client.Character);
        }

        [WorldHandler(StopGuildChestContributionMessage.Id)]
        public static void HandleStopGuildChestContributionMessage(WorldClient client, StopGuildChestContributionMessage message)
        {
            var chest = ChestOf(client, out var dialog);
            if (dialog != null)
                chest.StopContribution(client.Character);
        }

        [WorldHandler(GuildGetChestTabContributionsRequestMessage.Id)]
        public static void HandleGuildGetChestTabContributionsRequestMessage(WorldClient client, GuildGetChestTabContributionsRequestMessage message)
        {
            var chest = ChestOf(client, out var dialog);
            if (dialog != null)
                chest.SendContributions(client.Character);
        }

        [WorldHandler(GuildUpdateChestTabRequestMessage.Id)]
        public static void HandleGuildUpdateChestTabRequestMessage(WorldClient client, GuildUpdateChestTabRequestMessage message)
        {
            var chest = ChestOf(client, out var dialog);
            if (dialog != null && message.Tab != null)
                chest.UpdateTab(client.Character, message.Tab);
        }

        [WorldHandler(ExchangeObjectMoveToTabMessage.Id)]
        public static void HandleExchangeObjectMoveToTabMessage(WorldClient client, ExchangeObjectMoveToTabMessage message)
        {
            var chest = ChestOf(client, out var dialog);
            if (dialog != null)
                chest.MoveToTab(client.Character, message.ObjectUID, message.Quantity, message.TabNumber);
        }

        [WorldHandler(StartListenGuildChestStructureMessage.Id)]
        public static void HandleStartListenGuildChestStructureMessage(WorldClient client, StartListenGuildChestStructureMessage message)
        {
            var guild = client.Character.Guild;
            if (guild != null)
                client.Send(new MultiTabStorageMessage(guild.Chest.GetNetworkTabs()));
        }

        [WorldHandler(StopListenGuildChestStructureMessage.Id)]
        public static void HandleStopListenGuildChestStructureMessage(WorldClient client, StopListenGuildChestStructureMessage message)
        {
        }
    }
}
