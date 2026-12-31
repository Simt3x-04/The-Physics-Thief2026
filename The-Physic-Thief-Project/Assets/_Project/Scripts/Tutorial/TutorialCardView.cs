using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Core;
using PhysicsThief.UI;

namespace PhysicsThief.Tutorial
{
    /// <summary>
    /// The tutorial card on the left of the screen, built from code: a "TUTORIAL" label, the stage title, one row per task
    /// (key caps + action + detail) and a box with a hint at the bottom. Every key cap fills up with white as its task progresses and
    /// pops when it is full; finished rows are dimmed. A small panel under the card says how to skip the tutorial.
    ///
    /// Look: same family as the HUD scanner panel (rounded dark-navy card, BBH Bogle in upper case with wide spacing) and
    /// the briefcase slots (rounded grey caps). Colours, sizes and timings are the constants below.
    /// </summary>
    internal class TutorialCardView
    {
        // Palette taken from the HUD prefab (ScannerPanel, briefcase slots, scanner text).
        private static readonly Color PanelColor = new Color(0.06f, 0.09f, 0.16f, 0.9f);
        private static readonly Color CapColor = new Color(0.47f, 0.47f, 0.46f, 1f);
        private static readonly Color CapFillColor = Color.white;
        private static readonly Color TextColor = new Color(0.95f, 0.97f, 1f, 1f);
        private static readonly Color TextSoft = new Color(0.95f, 0.97f, 1f, 0.55f);
        private static readonly Color HintBoxColor = new Color(1f, 1f, 1f, 0.09f);
        private static readonly Color HintFlashColor = new Color(1f, 0.702f, 0.278f, 0.45f);

        // Text sizes (reference resolution 1920x1080).
        private const float SmallTextSize = 25f;    // "TUTORIAL" label, details under the actions
        private const float HintTextSize = 24f;
        private const float HintLabelSize = 17f;    // "TIP" above the hint
        private const float MinSmallTextSize = 18f; // a long detail or hint shrinks down to this before leaving its box
        private const float ActionTextSize = 30f;
        private const float TitleTextSize = 44f;
        private const float KeyTextSize = 26f;      // single letters on the key caps
        private const float LongKeyTextSize = 20f;  // "SPACE", "SHIFT"...

        // The closing message: small and out of the way, like the banner of the pauses (WaveWarningUI)
        private const float BannerTextSize = 25f;
        private const float BannerWidth = 560f;
        private const float BannerHeight = 52f;
        private const float BannerScreenHeight = 0.84f;   // 0 = bottom of the screen, 1 = top: under the health bar
        private const float BannerFadeSpeed = 4f;         // 1 / seconds
        private const float CardWidth = 560f;
        private const float CardX = 24f;
        private const float CardTop = 246f;         // from the top of the screen: under the minimap
        private const float SlideIn = 40f;
        private const float Pad = 24f;
        private const float RowsTop = 112f;
        private const float RowBody = 64f;          // height of a row: the action line, then the detail
        private const float ActionLine = 34f;
        private const float RowHeight = 71f;        // row + gap
        private const float HintHeight = 108f;      // the box: the label, then up to three lines
        private const float HintBottom = 16f;
        private const float HintLabelHeight = 22f;
        private const float HintFlashSeconds = 0.9f;    // the box lights up when the hint changes
        private const float HintGap = 2f;           // between the last row and the box
        private const float CapHeight = 46f;
        private const float MouseCapWidth = 54f;
        private const float MouseSize = 42f;
        private const float CapGap = 8f;
        private const float SkipHeight = 56f;       // "Press T to skip the tutorial"
        private const float SkipGap = 6f;           // with three rows and the box it ends above the slots
        private const float PopSeconds = 0.25f;
        private const float DoneRowAlpha = 0.5f;
        private const float FadeInSeconds = 0.6f;
        private const float FadeOutSeconds = 0.25f;

        private class KeyCap
        {
            public RectTransform Rect;
            public RectTransform Mask;   // its height is the fill level
            public TextMeshProUGUI Label;
            public Image Mouse;          // instead of the label, for a mouse button
            public float Shown;          // displayed fill, eased toward the real progress
            public float Pop;            // 1 right after the cap got full, back to 0 over PopSeconds
            public bool WasFull;
        }

        private class Row
        {
            public TutorialTask Task;
            public CanvasGroup Group;
            public KeyCap[] Caps;
        }

