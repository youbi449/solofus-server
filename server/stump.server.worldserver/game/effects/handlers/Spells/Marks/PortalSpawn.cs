using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Effects.Instances;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Fights.Triggers;
using Stump.Server.WorldServer.Game.Fights.Teams;
using System.Drawing;
using NLog;
using Stump.Server.WorldServer.Core.Network;
using Spell = Stump.Server.WorldServer.Game.Spells.Spell;
using Stump.Server.WorldServer.Game.Spells;
using Stump.Server.WorldServer.Game.Spells.Casts;
using System.Linq;
using Stump.Server.WorldServer.Handlers.Context;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells
{
    [EffectHandler((EffectsEnum)1181)]
    public class PortalSpawn : SpellEffectHandler
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public PortalSpawn(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical) : base(effect, caster, castHandler, targetedCell, critical)
        {
            SpellcastId = effect.Value;
        }
        public int SpellcastId;
        protected override bool InternalApply()
        {
            var portalout = Fight.GetTriggers().FirstOrDefault(x => x is Portal && x.ContainsCell(TargetedCell)) as Portal;
            if (portalout != null) return false;
            // SUCCESSFUL_TELEPORTAL is the internal SpellLevel id (5426),
            // not the SpellTemplate id. Resolve the owning spell through the
            // level record before constructing the runtime Spell.
            var portalSpellLevel = SpellManager.Instance.GetSpellLevel((int)SpellIdEnum.SUCCESSFUL_TELEPORTAL);
            var portalSpellTemplate = portalSpellLevel?.Spell;
            if (portalSpellTemplate == null || !SpellManager.Instance.GetSpellLevels(portalSpellTemplate).Any())
            {
                Logger.Error(
                    "Cannot find portal travel spell id = {0}, level = {1}. Casted Spell = {2}",
                    (int)SpellIdEnum.SUCCESSFUL_TELEPORTAL, 1,
                    Spell.Id);
                return false;
            }
            var spell = new Spell(portalSpellTemplate, 1);
            if (!Caster.Fight.PortalsManager.CanPortal(Caster.Team))
            {
                Caster.Fight.PortalsManager.RemoveFirstPortal(Caster.Team);
            }

            var portal = new Portal((short)Fight.PopNextTriggerId(), Caster, Spell, TargetedCell, Dice, EffectZone.ShapeType, 0, 0, GetColorByTeam(Caster.Team), spell);
            Fight.AddTriger(portal);
            {
                if (Fight.GetOneFighter(TargetedCell) != null)
                    portal.Trigger(Fight.GetOneFighter(TargetedCell));
                Fight.PortalsManager.RefreshClientsPortals();
            }
            return true;
        }

        private static Color GetColorByTeam(FightTeam team)
        {
            return team == team.Fight.ChallengersTeam ? Color.Red : Color.Blue;
        }
    }

    [EffectHandler((EffectsEnum)1183)]
    public class PortalDisable : SpellEffectHandler
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        public PortalDisable(EffectDice effect, FightActor caster, SpellCastHandler castHandler, Cell targetedCell, bool critical) : base(effect, caster, castHandler, targetedCell, critical)
        {

        }
        protected override bool InternalApply()
        {
            var portalout = Fight.GetTriggers().Where(x => x is Portal && AffectedCells.Contains(x.CenterCell));
            foreach(var port in portalout)
            {
                if (port != null)
                {
                    var portal = port as Portal;
                    if (portal.Caster.Team == Caster.Team)
                    {
                        portal.IsNeutral = true;
                        portal.Disable();
                    }
                }
            }
            
            Fight.PortalsManager.RefreshClientsPortals();
            return true;
        }
    }
}
