using UnityEngine;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Shapes for the UI built from code (tutorial card, minimap), so they need no asset reference.
    /// </summary>
    public static class UIShapes
    {
        private static Sprite rounded;

        /// <summary>
        /// A white rounded square, 9-sliced: the same shape as HUD_SlotRounded. Use it with Image.Type.Sliced;
        /// pixelsPerUnitMultiplier on each Image sets the corner radius (higher = smaller corners).
        /// </summary>
        public static Sprite Rounded()
        {
            if (rounded != null) return rounded;

            const int size = 64;
            const int radius = 24;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "UIRounded"
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Distance from the inner rectangle: > radius is outside the rounded corner.
                    float dx = Mathf.Max(radius - (x + 0.5f), (x + 0.5f) - (size - radius), 0f);
                    float dy = Mathf.Max(radius - (y + 0.5f), (y + 0.5f) - (size - radius), 0f);
                    float alpha = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            rounded = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
            rounded.name = "UIRounded";
            return rounded;
        }
    }
}
