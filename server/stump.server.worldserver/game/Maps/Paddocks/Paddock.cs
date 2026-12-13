using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Mounts;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Mounts;
using Stump.Server.WorldServer.Game.Guilds;

namespace Stump.Server.WorldServer.Game.Maps.Paddocks
{
    public class Paddock
    {
        private readonly List<Mount> m_mounts;

        public Paddock(WorldMapPaddockRecord record)
        {
            Record = record;

            if (record.Map == null)
                throw new Exception(string.Format("Paddock's map({0}) not found", record.MapId));

            m_mounts = Record.Mounts.Select(x => new Mount(x)).ToList();
        }

        private WorldMapPaddockRecord Record
        {
            get;
        }

        public int Id => Record.Id;

        public Guild Guild
        {
            get { return Record.Guild; }
            protected set
            {
                IsRecordDirty = true;
                Record.Guild = value;
            }
        }

        public Map Map
        {
            get { return Record.Map; }
            protected set
            {
                IsRecordDirty = true;
                Record.Map = value;
            }
        }

        public ReadOnlyCollection<Mount> PaddockedMounts => m_mounts.AsReadOnly();

        public uint MaxOutdoorMount
        {
            get { return Record.MaxOutdoorMount; }
            protected set
            {
                IsRecordDirty = true;
                Record.MaxOutdoorMount = value;
            }
        }

        public uint MaxItems
        {
            get { return Record.MaxItems; }
            protected set
            {
                IsRecordDirty = true;
                Record.MaxItems = value;
            }
        }

        public bool Abandonned
        {
            get { return Record.Abandonned; }
            protected set
            {
                IsRecordDirty = true;
                Record.Abandonned = value;
            }
        }

        public bool OnSale
        {
            get { return Record.OnSale; }
            protected set
            {
                IsRecordDirty = true;
                Record.OnSale = value;
            }
        }

        public bool Locked
        {
            get { return Record.Locked; }
            protected set
            {
                IsRecordDirty = true;
                Record.Locked = value;
            }
        }

        public int Price
        {
            get { return Record.Price; }
            protected set
            {
                IsRecordDirty = true;
                Record.Price = value;
            }
        }

        public bool IsRecordDirty
        {
            get;
            private set;
        }

        public bool IsPublicPaddock() => Guild == null;

        public void Save(ORM.Database database)
        {
            if (IsRecordDirty)
            {
                database.Update(Record);
                IsRecordDirty = false;

                foreach (var mount in PaddockedMounts.Where(x => x.IsDirty))
                    database.Save(mount);
            }
        }

        public const int DefaultPrice = 5000000;

        /// <summary>Enclos libre à l'achat : abandonné ou mis en vente par sa guilde.</summary>
        public bool IsForSale => OnSale || Abandonned;

        public bool CanBuy(Character character)
            => IsForSale && character.Guild != null && character.Guild.Id != Guild?.Id
               && character.GuildMember != null && character.GuildMember.HasRight(GuildRank.RightBuyPaddock);

        public bool CanSell(Character character)
            => Guild != null && character.Guild?.Id == Guild.Id && character.GuildMember != null
               && character.GuildMember.HasRight(GuildRank.RightSellPaddock);

        /// <summary>PaddockBuyRequest : la guilde de l'acheteur devient propriétaire, les kamas vont à la guilde vendeuse.</summary>
        public bool Buy(Character buyer, ulong proposedPrice)
        {
            var price = (ulong)Price;
            if (!CanBuy(buyer) || proposedPrice != price || buyer.Kamas < price)
                return false;

            buyer.Inventory.SubKamas(price);
            var seller = Guild?.Boss;
            if (seller != null && price > 0)
            {
                var online = World.Instance.GetCharacter(seller.Id);
                if (online != null)
                    online.Inventory.AddKamas(price);
                else
                    WorldServer.Instance.DBAccessor.Database.Execute("UPDATE characters SET Kamas = Kamas + @0 WHERE Id=@1", (long)price, seller.Id);
            }

            Guild = buyer.Guild;
            OnSale = false;
            Abandonned = false;
            Locked = false;
            Price = 0;
            Save(WorldServer.Instance.DBAccessor.Database);
            RefreshDoors();
            return true;
        }

        /// <summary>PaddockSellRequest : la guilde propriétaire fixe le prix demandé ou retire l'offre.</summary>
        public bool Sell(Character seller, ulong price, bool forSale)
        {
            if (!CanSell(seller))
                return false;

            OnSale = forSale;
            Price = forSale ? (int)price : 0;
            Save(WorldServer.Instance.DBAccessor.Database);
            RefreshDoors();
            return true;
        }

        /// <summary>Les portes changent d'offre (Acheter / Vendre / Modifier) : on renvoie les éléments aux joueurs de la carte.</summary>
        void RefreshDoors()
        {
            var doors = Map.GetInteractiveObjects().Where(x => x.GetSkills().Any(s => s is Interactives.Skills.SkillPaddockBuy
                || s is Interactives.Skills.SkillPaddockSell || s is Interactives.Skills.SkillPaddockModifySell)).ToList();
            foreach (var character in Map.GetAllCharacters())
                foreach (var door in doors)
                    Handlers.Interactives.InteractiveHandler.SendInteractiveElementUpdatedMessage(character.Client, character, door);
        }

        public bool IsPaddockOwner(Character character)
        {
            if (IsPublicPaddock())
                return true;

            return character.Guild?.Id == Guild.Id;
        }

        public void AddMountToStable(Mount mount)
        {
            if (mount.Paddock == null && !mount.IsInStable)
            {
                mount.Paddock = this;
                mount.IsInStable = true;
            }
        }

        public void RemoveMountFromStable(Mount mount)
        {
            if (mount.Paddock == this)
            {
                mount.Paddock = null;
                mount.IsInStable = false;
            }
        }

        public void AddMountToPaddock(Mount mount)
        {
            if (!mount.IsInStable)
            {
                IsRecordDirty = true;

                if (!IsPublicPaddock())
                {
                    m_mounts.Add(mount);
                    Record.Mounts.Add(mount.Record);
                }
                else
                    mount.Owner.AddPublicPaddockedMount(mount);

                mount.Paddock = this;
            }
        }

        public void RemoveMountFromPaddock(Mount mount)
        {
            if (mount.Paddock == this && !mount.IsInStable)
            {
                IsRecordDirty = true;

                if (!IsPublicPaddock())
                {
                    m_mounts.Remove(mount);
                    Record.Mounts.Remove(mount.Record);
                }
                else
                    mount.Owner.RemovePublicPaddockedMount(mount);

                mount.Paddock = null;
            }
        }

        public Mount GetPaddockedMount(Character character, int mountId)
        {
            return IsPublicPaddock() ? character.GetPublicPaddockedMount(mountId) : PaddockedMounts.FirstOrDefault(x => x.Id == mountId);
        }

        #region Network

        public PaddockPropertiesMessage GetPaddockPropertiesMessage()
        {
            var properties = new PaddockInstancesInformations((ushort)MaxOutdoorMount, (ushort)MaxItems, this.IsPublicPaddock() ? new PaddockBuyableInformations[0] : new[] { new PaddockBuyableInformations((ulong)Price, Locked) });
            return new PaddockPropertiesMessage(properties);
        }

        #endregion
    }
}