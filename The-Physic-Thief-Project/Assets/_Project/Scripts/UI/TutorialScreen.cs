using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Core;

namespace PhysicsThief.UI
{
    /// <summary>
    /// "How to play" guide. Shown while the GameManager is in GameState.Tutorial:
    ///  - right after the level finishes loading from the main menu (GameManager.showTutorialOnLevelStart);
    ///  - whenever the player presses H during play.
    /// Any key or mouse click closes it and gameplay resumes. Gameplay time is frozen while it is open.
    /// Built from code and kept across scenes: no prefab or scene wiring.
    /// </summary>
    public class TutorialScreen : MonoBehaviour
    {
        private const Key OpenKey = Key.H;

        private const string Title = "Welcome to The Physics Thief!";

        private const string Intro =
            "Clear enemy waves, solve mini-puzzles between rounds to upgrade your briefcase, and defeat the final boss as fast as possible.";

        private const string Body =
            "<b><color=#FFB347>How to play:</color></b>\n" +
            "•  <b>W A S D:</b> Move.\n" +
            "•  <b>Shift (Hold):</b> Sprint.\n" +
            "•  <b>C (Hold):</b> Crouch.\n" +
            "•  <b>Right Click (Hold):</b> Open the inspecting menu to scan properties. While scanning, press the number corresponding to the property you want to steal to store it in your inventory.\n" +
            "•  <b>Number Keys (1-5):</b> Select the slots to use: selected slots are bigger and lit.\n" +
            "•  <b>Left Click:</b> Paste the selected properties onto another object or enemy.\n" +
            "•  <b>X:</b> Open the briefcase and discard properties: click them or press their number. X or Esc closes it.\n" +
            "\n" +
            "<b><color=#FFB347>Property guide:</color></b>\n" +
            "•  <b>Velocity:</b> Click to apply it to a target, set the vector's direction and release the key. Higher velocity usually means higher damage!\n" +
            "•  <b>Mass:</b> Higher mass means higher kinetic energy—and higher damage! (Tip: try applying a massive weight to a flying enemy and see what happens).\n" +
            "•  <b>Hardness:</b> If I throw a pillow at you, it doesn't hurt. If I throw a rock, you're gonna dodge. You get the idea.\n" +
            "•  <b>Temperature:</b> Extreme heat can melt metal and ignite enemies, while extreme cold can pull off some neat magic tricks. From 100 degrees the object bursts into flames and sets fire to the enemies around it. Just be careful to not burn yourself!\n" +
            "•  <b>Magnetism:</b> Turns an object into a magnet: it drags the metal around it and tears the armor off the beetles.\n" +
            "•  <b>Black hole:</b> Select a magnetism and a mass of at least 200 kg, and paste them together: everything around gets sucked in, enemies too. Add a temperature of 100 or more and it burns them as well!\n" +
            "•  <b>Shatter:</b> Paste a temperature of 0 or less together with a hardness of 3 or less: the enemy freezes and blows up, and the splinters hit the others.\n" +
            "•  <b>Hot air balloon:</b> Paste a temperature of 100 or more together with a mass of 2 kg or less: the enemy floats up and explodes in a ball of fire.\n" +
            "•  <b>Magnetic cannon:</b> Paste a temperature of 0 or less together with a magnetism: the object shoots through all the enemies nearby.\n" +
            "\n" +
            "<b>Need health?</b> An apple a day keeps the doctor away. Grab apples from trees to heal up!";

        private const string FooterFirstTime = "Press any key to start.";
        private const string FooterReopened = "Press any key to continue.";
        private const string FooterHint = "Press “H” anytime to open this guide.";

        private static TutorialScreen instance;

