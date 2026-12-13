using System.Collections.Generic;
using System.Collections.ObjectModel;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics
{
    public sealed class AdventurerMechanicRegistry
    {
        public static readonly AdventurerMechanicRegistry Instance = new AdventurerMechanicRegistry();

        private readonly IReadOnlyDictionary<PlayableBreedEnum, IBreedMechanicAdvisor> m_advisors;

        private AdventurerMechanicRegistry()
        {
            var advisors = new Dictionary<PlayableBreedEnum, IBreedMechanicAdvisor>
            {
                { PlayableBreedEnum.Roublard, new RoublardBombAdvisor() },
                { PlayableBreedEnum.Huppermage, new HuppermageRuneAdvisor() },
                { PlayableBreedEnum.Steamer, new SteamerTurretAdvisor() },
                { PlayableBreedEnum.Feca, new FecaGlyphAdvisor() },
                { PlayableBreedEnum.Iop, new IopBoostAdvisor() },
                { PlayableBreedEnum.Sram, new SramTrapAdvisor() },
                { PlayableBreedEnum.Cra, new CraBeaconAdvisor() },
                { PlayableBreedEnum.Eniripsa, new EniripsaLapinoAdvisor() },
                { PlayableBreedEnum.Enutrof, new EnutrofSummonAdvisor() },
                { PlayableBreedEnum.Sadida, new SadidaMechanicAdvisor() },
                { PlayableBreedEnum.Sacrieur, new SacrieurMechanicAdvisor() },
                { PlayableBreedEnum.Pandawa, new PandawaMechanicAdvisor() },
                { PlayableBreedEnum.Xelor, new XelorTelefragAdvisor() },
                { PlayableBreedEnum.Eliotrope, new EliotropePortalAdvisor() },
                { PlayableBreedEnum.Forgelance, new ForgelanceMechanicAdvisor() }
            };

            m_advisors = new ReadOnlyDictionary<PlayableBreedEnum, IBreedMechanicAdvisor>(advisors);
        }

        public IBreedMechanicAdvisor Resolve(PlayableBreedEnum breed)
        {
            IBreedMechanicAdvisor advisor;
            return m_advisors.TryGetValue(breed, out advisor) ? advisor : null;
        }
    }
}
