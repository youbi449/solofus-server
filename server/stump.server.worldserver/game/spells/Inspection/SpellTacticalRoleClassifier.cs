using System.Collections.Generic;
using System.Linq;

namespace Stump.Server.WorldServer.Game.Spells.Inspection
{
    /// <summary>
    /// Derives a best-effort advisory tactical role from canonical spell data.
    ///
    /// ADVISORY ONLY. This classification is derived from effect IDs and is never authoritative.
    /// Always verify against the raw Levels/Effects data in the inspection model.
    /// Custom cast handlers can override or extend template-defined behavior entirely.
    /// </summary>
    public static class SpellTacticalRoleClassifier
    {
        // --- Direct damage effect IDs (from EffectsEnum) ---
        private static readonly HashSet<int> DamageEffectIds = new HashSet<int>
        {
            96, 97, 98, 99, 100,     // Direct Water/Earth/Air/Fire/Neutral damage
            85, 86, 87, 88, 89,      // Percent HP damage (Water/Earth/Air/Fire/Neutral)
            91, 92, 93, 94, 95,      // HP steal (Water/Earth/Air/Fire/Neutral) — deals damage AND heals
            82,                       // HP steal fixed (Neutral)
            144,                      // Fixed Neutral damage
            109,                      // Damages the caster
        };

        // --- Heal effect IDs ---
        private static readonly HashSet<int> HealEffectIds = new HashSet<int>
        {
            81,  // HealHP_81
            108, // HealHP_108
            143, // HealHP_143
            110, // AddHealth (max HP boost)
            79,  // HealOrMultiply
        };

        // --- Summon effect IDs ---
        private static readonly HashSet<int> SummonEffectIds = new HashSet<int>
        {
            181, // Summon creature
            185, // Summon static
            180, // Double (clone)
        };

        // --- Movement effect IDs ---
        private static readonly HashSet<int> MovementEffectIds = new HashSet<int>
        {
            4,  // Teleport (self)
            5,  // PushBack
            6,  // PullForward
            8,  // SwitchPosition
            50, // Carry
            51, // Throw
        };

        // --- AP/MP steal/debuff IDs (control) ---
        private static readonly HashSet<int> ControlEffectIds = new HashSet<int>
        {
            84,  // StealAP
            77,  // StealMP
            101, // LostAP
            127, // LostMP
            168, // SubAP
            169, // SubMP
            140, // SkipTurn
            141, // Kill
            150, // Invisibility
        };

        // --- Stat buff IDs (buffs on targets or caster) ---
        private static readonly HashSet<int> BuffEffectIds = new HashSet<int>
        {
            111, 120,       // Add/Regain AP
            78, 128,        // Add/Regain MP
            112, 121,       // AddDamageBonus
            114,             // Damage multiplier
            115,             // CriticalHit+
            117, 136,       // Range+
            118,             // Strength+
            119,             // Agility+
            123,             // Chance+
            124,             // Wisdom+
            125,             // Vitality+
            126,             // Intelligence+
            137, 142,       // PhysicalDamage+
            138,             // IncreaseDamage (Puissance)
            165,             // DamageBonusPercent
            183,             // MagicDamageReduction+
            184,             // PhysicalDamageReduction+
            160, 161,       // DodgeAP/MP+
            174,             // Initiative+
            176,             // Prospecting+
            178,             // HealBonus+
        };

        public static string Classify(SpellInspectionModel model)
        {
            // Collect all effect IDs across all levels (use level 1 for base classification)
            var allEffectIds = new HashSet<int>(
                model.Levels.SelectMany(l => l.Effects.Select(e => e.EffectId)));

            if (allEffectIds.Count == 0 && model.HasCustomCastHandler)
                return "custom-handler";

            if (allEffectIds.Count == 0)
                return "unknown";

            bool hasDamage = allEffectIds.Any(id => DamageEffectIds.Contains(id));
            bool hasHeal = allEffectIds.Any(id => HealEffectIds.Contains(id));
            bool hasSummon = allEffectIds.Any(id => SummonEffectIds.Contains(id));
            bool hasMovement = allEffectIds.Any(id => MovementEffectIds.Contains(id));
            bool hasControl = allEffectIds.Any(id => ControlEffectIds.Contains(id));
            bool hasBuff = allEffectIds.Any(id => BuffEffectIds.Contains(id));

            // Summon is primary when present — summon spells rarely do direct damage
            if (hasSummon && !hasDamage)
                return "summon";

            if (hasSummon && hasDamage)
                return "summon+damage";

            // Heal without meaningful damage → heal
            if (hasHeal && !hasDamage)
            {
                return hasBuff ? "heal+buff" : "heal";
            }

            // Drain (steals HP — both damages and heals)
            if (hasDamage && hasHeal)
                return "drain";

            if (hasDamage)
            {
                if (hasControl) return "damage+control";
                if (hasMovement) return "damage+movement";
                return "damage";
            }

            if (hasControl)
                return "control";

            if (hasMovement)
                return "movement";

            if (hasBuff)
                return "buff";

            return model.HasCustomCastHandler ? "custom-handler" : "utility";
        }
    }
}
