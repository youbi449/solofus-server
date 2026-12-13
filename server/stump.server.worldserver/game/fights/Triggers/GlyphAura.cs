using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.Game.Fights.Triggers
{
    public class GlyphAura : Glyph
    {
        private List<FightActor> m_actorsInside = new List<FightActor>();

        public GlyphAura(short id, FightActor caster, Spell castedSpell, EffectDice originEffect, Spell glyphSpell, Cell centerCell, SpellShapeEnum shape, byte minSize, byte size, Color color)
            : base(id, caster, castedSpell, originEffect, glyphSpell, centerCell, shape, minSize, size, color, false)
        {
            Removed += OnRemoved;
        }

        public override TriggerType TriggerType => TriggerType.MOVE | TriggerType.CREATION;
        public override bool StopMovement => false;

        private void Enter(FightActor actor)
        {
            try
            {
                var handler = SpellManager.Instance.GetSpellCastHandler(Caster, GlyphSpell, actor.Cell, false);
                handler.MarkTrigger = this;
                handler.Initialize();
                foreach (var effectHandler in handler.GetEffectHandlers())
                {
                    effectHandler.SetAffectedActors(effectHandler.IsValidTarget(actor)
                        ? new[] { actor }
                        : new FightActor[0]);
                }
                handler.Execute();

                actor.PositionChanged += OnPositionChanged;
                m_actorsInside.Add(actor);
            }
            catch { }
        }

        private void OnPositionChanged(ContextActor actor, ObjectPosition position)
        {
            var fighter = actor as FightActor;
            if (!CanTrigger(fighter) && !ContainsCell(actor.Cell))
                Leave(fighter);
        }

        private void Leave(FightActor actor)
        {
            var buffs = actor.GetBuffs(x => x.EffectHandler != null && x.EffectHandler.MarkTrigger == this).ToArray();
            foreach(var buff in buffs)
            {
                actor.RemoveBuff(buff);
            }

            actor.PositionChanged -= OnPositionChanged;
            m_actorsInside.Remove(actor);
        }

        private void OnRemoved(MarkTrigger trigger)
        {
            foreach (var actor in m_actorsInside.ToArray())
            {
                Leave(actor);
            }

            Removed -= OnRemoved;
        }

        public override void Trigger(FightActor trigger, Cell triggerCell)
        {
            if (CanTrigger(trigger))
            {
                if ((GlyphSpell.Id == 9610 || GlyphSpell.CurrentSpellLevel.Effects.Any(x => x.EffectId == EffectsEnum.Effect_SwitchPosition || x.EffectId == EffectsEnum.Effect_SwitchPosition_1023)) && (trigger.Cell == Caster.Cell || trigger == Caster)) return;
                NotifyTriggered(trigger, GlyphSpell);
                Enter(trigger);
            }
        }

        public override bool CanTrigger(FightActor actor)
        {
            return !m_actorsInside.Contains(actor);
        }

        public override void Remove()
        {
            base.Remove();
        }
    }
}
