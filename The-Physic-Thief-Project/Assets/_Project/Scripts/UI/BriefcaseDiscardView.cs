using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Player;
using PhysicsThief.Properties;
using PhysicsThief.Tutorial;

namespace PhysicsThief.UI
{
    /// <summary>
    /// What is written over the open briefcase: the number under each energy and, on the lid, what the cursor is on (or how
    /// to throw things away). Built from code by BriefcaseDiscard, which moves the numbers along with the energies.
    /// </summary>
    public class BriefcaseDiscardView : MonoBehaviour
    {
        // In pixels of a screen 1080 high.
        private const float ScreenHeight = 1080f;
        private const float NumberBelow = 74f;
        private const float LidAbove = 316f;
        private const float FadeTime = 0.12f;
        private const string Help = "CLICK OR PRESS 1-5 TO DISCARD\n<size=75%><color=#FFFFFFB0>X / ESC   CLOSE</color></size>";
        private const string EmptyHelp = "EMPTY\n<size=75%><color=#FFFFFFB0>X / ESC   CLOSE</color></size>";

        private readonly TextMeshProUGUI[] numbers = new TextMeshProUGUI[BriefcaseModel.MaxSlotCount];
        private readonly Image[] caps = new Image[BriefcaseModel.MaxSlotCount];
        private TextMeshProUGUI lid;
        private Canvas canvas;
        private CanvasGroup group;

        public static BriefcaseDiscardView Create()
        {
            return new GameObject("BriefcaseDiscardView").AddComponent<BriefcaseDiscardView>();
        }

        private void Awake()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5;    // above the HUD, below the menus
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, ScreenHeight);
            scaler.matchWidthOrHeight = 1f;     // like the camera: its view follows the height of the screen
            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;

            TMP_FontAsset font = TutorialCardView.FindFont();
            for (int i = 0; i < numbers.Length; i++)
            {
                RectTransform cap = Child("Number " + (i + 1), transform, new Vector2(34f, 34f));
                caps[i] = cap.gameObject.AddComponent<Image>();
                caps[i].raycastTarget = false;
                numbers[i] = Write(Child("Text", cap, new Vector2(34f, 34f)), font, 22f);
                numbers[i].text = (i + 1).ToString();
            }
            lid = Write(Child("Lid", transform, new Vector2(560f, 110f)), font, 34f);
            lid.enableAutoSizing = true;
            lid.fontSizeMin = 12f;
            lid.fontSizeMax = 34f;
            canvas.enabled = false;
        }

        /// <summary>Shows or hides everything; 'pointed' = the slot under the cursor, -1 if none.</summary>
        public void Show(bool shown, BriefcaseModel model, int pointed)
        {
            // Unscaled: it also goes away when a menu freezes the game.
            group.alpha = Mathf.MoveTowards(group.alpha, shown ? 1f : 0f, Time.unscaledDeltaTime / FadeTime);
            canvas.enabled = group.alpha > 0f;
            if (!canvas.enabled || !shown) return;

            for (int i = 0; i < numbers.Length; i++)
            {
                PropertyValue? content = model.GetSlot(i);
                caps[i].gameObject.SetActive(model.IsSlotUnlocked(i));
                bool on = i == pointed;
                Color color = content.HasValue ? AttributePalette.Get(content.Value.type) : new Color(1f, 1f, 1f, 0.3f);
                caps[i].color = on ? color : new Color(0.06f, 0.03f, 0.02f, content.HasValue ? 0.75f : 0.35f);
                numbers[i].color = on ? new Color(0.06f, 0.03f, 0.02f) : color;
                caps[i].rectTransform.localScale = Vector3.one * (on ? 1.2f : 1f);
            }

            PropertyValue? named = model.GetSlot(pointed);
            if (named.HasValue)
            {
                Color color = AttributePalette.Get(named.Value.type);
                lid.text = "<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">" + named.Value.type.ToString().ToUpperInvariant()
                         + "</color>\n" + named.Value.GetFormattedValue();
            }
            else lid.text = model.IsEmpty ? EmptyHelp : Help;
        }

        /// <summary>Puts the number of a slot under its energy; the lid is above the middle ones.</summary>
        public void Place(int slot, Vector2 onScreen)
        {
            if (slot >= caps.Length) return;
            Vector2 place = FromCorner(onScreen);
            caps[slot].rectTransform.anchoredPosition = place + Vector2.down * NumberBelow;
            if (slot == 0) lid.rectTransform.anchoredPosition = FromCorner(new Vector2(0.5f, onScreen.y)) + Vector2.up * LidAbove;
        }

        private static Vector2 FromCorner(Vector2 onScreen) =>
            new Vector2(onScreen.x * ScreenHeight * Screen.width / Screen.height, onScreen.y * ScreenHeight);

        private static RectTransform Child(string childName, Transform parent, Vector2 size)
        {
            var child = new GameObject(childName, typeof(RectTransform));
            var rect = (RectTransform)child.transform;
            rect.SetParent(parent, false);
            bool top = parent.GetComponent<Canvas>() != null;
            rect.anchorMin = rect.anchorMax = top ? Vector2.zero : new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            return rect;
        }

        private static TextMeshProUGUI Write(RectTransform place, TMP_FontAsset font, float size)
        {
            TextMeshProUGUI text = place.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }
    }
}
