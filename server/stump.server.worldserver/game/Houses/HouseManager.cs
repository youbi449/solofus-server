using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Houses;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Interactives;
using Stump.Server.WorldServer.Game.Interactives.Skills;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Handlers.Interactives;

namespace Stump.Server.WorldServer.Game.Houses
{
    /// <summary>
    /// Maisons vues de l'extérieur : achat à la porte (compétence « Acheter »), mise en vente et retrait de la vente par le propriétaire
    /// (compétence « Vendre »). Pas d'intérieur ni de coffre : le dépôt n'a pas de cartes d'intérieur.
    /// </summary>
    public class HouseManager : Singleton<HouseManager>
    {
        static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public const long DefaultPriceBase = 1000000;
        public const int ModelCount = 20;

        readonly Dictionary<int, HouseRecord> m_houses = new Dictionary<int, HouseRecord>();
        readonly object m_lock = new object();

        /// <summary>La maison d'une porte, créée à la demande avec le prix par défaut de son modèle.</summary>
        public HouseRecord GetOrCreate(InteractiveObject door)
        {
            lock (m_lock)
            {
                if (m_houses.TryGetValue(door.ElementId, out var known))
                    return known;

                var db = WorldServer.Instance.DBAccessor.Database;
                var record = db.Fetch<HouseRecord>(HouseRelator.FetchBySpawn, door.ElementId).FirstOrDefault();
                if (record == null)
                {
                    int model = 1 + Math.Abs(door.ElementId) % ModelCount;
                    record = new HouseRecord
                    {
                        SpawnId = door.ElementId,
                        MapId = door.Map.Id,
                        DoorCellId = (short)door.Cell.Id,
                        ModelId = model,
                        OwnerName = string.Empty,
                        Price = DefaultPrice(model),
                    };
                    db.Insert(record);
                }

                m_houses[door.ElementId] = record;
                return record;
            }
        }

        public static long DefaultPrice(int modelId) => DefaultPriceBase * (1 + modelId % 5);

        public static bool IsForSale(HouseRecord house) => house.OwnerCharacterId == 0 || house.Price > 0;

        /// <summary>Les portes de maison d'une carte : un élément interactif portant une compétence d'achat ou de vente.</summary>
        public IEnumerable<InteractiveObject> GetDoors(Map map)
            => map.GetInteractiveObjects().Where(x => x.GetSkills().Any(s => s is SkillHouseBuy || s is SkillHouseSell));

        public HouseInformations[] GetMapHouses(Map map)
        {
            return GetDoors(map).Select(door =>
            {
                var house = GetOrCreate(door);
                return (HouseInformations)new HouseOnMapInformations((uint)house.Id, (ushort)house.ModelId, new[] { (int)house.DoorCellId },
                    new[] { GetInstance(house) });
            }).ToArray();
        }

        public HouseInstanceInformations GetInstance(HouseRecord house)
            => new HouseInstanceInformations(false, house.Locked, false, house.Id, house.OwnerName, IsForSale(house) ? house.Price : 0);

        public HouseRecord Get(int houseId)
        {
            lock (m_lock)
            {
                var known = m_houses.Values.FirstOrDefault(x => x.Id == houseId);
                if (known != null)
                    return known;
            }

            var record = WorldServer.Instance.DBAccessor.Database.SingleOrDefault<HouseRecord>("SELECT * FROM houses WHERE Id=@0", houseId);
            if (record != null)
                lock (m_lock)
                    m_houses[record.SpawnId] = record;
            return record;
        }

        void Save(HouseRecord house) => WorldServer.Instance.DBAccessor.Database.Update(house);

        /// <summary>HouseBuyRequest : le prix proposé doit être le prix demandé ; le vendeur (s'il y en a un) reçoit les kamas.</summary>
        public void Buy(Character buyer, HouseRecord house, ulong proposedPrice)
        {
            var price = (ulong)house.Price;
            bool ok = IsForSale(house) && house.OwnerCharacterId != buyer.Id && proposedPrice == price && buyer.Kamas >= price;
            if (!ok)
            {
                buyer.Client.Send(new HouseBuyResultMessage(false, false, (uint)house.Id, house.Id, price));
                return;
            }

            buyer.Inventory.SubKamas(price);
            var previous = house.OwnerCharacterId;
            if (previous != 0)
                Credit(previous, price);

            house.OwnerCharacterId = buyer.Id;
            house.OwnerName = buyer.Name;
            house.Price = 0;
            house.Locked = false;
            Save(house);

            buyer.Client.Send(new HouseBuyResultMessage(false, true, (uint)house.Id, house.Id, price));
            Refresh(house);
            logger.Info("[House] {0} achète la maison {1} (carte {2}) pour {3} kamas", buyer.Name, house.Id, house.MapId, price);
        }

        /// <summary>HouseSellRequest : le propriétaire fixe le prix demandé (ForSale) ou retire la vente.</summary>
        public void Sell(Character seller, HouseRecord house, ulong amount, bool forSale)
        {
            if (house.OwnerCharacterId != seller.Id)
                return;

            house.Price = forSale ? (long)amount : 0;
            Save(house);
            seller.Client.Send(new HouseSellingUpdateMessage((uint)house.Id, house.Id, false, forSale ? amount : 0, house.OwnerName));
            Refresh(house);
        }

        static void Credit(int characterId, ulong amount)
        {
            var online = World.Instance.GetCharacter(characterId);
            if (online != null)
            {
                online.Inventory.AddKamas(amount);
                return;
            }

            WorldServer.Instance.DBAccessor.Database.Execute("UPDATE characters SET Kamas = Kamas + @0 WHERE Id=@1", (long)amount, characterId);
        }

        /// <summary>La porte change d'offre (Acheter / Vendre) : on renvoie l'élément aux joueurs de la carte.</summary>
        void Refresh(HouseRecord house)
        {
            var map = World.Instance.GetMap(house.MapId);
            var door = map?.GetInteractiveObjects().FirstOrDefault(x => x.ElementId == house.SpawnId);
            if (door == null)
                return;

            foreach (var character in map.GetAllCharacters())
                InteractiveHandler.SendInteractiveElementUpdatedMessage(character.Client, character, door);
        }
    }
}
