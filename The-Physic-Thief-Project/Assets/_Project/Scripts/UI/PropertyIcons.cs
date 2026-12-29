using System;
using UnityEngine;
using PhysicsThief.Properties;

namespace PhysicsThief.UI
{
    /// <summary>
    /// One picture per attribute, shared by the briefcase slots and the scanner panel. Temperature has three:
    /// snowflake when freezing, fire when burning hot, thermometer in between.
    /// The pictures are in Art/Textures/Resources/PropertyIcons: replace a PNG (same name) to change an icon.
    /// </summary>
    public static class PropertyIcons
    {
        // Same limits as TemperatureReactor: water freezes at 0 C, metal burns from 70 C.
        // PlayerAudio uses them too, so that the sound always matches the picture.
        public const float ColdMax = 0f;
        public const float HotMin = 70f;

        private const string Folder = "PropertyIcons/Property_";
        private static readonly int TypeCount = Enum.GetValues(typeof(AttributeType)).Length;

        // The attributes in enum order, then Cold and Hot.
        private static readonly Sprite[] Loaded = new Sprite[TypeCount + 2];

        public static Sprite Get(AttributeType type, float value)
        {
            if (type == AttributeType.Temperature && value <= ColdMax) return Load(TypeCount, "Cold");
            if (type == AttributeType.Temperature && value >= HotMin) return Load(TypeCount + 1, "Hot");
            return Load((int)type, type.ToString());
        }

        private static Sprite Load(int index, string name)
        {
            if (Loaded[index] == null) Loaded[index] = Resources.Load<Sprite>(Folder + name);
            return Loaded[index];
        }
    }
}
