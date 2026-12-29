using UnityEngine;
using UnityEngine.UI;
using PhysicsThief.Player;
using PhysicsThief.Properties;

namespace PhysicsThief.UI
{
    /// <summary>
    /// The crosshair: a white dot in a thin circle. While scanning it turns light blue and the circle opens into four
    /// brackets, which close around the dot when there is an object to read; copying an attribute makes them pop.
    /// It disappears while the briefcase is open: the mouse cursor is used there.
    /// Every picture has a thin dark border, so it can be seen on the sky and on the grass. Put it on the Crosshair of the HUD.
    /// </summary>
    public class CrosshairView : MonoBehaviour
    {
        [Header("Pictures")]
        [SerializeField] private Texture2D dotPicture;
        [SerializeField] private Texture2D ringPicture;
        [SerializeField] private Texture2D bracketsPicture;

        [Header("Look")]
        [Tooltip("Multiplies the size of everything.")]
        [SerializeField, Range(0.5f, 3f)] private float size = 1f;
        [SerializeField] private Color idleColor = new Color(1f, 1f, 1f, 0.95f);
        [SerializeField] private Color scanColor = new Color(0.6f, 0.92f, 1f, 1f);
        [Tooltip("How quickly it changes shape.")]
        [SerializeField, Min(1f)] private float speed = 16f;

        // Sizes in HUD units (the HUD is 800 wide).
        private const float DotSize = 5f;
        private const float RingIdle = 14f;
        private const float RingReading = 11f;
        private const float BracketsHidden = 34f;
        private const float BracketsSearching = 24f;
        private const float BracketsReading = 18.5f;
        private const float RingAlpha = 0.6f;

        private RawImage dot;
        private RawImage ring;
        private RawImage brackets;
        private PlayerScanner scanner;
        private float scan;     // 0 = normal, 1 = scanning
        private float read;     // 0 = nothing under it, 1 = an object is being read
        private float pop;
        private float hidden;   // 1 = gone, while Gino looks into the briefcase

        private void Awake()
        {
            ring = AddPicture("Ring", ringPicture);
            brackets = AddPicture("Brackets", bracketsPicture);
            dot = AddPicture("Dot", dotPicture);
            Draw();
        }

        private RawImage AddPicture(string pictureName, Texture picture)
        {
            var child = new GameObject(pictureName, typeof(RectTransform));
            child.transform.SetParent(transform, false);
            RawImage image = child.AddComponent<RawImage>();
            image.texture = picture;
            image.raycastTarget = false;
            return image;
        }

        private void OnDestroy()
        {
            if (scanner != null) scanner.OnPropertyCopied -= HandleCopied;
        }

        private void HandleCopied(AttributeType type) => pop = 1f;

        private void LateUpdate()
        {
            if (scanner == null)
            {
                scanner = FindFirstObjectByType<PlayerScanner>();
                if (scanner != null) scanner.OnPropertyCopied += HandleCopied;
            }
            bool scanning = scanner != null && scanner.IsScanning;
            bool reading = scanning && scanner.CurrentTarget != null;

            // Unscaled, like the rest of the HUD.
            float step = 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);
            scan = Mathf.Lerp(scan, scanning ? 1f : 0f, step);
            read = Mathf.Lerp(read, reading ? 1f : 0f, step);
            pop = Mathf.Lerp(pop, 0f, step * 0.6f);
            hidden = Mathf.Lerp(hidden, BriefcaseDiscard.IsAnyOpen ? 1f : 0f, step);
            Draw();
        }

        private void Draw()
        {
            Color color = Color.Lerp(idleColor, scanColor, scan);
            Show(dot, color, 1f, DotSize * (1f + 0.35f * pop), 0f);
            Show(ring, color, RingAlpha * (1f - scan) + 0.8f * read, Mathf.Lerp(RingIdle, RingReading, read), 0f);

            float bracketsSize = Mathf.Lerp(Mathf.Lerp(BracketsHidden, BracketsSearching, scan), BracketsReading, read);
            Show(brackets, color, scan, bracketsSize * (1f + 0.3f * pop), 45f * read);
        }

        private void Show(RawImage picture, Color color, float alpha, float pictureSize, float degrees)
        {
            color.a = Mathf.Clamp01(color.a * alpha * (1f - hidden));
            picture.color = color;
            picture.enabled = color.a > 0.01f;
            picture.rectTransform.sizeDelta = new Vector2(pictureSize, pictureSize) * size;
            picture.rectTransform.localRotation = Quaternion.Euler(0f, 0f, degrees);
        }
    }
}
