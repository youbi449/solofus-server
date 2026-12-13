using System;
using System.Collections.Generic;

namespace Stump.Server.WorldServer.Game.Spells.Contracts
{
    public sealed class SpellContractProviderRegistry
    {
        private static readonly Lazy<SpellContractProviderRegistry> s_instance =
            new Lazy<SpellContractProviderRegistry>(() => new SpellContractProviderRegistry());

        private readonly Dictionary<string, ISpellContractProvider> m_providers =
            new Dictionary<string, ISpellContractProvider>(StringComparer.Ordinal);

        public static SpellContractProviderRegistry Instance => s_instance.Value;

        private SpellContractProviderRegistry()
        {
            Register(new ExplicitCustomHandlerContractProvider(
                "Fusion",
                "Osamodas animal-link fusion delegates to declared sub-spells and suppresses direct StatsBuff handlers.",
                new[] { "Target must match one of the declared animal-family or self target masks." },
                new[] { "Applies/removes fusion states through declared sub-spells.", "May consume an owned summon through declared kill effects." },
                new[] { "No eligible owned summon for the selected family.", "Caster already has the resulting fusion state." },
                new[] { "spell:26|fusion-state|caster" }));
            Register(new ExplicitCustomHandlerContractProvider(
                "KillSummon",
                "Osamodas summon recall is a custom control spell over owned summons.",
                new[] { "Target must be an owned summon allowed by the declared target masks." },
                new[] { "Consumes or recalls the selected summon according to declared effects." },
                new[] { "Target is not owned by caster.", "Target is not a summon." },
                new[] { "spell:37|owned-summon|target" }));
            Register(new ExplicitCustomHandlerContractProvider("Deplumage", "Osamodas Plucking uses its explicit handler while preserving declared effect targeting."));
            Register(new ExplicitCustomHandlerContractProvider("RoublabotCastHandler", "Roublard Boombot creation runs declared summon creation then initializes the summoned entity."));
            Register(new ExplicitCustomHandlerContractProvider("KickSpellCastHandler", "Roublard Kickback uses a custom displacement handler over declared effects."));
            Register(new ExplicitCustomHandlerContractProvider("Mimesis", "Roublard Mimesis uses a custom handler while preserving declared target constraints."));
            Register(new ExplicitCustomHandlerContractProvider("Boliche", "Zobal Boliche uses a custom push/damage handler over declared effects."));
            Register(new ExplicitCustomHandlerContractProvider("Brancard", "Pandawa Stretcher uses a custom movement/carry interaction handler."));
            Register(new ExplicitCustomHandlerContractProvider("Cascade", "Pandawa Waterfall uses a custom movement handler over declared effects."));
            Register(new ExplicitCustomHandlerContractProvider("Vertige", "Pandawa Vertigo uses a custom state/damage handler over declared effects."));
            Register(new ExplicitCustomHandlerContractProvider("ElementalShield", "Huppermage Elemental Shield uses a custom elemental-state defensive handler."));
            Register(new ExplicitCustomHandlerContractProvider("Espada", "Sacrieur Flying Sword uses a custom summon handler over declared effects."));
            Register(new ExplicitCustomHandlerContractProvider("Etire", "Eliotrope Stretch uses a custom portal movement handler."));
            Register(new ExplicitCustomHandlerContractProvider("StuporSpawn", "Eliotrope Stupor uses a custom portal/trap setup handler."));
            Register(new ExplicitCustomHandlerContractProvider("FateOfEcaflipCastHandler", "Ecaflip Fate uses a custom delayed damage/displacement handler."));
            Register(new ExplicitCustomHandlerContractProvider("FriendshipWordCastHandler", "Eniripsa Friendship Word uses a custom summon/heal handler."));
            Register(new ExplicitCustomHandlerContractProvider("Pendule", "Xelor Pendulum uses a custom telefrag/state handler."));
            Register(new ExplicitCustomHandlerContractProvider("Rampart", "Feca Rampart uses a custom protection handler."));
            Register(new ExplicitCustomHandlerContractProvider("Rekop", "Ecaflip Rekop uses a custom delayed damage handler."));
            Register(new ExplicitCustomHandlerContractProvider("SacrifiedDeadSpellCastHandler", "Sadida Tree uses a custom summon/setup handler."));
            Register(new ExplicitCustomHandlerContractProvider("TemporalDustCastHandler", "Xelor Temporal Dust uses a custom area/telefrag handler."));
            Register(new ExplicitCustomHandlerContractProvider("Trefle", "Ecaflip Clover uses a custom buff handler."));
            Register(new ExplicitCustomHandlerContractProvider(
                "Larcin",
                "Sram Larcin retargets declared self-centered effects to adjacent enemies so the D2O water damage and Chance steal apply.",
                new[] { "At least one enemy must be adjacent to the caster." },
                new[] { "Applies declared Chance steal and Water damage effects to adjacent enemies." },
                new[] { "No adjacent enemy around the caster." },
                new[] { "spell:9800|adjacent-enemy|caster" }));
        }

