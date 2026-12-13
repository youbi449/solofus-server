using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.PrepPlacement
{
    public static class AdventurerPrepPlacementSnapshotBuilder
    {
        public static PrepPlacementSnapshot Build(
            IFight fight,
            CharacterFighter player,
            IReadOnlyCollection<int> lockedCompanionIds,
            bool suggestionAlreadySent)
        {
            if (fight == null)
                throw new ArgumentNullException(nameof(fight));
            if (player == null)
                throw new ArgumentNullException(nameof(player));

            var placementCells = player.Team.PlacementCells.Select(c => c.Id).ToArray();
            var enemies = player.OpposedTeam.GetAllFighters().Select(f => f.Cell.Id).ToArray();

            var fighters = new List<PrepPlacementFighterSnapshot>();
            var playerSpells = EnumerateSpells(player.Character.Spells?.GetSpells());
            var playerProfile = AdventurerPrepRoleResolver.InferPlayerProfile(
                player.Character.BreedId,
                playerSpells,
                player.Stats);

            fighters.Add(new PrepPlacementFighterSnapshot
            {
                Id = player.Id,
                CellId = player.Cell.Id,
                Role = playerProfile.Role,
                PreferredMinRange = playerProfile.PreferredMinRange,
                PreferredMaxRange = playerProfile.PreferredMaxRange,
                MaxOffensiveRange = playerProfile.MaxOffensiveRange,
                MP = player.MP,
                IsPlayer = true,
                IsCompanion = false
            });

            foreach (var companion in player.Team.GetAllFighters<CompanionActor>()
                         .Where(IsOwnedAdventurerCompanion))
            {
                var profile = AdventurerPrepRoleResolver.ForCompanion(companion);
                fighters.Add(new PrepPlacementFighterSnapshot
                {
                    Id = companion.Id,
                    CellId = companion.Cell.Id,
                    Role = profile.Role,
                    PreferredMinRange = profile.PreferredMinRange,
                    PreferredMaxRange = profile.PreferredMaxRange,
                    MaxOffensiveRange = profile.MaxOffensiveRange,
                    MP = companion.MP,
                    IsPlayer = false,
                    IsCompanion = true,
                    IsLocked = lockedCompanionIds != null && lockedCompanionIds.Contains(companion.Id)
                });
            }

            return new PrepPlacementSnapshot
            {
                PlacementCellIds = placementCells,
                EnemyCellIds = enemies,
                PlayerCellId = player.Cell.Id,
                SuggestionAlreadySent = suggestionAlreadySent,
                Fighters = fighters,
                CanSee = (from, to) =>
                {
                    return fight.CanBeSeen(new MapPoint(from), new MapPoint(to), false);
                }
            };
        }

        public static bool IsOwnedAdventurerCompanion(CompanionActor companion)
        {
            if (companion?.Master == null)
                return false;
            if (companion.Master is BotCharacter bot)
                return bot.Owner != null && !bot.IsArenaGeneratedAdventurer;
            return false;
        }

        private static IEnumerable<Spell> EnumerateSpells(IEnumerable<CharacterSpell> spells)
        {
            if (spells == null)
                return Enumerable.Empty<Spell>();
            return spells;
        }
    }
}
