using System;
using System.Collections.Generic;
using System.Drawing;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "alignment" action type - sets character alignment
    /// ActionJson format: {"type":"alignment", "alignmentId":X, "itemId":Y, "qty":Z}
    /// itemId and qty are optional for old dialogs. The militiamen dialogs use them
    /// to require and remove the ten wooden weapons before joining.
    /// Feature: 001-npc-overlay-migration (Phase 8 - T055)
    /// </summary>
    public sealed class AlignmentReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "alignment", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[AlignmentReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                var alignmentIdToken = actionJson["alignmentId"];
                if (alignmentIdToken == null || !int.TryParse(alignmentIdToken.ToString(), out var alignmentId))
                {
                    Logger.Error("[AlignmentReplyParser] Invalid alignmentId for character {0}", character.Id);
                    dialog.Close();
                    return;
                }

                if (alignmentId != (int)AlignmentSideEnum.ALIGNMENT_ANGEL
                    && alignmentId != (int)AlignmentSideEnum.ALIGNMENT_EVIL)
                {
                    Logger.Error("[AlignmentReplyParser] AlignmentId {0} is not a joinable alignment for character {1}", alignmentId, character.Id);
                    character.SendServerMessage("Cet alignement ne peut pas être rejoint ici.", Color.Red);
                    dialog.Close();
                    return;
                }

                if (character.AlignmentSide != AlignmentSideEnum.ALIGNMENT_NEUTRAL)
                {
                    character.SendServerMessage("Vous avez déjà un alignement.", Color.Red);
                    dialog.Close();
                    return;
                }

                var itemIdToken = actionJson["itemId"];
                var quantityToken = actionJson["qty"];
                if (itemIdToken != null || quantityToken != null)
                {
                    if (itemIdToken == null || quantityToken == null
                        || !int.TryParse(itemIdToken.ToString(), out var itemId)
                        || !int.TryParse(quantityToken.ToString(), out var quantity)
                        || itemId <= 0 || quantity <= 0)
                    {
                        Logger.Error("[AlignmentReplyParser] Invalid payment for character {0}: {1}", character.Id, actionJson);
                        character.SendServerMessage("La demande de la milice est invalide.", Color.Red);
                        dialog.Close();
                        return;
                    }

                    if (!TryConsumeItems(character, itemId, quantity))
                    {
                        dialog.Close();
                        return;
                    }
                }

                var side = (AlignmentSideEnum)alignmentId;
                character.ChangeAlignementSide(side);
                character.AlignmentGrade = 1;
                dialog.Close();

                Logger.Info("[AlignmentReplyParser] Set alignment {0} for character {1}", side, character.Id);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "[AlignmentReplyParser] Exception");
                dialog.Close();
            }
        }

        private static bool TryConsumeItems(Character character, int itemId, int quantity)
        {
            var template = ItemManager.Instance.TryGetTemplate(itemId);
            if (template == null)
            {
                Logger.Error("[AlignmentReplyParser] Item template {0} was not found for character {1}", itemId, character.Id);
                character.SendServerMessage("L'objet demandé par la milice n'existe pas.", Color.Red);
                return false;
            }

            var items = new List<BasePlayerItem>(character.Inventory.GetItems(item =>
                item != null
                && item.Template != null
                && item.Template.Id == itemId
                && item.Position == CharacterInventoryPositionEnum.INVENTORY_POSITION_NOT_EQUIPED));

            var available = 0L;
            foreach (var item in items)
                available += item.Stack;

            if (available < quantity)
            {
                character.SendServerMessage(
                    string.Format("Vous devez posséder {0} {1} pour rejoindre cette milice.", quantity, template.Name),
                    Color.Red);
                return false;
            }

            var remaining = quantity;
            foreach (var item in items)
            {
                if (remaining <= 0)
                    break;

                var amount = item.Stack < (uint)remaining ? (int)item.Stack : remaining;
                var removed = character.Inventory.RemoveItem(item, amount);
                remaining -= removed;
            }

            if (remaining > 0)
            {
                Logger.Error("[AlignmentReplyParser] Could not consume {0} of item {1} for character {2}", remaining, itemId, character.Id);
                character.SendServerMessage("Impossible de remettre les objets à la milice.", Color.Red);
                return false;
            }

            return true;
        }
    }
}