        public void Register(ISpellContractProvider provider)
        {
            if (provider == null || string.IsNullOrWhiteSpace(provider.HandlerType))
                throw new ArgumentException("Provider must expose an explicit handler type.", nameof(provider));

            m_providers[provider.HandlerType] = provider;
        }

        public bool TryDescribe(SpellMechanicalContract contract)
        {
            if (contract == null || !contract.HasCustomCastHandler)
                return false;

            contract.CustomHandlerContract = new CustomHandlerContract
            {
                HandlerType = contract.CustomCastHandlerType,
                Status = ContractVerificationStatus.Unresolved
            };

            ISpellContractProvider provider;
            if (string.IsNullOrWhiteSpace(contract.CustomCastHandlerType)
                || !m_providers.TryGetValue(contract.CustomCastHandlerType, out provider))
            {
                return false;
            }

            var context = new SpellContractProviderContext
            {
                SpellId = contract.SpellId,
                SpellName = contract.SpellName,
                CustomCastHandlerType = contract.CustomCastHandlerType,
                Contract = contract
            };
            provider.DescribeContract(new SpellContractBuilder(contract), context);
            return contract.CustomHandlerContract.Status == ContractVerificationStatus.HandlerProvided;
        }

        private sealed class ExplicitCustomHandlerContractProvider : ISpellContractProvider
        {
            private readonly string m_summary;
            private readonly string[] m_preconditions;
            private readonly string[] m_postconditions;
            private readonly string[] m_noEffectCases;
            private readonly string[] m_redundancyKeys;

            public ExplicitCustomHandlerContractProvider(
                string handlerType,
                string summary,
                string[] preconditions = null,
                string[] postconditions = null,
                string[] noEffectCases = null,
                string[] redundancyKeys = null)
            {
                HandlerType = handlerType;
                m_summary = summary;
                m_preconditions = preconditions ?? new string[0];
                m_postconditions = postconditions ?? new string[0];
                m_noEffectCases = noEffectCases ?? new string[0];
                m_redundancyKeys = redundancyKeys ?? new string[0];
            }

            public string HandlerType { get; }

            public void DescribeContract(SpellContractBuilder builder, SpellContractProviderContext context)
            {
                builder.CustomHandler.HandlerType = HandlerType;
                builder.MarkHandlerProvided(GetType().Name, m_summary);
                builder.AddTargetingRule("Declared target predicate remains authoritative unless a provider precondition narrows it.");

                foreach (var precondition in m_preconditions)
                    builder.AddPrecondition(precondition);
                foreach (var postcondition in m_postconditions)
                    builder.AddPostcondition(postcondition);
                foreach (var noEffectCase in m_noEffectCases)
                    builder.AddNoEffectCase(noEffectCase);
                foreach (var redundancyKey in m_redundancyKeys)
                    builder.AddRedundancyKey(redundancyKey);
            }
        }
    }
}
