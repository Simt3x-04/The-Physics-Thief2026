using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Core;
using PhysicsThief.Level;

namespace PhysicsThief.UI
{
    /// <summary>
    /// What is on the death screen, with the same look as the ending screen (EndingResults): the village behind, Gino defeated
    /// on a framed picture, and a card that says how far he got, where he starts again and a tip for the next try.
    /// Built in code by DeathScreenController inside its panel; the buttons are the ones of the prefab.
    /// </summary>
    public class DeathResults : MonoBehaviour
    {
        // Canvas units, reference 1920x1080. The cards have the sizes of the ending screen.
        private const float RowHeight = 66f, RowGap = 12f;
        private const float RowsTop = 34f;
        private const float TipHeight = 146f;
        private const float SlideSeconds = 0.45f;
        private const float SlideFrom = 70f;

        private static readonly Color Shade = new Color(0.10f, 0.03f, 0.09f, 0.78f);       // darker and redder than the ending
        private static readonly Color TitleColor = new Color(1f, 0.45f, 0.42f, 1f);

        private static readonly string[] Tips =
        {
            "Velocity and Hardness on the same object make a deadly shot",
            "Paste a low Hardness on an enemy: every hit hurts it more",
            "Temperature 0 or less freezes an enemy, 100 or more burns it",
            "A huge Mass pins an enemy down, and makes a hornet fall",
            "The apples on the trees give you health back",
            "Win the minigames between the waves: they upgrade your briefcase"
        };
        private static int nextTip = -1;

        private RectTransform titleRect, picture, card;
        private CanvasGroup titleGroup, pictureGroup, cardGroup;
        private TextMeshProUGUI tip;
        private readonly List<TextMeshProUGUI> values = new List<TextMeshProUGUI>();
        private TMP_FontAsset font;

        /// <summary>Puts everything in 'panel', behind the buttons.</summary>
        public static DeathResults Create(RectTransform panel, Sprite background, Sprite scene, TMP_FontAsset font, string title)
        {
            var root = new GameObject("Results", typeof(RectTransform));
            root.transform.SetParent(panel, false);
            root.transform.SetAsFirstSibling();
            EndingResults.Fill((RectTransform)root.transform);
            var view = root.AddComponent<DeathResults>();
            view.font = font;
            view.Build(background, scene, title);
            return view;
        }

        private void Build(Sprite background, Sprite scene, string title)
        {
            EndingResults.BuildBackdrop(transform, background, Shade);

            titleRect = (RectTransform)new GameObject("Title", typeof(RectTransform)).transform;
            titleRect.SetParent(transform, false);
            titleRect.anchoredPosition = new Vector2(0f, 366f);
            titleRect.sizeDelta = new Vector2(1500f, 100f);
            titleGroup = titleRect.gameObject.AddComponent<CanvasGroup>();
            TextMeshProUGUI text = RunTimerUI.Write("Text", titleRect, font, 88f, TitleColor, TextAlignmentOptions.Center);
            EndingResults.Fill(text.rectTransform);
            text.text = title;

            const float left = -(EndingResults.PictureWidth + EndingResults.Gap + EndingResults.ResultsWidth) * 0.5f;
            picture = EndingResults.Card("Picture", transform, left + EndingResults.PictureWidth * 0.5f, EndingResults.PictureWidth, out pictureGroup);
            EndingResults.BuildPicture(picture, scene, font, "The vegetables got you this time, Gino...");
            card = EndingResults.Card("Card", transform, left + EndingResults.PictureWidth + EndingResults.Gap + EndingResults.ResultsWidth * 0.5f,
                                      EndingResults.ResultsWidth, out cardGroup);
            AddRow("Defeated in", RunTimerUI.TextColor);
            AddRow("Run time", RunTimerUI.TextColor);
            AddRow("Upgrades", RunTimerUI.TextColor);
            AddRow("You restart from", MenuStyle.AccentAmber);
            BuildTip();
        }