        private readonly RectTransform card;
        private readonly CanvasGroup cardGroup;
        private readonly TextMeshProUGUI title;
        private readonly TextMeshProUGUI hint;
        private readonly TextMeshProUGUI hintLabel;
        private readonly Image hintBox;
        private readonly RectTransform hintRoot;
        private float hintFlash;        // 1 right after the hint has changed, back to 0 over HintFlashSeconds
        private readonly RectTransform rowsRoot;
        private readonly CanvasGroup banner;
        private readonly TextMeshProUGUI bannerText;
        private bool bannerShown;
        private readonly List<Row> rows = new List<Row>();
        private TMP_FontAsset font;

        /// <summary>Builds the overlay canvas and the (hidden) card under 'root'.</summary>
        public TutorialCardView(GameObject root)
        {
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;   // above the HUD, below the "How to play" guide (900)
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Card on the left, under the minimap: clear of the crosshair and of the slots.
            card = Rounded("Card", root.transform, PanelColor, 1.2f);
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0f, 1f);
            card.anchoredPosition = new Vector2(CardX - SlideIn, -CardTop);
            cardGroup = card.gameObject.AddComponent<CanvasGroup>();
            cardGroup.alpha = 0f;
            cardGroup.blocksRaycasts = false;
            cardGroup.interactable = false;

            TextMeshProUGUI label = Text("Label", card, "Tutorial", SmallTextSize, TextSoft, TextAlignmentOptions.Left);
            label.characterSpacing = 10f;
            PlaceTop(label.rectTransform, 18f, 30f);

            title = Text("Title", card, "", TitleTextSize, TextColor, TextAlignmentOptions.Left);
            title.characterSpacing = 4f;
            ShrinkToFit(title, 30f);
            PlaceTop(title.rectTransform, 46f, 54f);

            RectTransform line = Rounded("Line", card, new Color(1f, 1f, 1f, 0.12f), 20f);
            PlaceTop(line, 104f, 2f);

            rowsRoot = (RectTransform)new GameObject("Rows", typeof(RectTransform)).transform;
            rowsRoot.SetParent(card, false);
            rowsRoot.anchorMin = Vector2.zero;
            rowsRoot.anchorMax = Vector2.one;
            rowsRoot.offsetMin = rowsRoot.offsetMax = Vector2.zero;

            // A box of its own with an amber edge, so that it is not taken for one more detail of the tasks.
            hintRoot = Rounded("Hint", card, HintBoxColor, 1.8f);
            hintBox = hintRoot.GetComponent<Image>();
            hintRoot.anchorMin = Vector2.zero;
            hintRoot.anchorMax = new Vector2(1f, 0f);
            hintRoot.pivot = new Vector2(0.5f, 0f);
            hintRoot.anchoredPosition = new Vector2(0f, HintBottom);
            hintRoot.sizeDelta = new Vector2(-Pad * 2f, HintHeight);

            RectTransform edge = Rounded("Edge", hintRoot, MenuStyle.AccentAmber, 10f);
            edge.anchorMin = Vector2.zero;
            edge.anchorMax = new Vector2(0f, 1f);
            edge.pivot = new Vector2(0f, 0.5f);
            edge.anchoredPosition = new Vector2(8f, 0f);
            edge.sizeDelta = new Vector2(6f, -20f);

            hintLabel = Text("Label", hintRoot, "Tip", HintLabelSize, MenuStyle.AccentAmber, TextAlignmentOptions.Left);
            hintLabel.characterSpacing = 8f;
            PlaceInHint(hintLabel.rectTransform, 8f, HintLabelHeight);
            hint = Text("Text", hintRoot, "", HintTextSize, TextColor, TextAlignmentOptions.TopLeft);
            hint.characterSpacing = 2f;
            AllowTwoLines(hint);
            ShrinkToFit(hint, MinSmallTextSize);
            PlaceInHint(hint.rectTransform, 8f + HintLabelHeight, HintHeight - HintLabelHeight - 16f);

            // Under the card, so it moves and fades together with it.
            RectTransform skip = Rounded("Skip", card, PanelColor, 1.6f);
            skip.anchorMin = Vector2.zero;
            skip.anchorMax = new Vector2(1f, 0f);
            skip.pivot = new Vector2(0.5f, 1f);
            skip.anchoredPosition = new Vector2(0f, -SkipGap);
            skip.sizeDelta = new Vector2(0f, SkipHeight);
            CreateCap(skip, "T", Pad, CapHeight);
            TextMeshProUGUI skipText = Text("Text", skip, "Press T to skip the tutorial", SmallTextSize, TextColor, TextAlignmentOptions.MidlineLeft);
            skipText.characterSpacing = 3f;
            ShrinkToFit(skipText, MinSmallTextSize);
            Stretch(skipText.rectTransform, Pad + CapHeight + 16f, 0f, 1f);
            skipText.rectTransform.offsetMax = new Vector2(-Pad, 0f);

