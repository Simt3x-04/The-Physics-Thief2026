using System;

namespace PhysicsThief.Properties
{
    /// <summary>
    /// Damage formulas of the physical properties. Pure C#, testable without a scene.
    /// Tune the constants here.
    /// </summary>
    public static class DamageRules
    {
        // ---------- heat ----------
        public const float IgnitionTemperature = 100f;
        public const float MaxTemperature = 500f;               // cap on pasted temperatures (PropertyRules)
        public const float HeatDamageAtIgnition = 5f;
        public const float HeatDamageAtMaxTemperature = 17f;    // below the health of the weakest enemy: one paste never kills

        /// <summary>Total damage of ONE heat paste, spread over its duration. E.g. 100 C = 5, 300 C = 11, 500 C = 17.</summary>
        public static float HeatDamagePerPaste(float temperature)
        {
            if (temperature < IgnitionTemperature) return 0f;
            float t = Math.Min(1f, (temperature - IgnitionTemperature) / (MaxTemperature - IgnitionTemperature));
            return HeatDamageAtIgnition + (HeatDamageAtMaxTemperature - HeatDamageAtIgnition) * t;
        }

        // ---------- impacts of thrown or falling objects ----------
        public const float MinImpactSpeed = 2f;                 // slower than this (m/s) is just a bump
        public const float ReferenceMass = 25f;                 // a barrel: mass factor 1
        public const float MassExponent = 0.35f;                // mass counts, but 1000 kg is not 40 times a barrel
        public const float MinMassFactor = 0.15f;
        public const float MaxMassFactor = 3.5f;
        public const float ReferenceHardness = 5f;              // hardness factor 1
        public const float HardnessExponent = 1.7f;             // hardness weighs the most
        public const float MaxDamageToPlayer = 30f;             // GDD 3.9: heavy objects never kill Gino instantly
        public const float MaxDamageToOthers = 40f;

        // ---------- enemies: their OWN hardness decides how much a blow hurts them ----------
        public const float LivingReferenceHardness = 3f;        // factor 1 (carrot, corn)
        public const float CrashDamagePerSpeed = 2f;            // per m/s above MinImpactSpeed, at the reference hardness
        public const float LivingImpactScale = 2f;              // objects thrown at an enemy, compared with the base formula

        /// <summary>Multiplier of the damage an enemy takes: soft bodies suffer, hard ones resist. Hardness 1 = 3, 2 = 1.5, 3 = 1, 8 = 0.38.</summary>
        public static float Vulnerability(float hardness)
        {
            return LivingReferenceHardness / Math.Max(1f, hardness);
        }

        /// <summary>
        /// Damage an enemy takes when a pasted velocity makes it SLAM INTO something.
        /// E.g. at 6 m/s: hardness 2 = 12, hardness 3 = 8, hardness 8 = 3.
        /// </summary>
        public static float CrashDamage(float speed, float ownHardness)
        {
            if (speed <= MinImpactSpeed) return 0f;
            return Math.Min(MaxDamageToOthers, (speed - MinImpactSpeed) * CrashDamagePerSpeed * Vulnerability(ownHardness));
        }

        /// <summary>Damage an enemy takes when an object hits it: the object's blow, weighed by the enemy's own hardness.</summary>
        public static float ImpactDamageToEnemy(float speed, float mass, float objectHardness, float enemyHardness)
        {
            return Math.Min(MaxDamageToOthers, ImpactDamage(speed, mass, objectHardness) * LivingImpactScale * Vulnerability(enemyHardness));
        }

        /// <summary>
        /// (speed - 2) x mass factor x hardness factor. Speed is how fast the object moves INTO the victim, in m/s.
        /// E.g. at 10 m/s: barrel (25 kg, hardness 3) = 3.4; boulder (120 kg, hardness 8) = 30.8; pillow (hardness 1) = 0.5.
        /// </summary>
        public static float ImpactDamage(float speed, float mass, float hardness)
        {
            if (speed <= MinImpactSpeed) return 0f;
            double massFactor = Math.Min(MaxMassFactor, Math.Max(MinMassFactor, Math.Pow(Math.Max(0f, mass) / ReferenceMass, MassExponent)));
            double hardnessFactor = Math.Pow(Math.Max(0f, hardness) / ReferenceHardness, HardnessExponent);
            return (float)((speed - MinImpactSpeed) * massFactor * hardnessFactor);
        }
    }
}
