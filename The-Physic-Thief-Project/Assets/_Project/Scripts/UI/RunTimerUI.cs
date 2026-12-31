using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Core;
using PhysicsThief.Level;
using PhysicsThief.Tutorial;

namespace PhysicsThief.UI
{
    /// <summary>
    /// The clock of the speedrun, in the top right corner: the time of the run (GameManager.RunTime, from the end of the
    /// tutorial to the death of the boss), a dial that goes round once a minute, and one box for each wave with the time at
    /// which it was cleared. The best run is saved on this computer: a wave cleared sooner than in that run is green, later
    /// is red. It only shows the state of the GameManager and of the WaveDirector.
    /// It creates itself in every level that has a WaveDirector: nothing to place in the scene.
    /// </summary>
    public class RunTimerUI : MonoBehaviour
    {
        // Same family as the minimap and the tutorial card. Canvas units, reference 1920x1080.
        internal static readonly Color PanelColor = new Color(0.06f, 0.09f, 0.16f, 0.9f);
        internal static readonly Color BoxColor = new Color(1f, 1f, 1f, 0.07f);
        internal static readonly Color TextColor = new Color(0.95f, 0.97f, 1f, 1f);
        internal static readonly Color TextSoft = new Color(0.95f, 0.97f, 1f, 0.5f);
        internal static readonly Color Track = new Color(1f, 1f, 1f, 0.14f);
        internal static readonly Color Ahead = new Color(0.45f, 0.93f, 0.55f, 1f);
        internal static readonly Color Behind = new Color(1f, 0.45f, 0.42f, 1f);

        private const float Margin = 24f;           // like the minimap on the other side
        private const float Width = 372f;
        private const float Height = 152f;
        private const float Pad = 14f;
        private const float DialSize = 56f;
        private const float TimeSize = 58f;
        private const float BoxHeight = 46f;
        private const float BoxGap = 8f;
        private const float FadeSeconds = 0.5f;
        private const float SlideIn = 40f;
        private const float DeltaSeconds = 5f;      // the difference from the best run stays this long
        private const string BestKey = "PhysicsThief.BestRun";

        private class Box
        {
            public TextMeshProUGUI Name, Time;
            public Image Bar;
            public string Title;
            public float Split = -1f;               // seconds of the run when it was cleared, negative = not yet
            public float ClearedAt = -1f;
            public float Pop;
        }

        private static RunTimerUI current;

        /// <summary>Lower edge of the panel, in pixels from the bottom of the screen; 0 while it is not shown.</summary>
        public static float BottomOnScreen =>
            current != null && current.canvas.enabled ? current.corners[0].y : 0f;

        /// <summary>True if the run that has just ended was the best one so far.</summary>
        public static bool IsNewRecord { get; private set; }

        /// <summary>One wave of a finished run, for the ending screen. Seconds of the run; best is 0 without an earlier run.</summary>
        public struct Split
        {
            public string name;
            public float time, best;
        }

        /// <summary>The waves of the run that has just ended (empty until then).</summary>
        public static IReadOnlyList<Split> LastRun => lastRun;
        private static readonly List<Split> lastRun = new List<Split>();

        private readonly List<Box> boxes = new List<Box>();
        private readonly Vector3[] corners = new Vector3[4];
        private WaveDirector director;
        private Canvas canvas;
        private CanvasGroup group;
        private RectTransform panel, hand;
        private Image dial;
        private TextMeshProUGUI caption, best, clock;
        private Sprite ring;
        private float[] bestSplits = new float[0];
        private bool started, ended;
        private int cleared;
        private float shown;            // 0 = hidden, 1 = in place

        // ---------- auto-create ----------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (current != null) return;
            WaveDirector waves = FindFirstObjectByType<WaveDirector>();
            if (waves == null) return;      // main menu
            var root = new GameObject("RunTimerCanvas");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<RunTimerUI>().director = waves;
        }

