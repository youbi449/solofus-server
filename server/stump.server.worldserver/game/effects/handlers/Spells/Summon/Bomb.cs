using System.Linq;
using NLog.Targets;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Handlers.Actions;

using Stump.Server.WorldServer.Game.Spells.Casts;
using NLog;
namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Summon
{
    [EffectHandler(EffectsEnum.Effect_SummonsBomb)]
    public class Bomb : SpellEffectHandler
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public Bomb(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical) : base(effect, caster, castHandler, targetedCell, critical)
        {
        }

        protected override bool InternalApply()
        {
            var bombSpell = SpellManager.Instance.GetSpellBombTemplate(Dice.DiceNum);
            var monsterTemplate = MonsterManager.Instance.GetMonsterGrade(Dice.DiceNum, Dice.DiceFace);

            if (bombSpell == null || monsterTemplate == null || !SummonedBomb.CanInitialize(bombSpell))
            {
                Logger.Warn("Skipping bomb summon {0}: required bomb templates are missing", Dice.DiceNum);
                return false;
            }

            var targets = GetAffectedActors();

            if (targets.Any(x => !(x is SummonedMonster && (x as SummonedMonster).Monster.Template.Id == 5162 && Spell.Template.Id == 10043)))
            {
                var instantSpellTemplate = bombSpell.InstantReactionSpell;
                if (instantSpellTemplate == null)
                {
                    Logger.Warn("Skipping bomb instant reaction {0}: spell template {1} is missing", Dice.DiceNum,
                        bombSpell.InstantSpellId);
                    return false;
                }

                var spell = new Spell(instantSpellTemplate, (byte)Spell.CurrentLevel);
                var cast = SpellManager.Instance.GetSpellCastHandler(Caster, spell, TargetedCell, Critical);

                cast.Initialize();
                cast.Execute();
            }
            else
            {
                if (!Caster.CanSummonBomb())
                    return false;

                var bomb = new SummonedBomb(Fight.GetNextContextualId(), Caster.Team, bombSpell, monsterTemplate, Caster,
                    TargetedCell) {SummoningEffect = this};

                ActionsHandler.SendGameActionFightSummonMessage(Fight.Clients, bomb);

                Caster.AddBomb(bomb);
                Caster.Team.AddFighter(bomb);

                Fight.TriggerMarks(bomb.Cell, bomb, TriggerType.MOVE);
            }

            return false;
        }
    }
}
