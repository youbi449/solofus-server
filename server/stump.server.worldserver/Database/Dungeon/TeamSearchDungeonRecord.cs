using Stump.ORM;
using Stump.ORM.SubSonic.SQLGeneration.Schema;

namespace Stump.Server.WorldServer.Database.Dungeon
{
    public class TeamSearchDungeonRelator
    {
        public static string FetchQuery = "SELECT * FROM team_search_dungeons";
    }

    /// <summary>Donjon connu du client 2.73 (Dungeons.d2o) : seuls ces identifiants sont acceptés par la recherche d'équipe.</summary>
    [TableName("team_search_dungeons")]
    public class TeamSearchDungeonRecord
    {
        [PrimaryKey("Id", false)]
        public int Id { get; set; }

        public int OptimalPlayerLevel { get; set; }
    }
}