        private void AddRow(string label, Color valueColor)
        {
            const float width = EndingResults.ResultsWidth - EndingResults.Pad * 2f;
            RectTransform back = RunTimerUI.Rounded("Row " + label, card, RunTimerUI.BoxColor, 2.4f);
            RunTimerUI.Place(back, EndingResults.Pad, RowsTop + values.Count * (RowHeight + RowGap), width, RowHeight);
            RectTransform bar = RunTimerUI.Rounded("Bar", back, valueColor == MenuStyle.AccentAmber ? valueColor : TitleColor, 10f);
            RunTimerUI.Place(bar, 12f, 13f, 6f, RowHeight - 26f);

            Cell(back, label, RunTimerUI.TextSoft, 34f, width * 0.52f - 34f, TextAlignmentOptions.Left);
            values.Add(Cell(back, "", valueColor, width * 0.52f, width * 0.48f - 24f, TextAlignmentOptions.Right));
        }

        private TextMeshProUGUI Cell(RectTransform row, string content, Color color, float x, float width, TextAlignmentOptions alignment)
        {
            TextMeshProUGUI text = RunTimerUI.Write("Text", row, font, 30f, color, alignment);
            RunTimerUI.Place(text.rectTransform, x, 9f, width, RowHeight - 18f);
            text.enableAutoSizing = true;
            text.fontSizeMin = 16f;
            text.fontSizeMax = 30f;
            text.text = content;
            return text;
        }

        private void BuildTip()
        {
            const float width = EndingResults.ResultsWidth - EndingResults.Pad * 2f;
            RectTransform box = RunTimerUI.Rounded("Tip", card, new Color(1f, 0.702f, 0.278f, 0.13f), 1.8f);
            RunTimerUI.Place(box, EndingResults.Pad, EndingResults.CardHeight - EndingResults.Pad - TipHeight, width, TipHeight);
            TextMeshProUGUI label = RunTimerUI.Write("Label", box, font, 20f, MenuStyle.AccentAmber, TextAlignmentOptions.Left);
            label.characterSpacing = 8f;
            RunTimerUI.Place(label.rectTransform, 24f, 14f, width - 48f, 26f);
            label.text = "Tip";
            tip = RunTimerUI.Write("Text", box, font, 27f, RunTimerUI.TextColor, TextAlignmentOptions.TopLeft);
            RunTimerUI.Place(tip.rectTransform, 24f, 44f, width - 48f, TipHeight - 56f);
            tip.textWrappingMode = TextWrappingModes.Normal;
            tip.enableAutoSizing = true;
            tip.fontSizeMin = 17f;
            tip.fontSizeMax = 27f;
        }

        // ---------- the show ----------

        /// <summary>Reads how the run was going, then slides everything in.</summary>
        public void Play()
        {
            GameManager gm = GameManager.Instance;
            WaveDirector waves = FindFirstObjectByType<WaveDirector>();
            bool inRun = gm != null && gm.CheckpointReached && waves != null;
            string step = waves != null && !waves.AllCleared ? waves.StepName(waves.CurrentStep) : "Boss";

            values[0].text = inRun ? step : "Tutorial";
            values[1].text = inRun ? RunTimerUI.Short(gm.RunTime) : "--:--";
            values[2].text = waves != null ? waves.CollectedUpgrades + "/" + waves.UpgradeCount : "-";
            values[3].text = gm != null && !gm.RestartLevelOnRetry && waves != null ? step : "The beginning";

            nextTip = nextTip < 0 ? Random.Range(0, Tips.Length) : (nextTip + 1) % Tips.Length;
            tip.text = Tips[nextTip];

            StopAllCoroutines();
            StartCoroutine(Show());
        }

        private IEnumerator Show()
        {
            // Unscaled: the game is frozen on this screen
            for (float t = 0f; t < SlideSeconds; t += Time.unscaledDeltaTime)
            {
                Slide(t / SlideSeconds);
                yield return null;
            }
            Slide(1f);
        }

        private void Slide(float x)
        {
            float k = Mathf.SmoothStep(0f, 1f, x);
            titleGroup.alpha = pictureGroup.alpha = cardGroup.alpha = k;
            titleRect.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, k);
            const float left = -(EndingResults.PictureWidth + EndingResults.Gap + EndingResults.ResultsWidth) * 0.5f;
            float away = SlideFrom * (1f - k);
            picture.anchoredPosition = new Vector2(left + EndingResults.PictureWidth * 0.5f - away, EndingResults.CardY);
            picture.localRotation = Quaternion.Euler(0f, 0f, -1.6f * k);    // fallen a little on one side
            card.anchoredPosition = new Vector2(left + EndingResults.PictureWidth + EndingResults.Gap + EndingResults.ResultsWidth * 0.5f + away,
                                                EndingResults.CardY);
        }
    }
}
