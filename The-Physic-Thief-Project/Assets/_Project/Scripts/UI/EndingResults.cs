using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PhysicsThief.UI
{
    /// <summary>
    /// What is on the ending screen: the village behind, Gino waking up on a framed picture, and a card with the results of
    /// the run in the style of the run timer (dial, big time, one row for each wave, the record). Built in code by
    /// EndingScreenController inside its panel; the buttons are the ones of the prefab.
    /// </summary>
    public class EndingResults : MonoBehaviour
    {
        // Canvas units, reference 1920x1080
        internal const float CardHeight = 540f;
        internal const float CardY = 0f;
        internal const float PictureWidth = 800f, ResultsWidth = 660f;
        internal const float Gap = 40f;
        internal const float Pad = 34f;
        private const float DialSize = 104f;
        private const float RowHeight = 58f, RowGap = 10f;
        private const float CountSeconds = 1.4f;        // the time runs up to the final one
        private const float RowSeconds = 0.18f;
        private const float SlideSeconds = 0.55f;
        private const float SlideFrom = 70f;

        private class Row
        {
            public CanvasGroup group;
            public RectTransform rect;
        }

        private RectTransform titleRect, picture, results, badge, hand;
        private CanvasGroup titleGroup, pictureGroup, resultsGroup, badgeGroup;
        private Image dial;
        private TextMeshProUGUI clock, best;
        private RectTransform rowsRoot;
        private readonly List<Row> rows = new List<Row>();
        private TMP_FontAsset font;
        private Sprite ring;
        private bool record;

        // ---------- building ----------

        /// <summary>Puts everything in 'panel', behind the buttons.</summary>
        public static EndingResults Create(RectTransform panel, Sprite background, Sprite scene, TMP_FontAsset font)
        {
            var root = new GameObject("Results", typeof(RectTransform));
            root.transform.SetParent(panel, false);
            root.transform.SetAsFirstSibling();
            Fill((RectTransform)root.transform);
            var view = root.AddComponent<EndingResults>();
            view.font = font;
            view.Build(background, scene);
            return view;
        }

        private void Build(Sprite background, Sprite scene)
        {
            BuildBackdrop(transform, background, new Color(0.035f, 0.05f, 0.12f, background != null ? 0.72f : 0.4f));
            BuildTitle();
            float left = -(PictureWidth + Gap + ResultsWidth) * 0.5f;
            picture = Card("Picture", transform, left + PictureWidth * 0.5f, PictureWidth, out pictureGroup);
            BuildPicture(picture, scene, font, "Wake up, Gino! You are late for the math exam...");
            results = Card("Card", transform, left + PictureWidth + Gap + ResultsWidth * 0.5f, ResultsWidth, out resultsGroup);
            BuildResults();
        }

        /// <summary>The village, blurred, under a layer of 'shade'. Also behind the death screen.</summary>
        internal static void BuildBackdrop(Transform parent, Sprite background, Color shade)
        {
            if (background != null)
            {
                Image village = Picture("Village", parent, background);
                var fitter = village.gameObject.AddComponent<AspectRatioFitter>();      // covers any shape of screen
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = background.rect.width / background.rect.height;
            }
            Image night = Picture("Night", parent, null);
            night.color = shade;
            Fill(night.rectTransform);
        }

        private void BuildTitle()
        {
            titleRect = (RectTransform)new GameObject("Title", typeof(RectTransform)).transform;
            titleRect.SetParent(transform, false);
            titleRect.anchorMin = titleRect.anchorMax = new Vector2(0.5f, 0.5f);
            titleRect.anchoredPosition = new Vector2(0f, 378f);
            titleRect.sizeDelta = new Vector2(1500f, 150f);
            titleGroup = titleRect.gameObject.AddComponent<CanvasGroup>();

            TextMeshProUGUI title = RunTimerUI.Write("Text", titleRect, font, 88f, MenuStyle.AccentAmber, TextAlignmentOptions.Center);
            RunTimerUI.Place(title.rectTransform, 0f, 0f, 1500f, 100f);
            title.text = "The nightmare is over!";
            TextMeshProUGUI thanks = RunTimerUI.Write("Thanks", titleRect, font, 32f, RunTimerUI.TextColor, TextAlignmentOptions.Center);
            RunTimerUI.Place(thanks.rectTransform, 0f, 102f, 1500f, 40f);
            thanks.text = "Thanks for playing";
        }

        /// <summary>Fills a card with the picture, in rounded corners, and a line of text under it.</summary>
        internal static void BuildPicture(RectTransform picture, Sprite scene, TMP_FontAsset font, string captionText)
        {
            // Dark: a thread of its color shows at the edges, because the card is tilted
            RectTransform frame = RunTimerUI.Rounded("Frame", picture, new Color(0.05f, 0.06f, 0.14f, 1f), 2.2f);
            const float border = 16f, caption = 58f;
            frame.anchorMin = Vector2.zero;
            frame.anchorMax = Vector2.one;
            frame.offsetMin = new Vector2(border, border + caption);
            frame.offsetMax = new Vector2(-border, -border);
            frame.gameObject.AddComponent<Mask>();      // rounded corners for the picture
            if (scene != null)
            {
                Image drawing = Picture("Drawing", frame, scene);
                var fitter = drawing.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = scene.rect.width / scene.rect.height;
            }

            TextMeshProUGUI text = RunTimerUI.Write("Caption", picture, font, 28f, RunTimerUI.TextColor, TextAlignmentOptions.Center);
            RunTimerUI.Place(text.rectTransform, border, CardHeight - border - caption + 10f, PictureWidth - border * 2f, 44f);
            text.text = captionText;
            text.enableAutoSizing = true;
            text.fontSizeMin = 16f;
            text.fontSizeMax = 28f;
        }

        private void BuildResults()
        {
            ring = RunTimerUI.MakeRing();
            const float dialY = Pad + 22f;
            Ring("Track", RunTimerUI.Track, dialY);
            dial = Ring("Fill", MenuStyle.AccentAmber, dialY);
            dial.type = Image.Type.Filled;
            dial.fillMethod = Image.FillMethod.Radial360;
            dial.fillOrigin = (int)Image.Origin360.Top;
            dial.fillClockwise = true;
            hand = RunTimerUI.Rounded("Hand", results, RunTimerUI.TextColor, 10f);
            hand.anchorMin = hand.anchorMax = new Vector2(0f, 1f);
            hand.pivot = new Vector2(0.5f, 0.12f);
            hand.anchoredPosition = new Vector2(Pad + DialSize * 0.5f, -dialY - DialSize * 0.5f);
            hand.sizeDelta = new Vector2(7f, DialSize * 0.36f);

            float left = Pad + DialSize + 28f, right = ResultsWidth - left - Pad;
            TextMeshProUGUI caption = RunTimerUI.Write("Caption", results, font, 28f, RunTimerUI.TextSoft, TextAlignmentOptions.Left);
            RunTimerUI.Place(caption.rectTransform, left, Pad - 8f, right, 34f);
            caption.text = "Final time";
            clock = RunTimerUI.Write("Clock", results, font, 118f, RunTimerUI.TextColor, TextAlignmentOptions.Left);
            clock.characterSpacing = 0f;
            RunTimerUI.Place(clock.rectTransform, left, Pad + 20f, right, 120f);

            // "New record!" on the corner of the card, a little crooked, like a stamp
            badge = RunTimerUI.Rounded("Badge", results, MenuStyle.AccentAmber, 1.4f);
            badge.anchorMin = badge.anchorMax = Vector2.one;
            badge.anchoredPosition = new Vector2(-96f, -4f);
            badge.sizeDelta = new Vector2(236f, 56f);
            badge.localRotation = Quaternion.Euler(0f, 0f, -5f);
            badgeGroup = badge.gameObject.AddComponent<CanvasGroup>();
            TextMeshProUGUI stamp = RunTimerUI.Write("Text", badge, font, 34f, RunTimerUI.PanelColor, TextAlignmentOptions.Center);
            Fill(stamp.rectTransform);
            stamp.text = "New record!";

            rowsRoot = (RectTransform)new GameObject("Rows", typeof(RectTransform)).transform;
            rowsRoot.SetParent(results, false);
            Fill(rowsRoot);

            best = RunTimerUI.Write("Best", results, font, 28f, MenuStyle.AccentAmber, TextAlignmentOptions.Center);
            RunTimerUI.Place(best.rectTransform, Pad, CardHeight - Pad - 38f, ResultsWidth - Pad * 2f, 40f);
        }

        private Image Ring(string objectName, Color color, float y)
        {
            Image circle = Picture(objectName, results, ring);
            circle.color = color;
            RunTimerUI.Place(circle.rectTransform, Pad, y, DialSize, DialSize);
            return circle;
        }

        internal static RectTransform Card(string objectName, Transform parent, float x, float width, out CanvasGroup group)
        {
            RectTransform card = RunTimerUI.Rounded(objectName, parent, RunTimerUI.PanelColor, 0.9f);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = new Vector2(x, CardY);
            card.sizeDelta = new Vector2(width, CardHeight);
            group = card.gameObject.AddComponent<CanvasGroup>();
            return card;
        }

        private void CreateRow(RunTimerUI.Split split)
        {
            float y = Pad + 158f + rows.Count * (RowHeight + RowGap), width = ResultsWidth - Pad * 2f;
            RectTransform back = RunTimerUI.Rounded("Row " + split.name, rowsRoot, RunTimerUI.BoxColor, 2.4f);
            RunTimerUI.Place(back, Pad, y, width, RowHeight);

            bool compared = split.best > 0f;
            float delta = split.time - split.best;
            Color color = !compared ? RunTimerUI.TextColor : delta <= 0f ? RunTimerUI.Ahead : RunTimerUI.Behind;
            RectTransform bar = RunTimerUI.Rounded("Bar", back, compared ? color : MenuStyle.AccentAmber, 10f);
            RunTimerUI.Place(bar, 12f, 13f, 6f, RowHeight - 26f);

            Cell(back, split.name, RunTimerUI.TextColor, 34f, width * 0.4f, TextAlignmentOptions.Left);
            string difference = compared ? (delta <= 0f ? "-" : "+") + Mathf.Abs(delta).ToString("0.0", CultureInfo.InvariantCulture) : "";
            Cell(back, difference, color, width * 0.42f, width * 0.22f, TextAlignmentOptions.Right);
            Cell(back, RunTimerUI.Short(split.time), RunTimerUI.TextColor, width * 0.62f, width * 0.38f - 24f, TextAlignmentOptions.Right);

            var row = new Row { rect = back, group = back.gameObject.AddComponent<CanvasGroup>() };
            row.group.alpha = 0f;
            rows.Add(row);
        }

        private void Cell(RectTransform row, string content, Color color, float x, float width, TextAlignmentOptions alignment)
        {
            TextMeshProUGUI text = RunTimerUI.Write("Text", row, font, 32f, color, alignment);
            RunTimerUI.Place(text.rectTransform, x, 9f, width, RowHeight - 18f);
            text.text = content;
        }

        internal static Image Picture(string objectName, Transform parent, Sprite sprite)
        {
            var go = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        internal static void Fill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private void OnDestroy()
        {
            if (ring == null) return;
            Destroy(ring.texture);
            Destroy(ring);
        }

        // ---------- the show ----------

        /// <summary>Everything slides in, the time runs up to the final one, then the waves one by one and the record.</summary>
        public void Play(float time, IReadOnlyList<RunTimerUI.Split> splits, bool isRecord)
        {
            record = isRecord;
            foreach (Row row in rows) Destroy(row.rect.gameObject);
            rows.Clear();
            foreach (RunTimerUI.Split split in splits) CreateRow(split);

            float before = splits.Count > 0 ? splits[splits.Count - 1].best : 0f;
            best.text = before <= 0f ? "" : (isRecord ? "Previous best  " : "Best  ") + RunTimerUI.Format(before);
            badgeGroup.alpha = 0f;
            ShowTime(0f, false);
            StopAllCoroutines();
            StartCoroutine(Show(time));
        }

        private IEnumerator Show(float time)
        {
            // Unscaled: the game is frozen on this screen
            for (float t = 0f; t < SlideSeconds; t += Time.unscaledDeltaTime)
            {
                Slide(t / SlideSeconds);
                yield return null;
            }
            Slide(1f);

            for (float t = 0f; t < CountSeconds; t += Time.unscaledDeltaTime)
            {
                float left = 1f - t / CountSeconds;
                ShowTime(time * (1f - left * left * left), false);
                yield return null;
            }
            ShowTime(time, true);

            foreach (Row row in rows)
            {
                for (float t = 0f; t < RowSeconds; t += Time.unscaledDeltaTime)
                {
                    Pop(row.rect, row.group, t / RowSeconds, 0.85f);
                    yield return null;
                }
                Pop(row.rect, row.group, 1f, 0.85f);
            }
            if (!record) yield break;

            for (float t = 0f; t < 0.3f; t += Time.unscaledDeltaTime)
            {
                Pop(badge, badgeGroup, t / 0.3f, 2f);       // stamped from above
                yield return null;
            }
            badgeGroup.alpha = 1f;
            while (true)
            {
                badge.localScale = Vector3.one * (1f + 0.03f * Mathf.Sin(Time.unscaledTime * 4f));
                yield return null;
            }
        }

        private void Slide(float x)
        {
            float k = Mathf.SmoothStep(0f, 1f, x);
            titleGroup.alpha = pictureGroup.alpha = resultsGroup.alpha = k;
            titleRect.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, k);
            float left = -(PictureWidth + Gap + ResultsWidth) * 0.5f, away = SlideFrom * (1f - k);
            picture.anchoredPosition = new Vector2(left + PictureWidth * 0.5f - away, CardY);
            picture.localRotation = Quaternion.Euler(0f, 0f, 1.6f * k);     // hung a little crooked
            results.anchoredPosition = new Vector2(left + PictureWidth + Gap + ResultsWidth * 0.5f + away, CardY);
        }

        private static void Pop(RectTransform rect, CanvasGroup group, float x, float from)
        {
            float k = Mathf.SmoothStep(0f, 1f, x);
            group.alpha = k;
            rect.localScale = Vector3.one * Mathf.Lerp(from, 1f, k);
        }

        private void ShowTime(float time, bool final)
        {
            clock.text = RunTimerUI.ClockText(time, ColorUtility.ToHtmlStringRGB(final && record ? MenuStyle.AccentAmber : RunTimerUI.TextColor));
            float minute = Mathf.Repeat(time, 60f) / 60f;
            dial.fillAmount = final ? 1f : minute;
            hand.localRotation = Quaternion.Euler(0f, 0f, -360f * minute);
        }
    }
}
