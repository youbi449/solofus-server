using System;
using System.Collections.Generic;
using System.ComponentModel;
using NLog;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Database.Items.Shops;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player.Custom;

namespace Stump.Server.WorldServer.Database.Npcs.Actions
{
    [Discriminator(Discriminator, typeof(NpcActionDatabase), typeof(NpcActionRecord))]
    public class NpcBuySellAction : NpcActionDatabase
    {
        public const string Discriminator = "Shop";
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        private ItemTemplate m_token;

        public NpcBuySellAction(NpcActionRecord record)
            : base(record)
        {
        }

        /// <summary>
        /// Read-only
        /// </summary>
        public List<NpcItem> Items
        {
            get {
                var m_items = ItemManager.Instance.GetNpcShopItems(Record.Id);
                foreach (var item in m_items)
                {
                    var pet = PetManager.Instance.GetPetTemplate(item.Item.Id);
                    if (pet != null)
                        item.Item.Effects = pet.PossibleEffects;
                }
                return m_items;
            }
        }

        /// <summary>
        /// Parameter 0
        /// </summary>
        public int TokenId
        {
            get { return Record.GetParameter<int>(0, true); }
            set { Record.SetParameter(0, value); }
        }

        public ItemTemplate Token
        {
            get { return TokenId > 0 ? m_token ?? (m_token = ItemManager.Instance.TryGetTemplate(TokenId)) : null; }
            set
            {
                m_token = value;
                TokenId = value == null ? 0 : m_token.Id;
            }
        }

        /// <summary>
        /// Parameter 1
        /// </summary>
        [DefaultValue(1)]
        public bool CanSell
        {
            get { return Record.GetParameter<int>(1, true) == 1; }
            set { Record.SetParameter(1, value); }
        }

        /// <summary>
        /// Parameter 2
        /// </summary>
        public bool MaxStats
        {
            get { return Record.GetParameter<int>(2, true) == 1; }
            set { Record.SetParameter(2, value); }
        }

        public override NpcActionTypeEnum[] ActionType
        {
            get { return new[] { NpcActionTypeEnum.ACTION_BUY_SELL, NpcActionTypeEnum.ACTION_SELL, NpcActionTypeEnum.ACTION_BUY }; }
        }

        /// <summary>
        /// Gets shop action ID from NPC profile BehaviorJson (overlay system support)
        /// Feature: 001-npc-overlay-migration (Phase 6 - T043)
        /// BehaviorJson format: {"shopActionId": 123}
        /// </summary>
        /// <param name="npcTemplateId">NPC template ID to lookup</param>
        /// <returns>Shop action ID if found, null otherwise</returns>
        public static int? GetShopActionIdFromProfile(int npcTemplateId)
        {
            try
            {
                var profile = Game.Npcs.Profiles.NpcProfileCache.Instance.Get(npcTemplateId);
                if (profile == null || profile.Profile == null)
                    return null;

                var behaviorJson = profile.Profile.BehaviorJson;
                if (string.IsNullOrWhiteSpace(behaviorJson) || behaviorJson == "{}")
                    return null;

                var jsonObj = Newtonsoft.Json.Linq.JObject.Parse(behaviorJson);
                var shopActionIdToken = jsonObj["shopActionId"];
                if (shopActionIdToken == null)
                    return null;

                if (int.TryParse(shopActionIdToken.ToString(), out var shopActionId) && shopActionId > 0)
                    return shopActionId;

                return null;
            }
            catch (Exception ex)
            {
                logger.Error("[NpcBuySellAction] Error parsing BehaviorJson for template {0}: {1}", npcTemplateId, ex);
                return null;
            }
        }

        public override void Execute(Npc npc, Character character)
        {
            var dialog = new NpcShopDialogLogger(character, npc, Items, Token)
                {
                    CanSell = CanSell,
                    MaxStats = MaxStats
                };
            dialog.Open();

            if (npc.Template.Id == 3627)
            {
                character.OpenPopup("Si un familier ou montilier affiche plusieurs stats il vous en donnera une al�atoirement");
            }          
        }
    }
}
