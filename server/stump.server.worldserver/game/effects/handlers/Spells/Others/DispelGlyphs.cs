using System.Linq;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Spells.Casts;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Others
{
    [EffectHandler(EffectsEnum.Effect_DispelGlyphs)]
    public class DispelGlyphs : SpellEffectHandler
    {
        public DispelGlyphs(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical)
            : base(effect, caster, castHandler, targetedCell, critical)
        {
        }

        protected override bool InternalApply()
        {
            var actors = GetAffectedActors().ToArray();
            var glyphs = Fight.GetTriggers().OfType<Glyph>().ToArray();

            foreach (var glyph in glyphs)
            {
                if (Dice.DiceNum != 0)
                {
                    if (glyph.GlyphSpell != null && glyph.GlyphSpell.Id == Dice.DiceNum)
                        glyph.Remove();

                    continue;
                }

                if (actors.Any(actor => actor.Cell != null && glyph.CenterCell != null && actor.Cell.Id == glyph.CenterCell.Id))
                    glyph.Remove();
            }

            return true;
        }
    }
}
