using System.Text.RegularExpressions;
using UnityEngine;
using TMPro;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Visual-only helper for the scanner (property) panel. Does NOT touch HUDManager or any data:
    ///   • Fixed-width name column: the "&lt;pos=42%&gt;" tab in the body text is drawn at a fixed
    ///     position instead, so the panel can be narrow (TMP text preprocessor, only affects rendering).
    ///   • Auto width: the panel shrinks / grows to fit its text, so there is no empty block on the right.
    ///     The panel's pivot is on its right edge, so it grows to the left.
    ///   • Optional body font (made into a TMP font asset at runtime, no extra asset needed).
    ///   • Optional "light background" mode: darkens the rich-text colours a bit so they stay readable on white.
    /// Remove this component (or disable it) to get the old look back.
    /// </summary>
    public class ScannerPanelStyle : MonoBehaviour, ITextPreprocessor
    {
        [SerializeField] private RectTransform panel;
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text body;

        [Header("Layout")]
        [Tooltip("Where the value column starts, in UI units from the left of the text.")]
        [SerializeField] private float labelColumn = 140f;
        [Tooltip("Space between the text and the panel border (left and right).")]
        [SerializeField] private float horizontalPadding = 22f;
        [SerializeField] private float minWidth = 220f;
        [SerializeField] private float maxWidth = 460f;

        [Header("Font")]
        [Tooltip("Optional: font for the property list (a TMP font asset is made from it at runtime).")]
        [SerializeField] private Font bodyFont;
        private static TMP_FontAsset s_bodyFontAsset;
        private static Font s_bodyFontSource;

        [Header("Light background")]
        [Tooltip("Darkens the coloured words so they read well on a white panel.")]
        [SerializeField] private bool darkenTextColors;
        [SerializeField, Range(0.3f, 1f)] private float darkenFactor = 0.72f;

        private static readonly Regex HexColor = new Regex("<color=#([0-9A-Fa-f]{6})>", RegexOptions.Compiled);

        private void OnEnable()
        {
            if (panel == null) panel = (RectTransform)transform;
            if (body != null)
            {
                ApplyBodyFont();
                body.textPreprocessor = this;
                body.SetAllDirty();
            }
        }

        private void ApplyBodyFont()
        {
            if (bodyFont == null) return;
            if (s_bodyFontAsset == null || s_bodyFontSource != bodyFont)
            {
                s_bodyFontAsset = TMP_FontAsset.CreateFontAsset(bodyFont);
                s_bodyFontSource = bodyFont;
            }
            if (s_bodyFontAsset != null && body.font != s_bodyFontAsset)
            {
                body.font = s_bodyFontAsset;
                body.fontStyle = FontStyles.Normal;
            }
        }

        private void OnDisable()
        {
            if (body != null && ReferenceEquals(body.textPreprocessor, this))
            {
                body.textPreprocessor = null;
                body.SetAllDirty();
            }
        }

        public string PreprocessText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            text = text.Replace("<pos=42%>", "<pos=" + labelColumn.ToString(System.Globalization.CultureInfo.InvariantCulture) + ">");
            if (darkenTextColors) text = HexColor.Replace(text, Darken);
            return text;
        }

        private string Darken(Match m)
        {
            if (!ColorUtility.TryParseHtmlString("#" + m.Groups[1].Value, out Color c)) return m.Value;
            c = new Color(c.r * darkenFactor, c.g * darkenFactor, c.b * darkenFactor, 1f);
            return "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">";
        }

        private void LateUpdate()
        {
            if (panel == null || body == null) return;
            float content = body.preferredWidth;
            if (title != null) content = Mathf.Max(content, title.preferredWidth);
            float width = Mathf.Clamp(content + 2f * horizontalPadding, minWidth, maxWidth);
            Vector2 size = panel.sizeDelta;
            if (Mathf.Abs(size.x - width) > 0.5f) panel.sizeDelta = new Vector2(width, size.y);
        }
    }
}
