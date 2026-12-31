using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Enemies;
using PhysicsThief.Properties;

namespace PhysicsThief.Abilities
{
    public enum Combo { None, BurningHole, BlackHole, Cannon, Shatter, Balloon }

    /// <summary>
    /// Two properties pasted together that become something new (three for the burning black hole). They are used up by it:
    /// the object gets none of them. Anything
    /// else pasted with them acts as usual, and a Velocity launches the whole thing. One combo at a time: the first that fits
    /// in the order of this list.
    /// </summary>
    public static class Combos
    {
        public const float ColdTemperature = 0f;        // up to this it freezes
        public const float FragileHardness = 3f;        // up to this things break, as in HardnessReactor

        public static Combo Find(IReadOnlyList<PropertyValue> properties, PhysicalObject target)
        {
            bool heavy = false, magnetic = false, cold = false, fragile = false, hot = false, light = false;
            foreach (PropertyValue property in properties)
            {
                heavy |= property.type == AttributeType.Mass && property.value >= BlackHole.LeastMass;
                magnetic |= property.type == AttributeType.Magnetism && property.value >= BlackHole.LeastMagnetism;
                cold |= property.type == AttributeType.Temperature && property.value <= ColdTemperature;
                fragile |= property.type == AttributeType.Hardness && property.value <= FragileHardness;
                hot |= property.type == AttributeType.Temperature && property.value >= Balloon.HotTemperature;
                light |= property.type == AttributeType.Mass && property.value <= Balloon.LightMass;
            }
            if (heavy && magnetic) return hot ? Combo.BurningHole : Combo.BlackHole;
            if (cold && magnetic && IsLoose(target)) return Combo.Cannon;
            if (cold && fragile && IsLoose(target)) return Combo.Shatter;
            if (hot && light && IsLoose(target)) return Combo.Balloon;
            return Combo.None;
        }

        /// <summary>Enemies and loose objects. On the pond, on a house... the properties keep their own effects.</summary>
        private static bool IsLoose(PhysicalObject target)
        {
            if (target == null || target.GetMaterial() == MaterialTag.Water) return false;
            return target.GetComponent<EnemyBase>() != null || target.TryGetComponent(out Rigidbody body) && !body.isKinematic;
        }

        public static bool Uses(Combo combo, AttributeType type)
        {
            switch (combo)
            {
                case Combo.BurningHole: return type == AttributeType.Mass || type == AttributeType.Magnetism || type == AttributeType.Temperature;
                case Combo.BlackHole: return type == AttributeType.Mass || type == AttributeType.Magnetism;
                case Combo.Cannon: return type == AttributeType.Temperature || type == AttributeType.Magnetism;
                case Combo.Shatter: return type == AttributeType.Temperature || type == AttributeType.Hardness;
                case Combo.Balloon: return type == AttributeType.Temperature || type == AttributeType.Mass;
                default: return false;
            }
        }

        public static string Message(Combo combo)
        {
            switch (combo)
            {
                case Combo.BurningHole: return "Mass + Magnetism + Heat: BURNING BLACK HOLE!";
                case Combo.BlackHole: return "Mass + Magnetism: BLACK HOLE!";
                case Combo.Cannon: return "Cold + Magnetism: MAGNETIC CANNON!";
                case Combo.Shatter: return "Cold + Low hardness: SHATTER!";
                case Combo.Balloon: return "Heat + Low mass: HOT AIR BALLOON!";
                default: return null;
            }
        }
    }
}
