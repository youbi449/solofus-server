using System;
using System.Collections.Generic;
using Stump.Core.Extensions;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.BaseServer.Network;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Game;
using Stump.Server.WorldServer.Game.Actors.Interfaces;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Social;
using MongoDB.Bson;
using Stump.Server.BaseServer.Logging;
using System.Globalization;
using System.Linq;
using Stump.Server.WorldServer.Services;

namespace Stump.Server.WorldServer.Handlers.Chat
{
    public partial class ChatHandler : WorldHandlerContainer
    {
        [WorldHandler(ChatClientPrivateMessage.Id)]
        public static void HandleChatClientPrivateMessage(WorldClient client, ChatClientPrivateMessage message)
        {
            if (string.IsNullOrEmpty(message.Content))
                return;

            var sender = client.Character;
            var receiver = World.Instance.GetCharacter(message.ReceiverName);

            if (TryHandleAdventurerPrivateMessage(sender, receiver, message.Content))
                return;

            if (receiver == null)
            {
                SendChatErrorMessage(client, ChatErrorEnum.CHAT_ERROR_RECEIVER_NOT_FOUND);
                return;
            }

            if (sender.IsMuted())
            {
                //Le principe de prcaution vous a rendu muet pour %1 seconde(s).
                client.Character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 123, (int)client.Character.GetMuteRemainingTime().TotalSeconds);
                return;
            }

            if (receiver.IsMuted())
            {
                //Message automatique : Le joueur <b>%1</b> a �t� rendu muet pour ne pas avoir respect� les r�gles. <b>%1</b> ne pourra pas vous r�pondre avant <b>%2</b> minutes.
                sender.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 168, receiver.Name, (int)receiver.GetMuteRemainingTime().TotalMinutes);
                return;
            }

            if (sender == receiver)
            {
                //Le joueur %1 �tait absent et n'a donc pas re�u votre message.
                SendChatErrorMessage(client, ChatErrorEnum.CHAT_ERROR_INTERIOR_MONOLOGUE);
                return;
            }

            var badword = ChatManager.Instance.CanSendMessage(message.Content);
            if (badword != string.Empty)
            {
                client.Character.SendServerMessage($"Message non envoy�. Le terme <b>{badword}</b> est interdit sur le serveur !");
                return;
            }

