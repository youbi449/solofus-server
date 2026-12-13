using System.Collections.Generic;
using System.Collections.ObjectModel;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Rotations;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers
{
    public sealed class AdventurerScriptRegistry
    {
        private static readonly AdventurerScriptRegistry s_instance = new AdventurerScriptRegistry();
        private readonly Dictionary<PlayableBreedEnum, BreedRotationBook> m_books;

        private AdventurerScriptRegistry()
        {
            Generic = new GenericBreedRotationBook();
            m_books = new Dictionary<PlayableBreedEnum, BreedRotationBook>
            {
                { PlayableBreedEnum.Cra, new CraRotationBook() },
                { PlayableBreedEnum.Ecaflip, new EcaflipRotationBook() },
                { PlayableBreedEnum.Eliotrope, new EliotropeRotationBook() },
                { PlayableBreedEnum.Eniripsa, new EniripsaRotationBook() },
                { PlayableBreedEnum.Enutrof, new EnutrofRotationBook() },
                { PlayableBreedEnum.Feca, new FecaRotationBook() },
                { PlayableBreedEnum.Huppermage, new HuppermageRotationBook() },
                { PlayableBreedEnum.Iop, new IopRotationBook() },
                { PlayableBreedEnum.Osamodas, new OsamodasRotationBook() },
                { PlayableBreedEnum.Ouginak, new OuginakRotationBook() },
                { PlayableBreedEnum.Pandawa, new PandawaRotationBook() },
                { PlayableBreedEnum.Roublard, new RoublardRotationBook() },
                { PlayableBreedEnum.Sacrieur, new SacrieurRotationBook() },
                { PlayableBreedEnum.Sadida, new SadidaRotationBook() },
                { PlayableBreedEnum.Sram, new SramRotationBook() },
                { PlayableBreedEnum.Steamer, new SteamerRotationBook() },
                { PlayableBreedEnum.Xelor, new XelorRotationBook() },
                { PlayableBreedEnum.Zobal, new ZobalRotationBook() },
                { PlayableBreedEnum.Forgelance, new ForgelanceRotationBook() }
            };
        }

        public static AdventurerScriptRegistry Instance => s_instance;

        public BreedRotationBook Generic { get; }

        public ReadOnlyDictionary<PlayableBreedEnum, BreedRotationBook> Books =>
            new ReadOnlyDictionary<PlayableBreedEnum, BreedRotationBook>(m_books);

        public BreedRotationBook Resolve(PlayableBreedEnum breed)
        {
            BreedRotationBook book;
            return m_books.TryGetValue(breed, out book) ? book : Generic;
        }
    }
}
