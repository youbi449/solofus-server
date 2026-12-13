using System;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.Alliances;
using Stump.Server.WorldServer.Game.Actors.Look;
using Stump.Server.WorldServer.Game.Actors.RolePlay;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Game.Maps.Pathfinding;

namespace Stump.Server.WorldServer.Game.Alliances.Prisms
{
    /// <summary>Etats du prisme (PrismStateEnum du client 2.73).</summary>
    public static class PrismState
    {
        public const sbyte Normal = 0;
        public const sbyte Weakened = 1;
        public const sbyte Vulnerable = 2;
        public const sbyte Protected = 3;
        public const sbyte Inhibited = 4;
    }

    /// <summary>
    /// Prisme d'alliance pose sur une carte : acteur fixe (GameRolePlayPrismInformations) qui revendique toute sa sous-zone.
    /// </summary>
    public class PrismNpc : NamedActor
    {
        /// <summary>Squelette du monstre « Prisme d'alliance » (monsters_templates 3451).</summary>
        public const int PrismBones = 2211;

        readonly int m_contextId;
        ActorLook m_look;

        public PrismNpc(AlliancePrismRecord record, Alliance alliance, ObjectPosition position, int contextId)
        {
            Record = record;
            Alliance = alliance;
            Position = position;
            m_contextId = contextId;
        }

        public AlliancePrismRecord Record { get; }

        public Alliance Alliance { get; }

        public override int Id => m_contextId;

        public override string Name => "Prisme " + Alliance.Name;

        public int SubAreaId => Record.SubAreaId;

        /// <summary>Combat en cours contre ce prisme (un seul a la fois).</summary>
        public Fights.FightPvPr Fight { get; set; }

        public sbyte State => Record.State;

        public override ActorLook Look => m_look ?? RefreshLook();

        public ActorLook RefreshLook()
        {
            var emblem = Alliance.Record;
            m_look = new ActorLook { BonesID = PrismBones };
            m_look.AddColor(1, System.Drawing.Color.FromArgb(emblem.SymbolColor));
            m_look.AddColor(2, System.Drawing.Color.FromArgb(emblem.BackgroundColor));
            return m_look;
        }

        public override bool StartMove(Path movementPath) => false;

        public void SetState(sbyte state, long nextEvolutionDate = 0)
        {
            Record.State = state;
            Record.NextEvolutionDate = nextEvolutionDate;
            Record.IsDirty = true;
        }

        // ---- reseau ---------------------------------------------------------------------------------

        /// <summary>Etat vu par un membre de l'alliance : modules et cristaux compris (jamais poses pour l'instant).</summary>
        PrismInformation GetInsiderInformation() => new AllianceInsiderPrismInformation
        {
            State = Record.State,
            PlacementDate = Record.PlacementDate,
            NuggetsCount = Record.NuggetsCount,
            Durability = Record.Durability,
            NextEvolutionDate = Record.NextEvolutionDate,
            ModuleObject = new ObjectItem(0, 0, new ObjectEffect[0], 0, 0),
            ModuleType = -1,
            CristalObject = new ObjectItem(0, 0, new ObjectEffect[0], 0, 0),
            CristalType = -1,
            CristalNumberLeft = 0,
        };

        PrismInformation GetOutsiderInformation() => new AlliancePrismInformation
        {
            State = Record.State,
            PlacementDate = Record.PlacementDate,
            NuggetsCount = Record.NuggetsCount,
            Durability = Record.Durability,
            NextEvolutionDate = Record.NextEvolutionDate,
            Alliance = Alliance.GetInformation(),
        };

        public PrismInformation GetInformation(bool insider) => insider ? GetInsiderInformation() : GetOutsiderInformation();

        public PrismGeolocalizedInformation GetGeolocalized(bool insider) => new PrismGeolocalizedInformation(
            (ushort)Record.SubAreaId, (uint)Record.AllianceId,
            (short)Position.Map.Position.X, (short)Position.Map.Position.Y, Position.Map.Id, GetInformation(insider));

        public override GameContextActorInformations GetGameContextActorInformations(Character character)
        {
            return new GameRolePlayPrismInformations(Id, Look.GetEntityLook(), GetEntityDispositionInformations(),
                GetInformation(character != null && character.AllianceMember != null && character.AllianceMember.Alliance == Alliance));
        }
    }
}
