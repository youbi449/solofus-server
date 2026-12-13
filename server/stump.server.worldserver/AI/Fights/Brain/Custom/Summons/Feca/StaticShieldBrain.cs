using System.Drawing;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier(BarricadeShieldMonsterId, BastionShieldMonsterId)]
    public sealed class StaticShieldBrain : Brain
    {
        private const int BarricadeShieldMonsterId = 7864;
        private const int BastionShieldMonsterId = 7865;
        private const int BarricadeSpellId = 12979;
        private const int BastionSpellId = 12995;
        private const int BarricadeAuraSpellId = 29050;
        private const int BastionAuraSpellId = 29051;

        private GlyphAura m_aura;

        public StaticShieldBrain(AIFighter fighter)
            : base(fighter)
        {
            fighter.Team.FighterAdded += OnFighterAdded;
            fighter.Fight.TurnStarted += OnTurnStarted;
            fighter.Dead += OnDead;
        }

        private void OnFighterAdded(FightTeam team, FightActor fighter)
        {
            if (fighter != Fighter)
                return;

            var shield = fighter as SummonedMonster;
            var summoningEffect = shield?.SummoningEffect;
            var summoner = shield?.Summoner;
            if (shield == null || summoningEffect == null || summoner == null)
                return;

            var expectedSpellId = shield.Monster.Template.Id == BarricadeShieldMonsterId
                ? BarricadeSpellId
                : BastionSpellId;
            var auraSpellId = shield.Monster.Template.Id == BarricadeShieldMonsterId
                ? BarricadeAuraSpellId
                : BastionAuraSpellId;

            if (summoningEffect.Spell.Id != expectedSpellId)
                return;

            var auraLevel = ResolveAuraLevel(summoningEffect.Spell, auraSpellId);
            var auraSpell = new Spell(auraSpellId, auraLevel);
            if (auraSpell.Template == null || !auraSpell.ByLevel.ContainsKey(auraLevel))
                return;

            var auraEffect = new EffectDice(EffectsEnum.Effect_GlyphAura, 0, auraSpellId, auraLevel)
            {
                Duration = 1,
                ZoneShape = SpellShapeEnum.C,
                ZoneMinSize = 1,
                ZoneSize = 1
            };

            m_aura = new GlyphAura(
                (short)fighter.Fight.PopNextTriggerId(),
                summoner,
                summoningEffect.Spell,
                auraEffect,
                auraSpell,
                shield.Cell,
                SpellShapeEnum.C,
                1,
                1,
                Color.Red);

            fighter.Fight.AddTriger(m_aura);
        }

        private static byte ResolveAuraLevel(Spell spell, int auraSpellId)
        {
            var castEffect = spell.CurrentSpellLevel.Effects
                .FirstOrDefault(effect => effect.EffectId == EffectsEnum.Effect_CastSpell_1160
                    && effect is EffectDice dice
                    && dice.DiceNum == auraSpellId) as EffectDice;

            return (byte)(castEffect?.DiceFace ?? 1);
        }

        private void OnTurnStarted(IFight fight, FightActor fighter)
        {
            var shield = Fighter as SummonedMonster;
            if (shield == null || fighter != shield.Summoner || !shield.IsAlive())
                return;

            shield.Die(shield.Summoner);
        }

        private void OnDead(FightActor fighter, FightActor killedBy)
        {
            if (m_aura != null && fighter.Fight.GetTriggers().Contains(m_aura))
                m_aura.Remove();

            Fighter.Team.FighterAdded -= OnFighterAdded;
            Fighter.Fight.TurnStarted -= OnTurnStarted;
            Fighter.Dead -= OnDead;
        }
    }
}
