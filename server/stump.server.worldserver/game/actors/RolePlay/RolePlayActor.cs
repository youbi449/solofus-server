using System;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Database.World;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Actors.RolePlay
{
    public abstract class RolePlayActor : ContextActor
    {
        public event Action<RolePlayActor, Map> EnterMap;
        public event Action<RolePlayActor, SubArea> ChangeSubArea;

        public virtual void OnEnterMap(Map map)
        {
            if (LastMap == null || LastMap.SubArea != map.SubArea)
            {
                OnChangeSubArea(map.SubArea);
            }

            EnterMap?.Invoke(this, map);
        }
        public virtual void OnChangeSubArea(SubArea subArea)
        {
            ChangeSubArea?.Invoke(this, subArea);
        }

        public event Action<RolePlayActor, Map> LeaveMap;
        public virtual void OnLeaveMap(Map map)
        {
            var handler = LeaveMap;
            if (handler != null) handler(this, map);
        }

        #region Network

        public override GameContextActorInformations GetGameContextActorInformations(Character character)
        {
            return new GameRolePlayActorInformations(Id, Look.GetEntityLook(), GetEntityDispositionInformations());
        }

        #endregion

        #region Actions

        #region Teleport

        public event Action<ContextActor, ObjectPosition> Teleported;

        protected virtual void OnTeleported(ObjectPosition position)
        {
            var handler = Teleported;
            if (handler != null) handler(this, position);
        }

        protected override void OnInstantMoved(Cell cell)
        {
            Map.Clients.Send(new TeleportOnSameMapMessage(Id, (ushort)cell.Id));

            base.OnInstantMoved(cell);
        }

        public virtual bool Teleport(MapNeighbour mapNeighbour)
        {
            var neighbour = Position.Map.GetNeighbouringMap(mapNeighbour);

            if (neighbour == null)
                return false;

            var character = this as Character;
            if(character != null)
            if (character.Area.Id == 42 && character.IsInIncarnation && neighbour.SubArea.Id != character.SubArea.Id)
            {
                return false;
            }

            var cell = Position.Map.GetCellAfterChangeMap(Position.Cell.Id, mapNeighbour);

            if (cell < 0 || cell >= 560)
            {
                logger.Error("Cell {0} out of range, current={1} neighbour={2}", cell, Cell.Id, mapNeighbour);
                return false;
            }

            var destinationCell = ResolveScrollMapDestinationCell(neighbour, cell, mapNeighbour);
            if (destinationCell == null)
                return false;

            var destination = new ObjectPosition(neighbour,
                destinationCell, Position.Direction);

            return Teleport(destination);
        }

        public virtual bool Teleport(Map mapScroll, MapNeighbour mapNeighbour)
        {
            var neighbour = mapScroll;

            if (neighbour == null)
                return false;

            var cell = Position.Map.GetCellAfterChangeMap(Position.Cell.Id, mapNeighbour);
            if (neighbour.Id == 154010883)
                cell = 370;
            if (cell < 0 || cell >= 560)
            {
                logger.Error("Cell {0} out of range, current={1} neighbour={2}", cell, Cell.Id, mapNeighbour);
                return false;
            }

            var destinationCell = ResolveMapChangeDestinationCell(neighbour, cell, mapNeighbour);
            if (destinationCell == null)
                return false;

            var destination = new ObjectPosition(neighbour,
                destinationCell, Position.Direction);

            return Teleport(destination);
        }

        private static Cell ResolveScrollMapDestinationCell(Map neighbour, short intendedCell, MapNeighbour mapNeighbour)
        {
            var destinationCell = ResolveMapChangeDestinationCell(neighbour, intendedCell, mapNeighbour);

            // Some scroll-action destinations are indoor maps without a walkable border.
            // In that case, use the first free cell near the middle of the map.
            return destinationCell ?? neighbour.GetFirstFreeCellNearMiddle();
        }

        private static Cell ResolveMapChangeDestinationCell(Map neighbour, short intendedCell, MapNeighbour mapNeighbour)
        {
            var destination = neighbour.Cells[intendedCell];
            if (neighbour.IsCellWalkable(destination))
                return destination;

            var fallbackBorder = GetFallbackBorder(mapNeighbour);
            var walkablePoint = MapPoint.GetBorderCells(fallbackBorder)
                .Select(point => neighbour.Cells[point.CellId])
                .Where(neighbour.IsCellWalkable)
                .Select(cell => new MapPoint(cell))
                .OrderBy(point => point.EuclideanDistanceTo(new MapPoint(destination)))
                .FirstOrDefault();

            return walkablePoint != null ? neighbour.Cells[walkablePoint.CellId] : null;
        }

        private static MapNeighbour GetFallbackBorder(MapNeighbour exitBorder)
        {
            // GetBorderCells uses the exit direction and already returns the
            // opposite visual border on the destination map.
            return exitBorder;
        }

        public virtual bool Teleport(Map map, Cell cell) => Teleport(new ObjectPosition(map, cell));

        public virtual bool Teleport(ObjectPosition destination, bool performCheck = true)
        {
            if (IsMoving())
                // A teleport interrupts the walk; completing its end cell can fire a map trigger.
                StopMove(Position);

            if (!CanChangeMap() && performCheck)
                return false;

            if (Position.Map == destination.Map)
                return MoveInstant(destination);

            NextMap = destination.Map;
            LastMap = Map;

            Position.Map.Leave(this);

            if (!NextMap.Area.IsRunning)
                NextMap.Area.Start();

            NextMap.Area.ExecuteInContext(() =>
                {
                    Position = destination.Clone();
                    Position.Map.Enter(this);

                    NextMap = null;
                    LastMap = null;

                    OnTeleported(Position);
                });

            return true;
        }

        public virtual bool CanChangeMap() => Map != null && Map.IsActor(this);

        #endregion

        #endregion

        protected override void OnDisposed()
        {
            if (Map != null && Map.IsActor(this))
            {
                Map.Area.ExecuteInContext(() =>
                {
                    if (Map != null && Map.IsActor(this))
                        Map.Leave(this);

                    base.OnDisposed();
                });
            }
            else
            {
                base.OnDisposed();
            }
        }
    }
}
