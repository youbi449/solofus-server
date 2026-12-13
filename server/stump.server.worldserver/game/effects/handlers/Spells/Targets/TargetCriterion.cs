using System;
using System.Collections.Generic;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Game.Actors.Fight;

namespace Stump.Server.WorldServer.Game.Effects.Handlers.Spells.Targets
{
    /// <summary>
    /// Parses and evaluates single-character target criteria from the protocol targetMask string.
    /// A targetMask is composed of two kinds of characters:
    ///   1. Target type letters (a, A, g, C, etc.) — mapped via m_targetsMapping → SpellTargetType flags
    ///   2. Criteria letters (e, E, f, v, U, K, etc.) — parsed here into TargetCriterion subclasses
    /// 
    /// Format: [*]{letter}[{numeric_param}]
    ///   - Prefix '*' = check applies to the CASTER instead of the target
    ///   - Numeric param (optional) = state ID, monster ID, breed ID, or life %
    /// 
    /// See: Docs/protocol/SPELL_EFFECT_PROTOCOL.md
    /// Client source: Client/src/damageCalculation/spellManagement/SpellManager.as (passMaskExclusion)
    /// </summary>
    public abstract class TargetCriterion
    {
        /// <summary>
        /// Maps single-character target type letters to SpellTargetType bit flags.
        /// Convention: lowercase = ally, UPPERCASE = enemy.
        /// These are "inclusion" masks — they define WHICH fighters are eligible targets.
        /// </summary>
        static readonly Dictionary<char, SpellTargetType> m_targetsMapping = new Dictionary<char, SpellTargetType>
        {
            {'C', SpellTargetType.SELF_ONLY},       // Lanceur uniquement (exclusif)
            {'c', SpellTargetType.SELF},             // Lanceur (dans un groupe)

            {'s', SpellTargetType.ALLY_MONSTER_SUMMON},      // Invocations-monstre alliees
            {'j', SpellTargetType.ALLY_SUMMON},              // Toutes invocations alliees
            {'i', SpellTargetType.ALLY_NON_MONSTER_SUMMON},  // Invocations non-monstre alliees
            {'d', SpellTargetType.ALLY_COMPANION},           // Compagnons allies
            {'m', SpellTargetType.ALLY_MONSTER},             // Monstres allies (non-invocations)
            {'h', SpellTargetType.ALLY_SUMMONER},            // Invocateur allie
            {'l', SpellTargetType.ALLY_PLAYER},              // Joueurs allies

            {'a', SpellTargetType.ALLY_ALL},                 // Tous allies (y compris soi)
            {'g', SpellTargetType.ALLY_ALL_EXCEPT_SELF},     // Tous allies SAUF le lanceur

            {'S', SpellTargetType.ENEMY_MONSTER_SUMMON},     // Invocations-monstre ennemies
            {'J', SpellTargetType.ENEMY_SUMMON},             // Toutes invocations ennemies
            {'I', SpellTargetType.ENEMY_NON_MONSTER_SUMMON}, // Invocations non-monstre ennemies
            {'D', SpellTargetType.ENEMY_COMPANION},          // Compagnons ennemis
            {'M', SpellTargetType.ENEMY_MONSTER},            // Monstres ennemis
            {'H', SpellTargetType.ENEMY_UNKN_1},             // Type ennemi inconnu (reserve Ankama)
            {'L', SpellTargetType.ENEMY_PLAYER},             // Joueurs ennemis

            {'A', SpellTargetType.ENEMY_ALL},                // Tous ennemis
        };

        public abstract bool IsTargetValid(FightActor actor, SpellEffectHandler handler);

        public virtual bool IsDisjonction => true;

        public virtual bool CheckWhenExecute => false;

        /// <summary>
        /// Parses a criterion string into a typed TargetCriterion instance.
        /// 
        /// Format: [*]{letter}[{param}]
        ///   '*' prefix → caster=true (check the caster, not the target)
        ///   letter     → criterion type (see switch below)
        ///   param      → optional numeric argument
        /// </summary>
        public static TargetCriterion ParseCriterion(string str)
        {
            try
            {
                // '*' prefix: criterion applies to caster instead of target
                // Ex: "*B2" = caster is NOT breed 2, "*e10" = caster has state 10
                var caster = str[0] == '*';

                if (caster)
                    str = str.Remove(0, 1);

                if (m_targetsMapping.ContainsKey(str[0]))
                {
                    return new TargetTypeCriterion(m_targetsMapping[str[0]], caster);
                }

                switch(str[0])
                {
                    // 'e' + stateId: target does NOT have state N (ex: "e5" = not Pesanteur)
                    case 'e':
                        return new StateCriterion(int.Parse(str.Remove(0, 1)), caster, false);
                    // 'E' + stateId: target HAS state N (ex: "E5" = has Pesanteur)
                    case 'E':
                        return new StateCriterion(int.Parse(str.Remove(0, 1)), caster, true);
                    // 'f' + monsterId: target is NOT monster N (ex: "f12")
                    case 'f':
                        return new MonsterCriterion(int.Parse(str.Remove(0, 1)), caster, false);
                    // 'F' + monsterId: target IS monster N (ex: "F12" = is monster ID 12)
                    case 'F':
                        return new MonsterCriterion(int.Parse(str.Remove(0, 1)), caster, true);
                    // 'v' + percent: target life > N% (ex: "v50" = HP > 50%)
                    case 'v':
                        return new LifeCriterion(int.Parse(str.Remove(0, 1)), true);
                    // 'V' + percent: target life < N% (ex: "V50" = HP < 50%)
                    case 'V':
                        return new LifeCriterion(int.Parse(str.Remove(0, 1)), false);
                    // 'K': target is being carried (carry/throw mechanic)
                    case 'K':
                        return new CarriedCriterion();
                    // 'R': target is near a portal (Eliotrope)
                    case 'R':
                        return new PortalCriterion();
                    // 'r': target is NOT near a portal
                    case 'r':
                        return new NoPortalCriterion();
                    // 'T': target can be telefragged
                    case 'T':
                        return new TelefragCriterion();
                    // 'P': target IS a summoner
                    case 'P':
                        return new SummonerCriterion(true);
                    // 'p': target is NOT a summoner
                    case 'p':
                        return new SummonerCriterion(false);
                    // 'q': fighter still has a free summon slot
                    case 'q':
                        return new SummonCapacityCriterion(caster, true);
                    // 'Q': fighter has reached its summon limit
                    case 'Q':
                        return new SummonCapacityCriterion(caster, false);
                    // 'U': target was just summoned this turn
                    case 'U':
                        return new JustSummonedCriterion();
                    // 'u' is present in a few 2.73 masks but SpellManager does
                    // not include it in either target types or exclusive masks.
                    case 'u':
                        return new ClientIgnoredCriterion('u');
                    // 'b' + breedId: target is NOT breed N (ex: "b1")
                    case 'b':
                        return new BreedCriterion(int.Parse(str.Remove(0, 1)), caster, false);
                    // 'B' + breedId: target IS breed N (ex: "B1" = Feca)
                    case 'B':
                        return new BreedCriterion(int.Parse(str.Remove(0, 1)), caster, true);
                    // 'O': target IS the last attacker
                    case 'O':
                        return new LastAttackerCriterion(true);
                    // 'o': target is NOT the last attacker
                    case 'o':
                        return new LastAttackerCriterion(false);
                }

                return new UnknownCriterion(str);
            }
            catch(Exception ex)
            {
                throw new Exception("Invalid target criterion : " + str, ex);
            }
        }
    }
}
