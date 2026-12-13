using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Commands;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Actors.RolePlay.TaxCollectors;

namespace Stump.Server.WorldServer.Commands.Commands
{
    class TaxCollectorCommand : SubCommandContainer
    {
        public TaxCollectorCommand()
        {
            Aliases = new[] { "taxcollector" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Tax collector tools";
        }
    }

    public class TaxCollectorHireCommand : SubCommand
    {
        public TaxCollectorHireCommand()
        {
            Aliases = new[] { "hire" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Hires a tax collector for the guild of a connected character on its current map (ignores map capabilities and guild rights)";
            ParentCommandType = typeof(TaxCollectorCommand);

            AddParameter<string>("character", "c", "Connected character name");
        }

        public override void Execute(TriggerBase trigger)
        {
            var character = World.Instance.GetCharacter(trigger.Get<string>("character"));
            if (character == null || character.Guild == null)
            {
                trigger.ReplyError("Character not connected or without guild");
                return;
            }

            trigger.Reply(TaxCollectorManager.Instance.AddTaxCollectorSpawn(character, true)
                ? "Tax collector hired on map " + character.Map.Id
                : "Tax collector refused (see the character's error message)");
        }
    }

    public class TaxCollectorRemoveCommand : SubCommand
    {
        public TaxCollectorRemoveCommand()
        {
            Aliases = new[] { "remove" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Removes the tax collectors of the guild of a connected character";
            ParentCommandType = typeof(TaxCollectorCommand);

            AddParameter<string>("character", "c", "Connected character name");
        }

        public override void Execute(TriggerBase trigger)
        {
            var character = World.Instance.GetCharacter(trigger.Get<string>("character"));
            if (character == null || character.Guild == null)
            {
                trigger.ReplyError("Character not connected or without guild");
                return;
            }

            var count = character.Guild.TaxCollectors.Count;
            foreach (var taxCollector in character.Guild.TaxCollectors.ToArray())
            {
                taxCollector.Map.Leave(taxCollector);
                character.Guild.RemoveTaxCollector(taxCollector);
            }

            trigger.Reply(count + " tax collector(s) removed, map still holds one: " + (character.Map.TaxCollector != null) + ", guild left: " + character.Guild.TaxCollectors.Count);
        }
    }

    public class TaxCollectorGiveCommand : SubCommand
    {
        public TaxCollectorGiveCommand()
        {
            Aliases = new[] { "give" };
            RequiredRole = RoleEnum.GameMaster;
            Description = "Puts items (and kamas) in the bag of the guild tax collector standing on the map of a connected character";
            ParentCommandType = typeof(TaxCollectorCommand);

            AddParameter<string>("character", "c", "Connected character name");
            AddParameter<int>("item", "i", "Item template id");
            AddParameter<int>("amount", "a", "Quantity", 1, isOptional: true);
            AddParameter<long>("kamas", "k", "Kamas added to the collector", 0L, isOptional: true);
        }

        public override void Execute(TriggerBase trigger)
        {
            var character = World.Instance.GetCharacter(trigger.Get<string>("character"));
            var taxCollector = character?.Guild?.TaxCollectors.FirstOrDefault(x => x.Map == character.Map);
            if (taxCollector == null)
            {
                trigger.ReplyError("No tax collector of the guild on that map");
                return;
            }

            taxCollector.Bag.AddItem(Game.Items.ItemManager.Instance.CreateTaxCollectorItem(taxCollector, trigger.Get<int>("item"), trigger.Get<int>("amount")));
            taxCollector.GatheredKamas += trigger.Get<long>("kamas");
            trigger.Reply("Bag now holds " + taxCollector.Bag.Count + " stack(s) and " + taxCollector.GatheredKamas + " kamas");
        }
    }
}
