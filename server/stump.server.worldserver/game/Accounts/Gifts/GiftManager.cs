using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Accounts;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Database.Items;
using Stump.Server.WorldServer.Game.Items;

namespace Stump.Server.WorldServer.Game.Accounts.Gifts
{
    /// <summary>Cadeaux de compte : liste à la sélection du personnage, ajout en jeu, récupération sur le personnage choisi.</summary>
    public class GiftManager : Singleton<GiftManager>
    {
        public const int MaxItemsPerGift = 20;

        public struct GiftItem
        {
            public int TemplateId;
            public uint Amount;
            public bool MaxEffects;
        }

        public static IEnumerable<GiftItem> ParseItems(string items)
        {
            foreach (var part in (items ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = part.Trim().Split(':');
                if (fields.Length < 2 || !int.TryParse(fields[0], out var gid) || !uint.TryParse(fields[1], out var amount) || amount == 0)
                    continue;

                yield return new GiftItem { TemplateId = gid, Amount = amount, MaxEffects = fields.Length > 2 && fields[2] == "max" };
            }
        }

        /// <summary>Vérifie la liste d'objets d'une commande ; renvoie le texte normalisé ou null si un objet est inconnu.</summary>
        public string NormalizeItems(string items, out string error)
        {
            error = null;
            var parsed = ParseItems(items).ToList();

            if (parsed.Count == 0 || parsed.Count > MaxItemsPerGift)
            {
                error = "Items attendus : gid:quantité[,gid:quantité...] (1 à " + MaxItemsPerGift + " objets)";
                return null;
            }

            foreach (var item in parsed)
            {
                if (ItemManager.Instance.TryGetTemplate(item.TemplateId) == null)
                {
                    error = "Objet inconnu : " + item.TemplateId;
                    return null;
                }
            }

            return string.Join(",", parsed.Select(x => x.TemplateId + ":" + x.Amount + (x.MaxEffects ? ":max" : "")));
        }

        public List<AccountGiftRecord> GetPending(int accountId)
            => WorldServer.Instance.DBAccessor.Database.Fetch<AccountGiftRecord>(AccountGiftRelator.FetchPending, accountId);

        public static GameActionItem ToNetwork(AccountGiftRecord gift) => new GameActionItem(gift.Id, gift.Title ?? "", gift.Text ?? "", "", "",
            ParseItems(gift.Items).Select(x =>
            {
                var template = ItemManager.Instance.TryGetTemplate(x.TemplateId);
                return template == null ? null : new ObjectItemInformationWithQuantity((uint)template.Id, template.Effects.Select(e => e.GetObjectEffect()).ToArray(), x.Amount);
            }).Where(x => x != null).ToArray());

        public void SendList(WorldClient client)
        {
            if (client.Account == null)
                return;

            var gifts = GetPending(client.Account.Id);
            if (gifts.Count > 0)
                client.Send(new GameActionItemListMessage(gifts.Select(ToNetwork).ToArray()));
        }

        /// <summary>Crée un cadeau et prévient le compte s'il est connecté.</summary>
        public AccountGiftRecord Add(int accountId, string title, string text, string normalizedItems)
        {
            var gift = new AccountGiftRecord
            {
                AccountId = accountId,
                Title = title,
                Text = text,
                Items = normalizedItems,
                CreationDate = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            };

            WorldServer.Instance.DBAccessor.Database.Insert(gift);

            var online = World.Instance.GetCharacters(x => x.Account != null && x.Account.Id == accountId).FirstOrDefault();
            online?.Client.Send(new GameActionItemAddMessage(ToNetwork(gift)));
            return gift;
        }

        /// <summary>Donne le cadeau au personnage (connecté : sac direct ; hors ligne : lignes d'inventaire) et le marque récupéré.</summary>
        void Give(WorldClient client, AccountGiftRecord gift, CharacterRecord target)
        {
            var online = client.Character != null && client.Character.Id == target.Id ? client.Character : null;

            foreach (var item in ParseItems(gift.Items))
            {
                var template = ItemManager.Instance.TryGetTemplate(item.TemplateId);
                if (template == null)
                    continue;

                if (online != null)
                {
                    online.Inventory.AddItem(template, (int)item.Amount);
                    continue;
                }

                WorldServer.Instance.DBAccessor.Database.Insert(new PlayerItemRecord
                {
                    Id = PlayerItemRecord.PopNextId(),
                    OwnerId = target.Id,
                    Template = template,
                    Stack = item.Amount,
                    Position = CharacterInventoryPositionEnum.INVENTORY_POSITION_NOT_EQUIPED,
                    Effects = ItemManager.Instance.GenerateItemEffects(template, item.MaxEffects),
                });
            }

            gift.ConsumedDate = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            gift.ConsumedCharacterId = target.Id;
            WorldServer.Instance.DBAccessor.Database.Update(gift);
        }

        public void Consume(WorldClient client, int giftId, int characterId)
        {
            var target = client.Characters.FirstOrDefault(x => x.Id == characterId && !x.IsDeleted);
            var gift = client.Account == null ? null : GetPending(client.Account.Id).FirstOrDefault(x => x.Id == giftId);

            if (target == null || gift == null)
            {
                client.Send(new GameActionItemConsumedMessage(false, giftId, false));
                return;
            }

            Give(client, gift, target);
            client.Send(new GameActionItemConsumedMessage(true, giftId, false));
        }

        public void ConsumeAll(WorldClient client, int characterId)
        {
            if (client.Account == null)
                return;

            foreach (var gift in GetPending(client.Account.Id))
                Consume(client, gift.Id, characterId);
        }
    }
}
