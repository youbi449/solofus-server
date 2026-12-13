using System;
using Newtonsoft.Json.Linq;
using NLog;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Dialogs.Npcs;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Ranks;
using System.Drawing;
using Stump.Server.WorldServer.Game.Items;

namespace Stump.Server.WorldServer.Game.Npcs.Profiles.ReplyParsers
{
    /// <summary>
    /// Parses "rankReward" action type - grants PvP rank rewards (custom system)
    /// ActionJson format: {"type":"rankReward"}
    /// Feature: 001-npc-overlay-migration (Phase 10 - T084)
    /// </summary>
    public sealed class RankRewardReplyParser : IReplyParser
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public bool CanParse(JObject actionJson)
        {
            if (actionJson == null)
                return false;

            var type = actionJson["type"]?.ToString();
            return string.Equals(type, "rankReward", StringComparison.OrdinalIgnoreCase);
        }

        public void Execute(Character character, NpcDialog dialog, JObject actionJson)
        {
            if (character == null || dialog == null || actionJson == null)
            {
                Logger.Error("[RankRewardReplyParser] Null parameter(s)");
                return;
            }

            try
            {
                // Execute logic from legacy RankRewardReply
                var rewards = RankRewardManager.Instance.getRewardsByRank(character.CharacterRankId);
                
                if (rewards.Count == 0)
                {
                    character.SendServerMessage("Désolé, il n'y a aucune récompense pour ton grade pour le moment.", Color.OrangeRed);
                    dialog.Close();
                    return;
                }

                if (character.CharacterRankWin < 10)
                {
                    character.SendServerMessage("Il te faut un minimum de victoire pour réclamer une récompense.. Repasse me voir après avoir vaincu dix infidèles dans le battlefield.", Color.OrangeRed);
                    dialog.Close();
                    return;
                }

                var now = DateTime.Now;
                if ((character.CharacterRankReward.Month < now.Month || character.CharacterRankReward.Year < now.Year) || 
                    character.CharacterRankReward.Day < now.Day)
                {
                    // Award random reward (logic from RankRewardReply)
                    var rnd = new Random();
                    var selected = rewards[rnd.Next(rewards.Count)].Value;
                    
                    switch (selected.Type)
                    {
                        case "Item":
                            var quantity = 1;
                            if (selected.Optional2 != null && selected.Optional2.Length > 0)
                                quantity = int.Parse(selected.Optional2);
                            
                            var template = ItemManager.Instance.TryGetTemplate(int.Parse(selected.Optional1));
                            var item = ItemManager.Instance.CreatePlayerItem(character, template, quantity, true);
                            character.Inventory.AddItem(item, true);
                            character.SendServerMessage($"Tu as obtenu l'objet: <b>{template.Name} (X{quantity})</b>, félicitations pour ta bravoure en DeadMatch ! Repasse me voir demain.");
                            break;

                        case "Kamas":
                            character.Inventory.AddKamas((ulong)int.Parse(selected.Optional1));
                            character.SendServerMessage($"Tu as obtenu: <b>{int.Parse(selected.Optional1)}</b> kamas, félicitations pour ta bravoure en DeadMatch ! Repasse me voir demain.");
                            break;

                        case "Exp":
                            character.AddExperience(int.Parse(selected.Optional1));
                            character.SendServerMessage($"Tu as obtenu: <b>{int.Parse(selected.Optional1)}</b> points d'expérience, félicitations pour ta bravoure en DeadMatch! Repasse me voir demain.");
                            break;
                    }
                    
                    character.CharacterRankReward = DateTime.Now;
                }
                else
                {
                    character.SendServerMessage("Tu as déjà reçu une récompense aujourd'hui... repasse me voir demain.", Color.OrangeRed);
                }

                dialog.Close();
                ReplyParserLogger.LogSuccess("rankReward", character, dialog);
            }
            catch (Exception ex)
            {
                ReplyParserLogger.LogError("rankReward", character, dialog, "Exception during rank reward", ex, actionJson?.ToString());
                dialog.Close();
            }
        }
    }
}
