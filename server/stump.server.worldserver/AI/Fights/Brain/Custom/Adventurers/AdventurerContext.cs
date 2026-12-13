using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Teamwork;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class AdventurerContext
    {
        private readonly Dictionary<string, object> m_turnState = new Dictionary<string, object>();

        private AdventurerContext()
        {
            AnalysisCache = new AdventurerAnalysisCache();
        }

        public CompanionActor Fighter { get; private set; }

        public AdventurerBrain Brain { get; private set; }

        public PlayableBreedEnum Breed { get; private set; }

        public AdventurerElement DominantElement { get; private set; }

        public AdventurerDecisionTrace Trace { get; private set; }

        public AdventurerTurnCoordinator TurnCoordinator { get; private set; }

        public AdventurerTeamCoordinator TeamCoordinator { get; private set; }

        public AdventurerTeamTacticalSnapshot TeamSnapshot { get; private set; }

        public IReadOnlyList<FightActor> Enemies { get; private set; }

        public IReadOnlyList<FightActor> Allies { get; private set; }

        /// <summary>
        /// Memoization of board-state analysis (reachability, threat, cast
        /// plans). Rebuilt on every Refresh and on every effective action so a
        /// hit always reflects the live board.
        /// </summary>
        public AdventurerAnalysisCache AnalysisCache { get; private set; }

        public void InvalidateAnalysisCache()
        {
            AnalysisCache = new AdventurerAnalysisCache();
        }

        public T GetOrCreateTurnState<T>(string key, Func<T> factory) where T : class
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("A turn-state key is required.", nameof(key));

            object value;
            if (m_turnState.TryGetValue(key, out value))
                return value as T;

            var created = factory != null ? factory() : null;
            if (created != null)
                m_turnState[key] = created;
            return created;
        }

        public static AdventurerContext FromFighter(CompanionActor fighter, AdventurerBrain brain)
        {
            var breed = fighter != null ? fighter.Breed : 0;
            var element = fighter != null
                ? AdventurerElementResolver.Resolve(fighter.Stats, fighter.ForcedElement)
                : AdventurerElement.Unknown;

            var ctx = new AdventurerContext
            {
                Fighter = fighter,
                Brain = brain,
                Breed = breed,
                DominantElement = element,
                Trace = new AdventurerDecisionTrace(breed == 0 ? "Generic" : breed.ToString(), element),
                TurnCoordinator = new AdventurerTurnCoordinator(),
                Enemies = new List<FightActor>(),
                Allies = new List<FightActor>()
            };

            ctx.Refresh();
            if (fighter?.Fight != null && fighter.Team != null)
            {
                ctx.TeamCoordinator = AdventurerTeamCoordinatorRegistry.Instance.GetOrCreate(
                    fighter.Fight,
                    fighter.Team.Id);
                ctx.RefreshTeamSnapshot();
            }
            return ctx;
        }

        public static AdventurerContext CreateTest(PlayableBreedEnum breed, AdventurerElement element)
        {
            var ctx = new AdventurerContext
            {
                Breed = breed,
                DominantElement = element,
                Trace = new AdventurerDecisionTrace(breed == 0 ? "Generic" : breed.ToString(), element),
                TurnCoordinator = new AdventurerTurnCoordinator(),
                Enemies = new List<FightActor>(),
                Allies = new List<FightActor>()
            };
            ctx.TeamCoordinator = new AdventurerTeamCoordinator();
            ctx.TeamSnapshot = ctx.TeamCoordinator.RefreshBoard("test-board");
            return ctx;
        }

        public void Refresh()
        {
            InvalidateAnalysisCache();
            if (Fighter == null || Fighter.Fight == null)
            {
                Enemies = new List<FightActor>();
                Allies = new List<FightActor>();
                return;
            }

            // A summon, bomb or death can change the fight collections while a
            // complex turn is starting. Work from stable snapshots so every
            // advisor sees one coherent board instead of throwing mid-enumeration.
            Enemies = Fighter.OpposedTeam.GetAllFighters()
                .ToArray()
                .Where(entry => entry != null && entry.IsAlive())
                .Cast<FightActor>()
                .ToList();

            var fightActors = Fighter.Fight.GetAllFighters().ToArray();
            var allies = fightActors
                .Where(entry => entry != null && entry.IsAlive())
                .Cast<FightActor>()
                .Where(IsFriendlyToFighter)
                .GroupBy(entry => entry.Id)
                .Select(group => group.First())
                .ToList();
            var master = Fighter.Master;
            if (master != null)
            {
                var masterFighter = fightActors.OfType<CharacterFighter>()
                    .FirstOrDefault(entry => entry.IsAlive() && entry.Character == master);
                if (masterFighter != null
                    && IsFriendlyToFighter(masterFighter)
                    && allies.All(entry => entry.Id != masterFighter.Id))
                {
                    allies.Add(masterFighter);
                }

                var botMaster = master as BotCharacter;
                var owner = botMaster != null ? botMaster.Owner : null;
                if (owner != null)
                {
                    var ownerFighter = fightActors.OfType<CharacterFighter>()
                        .FirstOrDefault(entry => entry.IsAlive() && entry.Character == owner);
                    if (ownerFighter != null
                        && IsFriendlyToFighter(ownerFighter)
                        && allies.All(entry => entry.Id != ownerFighter.Id))
                    {
                        allies.Add(ownerFighter);
                    }
                }
            }

            Allies = allies;
            RefreshTeamSnapshot();
        }

        public void RefreshTeamSnapshot()
        {
            if (TeamCoordinator == null)
                return;

            var fingerprint = AdventurerTeamBoardFingerprint.Capture(this);
            if (string.IsNullOrWhiteSpace(fingerprint))
                fingerprint = "empty-board";
            TeamSnapshot = TeamCoordinator.RefreshBoard(fingerprint);
        }

        private bool IsFriendlyToFighter(FightActor actor)
        {
            if (Fighter == null || actor == null)
                return false;

            if (actor.Id == Fighter.Id)
                return true;

            if (actor.Summoner == Fighter || Fighter.Summoner == actor)
                return true;

            if (Fighter.Summoner != null && Fighter.Summoner == actor.Summoner)
                return true;

            return !Fighter.IsEnnemyWith(actor);
        }
    }
}
