using System.Collections.Generic;
using System.Collections.ObjectModel;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies
{
    public sealed class AdventurerBreedPolicyRegistry
    {
        public static readonly AdventurerBreedPolicyRegistry Instance = new AdventurerBreedPolicyRegistry();

        private readonly IReadOnlyDictionary<PlayableBreedEnum, IAdventurerBreedPolicy> m_policies;

        private AdventurerBreedPolicyRegistry()
        {
            var policies = new Dictionary<PlayableBreedEnum, IAdventurerBreedPolicy>
            {
                { PlayableBreedEnum.Cra, new CraAdventurerPolicy() },
                { PlayableBreedEnum.Iop, new IopAdventurerPolicy() },
                { PlayableBreedEnum.Sacrieur, new SacrieurAdventurerPolicy() },
                { PlayableBreedEnum.Feca, new FecaAdventurerPolicy() },
                { PlayableBreedEnum.Eniripsa, new EniripsaAdventurerPolicy() },
                { PlayableBreedEnum.Enutrof, new EnutrofAdventurerPolicy() },
                { PlayableBreedEnum.Sram, new SramAdventurerPolicy() },
                { PlayableBreedEnum.Roublard, new RoublardAdventurerPolicy() },
                { PlayableBreedEnum.Eliotrope, new EliotropeAdventurerPolicy() },
                { PlayableBreedEnum.Xelor, new XelorAdventurerPolicy() },
                { PlayableBreedEnum.Pandawa, new PandawaAdventurerPolicy() },
                { PlayableBreedEnum.Steamer, new SteamerAdventurerPolicy() },
                { PlayableBreedEnum.Osamodas, new OsamodasAdventurerPolicy() },
                { PlayableBreedEnum.Sadida, new SadidaAdventurerPolicy() },
                { PlayableBreedEnum.Zobal, new ZobalAdventurerPolicy() },
                { PlayableBreedEnum.Ecaflip, new EcaflipAdventurerPolicy() },
                { PlayableBreedEnum.Huppermage, new HuppermageAdventurerPolicy() },
                { PlayableBreedEnum.Ouginak, new OuginakAdventurerPolicy() },
                { PlayableBreedEnum.Forgelance, new ForgelanceAdventurerPolicy() }
            };

            m_policies = new ReadOnlyDictionary<PlayableBreedEnum, IAdventurerBreedPolicy>(policies);
        }

        public IAdventurerBreedPolicy Resolve(PlayableBreedEnum breed)
        {
            IAdventurerBreedPolicy policy;
            return m_policies.TryGetValue(breed, out policy) ? policy : new GenericAdventurerPolicy(breed);
        }
    }
}
