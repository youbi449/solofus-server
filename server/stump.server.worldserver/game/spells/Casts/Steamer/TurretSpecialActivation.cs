using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Fights;

namespace Stump.Server.WorldServer.Game.Spells.Casts.Steamer
{
    [SpellCastHandler(24234)]
    [SpellCastHandler(24235)]
    public class TurretSpecialActivation : DefaultSpellCastHandler
    {
        public TurretSpecialActivation(SpellCastInformations cast)
            : base(cast)
        {
        }

        public override void Execute()
        {
            var specialSpellId = ResolveSpecialSpellId(Spell.Id);
            var turret = Caster as SummonedTurret;
            if (specialSpellId <= 0 || turret == null)
            {
                base.Execute();
                return;
            }

            turret.CastSpell(new SpellCastInformations(
                turret,
                new Spell(specialSpellId, ResolveSpecialSpellLevel(Spell.Id)),
                TargetedCell)
            {
                Force = true,
                Silent = true,
                ApFree = true
            });
        }

        private static int ResolveSpecialSpellId(int wrapperSpellId)
        {
            switch (wrapperSpellId)
            {
                case 24234:
                    return Ecoutille;
                case 24235:
                    return Mortier;
                default:
                    return 0;
            }
        }

        private static byte ResolveSpecialSpellLevel(int wrapperSpellId)
        {
            return wrapperSpellId == 24235 ? (byte)3 : (byte)1;
        }

        private const int Ecoutille = 13853;
        private const int Mortier = 29127;
    }
}
