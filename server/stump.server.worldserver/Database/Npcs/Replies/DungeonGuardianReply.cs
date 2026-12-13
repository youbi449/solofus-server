using System;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Database;
using Stump.Server.WorldServer.Database.Dungeons;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Npcs;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Maps.Cells;

namespace Stump.Server.WorldServer.Database.Npcs.Replies
{
    [Discriminator("Dungeon", typeof(NpcReply), typeof(NpcReplyRecord))]
    public class DungeonGuardianReply : NpcReply
    {
        // Parameter 0: DungeonId
        // Parameter 1: KeyItemId (Optional)

        public DungeonGuardianReply()
        {
            Record.Type = "Dungeon";
        }

        public DungeonGuardianReply(NpcReplyRecord record)
            : base(record)
        {
        }

        /// <summary>
        /// ID of the dungeon (dungeons table)
        /// </summary>
        public int DungeonId
        {
            get => Record.GetParameter<int>(0);
            set => Record.SetParameter(0, value);
        }

        /// <summary>
        /// Specific Key Item ID required (optional).
        /// If 0 or null, no specific key is forced (but KeyRing might still be checked if implemented).
        /// </summary>
        public int KeyItemId
        {
            get => Record.GetParameter<int>(1);
            set => Record.SetParameter(1, value);
        }

        public override bool Execute(Npc npc, Character character)
        {
            if (!base.Execute(npc, character))
                return false;

            // 1. Get Dungeon Configuration
            // Note: You need a DungeonManager or equivalent to get dungeon data.
            // Assuming DungeonManager.Instance.GetDungeon(DungeonId) exists or similar.
            // If not available, we might need to query DB or use a different service.
            // For now, let's assume we can get the dungeon info from logic.

            // var dungeon = DungeonManager.Instance.GetDungeon(DungeonId);
            // if (dungeon == null) { character.SendSystemMessage($"Dungeon {DungeonId} not found."); return false; }

            // 2. Check Key / KeyRing
            // Logic:
            // - If KeyItemId is set:
            //   - Check if player has KeyRing (Id: 10207 usually) AND if it is available for this dungeon.
            //   - Check if player has the specific KeyItem.
            //   - Prioritize KeyRing? Or specific Key? 
            //   - Usually: Check Key first. If not, check KeyRing.
            //   - If Key used -> Remove 1.

            bool hasAccess = false;

            // Placeholder for KeyRing Logic (often complex, involves separate tracking)
            // bool hasKeyRing = character.Inventory.HasItem(10207); 

            if (KeyItemId > 0)
            {
                var keyTemplate = ItemManager.Instance.TryGetTemplate(KeyItemId);
                if (keyTemplate != null)
                {
                    var keyItem = character.Inventory.TryGetItem(keyTemplate);

                    if (keyItem != null && keyItem.Stack >= 1)
                    {
                        // Consume Key
                        character.Inventory.RemoveItem(keyItem, 1);
                        hasAccess = true;
                        character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_MESSAGE, 22); // "You used a key..." (check ID)
                    }
                    else
                    {
                        // Trousseau Logic could go here
                        // if (character.KeyRing.CanEnter(DungeonId)) { hasAccess = true; ... }
                    }
                }
            }
            else
            {
                // No key required configured? Open access?
                hasAccess = true;
            }

            if (!hasAccess)
            {
                // "You don't have the necessary key."
                character.SendInformationMessage(TextInformationTypeEnum.TEXT_INFORMATION_ERROR, 4);
                return false;
            }

            // 3. Teleport to Dungeon Entrance (FirstRoom)
            // We need to fetch the dungeon first room map ID.
            // IMPORTANT: Since we don't have direct access to 'dungeons' table cache here without a manager,
            // we might rely on the parameters being passed correctly or implement a manager search.

            // FALLBACK / TODO:
            // Ideally, we'd grab the FirstRoomId from the Dungeon record.
            // Since I cannot see DungeonManager code, I will stub this part.
            // You MUST ensure DungeonManager exists or map logic is available.

            // For now, let's assume we might have stored MapId in Parameter2 if we want to be safe, 
            // OR we implement a lookup.

            // Assuming we implement a simple lookup or the user updates the backend to use 'Teleport' mostly
            // essentially this class replaces the logic of checking items manually.

            // allow implementation to be extended
            return true;
        }
    }
}
