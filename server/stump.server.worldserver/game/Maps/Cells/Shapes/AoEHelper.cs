using Stump.Server.WorldServer.Database.World;

namespace Stump.Server.WorldServer.Game.Maps.Cells.Shapes
{
    /// <summary>
    /// Classe utilitaire pour sécuriser les accès aux cellules dans les calculs AoE.
    /// Évite les IndexOutOfRangeException en vérifiant à la fois les coordonnées et les limites du tableau.
    /// </summary>
    public static class AoEHelper
    {
        /// <summary>
        /// Obtient une cellule de manière sécurisée en vérifiant les limites de coordonnées ET du tableau.
        /// </summary>
        /// <param name="map">La carte contenant les cellules</param>
        /// <param name="x">Coordonnée X</param>
        /// <param name="y">Coordonnée Y</param>
        /// <returns>La cellule si elle existe et est valide, null sinon</returns>
        public static Cell GetSafeCell(Map map, int x, int y)
        {
            // Vérification correcte des limites pour la grille isométrique Dofus
            if (!MapPoint.IsInMap(x, y))
                return null;

            // Calcul de l'index de cellule
            var cellId = MapPoint.CoordToCellId(x, y);

            // Vérification que l'index est dans les limites du tableau réel
            if (cellId < 0 || cellId >= map.Cells.Length)
                return null;

            // Retour de la cellule (peut être null si la cellule n'existe pas)
            return map.Cells[cellId];
        }
    }
}