        private void Awake()
        {
            current = this;
            IsNewRecord = false;
            lastRun.Clear();
        }

        private void Start()
        {
            LoadBest();
            Build(TutorialCardView.FindFont());
        }

        private void OnDestroy()
        {
            if (current == this) current = null;
            if (ring != null)
            {
                Destroy(ring.texture);
                Destroy(ring);
            }
        }

        // ---------- every frame ----------

        private void Update()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || director == null) return;
            if (!started && gm.IsRunTimerRunning) Begin();

            // Hidden during the tutorial and behind the pause, death and guide screens.
            bool show = started && gm.State == GameState.Playing;
            shown = show ? Mathf.MoveTowards(shown, 1f, Time.unscaledDeltaTime / FadeSeconds) : 0f;
            canvas.enabled = shown > 0f;
            if (!canvas.enabled) return;

            float k = Mathf.SmoothStep(0f, 1f, shown);
            group.alpha = k;
            panel.anchoredPosition = new Vector2(-Margin + SlideIn * (1f - k), -Margin);
            panel.GetWorldCorners(corners);

            while (cleared < Mathf.Min(director.CurrentStep, boxes.Count)) Clear(boxes[cleared++], gm.RunTime);
            if (!ended && director.AllCleared) End();
            Draw(gm.RunTime);
        }

        private void Begin()
        {
            started = true;
            WaveSpawner.DebugKillUsed = false;
        }

        private void Clear(Box box, float time)
        {
            box.Split = time;
            box.ClearedAt = Time.time;
            box.Pop = 1f;
        }

        private void End()
        {
            ended = true;
            for (int i = 0; i < boxes.Count; i++)
                lastRun.Add(new Split { name = boxes[i].Title, time = boxes[i].Split, best = NothingToCompare ? 0f : bestSplits[i] });
            if (WaveSpawner.DebugKillUsed || boxes.Count == 0) return;     // enemies killed with the debug key: it does not count

            float time = boxes[boxes.Count - 1].Split;
            float record = BestTime;
            if (record > 0f && time >= record) return;
            IsNewRecord = true;
            SaveBest();
        }

        private void Draw(float time)
        {
            // The last instant shines: gold numbers, and a soft pulse
            float pulse = ended ? 0.5f + 0.5f * Mathf.Sin(Time.time * 6f) : 0f;
            string main = ColorUtility.ToHtmlStringRGB(ended ? Color.Lerp(MenuStyle.AccentAmber, Color.white, pulse * 0.6f) : TextColor);
            clock.text = ClockText(time, main);

            float minute = Mathf.Repeat(time, 60f) / 60f;
            dial.fillAmount = ended ? 1f : minute;
            hand.localRotation = Quaternion.Euler(0f, 0f, -360f * minute);

            caption.text = IsNewRecord ? "New record!" : ended ? "Final time" : "Run time";
            caption.color = IsNewRecord ? MenuStyle.AccentAmber : TextSoft;

            for (int i = 0; i < boxes.Count; i++) DrawBox(boxes[i], i, i == cleared && !ended);
        }

        private void DrawBox(Box box, int index, bool active)
        {
            box.Pop = Mathf.MoveTowards(box.Pop, 0f, Time.deltaTime / 0.35f);
            box.Bar.rectTransform.parent.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(box.Pop * Mathf.PI));

            if (box.Split < 0f)
            {
                box.Name.color = active ? MenuStyle.AccentAmber : TextSoft;
                box.Time.text = "--:--";
                box.Time.color = active ? TextColor : TextSoft;
                Color bar = MenuStyle.AccentAmber;
                bar.a = 0.45f + 0.45f * Mathf.Sin(Time.time * 4f);
                box.Bar.color = active ? bar : Track;
                return;
            }

            bool compared = !NothingToCompare && index < bestSplits.Length && bestSplits[index] > 0f;
            float delta = compared ? box.Split - bestSplits[index] : 0f;
            Color color = !compared ? TextColor : delta <= 0f ? Ahead : Behind;
            bool showDelta = compared && Time.time - box.ClearedAt < DeltaSeconds;
            box.Name.color = TextSoft;
            box.Time.text = showDelta ? (delta <= 0f ? "-" : "+") + Mathf.Abs(delta).ToString("0.0", CultureInfo.InvariantCulture)
                                      : Short(box.Split);
            box.Time.color = color;
            box.Bar.color = compared ? color : MenuStyle.AccentAmber;
        }

        // The very first run has nothing to be compared with.
        private bool NothingToCompare => bestSplits.Length != boxes.Count;

        // ---------- the best run ----------

        private float BestTime => bestSplits.Length > 0 ? bestSplits[bestSplits.Length - 1] : 0f;

        private void LoadBest()
        {
            string saved = PlayerPrefs.GetString(BestKey, "");
            var splits = new List<float>();
            foreach (string part in saved.Split(';'))
                if (float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds)) splits.Add(seconds);
            // Of a game with other waves: only a new run can tell
            bestSplits = splits.Count == director.StepCount ? splits.ToArray() : new float[0];
        }

        private void SaveBest()
        {
            var splits = new List<string>();
            foreach (Box box in boxes) splits.Add(box.Split.ToString("0.000", CultureInfo.InvariantCulture));
            PlayerPrefs.SetString(BestKey, string.Join(";", splits));
            PlayerPrefs.Save();
        }

        // ---------- texts ----------

        /// <summary>Minutes, seconds and hundredths: 04:07.35 (1:04:07.35 after an hour).</summary>
        public static string Format(float seconds)
        {
            int hundredths = Mathf.FloorToInt(Mathf.Max(0f, seconds) * 100f + 0.001f);
            int total = hundredths / 100;
            string hours = total >= 3600 ? total / 3600 + ":" : "";
            return $"{hours}{total / 60 % 60:00}:{total % 60:00}.{hundredths % 100:00}";
        }

        // Every digit as wide as the others, otherwise the numbers would tremble while they run; ':' and '.' keep their width.
        private static string Digits(string time) =>
            // The dot first: there is one inside the tag too
            Open + time.Replace(".", Close + "." + Open).Replace(":", Close + ":" + Open) + Close;
        private const string Open = "<mspace=0.45em>", Close = "</mspace>";

        /// <summary>The big numbers: minutes and seconds in 'color' (RRGGBB), the hundredths smaller and amber.</summary>
        internal static string ClockText(float time, string color)
        {
            string text = Format(time);
            int dot = text.LastIndexOf('.');
            string amber = ColorUtility.ToHtmlStringRGB(MenuStyle.AccentAmber);
            return $"<color=#{color}>{Digits(text.Substring(0, dot))}</color><size=62%><color=#{amber}>{Digits(text.Substring(dot))}</color></size>";
        }

        internal static string Short(float seconds) => Format(seconds).Substring(0, Format(seconds).Length - 1);

        // ---------- building ----------

        private void Build(TMP_FontAsset font)
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;       // with the minimap and the other HUD overlays
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            group = gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            panel = Rounded("Panel", transform, PanelColor, 1.2f);
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one;
            panel.sizeDelta = new Vector2(Width, Height);

            // The dial: an amber ring that fills up in a minute, with a hand
            ring = MakeRing();
            float dialY = Pad + 10f;
            Circle("Track", panel, Track, Pad, dialY);
            dial = Circle("Fill", panel, MenuStyle.AccentAmber, Pad, dialY);
            dial.type = Image.Type.Filled;
            dial.fillMethod = Image.FillMethod.Radial360;
            dial.fillOrigin = (int)Image.Origin360.Top;
            dial.fillClockwise = true;
            hand = Rounded("Hand", panel, TextColor, 12f);
            hand.anchorMin = hand.anchorMax = new Vector2(0f, 1f);
            hand.pivot = new Vector2(0.5f, 0.12f);
            hand.anchoredPosition = new Vector2(Pad + DialSize * 0.5f, -dialY - DialSize * 0.5f);
            hand.sizeDelta = new Vector2(4f, DialSize * 0.36f);

            float left = Pad + DialSize + 14f, right = Width - left - Pad;
            caption = Write("Caption", panel, font, 17f, TextSoft, TextAlignmentOptions.Left);
            Place(caption.rectTransform, left, Pad - 3f, right, 20f);
            best = Write("Best", panel, font, 17f, MenuStyle.AccentAmberDim, TextAlignmentOptions.Right);
            Place(best.rectTransform, left, Pad - 3f, right, 20f);
            best.text = BestTime > 0f ? "Best " + Format(BestTime) : "";
            clock = Write("Clock", panel, font, TimeSize, TextColor, TextAlignmentOptions.Left);
            clock.characterSpacing = 0f;
            Place(clock.rectTransform, left, Pad + 14f, right, 58f);

            int count = director.StepCount;
            float width = (Width - Pad * 2f - BoxGap * (count - 1)) / Mathf.Max(1, count);
            for (int i = 0; i < count; i++) boxes.Add(CreateBox(i, width, font));
            canvas.enabled = false;
        }

        private Box CreateBox(int index, float width, TMP_FontAsset font)
        {
            RectTransform back = Rounded("Wave " + (index + 1), panel, BoxColor, 3f);
            back.anchorMin = back.anchorMax = new Vector2(0f, 0f);
            back.pivot = new Vector2(0.5f, 0.5f);
            back.anchoredPosition = new Vector2(Pad + width * 0.5f + index * (width + BoxGap), Pad - 2f + BoxHeight * 0.5f);
            back.sizeDelta = new Vector2(width, BoxHeight);

            var box = new Box { Title = director.StepName(index) };
            box.Name = Write("Name", back, font, 15f, TextSoft, TextAlignmentOptions.Center);
            box.Name.text = box.Title;
            box.Name.enableAutoSizing = true;
            box.Name.fontSizeMin = 9f;
            box.Name.fontSizeMax = 15f;
            Place(box.Name.rectTransform, 4f, 3f, width - 8f, 17f);
            box.Time = Write("Time", back, font, 19f, TextColor, TextAlignmentOptions.Center);
            Place(box.Time.rectTransform, 2f, 18f, width - 4f, 21f);

            RectTransform bar = Rounded("Bar", back, Track, 14f);
            bar.anchorMin = Vector2.zero;
            bar.anchorMax = new Vector2(1f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.anchoredPosition = new Vector2(0f, 2f);
            bar.sizeDelta = new Vector2(-16f, 3f);
            box.Bar = bar.GetComponent<Image>();
            return box;
        }

        private Image Circle(string objectName, Transform parent, Color color, float x, float y)
        {
            var circle = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)circle.transform;
            rect.SetParent(parent, false);
            Place(rect, x, y, DialSize, DialSize);
            Image image = circle.GetComponent<Image>();
            image.sprite = ring;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        internal static Sprite MakeRing()
        {
            const int size = 128;
            const float outer = 62f, inner = 49f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "RunTimer ring",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - size * 0.5f, dy = y + 0.5f - size * 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - inner + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
        }

        /// <summary>From the top left corner of the parent.</summary>
        internal static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static RectTransform Rounded(string objectName, Transform parent, Color color, float cornerScale)
        {
            var box = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)box.transform;
            rect.SetParent(parent, false);
            Image image = box.GetComponent<Image>();
            image.sprite = UIShapes.Rounded();
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = cornerScale;
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        internal static TextMeshProUGUI Write(string objectName, Transform parent, TMP_FontAsset font, float size, Color color,
                                             TextAlignmentOptions alignment)
        {
            var go = new GameObject(objectName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.fontStyle = FontStyles.UpperCase;
            text.characterSpacing = 3f;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            return text;
        }
    }
}
