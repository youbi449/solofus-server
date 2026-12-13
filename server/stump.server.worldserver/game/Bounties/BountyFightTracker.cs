using System.Linq;
using NLog;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Fights;

namespace Stump.Server.WorldServer.Game.Bounties
{
    /// <summary>
    /// Tracks monster kills during fights for the bounty system.
    /// Subscribes to Character.FightEnded event and records kills to BountySlotManager.
    /// </summary>
    public class BountyFightTracker
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private readonly Character _character;
        private bool _isSubscribed;

        public BountyFightTracker(Character character)
        {
            _character = character;
        }

        /// <summary>
        /// Subscribe to character's fight events
        /// </summary>
        public void Subscribe()
        {
            if (_isSubscribed) return;

            _character.FightEnded += OnFightEnded;
            _isSubscribed = true;

            Logger.Debug("[BountyFightTracker] Subscribed for character {0}", _character.Name);
        }

        /// <summary>
        /// Unsubscribe from character's fight events
        /// </summary>
        public void Unsubscribe()
        {
            if (!_isSubscribed) return;

            _character.FightEnded -= OnFightEnded;
            _isSubscribed = false;

            Logger.Debug("[BountyFightTracker] Unsubscribed for character {0}", _character.Name);
        }

        /// <summary>
        /// Handle fight end event - record monster kills for bounty tracking
        /// </summary>
        private void OnFightEnded(Character character, CharacterFighter fighter)
        {
            // Only process PvM fights
            if (!(fighter.Fight is FightPvM))
                return;

            // Skip arena fights
            if ((fighter.Fight as FightPvM).IsPvMArenaFight)
                return;

            // Only process if player won
            if (fighter.Fight.Winners != fighter.Team)
                return;

            // Get all dead monsters from the opposing team
            var deadMonsters = fighter.OpposedTeam.Fighters
                .OfType<MonsterFighter>()
                .Where(x => x.IsDead())
                .ToList();

            if (deadMonsters.Count == 0)
                return;

            Logger.Debug("[BountyFightTracker] Character {0} killed {1} monsters in fight",
                character.Name, deadMonsters.Count);

            var dungeonId = 0;
            var fightMap = fighter.Fight.Map;
            if (fightMap != null)
            {
                var dungeon = BountySlotManager.Instance.GetDungeonByMapId(fightMap.Id);
                if (dungeon != null)
                {
                    var bossKilled = deadMonsters.Any(m =>
                    {
                        var template = MonsterManager.Instance.GetTemplate(m.Monster.Template.Id);
                        return template?.IsBoss == true;
                    });

                    if (bossKilled)
                    {
                        Logger.Debug("[BountyFightTracker] Character {0} defeated boss in dungeon {1} (DungeonId={2})",
                            character.Name, dungeon.NameId, dungeon.Id);
                        dungeonId = dungeon.Id;
                    }
                }
            }

            BountyContractLifecycle.Instance.Progress(character, BountyProgressEvent.Fight(
                deadMonsters.Select(monster => monster.Monster.Template.Id), dungeonId));
        }
    }
}
