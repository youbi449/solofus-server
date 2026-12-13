namespace Stump.DofusProtocol.Enums {
    /// <summary>
    /// Zone shape codes for spell effects. Each value is the ASCII code of the character
    /// used in the rawZone string (first char). The client parses rawZone[0] as charCodeAt(0)
    /// then switches on these values to instantiate the correct zone geometry.
    /// See: Docs/protocol/SPELL_EFFECT_PROTOCOL.md
    /// Client source: Client/src/.../fight/managers/SpellZoneManager.as (getZone)
    /// </summary>
    public enum SpellShapeEnum {
        /// <summary>'X' (88) — Croix cardinale. Cross(minSize, size). 4 branches: N/S/E/O.</summary>
        X = 88,
        /// <summary>'L' (76) — Ligne droite depuis la cible. Line(size).</summary>
        L = 76,
        /// <summary>'T' (84) — Perpendiculaire (barre en T). Cross(0, size) avec onlyPerpendicular=true.</summary>
        T = 84,
        /// <summary>'P' (80) — Point (case unique). Cross(0, 0). Fallback par defaut.</summary>
        P = 80,
        /// <summary>'D' (68) — Demi-croix. Cross(0, size) sans rayon minimum.</summary>
        D = 68,
        /// <summary>'C' (67) — Losange ("cercle" Dofus). Lozenge(minSize, size).</summary>
        C = 67,
        /// <summary>'O' (79) — Anneau. Lozenge(size, size) : rayon min == rayon max.</summary>
        O = 79,
        /// <summary>'Q' (81) — Croix custom. Cross(min|1, size|1) : defauts a 1 si params absents.</summary>
        Q = 81,
        /// <summary>'R' (82) — Rectangle orienté. Rayon = demi-largeur, minRadius = profondeur.</summary>
        R = 82,
        /// <summary>'V' (86) — Cone (triangle ouvert). Cone(0, size).</summary>
        V = 86,
        /// <summary>'W' (87) — Carre sans coins. Square(0, size) avec diagonalFree=true.</summary>
        W = 87,
        /// <summary>'+' (43) — Croix diagonale. Cross(0, size) avec diagonal=true. Branches en X.</summary>
        plus = 43,
        /// <summary>'#' (35) — Croix diagonale avec rayon minimum. Cross(min, size) avec diagonal=true.</summary>
        sharp = 35,
        /// <summary>'*' (42) — Etoile 8 branches. Cross(0, size) avec allDirections=true. Cardinal + diagonal.</summary>
        star = 42,
        /// <summary>'/' (47) — Ligne diagonale. Line(size).</summary>
        slash = 47,
        /// <summary>'-' (45) — Barre diag-perp. Cross(0, size) onlyPerpendicular + diagonal.</summary>
        minus = 45,
        /// <summary>'G' (71) — Carre plein. Square(0, size). Inclut les diagonales.</summary>
        G = 71,
        /// <summary>'I' (73) — Anneau inverse (tout SAUF le cercle). Lozenge(size, 63). 63 = toute la map.</summary>
        I = 73,
        /// <summary>'U' (85) — Demi-losange. HalfLozenge(0, size).</summary>
        U = 85,
        /// <summary>'A' (65) — Carte entiere. Lozenge(0, 63) si !ignoreShapeA.</summary>
        A = 65,
        /// <summary>'a' (97) — Carte entiere (alias de A). Lozenge(0, 63).</summary>
        a = 97,
        /// <summary>'B' (66) — Reserve. Usage rare dans le protocole.</summary>
        B = 66,
        /// <summary>'Z' (90) — Reserve. Usage rare dans le protocole.</summary>
        Z = 90,
        /// <summary>';' (59) — Mur. Type special: markType = WALL.</summary>
        semicolon = 59,
        /// <summary>' ' (32) — Vide / pas de zone. Cross(0, 0).</summary>
        empty = 32,
        /// <summary>'l' (108) — Ligne depuis le lanceur. Line(size) avec fromCaster=true, supporte stopAtTarget et minRadius.</summary>
        l = 108,
    }
}
