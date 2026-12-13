using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Summon;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Summons
{
    [BrainIdentifier(5813)]
    public sealed class InformoBrain : Brain
    {
        public InformoBrain(AIFighter fighter)
            : base(fighter)
        {
        }

        public override void Play()
        {
            var informo = Fighter as SummonedMonster;
            if (informo == null)
                return;

            var spellId = informo.InformoAscendantSpellId;
            if (spellId == 0)
                spellId = ResolveCompanionFallback(informo.Summoner);

            var spell = spellId == 0 ? null : informo.GetSpell(spellId);
            if (spell == null
                || Fighter.AP < spell.CurrentSpellLevel.ApCost
                || Fighter.CanCastSpell(spell, Fighter.Cell) != SpellCastResult.OK)
                return;

            Fighter.CastSpell(spell, Fighter.Cell);
        }

        private static int ResolveCompanionFallback(FightActor summoner)
        {
            var companion = summoner as CompanionActor;
            if (companion == null || companion.Breed != PlayableBreedEnum.Osamodas)
                return 14159;

            switch (AdventurerElementResolver.Resolve(companion.Stats, companion.ForcedElement))
            {
                case AdventurerElement.Earth:
                    return OsamodasSummonChargeRules.GetAscendantSpellId(OsamodasSummonFamily.Bouftou);
                case AdventurerElement.Water:
                    return OsamodasSummonChargeRules.GetAscendantSpellId(OsamodasSummonFamily.Crapaud);
                case AdventurerElement.Fire:
                    return OsamodasSummonChargeRules.GetAscendantSpellId(OsamodasSummonFamily.Dragonnet);
                case AdventurerElement.Air:
                    return OsamodasSummonChargeRules.GetAscendantSpellId(OsamodasSummonFamily.Tofu);
                default:
                    return 14159;
            }
        }
    }
}
