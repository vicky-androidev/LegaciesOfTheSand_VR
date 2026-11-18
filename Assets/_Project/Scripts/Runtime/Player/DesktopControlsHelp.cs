using Legacies.Interface;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Legacies.Player
{
    /// <summary>
    /// Keyboard &amp; mouse controls panel, shown / hidden with I – the same key and the same idea as the XR Device Simulator
    /// help panel (<see cref="SimulatorHelpToggle"/>), but for the point-and-click mode (<see cref="DesktopPlayerController"/>).
    /// Works only while <see cref="InputModeManager"/> runs the Keyboard mode (in the Simulator mode I opens the
    /// simulator's own panel, with a headset there is no monitor to read it on). English / Polish follow
    /// <see cref="Localization"/>. The panel is a screen-space overlay built in code – nothing to set up in the scene.
    /// Put on the XR Origin.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Player/Desktop Controls Help (I)")]
    public class DesktopControlsHelp : MonoBehaviour
    {
        public Key toggleKey = Key.I;
        public bool showOnStart;
        [Tooltip("Header font (Cinzel). Empty = TMP default.")]
        public TMP_FontAsset headerFont;
        [Tooltip("Body font (Cormorant Garamond). Empty = TMP default.")]
        public TMP_FontAsset bodyFont;

        static readonly string[,] k_Rows =
        {
            // key                              English                                                    Polski
            { "Mouse over an object",           "it lights up",                                            "podświetla się" },
            { "LMB",                            "take / put down where the cursor points",                 "weź / odłóż tam, gdzie wskazuje kursor" },
            { "",                               "over a pedestal the amulet snaps into the socket",        "nad postumentem amulet wskakuje do gniazda" },
            { "Mouse wheel",                    "hold the object closer / further",                        "trzymaj przedmiot bliżej / dalej" },
            { "R  /  middle button",            "use the held object (roll up / unroll a scroll)",         "użyj przedmiotu (zwiń / rozwiń zwój)" },
            { "LMB on a button",                "press it (menu)",                                         "naciśnij przycisk (menu)" },
            { "RMB held + mouse",               "look around",                                             "rozglądaj się" },
            { "Q  /  E",                        "turn",                                                    "obrót" },
            { "W A S D  /  arrows",             "walk",                                                    "chodzenie" },
            { "F",                              "task scroll",                                             "zwój z zadaniem" },
        };

        GameObject m_Root;
        TMP_Text m_Title, m_Keys, m_Actions, m_Footer;
        bool m_Shown;

        public bool IsShown => m_Shown;

        void Start()
        {
            if (showOnStart) SetShown(true);
        }

        void OnEnable() => Localization.Changed += Refresh;
        void OnDisable()
        {
            Localization.Changed -= Refresh;
            SetShown(false);
        }

        void OnDestroy()
        {
            if (m_Root != null) Destroy(m_Root);
        }

        void Update()
        {
            bool keyboardMode = InputModeManager.Instance == null || InputModeManager.Instance.ActiveMode == InputMode.Keyboard;
            if (!keyboardMode)
            {
                if (m_Shown) SetShown(false);
                return;
            }
            var keyboard = Keyboard.current;
            if (keyboard != null && toggleKey != Key.None && keyboard[toggleKey].wasPressedThisFrame) Toggle();
        }

        public void Toggle() => SetShown(!m_Shown);

        public void SetShown(bool on)
        {
            m_Shown = on;
            if (on && m_Root == null) Build();
            if (m_Root != null) m_Root.SetActive(on);
            if (on) Refresh();
        }

        // ------------------------------------------------------------------ UI

        void Refresh()
        {
            if (m_Root == null) return;
            bool pl = Localization.Current == Language.Polish;
            int col = pl ? 2 : 1;

            m_Title.text = pl ? "STEROWANIE — KLAWIATURA I MYSZ" : "CONTROLS — KEYBOARD & MOUSE";
            var keys = new System.Text.StringBuilder();
            var actions = new System.Text.StringBuilder();
            for (int i = 0; i < k_Rows.GetLength(0); i++)
            {
                string key = k_Rows[i, 0];
                if (pl) key = key.Replace("Mouse over an object", "Kursor na przedmiocie").Replace("Mouse wheel", "Kółko myszy")
                                 .Replace("middle button", "środkowy")
                                 .Replace("LMB on a button", "LPM na przycisku").Replace("RMB held + mouse", "PPM + mysz")
                                 .Replace("arrows", "strzałki").Replace("LMB", "LPM");
                keys.AppendLine(key);
                actions.AppendLine(k_Rows[i, col]);
            }
            m_Keys.text = keys.ToString();
            m_Actions.text = actions.ToString();

            var mgr = InputModeManager.Instance;
            string f2 = mgr != null ? mgr.switchKey.ToString() : "F2";
            string f3 = mgr != null ? mgr.simulatorKey.ToString() : "F3";
            m_Footer.text = pl
                ? $"<b>{toggleKey}</b> – ukryj   ·   <b>{f2}</b> – kontrolery VR (gogle)   ·   <b>{f3}</b> – XR Device Simulator"
                : $"<b>{toggleKey}</b> – hide   ·   <b>{f2}</b> – VR controllers (headset)   ·   <b>{f3}</b> – XR Device Simulator";
        }

        void Build()
        {
            m_Root = new GameObject("Desktop Controls Help", typeof(RectTransform));
            DontDestroyOnLoad(m_Root);
            var canvas = m_Root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; // only on the monitor, never in the headset
            canvas.sortingOrder = 500;
            var scaler = m_Root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            // papyrus-dark card on the left side of the screen
            var panel = NewRect("Panel", m_Root.transform);
            panel.anchorMin = panel.anchorMax = new Vector2(0f, 0.5f);
            panel.pivot = new Vector2(0f, 0.5f);
            panel.anchoredPosition = new Vector2(32f, 0f);
            panel.sizeDelta = new Vector2(940f, 560f);
            var bg = panel.gameObject.AddComponent<Image>();
            bg.color = new Color(0.10f, 0.07f, 0.04f, 0.88f);
            bg.raycastTarget = false;
            var outline = panel.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.78f, 0.6f, 0.28f, 0.9f);
            outline.effectDistance = new Vector2(2f, -2f);

            var gold = new Color(0.93f, 0.76f, 0.40f);
            var parchment = new Color(0.94f, 0.89f, 0.78f);

            m_Title = NewText("Title", panel, headerFont, 34f, gold, TextAlignmentOptions.Center);
            Place(m_Title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -78), new Vector2(-24, -22));

            m_Keys = NewText("Keys", panel, bodyFont, 25f, gold, TextAlignmentOptions.TopRight);
            m_Keys.fontStyle = FontStyles.Bold;
            m_Keys.lineSpacing = 18f;
            Place(m_Keys.rectTransform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(24, 70), new Vector2(300, -100));

            m_Actions = NewText("Actions", panel, bodyFont, 25f, parchment, TextAlignmentOptions.TopLeft);
            m_Actions.lineSpacing = 18f;
            Place(m_Actions.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(330, 70), new Vector2(-24, -100));

            m_Footer = NewText("Footer", panel, bodyFont, 21f, new Color(0.8f, 0.72f, 0.58f), TextAlignmentOptions.Center);
            Place(m_Footer.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(24, 18), new Vector2(-24, 60));

            var rule = NewRect("Rule", panel);
            Place(rule, new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -88), new Vector2(-60, -86));
            var ruleImg = rule.gameObject.AddComponent<Image>();
            ruleImg.color = new Color(0.78f, 0.6f, 0.28f, 0.6f);
            ruleImg.raycastTarget = false;
        }

        static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static TMP_Text NewText(string name, RectTransform parent, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
        {
            var t = NewRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.richText = true;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        static void Place(RectTransform r, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            r.anchorMin = anchorMin;
            r.anchorMax = anchorMax;
            r.offsetMin = offsetMin;
            r.offsetMax = offsetMax;
        }
    }
}