            if (receiver.FriendsBook.IsIgnored(sender.Account.Id))
            {
                //Le joueur %1 �tait absent et n'a donc pas re�u votre message.
                sender.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 14, receiver.Name);
                return;
            }

            if (!receiver.IsAvailable(sender, true))
            {
                //Le joueur %1 �tait absent et n'a donc pas re�u votre message.
                sender.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 14, receiver.Name);
                return;
            }

            if (sender.Status.StatusId != (sbyte)PlayerStatusEnum.PLAYER_STATUS_AVAILABLE
                && sender.Status.StatusId != (sbyte)PlayerStatusEnum.PLAYER_STATUS_PRIVATE || !sender.FriendsBook.IsFriend(receiver.Account.Id))
                sender.SetStatus(PlayerStatusEnum.PLAYER_STATUS_AVAILABLE);

            var document = new BsonDocument
                    {
                        { "SenderId", sender.Id },
                        { "SenderName", sender.Name },
                        { "SenderAccountId", sender.Account.Id },
                        { "ReceiverId", receiver.Id },
                        { "ReceiverName", receiver.Name },
                        { "ReceiverAccountId", receiver.Account.Id },
                        { "Message", message.Content },
                        { "Channel", (int)ChatActivableChannelsEnum.PSEUDO_CHANNEL_PRIVATE },
                        { "Date", DateTime.Now.ToString(CultureInfo.InvariantCulture) }
                    };

            //MongoLogger.Instance.Insert("Chats", document);

            //Send to receiver only if the receiver is handled by a different client (avoid double message when adventurer shares client)
            if (receiver.Client != client)
                SendChatServerMessage(receiver.Client, sender, ChatActivableChannelsEnum.PSEUDO_CHANNEL_PRIVATE, message.Content);
            //Send a copy to sender
            SendChatServerCopyMessage(client, sender, receiver, ChatActivableChannelsEnum.PSEUDO_CHANNEL_PRIVATE, message.Content);

            if (receiver.Status.StatusId == (sbyte)PlayerStatusEnum.PLAYER_STATUS_AFK && receiver.Status is PlayerStatusExtended)
                SendChatServerMessage(sender.Client, receiver, ChatActivableChannelsEnum.PSEUDO_CHANNEL_PRIVATE, $"R�ponse automatique:{((PlayerStatusExtended)receiver.Status).Message}");
        }
    
        [WorldHandler(ChatClientPrivateWithObjectMessage.Id)]
        public static void HandleChatClientPrivateWithObjectMessage(WorldClient client, ChatClientPrivateWithObjectMessage message)
        {
            if (string.IsNullOrEmpty(message.Content))
                return;

            var sender = client.Character;
            var receiver = World.Instance.GetCharacter(message.ReceiverName);

            if (TryHandleAdventurerPrivateMessage(sender, receiver, message.Content))
                return;

            if (receiver == null)
            {
                SendChatErrorMessage(client, ChatErrorEnum.CHAT_ERROR_RECEIVER_NOT_FOUND);
                return;
            }

            if (sender.IsMuted())
            {
                //Le principe de prcaution vous a rendu muet pour %1 seconde(s).
                sender.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 123, (int)sender.GetMuteRemainingTime().TotalSeconds);
                return;
            }

            if (receiver.IsMuted())
            {
                //Message automatique : Le joueur <b>%1</b> at rendu muet pour ne pas avoir respect les rgles. <b>%1</b> ne pourra pas vous rpondre avant <b>%2</b> minutes.
                sender.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 168, receiver.Name, receiver.Name, (int)receiver.GetMuteRemainingTime().TotalMinutes);
                return;
            }

            if (sender == receiver)
            {
                SendChatErrorMessage(client, ChatErrorEnum.CHAT_ERROR_INTERIOR_MONOLOGUE);
                return;
            }

            var badword = ChatManager.Instance.CanSendMessage(message.Content);
            if (badword != string.Empty)
            {
                client.Character.SendServerMessage($"Message non envoy�. Le terme <b>{badword}</b> est interdit sur le serveur !");
                return;
            }

            if (receiver.FriendsBook.IsIgnored(sender.Account.Id))
            {
                //Le joueur %1 �tait absent et n'a donc pas re�u votre message.
                sender.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 14, receiver.Name);
                return;
            }

            if (!receiver.IsAvailable(sender, true))
            {
                //Le joueur %1 �tait absent et n'a donc pas re�u votre message.
                sender.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 14, receiver.Name);
                return;
            }

            if (sender.Status.StatusId != (sbyte)PlayerStatusEnum.PLAYER_STATUS_AVAILABLE
                && sender.Status.StatusId != (sbyte)PlayerStatusEnum.PLAYER_STATUS_PRIVATE || !sender.FriendsBook.IsFriend(receiver.Account.Id))
                sender.SetStatus(PlayerStatusEnum.PLAYER_STATUS_AVAILABLE);

            var document = new BsonDocument
                    {
                        { "SenderId", sender.Id },
                        { "SenderName", sender.Name },
                        { "SenderAccountId", sender.Account.Id },
                        { "ReceiverId", receiver.Id },
                        { "ReceiverName", receiver.Name },
                        { "ReceiverAccountId", receiver.Account.Id },
                        { "Message", message.Content },
                        { "Channel", (int)ChatActivableChannelsEnum.PSEUDO_CHANNEL_PRIVATE },
                        { "Date", DateTime.Now.ToString(CultureInfo.InvariantCulture) }
                    };

            //MongoLogger.Instance.Insert("Chats", document);

            //Send to receiver only if the receiver is handled by a different client (avoid double message when adventurer shares client)
            if (receiver.Client != client)
                SendChatServerWithObjectMessage(receiver.Client, sender, ChatActivableChannelsEnum.PSEUDO_CHANNEL_PRIVATE, message.Content, "", message.Objects);
            //Send a copy to sender
            SendChatServerCopyWithObjectMessage(client, sender, receiver, ChatActivableChannelsEnum.PSEUDO_CHANNEL_PRIVATE, message.Content, message.Objects);
            
            if (receiver.Status.StatusId == (sbyte)PlayerStatusEnum.PLAYER_STATUS_AFK && receiver.Status is PlayerStatusExtended)
                SendChatServerMessage(sender.Client, receiver, ChatActivableChannelsEnum.PSEUDO_CHANNEL_PRIVATE, $"R�ponse automatique:{((PlayerStatusExtended)receiver.Status).Message}");
        }

        [WorldHandler(ChatClientMultiMessage.Id)]
        public static void HandleChatClientMultiMessage(WorldClient client, ChatClientMultiMessage message)
        {
            ChatManager.Instance.HandleChat(client, (ChatActivableChannelsEnum)message.Channel, message.Content);
        }

        [WorldHandler(ChatClientMultiWithObjectMessage.Id)]
        public static void HandleChatClientMultiWithObjectMessage(WorldClient client, ChatClientMultiWithObjectMessage message)
        {
            ChatManager.Instance.HandleChat(client, (ChatActivableChannelsEnum)message.Channel, message.Content, message.Objects);
        }

        public static  void SendChatServerWithObjectMessage(IPacketReceiver client, INamedActor sender, ChatActivableChannelsEnum channel, string content, string fingerprint, IEnumerable<ObjectItem> objectItems)
        {
            content = TextEncodingRepair.NormalizeVisibleText(content);
            client.Send(new ChatServerWithObjectMessage((sbyte)channel, content, DateTime.Now.GetUnixTimeStamp(), fingerprint, sender.Id, sender.Name, "", 0, objectItems.ToArray()));
        }

        private static bool TryHandleAdventurerPrivateMessage(Character sender, Character receiver, string content)
        {
            var adventurer = receiver as BotCharacter;
            if (sender == null || adventurer == null)
                return false;

            var keyword = (content ?? string.Empty).Trim().ToLowerInvariant();
            IEnumerable<string> lines;

            switch (keyword)
            {
                case "stuff":
                case "equipement":
                case "equipment":
                case "details":
                    lines = BuildAdventurerStuffLines(adventurer);
                    break;
                case "stats":
                case "stat":
                    lines = BuildAdventurerStatsLines(adventurer);
                    break;
                default:
                    lines = BuildAdventurerHelpLines(adventurer);
                    break;
            }

            foreach (var line in lines)
                SendChatServerMessage(sender.Client, adventurer, ChatActivableChannelsEnum.PSEUDO_CHANNEL_PRIVATE, line);

            return true;
        }

        private static IEnumerable<string> BuildAdventurerHelpLines(BotCharacter adventurer)
        {
            return new[]
            {
                string.Format("{0}: Envoie moi \"stuff\" pour que je te communique le detail de mon stuff.", adventurer.Name),
                "Envoie moi \"stats\" pour que je te resume mes stats."
            };
        }

        private static IEnumerable<string> BuildAdventurerStatsLines(BotCharacter adventurer)
        {
            var stats = adventurer.Stats;
            var element = adventurer.ForcedElement.HasValue ? adventurer.ForcedElement.Value.ToString() : "auto";

            return new[]
            {
                string.Format("{0} - niveau {1} - classe {2} - element {3}", adventurer.Name, adventurer.Level, adventurer.BreedId, element),
                string.Format("Vitalite: {0}/{1} | PA: {2} | PM: {3} | PO: {4}", stats.Health.Total, stats.Health.TotalMax, stats.AP.Total, stats.MP.Total, GetStatTotal(stats, PlayerFields.Range)),
                string.Format("PV detail: base {0} | stuff {1} | donne {2} | contexte {3} | vita {4} | degats permanents {5} | total max {6}",
                    stats.Health.Base, stats.Health.Equiped, stats.Health.Given, stats.Health.Context, stats.Vitality.Total, stats.Health.PermanentDamages, stats.Health.TotalMax),
                string.Format("Vita detail: base {0} | permanent {1} | stuff {2} | donne {3} | contexte {4} | total {5}",
                    stats.Vitality.Base, stats.Vitality.Additional, stats.Vitality.Equiped, stats.Vitality.Given, stats.Vitality.Context, stats.Vitality.Total),
                string.Format("Stats: Terre {0} | Feu {1} | Eau {2} | Air {3} | Sagesse {4}", stats.Strength.Total, stats.Intelligence.Total, stats.Chance.Total, stats.Agility.Total, stats.Wisdom.Total),
                string.Format("Dommages: neutre {0} | terre {1} | feu {2} | eau {3} | air {4} | fixes {5} | puissance {6}",
                    GetStatTotal(stats, PlayerFields.NeutralDamageBonus),
                    GetStatTotal(stats, PlayerFields.EarthDamageBonus),
                    GetStatTotal(stats, PlayerFields.FireDamageBonus),
                    GetStatTotal(stats, PlayerFields.WaterDamageBonus),
                    GetStatTotal(stats, PlayerFields.AirDamageBonus),
                    GetStatTotal(stats, PlayerFields.DamageBonus),
                    GetStatTotal(stats, PlayerFields.DamageBonusPercent)),
                string.Format("Resistances: neutre {0}% | terre {1}% | feu {2}% | eau {3}% | air {4}%",
                    GetStatTotal(stats, PlayerFields.NeutralResistPercent),
                    GetStatTotal(stats, PlayerFields.EarthResistPercent),
                    GetStatTotal(stats, PlayerFields.FireResistPercent),
                    GetStatTotal(stats, PlayerFields.WaterResistPercent),
                    GetStatTotal(stats, PlayerFields.AirResistPercent))
            };
        }

        private static IEnumerable<string> BuildAdventurerStuffLines(BotCharacter adventurer)
        {
            var lines = new List<string>
            {
                string.Format("{0} - stuff equipe:", adventurer.Name)
            };

            var equippedItems = adventurer.Inventory != null
                ? adventurer.Inventory.GetEquipedItems()
                    .OrderBy(item => GetEquipmentSlotOrder(item.Position))
                    .ThenBy(item => item.Template != null ? item.Template.Level : 0)
                    .ToArray()
                : new Stump.Server.WorldServer.Game.Items.Player.BasePlayerItem[0];

            if (!equippedItems.Any())
            {
                lines.Add("Aucun equipement.");
                return lines;
            }

            foreach (var item in equippedItems)
            {
                var itemName = item.Template != null && !string.IsNullOrEmpty(item.Template.Name)
                    ? item.Template.Name
                    : string.Format("Item {0}", item.Template != null ? item.Template.Id.ToString() : "inconnu");
                var itemLevel = item.Template != null ? item.Template.Level : 0;
                lines.Add(string.Format("{0}: {1} (niv. {2})", GetEquipmentSlotName(item.Position), itemName, itemLevel));
            }

            var stats = adventurer.Stats;
            var bonuses = new List<string>();
            AddEquippedBonus(bonuses, "PA", stats.AP.Equiped);
            AddEquippedBonus(bonuses, "PM", stats.MP.Equiped);
            AddEquippedBonus(bonuses, "PO", GetStatEquipped(stats, PlayerFields.Range));
            AddEquippedBonus(bonuses, "Vita", stats.Health.Equiped);
            AddEquippedBonus(bonuses, "Terre", stats.Strength.Equiped);
            AddEquippedBonus(bonuses, "Feu", stats.Intelligence.Equiped);
            AddEquippedBonus(bonuses, "Eau", stats.Chance.Equiped);
            AddEquippedBonus(bonuses, "Air", stats.Agility.Equiped);
            AddEquippedBonus(bonuses, "Sagesse", stats.Wisdom.Equiped);
            AddEquippedBonus(bonuses, "Dommages", GetStatEquipped(stats, PlayerFields.DamageBonus));
            AddEquippedBonus(bonuses, "Puissance", GetStatEquipped(stats, PlayerFields.DamageBonusPercent));

            lines.Add(bonuses.Any()
                ? "Bonus stuff: " + string.Join(", ", bonuses)
                : "Bonus stuff: aucun bonus lisible.");

            return lines;
        }

        private static void AddEquippedBonus(ICollection<string> bonuses, string label, int value)
        {
            if (value != 0)
                bonuses.Add(string.Format("{0} {1}{2}", label, value > 0 ? "+" : string.Empty, value));
        }

        private static int GetStatTotal(Stump.Server.WorldServer.Game.Actors.Stats.StatsFields stats, PlayerFields field)
        {
            var stat = stats[field];
            return stat != null ? stat.Total : 0;
        }

        private static int GetStatEquipped(Stump.Server.WorldServer.Game.Actors.Stats.StatsFields stats, PlayerFields field)
        {
            var stat = stats[field];
            return stat != null ? stat.Equiped : 0;
        }

        private static int GetEquipmentSlotOrder(CharacterInventoryPositionEnum position)
        {
            switch (position)
            {
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_WEAPON:
                    return 0;
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_HAT:
                    return 1;
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_CAPE:
                    return 2;
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_AMULET:
                    return 3;
                case CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_LEFT:
                    return 4;
                case CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_RIGHT:
                    return 5;
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_BELT:
                    return 6;
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_BOOTS:
                    return 7;
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_SHIELD:
                    return 8;
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_PETS:
                    return 9;
                default:
                    return 99;
            }
        }

        private static string GetEquipmentSlotName(CharacterInventoryPositionEnum position)
        {
            switch (position)
            {
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_WEAPON:
                    return "Arme";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_HAT:
                    return "Coiffe";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_CAPE:
                    return "Cape";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_AMULET:
                    return "Amulette";
                case CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_LEFT:
                    return "Anneau 1";
                case CharacterInventoryPositionEnum.INVENTORY_POSITION_RING_RIGHT:
                    return "Anneau 2";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_BELT:
                    return "Ceinture";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_BOOTS:
                    return "Bottes";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_SHIELD:
                    return "Bouclier";
                case CharacterInventoryPositionEnum.ACCESSORY_POSITION_PETS:
                    return "Familier";
                default:
                    return position.ToString();
            }
        }

        public static void SendChatServerMessage(IPacketReceiver client, string message)
        {
            SendChatServerMessage(client, ChatActivableChannelsEnum.PSEUDO_CHANNEL_INFO, message, DateTime.Now.GetUnixTimeStamp(), "", 0, "", 0);
        }

        public static void SendChatServerMessage(IPacketReceiver client, INamedActor sender, ChatActivableChannelsEnum channel, string message)
        {
            SendChatServerMessage(client, sender, channel, message, DateTime.Now.GetUnixTimeStamp(), "");
        }

        public static void SendChatServerMessage(IPacketReceiver client, INamedActor sender, ChatActivableChannelsEnum channel, string message,
                                                 int timestamp, string fingerprint)
        {
            message = TextEncodingRepair.NormalizeVisibleText(message);
            client.Send(new ChatServerMessage(
                            (sbyte)channel,
                            message,
                            timestamp,
                            fingerprint,
                            sender.Id,
                            sender.Name,
                            "",
                            0));
        }

        public static void SendChatServerMessage(IPacketReceiver client, Character sender, ChatActivableChannelsEnum channel, string message)
        {
            SendChatServerMessage(client, sender, channel, message, DateTime.Now.GetUnixTimeStamp(), "");
        }

        public static void SendChatServerMessage(IPacketReceiver client, Character sender, ChatActivableChannelsEnum channel, string message, int timestamp, string fingerprint)
        {
            if (string.IsNullOrEmpty(message))
                return;

            message = TextEncodingRepair.NormalizeVisibleText(message);

            if (sender.UserGroup.Role <= RoleEnum.Moderator)
                message = message.HtmlEntities();

            client.Send(new ChatServerMessage(
                (sbyte)channel,
                message,
                timestamp,
                fingerprint,
                sender.Id,
                sender.Name,
                "",
                sender.Account.Id));
        }

        public static void SendChatServerMessage(IPacketReceiver client, ChatActivableChannelsEnum channel, string message, int timestamp, string fingerprint,
            int senderId, string senderName, int accountId)
        {
            if (!string.IsNullOrEmpty(message))
            {
                message = TextEncodingRepair.NormalizeVisibleText(message);
                client.Send(new ChatServerMessage(
                                (sbyte)channel,
                                message,
                                timestamp,
                                fingerprint,
                                senderId,
                                senderName,
                                "",
                                accountId));
            }
        }

        //public static void SendChatAdminServerMessage(IPacketReceiver client, Character sender, ChatActivableChannelsEnum channel, string message)
        //{
        //    SendChatAdminServerMessage(client, sender, channel, message, DateTime.Now.GetUnixTimeStamp(), "");
        //}

        //public static void SendChatAdminServerMessage(IPacketReceiver client, Character sender, ChatActivableChannelsEnum channel, string message,
        //                                              int timestamp, string fingerprint)
        //{
        //    SendChatAdminServerMessage(client, channel,
        //                               message,
        //                               timestamp,
        //                               fingerprint,
        //                               sender.Id,
        //                               sender.Name,
        //                               sender.Account.Id);
        //}

        //public static void SendChatAdminServerMessage(IPacketReceiver client, ChatActivableChannelsEnum channel, string message, int timestamp,
        //    string fingerprint, int senderId, string senderName, int accountId)
        //{
        //    if (!string.IsNullOrEmpty(message))
        //    {
        //        client.Send(new ChatAdminServerMessage((sbyte)channel,
        //                                               message,
        //                                               timestamp,
        //                                               fingerprint,
        //                                               senderId,
        //                                               senderName,
        //                                               accountId));
        //    }
        //}
        
        public static void SendChatServerCopyMessage(IPacketReceiver client, Character sender, Character receiver, ChatActivableChannelsEnum channel, string message)
        {
            SendChatServerCopyMessage(client, sender, receiver, channel, message, DateTime.Now.GetUnixTimeStamp(), "");
        }

        public static void SendChatServerCopyMessage(IPacketReceiver client, Character sender, Character receiver, ChatActivableChannelsEnum channel, string message, int timestamp, string fingerprint)
        {
            message = TextEncodingRepair.NormalizeVisibleText(message);

            if (!sender.UserGroup.IsGameMaster)
                message = message.HtmlEntities();

            client.Send(new ChatServerCopyMessage(
                            (sbyte)channel,
                            message,
                            timestamp,
                            fingerprint,
                            (ulong)receiver.Id,
                            receiver.Name));
        }

        public static void SendChatServerCopyWithObjectMessage(IPacketReceiver client, Character sender, Character receiver, ChatActivableChannelsEnum channel,
                                                     string message, IEnumerable<ObjectItem> objectItems)
        {
            SendChatServerCopyWithObjectMessage(client, sender, receiver, channel, message, DateTime.Now.GetUnixTimeStamp(), "", objectItems);
        }

        public static void SendChatServerCopyWithObjectMessage(IPacketReceiver client, Character sender, Character receiver, ChatActivableChannelsEnum channel, string message,
                                                     int timestamp, string fingerprint, IEnumerable<ObjectItem> objectItems)
        {
            message = TextEncodingRepair.NormalizeVisibleText(message);

            if (!sender.UserGroup.IsGameMaster)
                message = message.HtmlEntities();

            client.Send(new ChatServerCopyWithObjectMessage(
                            (sbyte)channel,
                            message,
                            timestamp,
                            fingerprint,
                            (ulong)receiver.Id,
                            receiver.Name,
                            objectItems.ToArray()));
        }

        public static void SendChatErrorMessage(IPacketReceiver client, ChatErrorEnum error)
        {
            client.Send(new ChatErrorMessage((sbyte)error));
        }
    }
}
