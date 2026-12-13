using System;
using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database;
using Stump.Server.WorldServer.Database.World;

namespace Stump.Server.WorldServer.Game.Maps.Cells.Shapes
{
    /// <summary>
    /// Dofus raw-zone shape 'R'. The target cell is the near edge of an
    /// oriented rectangle. Radius is the half-width and MinRadius is the
    /// forward depth, so R1,3 covers 3 cells by 4 cells.
    /// </summary>
    public class Rectangle : IShape
    {
        public Rectangle(byte minRadius, byte radius)
        {
            MinRadius = Math.Max((byte)1, minRadius);
            Radius = Math.Max((byte)1, radius);
            Direction = DirectionsEnum.DIRECTION_SOUTH_EAST;
        }

        public uint Surface => ((uint)Radius * 2 + 1) * ((uint)MinRadius + 1);

        public byte MinRadius { get; set; }

        public DirectionsEnum Direction { get; set; }

        public byte Radius { get; set; }

        public Cell[] GetCells(Cell centerCell, Map map)
        {
            var center = new MapPoint(centerCell);
            var result = new List<Cell>();
            var width = Radius * 2 + 1;

            for (var forward = 0; forward <= MinRadius; forward++)
            {
                for (var lateral = 0; lateral < width; lateral++)
                {
                    var offset = lateral - width / 2;
                    int x;
                    int y;

                    switch (Direction)
                    {
                        case DirectionsEnum.DIRECTION_SOUTH_WEST:
                            x = center.X + offset;
                            y = center.Y - forward;
                            break;
                        case DirectionsEnum.DIRECTION_NORTH_WEST:
                            x = center.X - forward;
                            y = center.Y + offset;
                            break;
                        case DirectionsEnum.DIRECTION_NORTH_EAST:
                            x = center.X + offset;
                            y = center.Y + forward;
                            break;
                        default:
                            // The client uses the south-east branch for any
                            // direction other than SW/NW/NE.
                            x = center.X + forward;
                            y = center.Y + offset;
                            break;
                    }

                    var cell = AoEHelper.GetSafeCell(map, x, y);
                    if (cell != null)
                        result.Add(cell);
                }
            }

            return result.ToArray();
        }
    }
}