            // Closing message, under the health bar (hidden until ShowWellDone gets one).
            RectTransform bannerRect = Rounded("Banner", root.transform, PanelColor, 1.2f);
            bannerRect.anchorMin = bannerRect.anchorMax = new Vector2(0.5f, BannerScreenHeight);
            bannerRect.sizeDelta = new Vector2(BannerWidth, BannerHeight);
            banner = bannerRect.gameObject.AddComponent<CanvasGroup>();
            banner.alpha = 0f;
            banner.blocksRaycasts = false;
            banner.interactable = false;

            bannerText = Text("Text", bannerRect, "", BannerTextSize, TextColor, TextAlignmentOptions.Center);
            bannerText.characterSpacing = 3f;
            ShrinkToFit(bannerText, 18f);
            RectTransform bannerTextRect = bannerText.rectTransform;
            bannerTextRect.anchorMin = Vector2.zero;
            bannerTextRect.anchorMax = Vector2.one;
            bannerTextRect.offsetMin = new Vector2(Pad, 0f);
            bannerTextRect.offsetMax = new Vector2(-Pad, 0f);
        }

        /// <summary>Shown or hidden at once (pause menu, death screen, end of the tutorial).</summary>
        public void SetVisible(bool visible)
        {
            if (card.gameObject.activeSelf != visible) card.gameObject.SetActive(visible);
            if (banner.gameObject.activeSelf != visible) banner.gameObject.SetActive(visible);
        }

        /// <summary>Uses the HUD / menu font for every text of the card.</summary>
        public void LoadFont()
        {
            font = FindFont();
            ApplyFont(card.gameObject);
            ApplyFont(banner.gameObject);
        }

        /// <summary>Replaces the title, the hint and the rows with the ones of the stage.</summary>
        public void Show(TutorialStage stage)
        {
            title.text = stage.Title;
            SetHint(stage.Hint, "Goal");

            foreach (Row row in rows) Object.Destroy(row.Group.gameObject);
            rows.Clear();
            float textX = TextColumn(stage);
            for (int i = 0; i < stage.Tasks.Count; i++) rows.Add(CreateRow(stage.Tasks[i], i, textX));

            float hintSpace = string.IsNullOrEmpty(stage.Hint) ? 0f : HintGap + HintHeight;
            card.sizeDelta = new Vector2(CardWidth, RowsTop + stage.Tasks.Count * RowHeight + hintSpace + HintBottom);
        }

        /// <summary>Writes in the box at the bottom, which lights up for a moment. Without a text the box goes away.</summary>
        public void SetHint(string text, string label = "Tip")
        {
            hint.text = text;
            hintLabel.text = label;
            hintFlash = 1f;
            hintRoot.gameObject.SetActive(!string.IsNullOrEmpty(text));
        }

        /// <summary>"Well done!" as title; 'message' (may be null) on the banner under the health bar.</summary>
        public void ShowWellDone(string message)
        {
            title.text = "Well done!";
            SetHint("");
            bannerText.text = message ?? "";
            bannerShown = message != null;
        }

        /// <summary>DEBUG: shows the banner with 'message', or hides it if it is already there. The card does not change.</summary>
        public void ToggleBanner(string message)
        {
            bannerShown = !bannerShown;
            if (bannerShown) bannerText.text = message;
        }

        /// <summary>Call every frame while the card is visible: fills the caps, pops the full ones, dims finished rows.</summary>
        public void Animate()
        {
            float dt = Time.unscaledDeltaTime;
            banner.alpha = Mathf.MoveTowards(banner.alpha, bannerShown ? 1f : 0f, dt * BannerFadeSpeed);
            hintFlash = Mathf.MoveTowards(hintFlash, 0f, dt / HintFlashSeconds);
            hintBox.color = Color.Lerp(HintBoxColor, HintFlashColor, hintFlash);
            hintRoot.localScale = Vector3.one * (1f + 0.03f * Mathf.Sin(hintFlash * Mathf.PI));
            foreach (Row row in rows)
            {
                for (int i = 0; i < row.Caps.Length; i++)
                {
                    KeyCap cap = row.Caps[i];
                    cap.Shown = Mathf.MoveTowards(cap.Shown, row.Task.CapProgress(i), dt * 6f);
                    cap.Mask.anchorMax = new Vector2(1f, cap.Shown);

                    bool full = cap.Shown >= 0.999f;
                    if (full && !cap.WasFull) cap.Pop = 1f;
                    cap.WasFull = full;
                    Graphic face = cap.Mouse != null ? cap.Mouse : cap.Label;
                    face.color = full ? PanelColor : TextColor;

                    cap.Pop = Mathf.MoveTowards(cap.Pop, 0f, dt / PopSeconds);
                    cap.Rect.localScale = Vector3.one * (1f + 0.18f * Mathf.Sin(cap.Pop * Mathf.PI));
                }

                float rowAlpha = row.Task.Done ? DoneRowAlpha : 1f;
                row.Group.alpha = Mathf.MoveTowards(row.Group.alpha, rowAlpha, dt * 3f);
            }
        }

