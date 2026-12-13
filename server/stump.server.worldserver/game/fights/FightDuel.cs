using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Fights.Results;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Handlers.Context;

namespace Stump.Server.WorldServer.Game.Fights
{
    public class FightDuel : Fight<FightDuelTeam, FightDuelTeam>
    {
        public FightDuel(int id, Map fightMap, FightDuelTeam defendersTeam, FightDuelTeam challengersTeam)
            : base(id, fightMap, defendersTeam, challengersTeam)
        {
        }

        /// <summary>
        /// When true, this duel is a 1v1 between the owner and one of their adventurers.
        /// Other adventurers will NOT auto-join.
        /// </summary>
        public bool IsAdventurerDuel { get; set; }

        /// <summary>
        /// Marks a headless runtime duel so the normal adventurer respawn flow
        /// does not run a second cleanup on the temporary adventurers.
        /// </summary>
        public bool IsCombatRuntimeDuel { get; set; }

        public override void StartPlacement()
        {
            base.StartPlacement();

            m_placementTimer = Map.Area.CallDelayed(FightConfiguration.PlacementPhaseTime, StartFighting);
        }

        public override void StartFighting()
        {
            m_placementTimer.Dispose();

            base.StartFighting();
        }

        public override bool IsDeathTemporarily => true;

        public override FightTypeEnum FightType => FightTypeEnum.FIGHT_TYPE_CHALLENGE;

        public override bool IsPvP => true;

        public override bool IsMultiAccountRestricted => false;

        protected override List<IFightResult> GetResults()
        {
           /* if (Map.Id == 172757504 && FighterPlaying.Team == Losers)
            { 
            
                    (FighterPlaying as CharacterFighter).Character.OpenPopup("Vous venez de perdre votre combat classement, vous êtes donc retomber niveau 1");
                    (FighterPlaying as CharacterFighter).Character.LevelDown(199);
                    (FighterPlaying as CharacterFighter).Character.Inventory.MoveItem(item, CharacterInventoryPositionEnum.INVENTORY_POSITION_NOT_EQUIPED)); 
                  
                    (FighterPlaying as CharacterFighter).Character.ResetStats(false);
                    (FighterPlaying as CharacterFighter).Character.Spells.ForgetAllSpells();
                    (FighterPlaying as CharacterFighter).Character.RefreshActor();
                    (FighterPlaying as CharacterFighter).Character.RefreshStats();
                    (FighterPlaying as CharacterFighter).Character.StatsPoints = 0;
                    (FighterPlaying as CharacterFighter).Character.SpellsPoints = 0;
                    (FighterPlaying as CharacterFighter).Character.ResetStats(false);
                    ;

                } */
            
                   
                
                return GetFightersAndLeavers().Where(entry => entry.HasResult).Select(fighter => fighter.GetFightResult()).ToList();

            }
        

        protected override void SendGameFightJoinMessage(CharacterFighter fighter)
        {
            ContextHandler.SendGameFightJoinMessage(fighter.Character.Client, CanCancelFight(), true, IsStarted, IsStarted ? 0 : (int)GetPlacementTimeLeft().TotalMilliseconds / 100, FightType);
        }

        public override TimeSpan GetPlacementTimeLeft()
        {
            var timeleft = TimeSpan.FromMilliseconds(FightConfiguration.PlacementPhaseTime) - ( DateTime.Now - CreationTime );

            if (timeleft < TimeSpan.Zero)
                timeleft = TimeSpan.Zero;

            return timeleft;
        }

        protected override bool CanCancelFight() => State == FightState.Placement;
    }

    public class FightDuelTeam : FightTeam
    {
        public FightDuelTeam(TeamEnum id, Cell[] placementCells)
            : base(id, placementCells)
        {
        }

        public override TeamTypeEnum TeamType => TeamTypeEnum.TEAM_TYPE_PLAYER;

        public override FighterRefusedReasonEnum CanJoin(Character character)
        {
            if (IsRestrictedToParty && Leader is CharacterFighter leader)
            {
                if (!leader.Character.IsInParty(PartyTypeEnum.PARTY_TYPE_CLASSICAL) || !leader.Character.Party.IsInGroup(character))
                    return FighterRefusedReasonEnum.TEAM_LIMITED_BY_MAINCHARACTER;
            }

            if (Fight.IsMultiAccountRestricted &&
                Fighters.OfType<CharacterFighter>().Any(entry => entry.Character.Client.IP == character.Client.IP))
                return FighterRefusedReasonEnum.MULTIACCOUNT_NOT_ALLOWED;

            return base.CanJoin(character);
        }
    }
}
