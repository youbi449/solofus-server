using System;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Spells.Semantics;

namespace Stump.Server.WorldServer.Game.Population
{
    /// <summary>
    /// Compact population occupant that lives off-map until a player observes its map.
    /// </summary>
    public sealed class PopulationGhost
    {
        public int Id { get; set; }
        public int MapId { get; set; }
        public short CellId { get; set; }
        public DirectionsEnum Direction { get; set; }
        public string Name { get; set; }
        public sbyte BreedId { get; set; }
        public SexTypeEnum Sex { get; set; }
        public ushort Level { get; set; }
        public ElementType PreferredElement { get; set; }
        public int PaletteIndex { get; set; }
        public int HeadSkinIndex { get; set; }
        public PopulationProfileType ProfileType { get; set; }
        public string GuildName { get; set; }
        public DateTime NextMoveUtc { get; set; }
        public int PreviousMapId { get; set; }
        public DateTime PreviousMapBlockedUntilUtc { get; set; }

        public static PopulationGhost FromLive(PopulationCharacter character)
        {
            if (character == null)
                return null;

            return new PopulationGhost
            {
                Id = character.Id,
                MapId = character.Map?.Id ?? 0,
                CellId = character.Cell?.Id ?? 0,
                Direction = character.Direction,
                Name = character.Name,
                BreedId = character.BreedId,
                Sex = character.Sex,
                Level = character.Level,
                PreferredElement = character.PreferredElement,
                PaletteIndex = character.PaletteIndex,
                HeadSkinIndex = character.HeadSkinIndex,
                ProfileType = character.ProfileType,
                GuildName = character.GuildName,
                NextMoveUtc = character.NextMoveDate == DateTime.MaxValue
                    ? DateTime.UtcNow
                    : character.NextMoveDate.ToUniversalTime(),
                PreviousMapId = character.PreviousMapId,
                PreviousMapBlockedUntilUtc = character.PreviousMapBlockedUntilUtc,
            };
        }
    }
}