        public IEnumerator FadeIn() => Fade(0f, 1f, FadeInSeconds);
        public IEnumerator FadeOut()
        {
            bannerShown = false;   // Animate fades it out together with the card
            return Fade(1f, 0f, FadeOutSeconds);
        }

        /// <summary>Fades and slides the card in from the left (or out to the left).</summary>
        private IEnumerator Fade(float from, float to, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)   // scaled: a pause freezes the fade
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                cardGroup.alpha = Mathf.Lerp(from, to, k);
                card.anchoredPosition = new Vector2(CardX + Mathf.Lerp(-SlideIn, 0f, cardGroup.alpha), -CardTop);
                yield return null;
            }
            cardGroup.alpha = to;
            card.anchoredPosition = new Vector2(CardX + (to > 0f ? 0f : -SlideIn), -CardTop);
        }

        // ── Font ─────────────────────────────────────────────────────────────
        /// <summary>The HUD / menu font (BBH Bogle): from the GameManager, otherwise borrowed from a HUD label.</summary>
        internal static TMP_FontAsset FindFont()
        {
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.TutorialFont != null) return gm.TutorialFont;

            foreach (TextMeshProUGUI text in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include,
                                                                                         FindObjectsSortMode.None))
                if (text.font != null && text.font.name.Contains("Bogle")) return text.font;
            return null;
        }

        private void ApplyFont(GameObject root)
        {
            if (font == null) return;
            foreach (TextMeshProUGUI text in root.GetComponentsInChildren<TextMeshProUGUI>(true)) text.font = font;
        }

        // ── Rows and key caps ────────────────────────────────────────────────
        private static float CapWidth(string key) =>
            MouseIcons.IsMouseKey(key) ? MouseCapWidth : key.Length <= 1 ? CapHeight : 26f + key.Length * 19f;

        /// <summary>Where the action texts of a stage start: right after its widest row of caps.</summary>
        private static float TextColumn(TutorialStage stage)
        {
            float widest = 0f;
            foreach (TutorialTask task in stage.Tasks)
            {
                float width = 0f;
                foreach (string key in task.Keys) width += CapWidth(key) + CapGap;
                widest = Mathf.Max(widest, width);
            }
            return widest + 12f;
        }

        private Row CreateRow(TutorialTask task, int index, float textX)
        {
            var go = new GameObject("Row" + index, typeof(RectTransform), typeof(CanvasGroup));
            var rect = (RectTransform)go.transform;
            rect.SetParent(rowsRoot, false);
            PlaceTop(rect, RowsTop + index * RowHeight, RowBody);

            var row = new Row { Task = task, Group = go.GetComponent<CanvasGroup>(), Caps = new KeyCap[task.Keys.Length] };

            // Key caps, left to right.
            float x = 0f;
            for (int i = 0; i < task.Keys.Length; i++)
            {
                float width = CapWidth(task.Keys[i]);
                row.Caps[i] = CreateCap(rect, task.Keys[i], x, width);
                x += width + CapGap;
            }

            // Action on the first line, then the optional detail on up to two lines (all actions of the stage start on
            // the same column). Without a detail the action is centred on the caps.
            bool hasDetail = !string.IsNullOrEmpty(task.Detail);
            float split = 1f - ActionLine / RowBody;

            TextMeshProUGUI action = Text("Action", rect, task.Action, ActionTextSize, TextColor, TextAlignmentOptions.MidlineLeft);
            action.characterSpacing = 3f;
            Stretch(action.rectTransform, textX, hasDetail ? split : 0f, 1f);

            if (hasDetail)
            {
                TextMeshProUGUI detail = Text("Detail", rect, task.Detail, SmallTextSize, TextSoft, TextAlignmentOptions.TopLeft);
                detail.characterSpacing = 2f;
                AllowTwoLines(detail);
                ShrinkToFit(detail, MinSmallTextSize);
                Stretch(detail.rectTransform, textX, 0f, split);
            }

            ApplyFont(go);
            return row;
        }

        private static KeyCap CreateCap(RectTransform row, string key, float x, float width)
        {
            RectTransform cap = Rounded("Key " + key, row, CapColor, 2.2f);
            cap.anchorMin = cap.anchorMax = new Vector2(0f, 0.5f);
            cap.pivot = new Vector2(0.5f, 0.5f);   // centred: the pop scales it in place
            cap.anchoredPosition = new Vector2(x + width * 0.5f, 0f);
            cap.sizeDelta = new Vector2(width, CapHeight);

            // White fill rising from the bottom: a full-size rounded fill (same corners as the cap) seen through a mask
            // that grows with the progress.
            var mask = (RectTransform)new GameObject("Mask", typeof(RectTransform), typeof(RectMask2D)).transform;
            mask.SetParent(cap, false);
            mask.anchorMin = Vector2.zero;
            mask.anchorMax = new Vector2(1f, 0f);
            mask.offsetMin = mask.offsetMax = Vector2.zero;

            RectTransform fill = Rounded("Fill", mask, CapFillColor, 2.2f);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(1f, 0f);
            fill.pivot = new Vector2(0.5f, 0f);
            fill.anchoredPosition = Vector2.zero;
            fill.sizeDelta = new Vector2(0f, CapHeight);

            TextMeshProUGUI label = Text("Label", cap, key, key.Length <= 1 ? KeyTextSize : LongKeyTextSize, TextColor,
                                         TextAlignmentOptions.Center);
            label.characterSpacing = key.Length <= 1 ? 0f : 3f;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;

            Image mouse = MouseIcons.IsMouseKey(key) && MouseIcons.Body != null ? CreateMouse(cap, key == MouseIcons.RightKey) : null;
            label.enabled = mouse == null;
            return new KeyCap { Rect = cap, Mask = mask, Label = label, Mouse = mouse };
        }

        /// <summary>A mouse with the button to press in amber. Returns its outline, which changes color with the cap.</summary>
        private static Image CreateMouse(RectTransform cap, bool rightButton)
        {
            Image outline = Picture("Mouse", cap, MouseIcons.Body, TextColor);
            Image button = Picture("Button", outline.rectTransform, MouseIcons.Button, MenuStyle.AccentAmber);
            if (rightButton) button.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            return outline;
        }

        private static Image Picture(string name, RectTransform parent, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.rectTransform.sizeDelta = new Vector2(MouseSize, MouseSize);
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        // ── Building blocks ──────────────────────────────────────────────────
        /// <summary>Stretches an element across the card width (minus padding), 'top' px below the card's top edge.</summary>
        private static void PlaceTop(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -top);
            rect.sizeDelta = new Vector2(-Pad * 2f, height);
        }

        /// <summary>Across the box of the hint, clear of its amber edge, 'top' px below its top edge.</summary>
        private static void PlaceInHint(RectTransform rect, float top, float height)
        {
            PlaceTop(rect, top, height);
            rect.offsetMin = new Vector2(26f, rect.offsetMin.y);
            rect.offsetMax = new Vector2(-12f, rect.offsetMax.y);
        }

        /// <summary>From 'left' px to the right edge of the parent, between two heights given as fractions.</summary>
        private static void Stretch(RectTransform rect, float left, float yMin, float yMax)
        {
            rect.anchorMin = new Vector2(0f, yMin);
            rect.anchorMax = new Vector2(1f, yMax);
            rect.offsetMin = new Vector2(left, 0f);
            rect.offsetMax = Vector2.zero;
        }

        private static TextMeshProUGUI Text(string name, Transform parent, string content, float size, Color color,
                                            TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.fontStyle = FontStyles.UpperCase;   // like the HUD titles and prompts
            text.richText = true;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>Wraps onto more lines, with tight line spacing, instead of running off the card.</summary>
        private static void AllowTwoLines(TextMeshProUGUI text)
        {
            text.textWrappingMode = TextWrappingModes.Normal;
            text.lineSpacing = -12f;
        }

        /// <summary>A text that would not fit on one line gets smaller (down to minSize) instead of leaving the card.</summary>
        private static void ShrinkToFit(TextMeshProUGUI text, float minSize)
        {
            text.enableAutoSizing = true;
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = minSize;
        }

        /// <summary>A rounded panel. A higher cornerScale gives smaller corners.</summary>
        private static RectTransform Rounded(string name, Transform parent, Color color, float cornerScale)
        {
            var box = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)box.transform;
            rect.SetParent(parent, false);
            var image = box.GetComponent<Image>();
            image.sprite = UIShapes.Rounded();
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = cornerScale;
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

    }
}
