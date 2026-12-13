using System;

namespace Stump.DofusProtocol.Enums {
    /// <summary>
    /// Bit flags representing target types in spell effect targetMask strings.
    /// Each flag maps to a single-character letter in the protocol.
    /// Convention: lowercase = ally, UPPERCASE = enemy.
    /// Multiple flags combine via OR to form composite masks (e.g. 'g' = all allies except self).
    /// See: Docs/protocol/SPELL_EFFECT_PROTOCOL.md
    /// Client source: Client/src/damageCalculation/spellManagement/SpellManager.as (isSelectedByMask)
    /// </summary>
    [Flags]
    public enum SpellTargetType {
        NONE = 0,

        // ──────────── SELF ────────────

        /// <summary>'C' — Lanceur uniquement (personne d'autre). Exclusif.</summary>
        SELF_ONLY = 0x80000, // C

        /// <summary>'c' — Lanceur inclus dans un groupe d'alliés.</summary>
        SELF = 0x1, // c

        // ──────────── ALLIES ────────────

        /// <summary>'s' — Invocations-monstre alliées (Tofu, Chaferfu, etc.).</summary>
        ALLY_MONSTER_SUMMON = 0x2, // s

        /// <summary>'j' — Toutes invocations alliées (monstre + non-monstre).</summary>
        ALLY_SUMMON = 0x4, // j

        /// <summary>'i' — Invocations non-monstre alliées (glyphes, pièges statiques).</summary>
        ALLY_NON_MONSTER_SUMMON = 0x8, // i

        /// <summary>'d' — Compagnons alliés (système compagnon PvM).</summary>
        ALLY_COMPANION = 0x10, // d

        /// <summary>'m' — Monstres alliés (PvM, non-invocations).</summary>
        ALLY_MONSTER = 0x20, // m

        /// <summary>'h' — Invocateur allié (le joueur qui a invoqué une créature).</summary>
        ALLY_SUMMONER = 0x40, // h

        /// <summary>'l' — Joueurs alliés (humains uniquement).</summary>
        ALLY_PLAYER = 0x80, // l

        /// <summary>
        /// 'g' — Tous alliés SAUF le lanceur.
        /// Combine: ALLY_MONSTER_SUMMON | ALLY_SUMMON | ALLY_NON_MONSTER_SUMMON |
        ///          ALLY_COMPANION | ALLY_MONSTER | ALLY_PLAYER
        /// Usage typique: soins/buffs d'équipe sans s'auto-cibler.
        /// </summary>
        ALLY_ALL_EXCEPT_SELF = ALLY_MONSTER_SUMMON | ALLY_SUMMON | ALLY_NON_MONSTER_SUMMON |
        ALLY_COMPANION | ALLY_COMPANION | ALLY_MONSTER | ALLY_PLAYER, // g

        /// <summary>
        /// 'a' — Tous alliés Y COMPRIS le lanceur.
        /// Combine: SELF | tous les flags alliés.
        /// Usage typique: soins de zone incluant le lanceur.
        /// </summary>
        ALLY_ALL = SELF | ALLY_MONSTER_SUMMON | ALLY_SUMMON | ALLY_NON_MONSTER_SUMMON |
        ALLY_COMPANION | ALLY_COMPANION | ALLY_MONSTER | ALLY_PLAYER, // a

        // ──────────── ENNEMIS ────────────

        /// <summary>'S' — Invocations-monstre ennemies.</summary>
        ENEMY_MONSTER_SUMMON = 0x100, // S

        /// <summary>'J' — Toutes invocations ennemies.</summary>
        ENEMY_SUMMON = 0x200, // J

        /// <summary>'I' — Invocations non-monstre ennemies.</summary>
        ENEMY_NON_MONSTER_SUMMON = 0x400, // I

        /// <summary>'D' — Compagnons ennemis.</summary>
        ENEMY_COMPANION = 0x800, // D

        /// <summary>'M' — Monstres ennemis (non-invocations).</summary>
        ENEMY_MONSTER = 0x1000, // M

        /// <summary>'H' — Type ennemi inconnu (réservé Ankama, usage rare).</summary>
        ENEMY_UNKN_1 = 0x2000, // H

        /// <summary>'L' — Joueurs ennemis (humains uniquement).</summary>
        ENEMY_PLAYER = 0x4000, // L

        /// <summary>
        /// 'A' — Tous ennemis.
        /// Combine: ENEMY_MONSTER_SUMMON | ENEMY_SUMMON | ENEMY_NON_MONSTER_SUMMON |
        ///          ENEMY_COMPANION | ENEMY_MONSTER | ENEMY_UNKN_1 | ENEMY_PLAYER
        /// </summary>
        ENEMY_ALL = ENEMY_MONSTER_SUMMON | ENEMY_SUMMON | ENEMY_NON_MONSTER_SUMMON |
        ENEMY_COMPANION | ENEMY_COMPANION | ENEMY_MONSTER | ENEMY_UNKN_1 | ENEMY_PLAYER // A
    }
}
