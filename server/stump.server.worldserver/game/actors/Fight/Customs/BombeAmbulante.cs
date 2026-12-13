using System;
using System.Collections.Generic;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Monsters;
using Stump.Server.WorldServer.Database.Spells;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Handlers.Actions;

namespace Stump.Server.WorldServer.Game.Actors.Fight.Customs
{
    public sealed class BombeAmbulante : SummonedMonster
    {
        private const int MimesisSpellId = 13495;
        private const int MaxCopiedCombos = 7;
        private const int CopyRange = 7;

        private static readonly Dictionary<int, int> s_elementBombMonsterIds = new Dictionary<int, int>
        {
            { 637, (int)MonsterIdEnum.EXPLOBOMBE },
            { 638, (int)MonsterIdEnum.TORNABOMBE },
            { 639, (int)MonsterIdEnum.BOMBE_A_EAU },
            { 640, (int)MonsterIdEnum.SISMOBOMBE }
        };

        public BombeAmbulante(int id, FightTeam team, FightActor summoner, MonsterGrade template, Cell cell)
            : base(id, team, summoner, template, cell)
        {
        }

        public override void OnTurnStarted(IFight fight, FightActor fighter)
        {
            if (!IsFighterTurn() || IsControlled())
                return;

            try
            {
                var source = FindCopySource();
                if (source != null && TryCastMimesis(source))
                {
                    var elementState = ResolveElementState();
                    if (elementState > 0)
                        PlaceBomb(elementState, source);
                }
            }
            finally
            {
                if (!fight.AIDebugMode && IsFighterTurn())
                    fight.StopTurn();
            }
        }

        private SummonedBomb FindCopySource()
        {
            if (Summoner == null || Cell == null)
                return null;

            return Summoner.Bombs
                .Where(bomb => bomb != null
                    && bomb.IsAlive()
                    && !bomb.Exploded
                    && !bomb.IsCarried()
                    && bomb.Cell != null
                    && bomb.Fight.GetOneFighter(bomb.Cell) == bomb
                    && Position.Point.ManhattanDistanceTo(bomb.Position.Point) <= CopyRange)
                .OrderByDescending(bomb => bomb.DamageBonusPercent)
                .ThenBy(bomb => bomb.Id)
                .FirstOrDefault();
        }

        private bool TryCastMimesis(SummonedBomb source)
        {
            var spell = GetSpell(MimesisSpellId);
            if (spell == null || source?.Cell == null)
                return false;

            return CastSpell(new SpellCastInformations(this, spell, source.Cell)
            {
                Force = true,
                Silent = true,
                ApFree = true
            });
        }

        private int ResolveElementState()
        {
            return s_elementBombMonsterIds.Keys.FirstOrDefault(HasState);
        }

        private void PlaceBomb(int elementState, SummonedBomb source)
        {
            int bombMonsterId;
            if (!s_elementBombMonsterIds.TryGetValue(elementState, out bombMonsterId))
                return;

            var bombSpell = SpellManager.Instance.GetSpellBombTemplate(bombMonsterId);
            var bombTemplate = source?.MonsterBombTemplate
                ?? MonsterManager.Instance.GetMonsterGrade(bombMonsterId, 1);
            if (bombSpell == null
                || bombTemplate == null
                || !SummonedBomb.CanInitialize(bombSpell)
                || Summoner == null
                || Cell == null
                || !Summoner.CanSummonBomb())
            {
                return;
            }

            var bomb = new SummonedBomb(
                Fight.GetNextContextualId(),
                Summoner.Team,
                bombSpell,
                bombTemplate,
                Summoner,
                Cell);

            var copiedCombos = source == null
                ? 0
                : Math.Min(MaxCopiedCombos, Math.Max(0, source.DamageBonusPercent));
            if (copiedCombos > 0)
                bomb.IncreaseDamageBonus(copiedCombos);

            ActionsHandler.SendGameActionFightSummonMessage(Fight.Clients, bomb);
            Summoner.AddBomb(bomb);
            Summoner.Team.AddFighter(bomb);
            Fight.TriggerMarks(bomb.Cell, bomb, TriggerType.MOVE);

            Die();
        }
    }
}
