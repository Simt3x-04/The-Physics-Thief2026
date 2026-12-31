using UnityEngine;
using TMPro;

namespace PhysicsThief.UI
{
    /// <summary>
    /// The picture of a mouse with one button pressed, used instead of the words "left click" and "right click".
    /// Everything is in Art/Textures/Resources/MouseButtons: MouseButtons.png (the drawings) and MouseButtonsText, the TMP
    /// sprite asset of the same drawings for the pictures inside a text.
    /// </summary>
    public static class MouseIcons
    {
        // How the tasks of the tutorial call the two buttons.
        public const string LeftKey = "LMB";
        public const string RightKey = "RMB";

        /// <summary>To write in a text whose spriteAsset is InText.</summary>
        public const string LeftTag = "<size=150%><sprite name=\"MouseLeft\"></size>";
        public const string RightTag = "<size=150%><sprite name=\"MouseRight\"></size>";

        private const string Folder = "MouseButtons/";
        private static Sprite body, button;
        private static TMP_SpriteAsset inText;

        public static bool IsMouseKey(string key) => key == LeftKey || key == RightKey;

        /// <summary>The outline of the mouse, white.</summary>
        public static Sprite Body => body != null ? body : body = Load("MouseBody");

        /// <summary>Only the left button, white, in the same frame as the outline. Mirrored, it is the right one.</summary>
        public static Sprite Button => button != null ? button : button = Load("MouseButton");

        public static TMP_SpriteAsset InText => inText != null ? inText : inText = Resources.Load<TMP_SpriteAsset>(Folder + "MouseButtonsText");

        private static Sprite Load(string spriteName)
        {
            foreach (Sprite sprite in Resources.LoadAll<Sprite>(Folder + "MouseButtons"))
                if (sprite.name == spriteName) return sprite;
            Debug.LogWarning($"[MouseIcons] No sprite {spriteName} in Resources/{Folder}MouseButtons.");
            return null;
        }
    }
}