        private GameObject panel;
        private TextMeshProUGUI footer;
        private bool shownBefore;
        private bool closing;
        private int openedFrame;
        private bool fontApplied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance == null) instance = Create();
        }

        private void Update()
        {
            GameManager gm = GameManager.Instance;
            bool wanted = gm != null && gm.State == GameState.Tutorial;

            if (wanted != panel.activeSelf)
            {
                if (wanted)
                {
                    ApplyFont(gm.TutorialFont);
                    footer.text = (shownBefore ? FooterReopened : FooterFirstTime) + "\n<size=80%>" + FooterHint + "</size>";
                    shownBefore = true;
                    openedFrame = Time.frameCount;
                }
                panel.SetActive(wanted);
            }

            if (gm == null) return;

            if (wanted)
            {
                // Skip the frame it opened on, so the H press that opened it does not close it again.
                if (!closing && Time.frameCount > openedFrame && AnyInputPressed()) StartCoroutine(CloseNextFrame());
            }
            else if (gm.State == GameState.Playing)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb[OpenKey].wasPressedThisFrame) gm.OpenTutorial();
            }
        }

        /// <summary>Uses the main menu font (assigned on the GameManager) for every text of the guide.</summary>
        private void ApplyFont(TMP_FontAsset font)
        {
            if (font == null || fontApplied) return;
            foreach (TextMeshProUGUI text in GetComponentsInChildren<TextMeshProUGUI>(true)) text.font = font;
            fontApplied = true;
        }

        // Closing one frame later keeps the closing key/click from also reaching the player (jump, paste...).
        private IEnumerator CloseNextFrame()
        {
            closing = true;
            yield return null;
            closing = false;
            if (GameManager.Instance != null) GameManager.Instance.CloseTutorial();
        }

        private static bool AnyInputPressed()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame) return true;

            Mouse mouse = Mouse.current;
            return mouse != null && (mouse.leftButton.wasPressedThisFrame
                                     || mouse.rightButton.wasPressedThisFrame
                                     || mouse.middleButton.wasPressedThisFrame);
        }

        // ── UI built from code ───────────────────────────────────────────────
        private static TutorialScreen Create()
        {
            var root = new GameObject("TutorialScreen", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(root);

            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;   // above the HUD and menus, below the loading indicator (1000)
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var screen = root.AddComponent<TutorialScreen>();

            // Full-screen dark scrim; it also swallows clicks on whatever is behind it.
            RectTransform scrim = Box("Scrim", root.transform, MenuStyle.PauseScrim, Vector2.zero, Vector2.one);
            screen.panel = scrim.gameObject;

            RectTransform card = Box("Card", scrim, MenuStyle.PanelCard, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            card.sizeDelta = new Vector2(1320f, 960f);

            // Amber accent bar along the top of the card.
            RectTransform accent = Box("Accent", card, MenuStyle.AccentAmber, new Vector2(0f, 1f), Vector2.one);
            accent.pivot = new Vector2(0.5f, 1f);
            accent.sizeDelta = new Vector2(0f, 6f);

            const float pad = 64f;

            TextMeshProUGUI title = Text("Title", card, Title, MenuStyle.PauseTitleSize, MenuStyle.AccentAmber, TextAlignmentOptions.Center);
            Place(title.rectTransform, top: 44f, height: 70f, pad);
            title.fontStyle = FontStyles.Bold;

            TextMeshProUGUI intro = Text("Intro", card, Intro, 26f, MenuStyle.TextPrimary, TextAlignmentOptions.Center);
            Place(intro.rectTransform, top: 122f, height: 76f, pad);
            intro.fontStyle = FontStyles.Italic;

            RectTransform separator = Box("Separator", card, MenuStyle.SeparatorLine, new Vector2(0f, 1f), Vector2.one);
            Place(separator, top: 212f, height: 2f, pad);

            TextMeshProUGUI body = Text("Body", card, Body, 24f, MenuStyle.TextPrimary, TextAlignmentOptions.TopLeft);
            Place(body.rectTransform, top: 236f, height: 560f, pad);
            body.enableAutoSizing = true;   // shrinks the text if it does not fit, never grows it
            body.fontSizeMin = 14f;
            body.fontSizeMax = 24f;
            body.lineSpacing = 6f;
            body.paragraphSpacing = 6f;

            screen.footer = Text("Footer", card, FooterFirstTime, 30f, MenuStyle.AccentAmber, TextAlignmentOptions.Center);
            RectTransform footerRect = screen.footer.rectTransform;
            footerRect.anchorMin = Vector2.zero;
            footerRect.anchorMax = new Vector2(1f, 0f);
            footerRect.pivot = new Vector2(0.5f, 0f);
            footerRect.anchoredPosition = new Vector2(0f, 36f);
            footerRect.sizeDelta = new Vector2(-pad * 2f, 90f);

            screen.panel.SetActive(false);
            return screen;
        }

        /// <summary>Stretches an element across the card width (minus padding), 'top' px below the card's top edge.</summary>
        private static void Place(RectTransform rect, float top, float height, float pad)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -top);
            rect.sizeDelta = new Vector2(-pad * 2f, height);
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
            text.richText = true;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            return text;
        }

        private static RectTransform Box(string name, Transform parent, Color color, Vector2 anchorMin, Vector2 anchorMax)
        {
            var box = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)box.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            box.GetComponent<Image>().color = color;
            return rect;
        }
    }
}
