using System.Collections;
using Legacies.Core;
using Legacies.Puzzle;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Legacies.Interface
{
    /// <summary>
    /// Sprint 5 – HUD informing the player about the state of the game, in two diegetic parts:
    ///  • Task scroll (<see cref="TaskScroll"/>) behind the right shoulder: taken with the hand and unrolled, it shows
    ///    the current objective and the four Covenant hieroglyphs (Anubis, Sekhmet, Set, Sobek) that light up blue for
    ///    every amulet laid correctly on the altar. Y / menu on the left controller or F on the keyboard presents it.
    ///  • Notification: a short papyrus that floats ~1.25 m in front of the player, below eye level
    ///    (<see cref="GazeFollower"/>), only when the objective changes (3 s), blood-red when the altar rejects a false
    ///    seal; it also reminds by itself after <see cref="remindAfter"/> seconds without progress.
    /// The public On… methods are wired (persistent UnityEvents) to GameStateManager, PuzzleController and the artifact.
    /// Put on the HUD root.
    /// </summary>
    public class ObjectiveHud : MonoBehaviour
    {
        // Objective / header keys (see Localization)
        public const string ObjStart = "obj.start";
        public const string ObjPlace = "obj.place";
        public const string ObjMistake = "obj.mistake";
        public const string ObjWarning = "obj.warning";
        public const string ObjSolved = "obj.solved";
        public const string ObjDone = "obj.done";

        [Header("Objective scroll")]
        public CanvasGroup scrollGroup;
        [Tooltip("Inner panel of the scroll – scaled while it unrolls (the canvas itself keeps its small world scale).")]
        public RectTransform scrollPanel;
        public GazeFollower scrollFollower;
        public TMP_Text scrollHeader;
        public TMP_Text scrollText;
        public Graphic scrollTint;
        public Color tintNormal = Color.white;
        public Color tintDanger = new Color(1f, 0.55f, 0.5f, 1f);
        public Color headerNormal = new Color(0.36f, 0.20f, 0.06f, 1f);
        public Color headerDanger = new Color(0.55f, 0.07f, 0.05f, 1f);

        [Header("Task scroll (taken from behind the shoulder)")]
        public TaskScroll taskScroll;
        public TMP_Text sheetText;
        public TMP_Text sheetProgress;
        [Tooltip("Covenant hieroglyphs on the sheet: Anubis, Sekhmet, Set, Sobek – left to right, like the sockets on the altar.")]
        public Graphic[] glyphSlots = new Graphic[4];
        [Tooltip("God shown by each glyph slot (same order as glyphSlots).")]
        public GodSymbol[] glyphGods = { GodSymbol.Anubis, GodSymbol.Sekhmet, GodSymbol.Set, GodSymbol.Sobek };
        [Tooltip("Puzzle asked which gods already lie in their sockets. Found in the scene if empty.")]
        public PuzzleController puzzle;
        public Color glyphDim = new Color(0.30f, 0.20f, 0.10f, 0.45f);
        public Color glyphLit = new Color(0.20f, 0.45f, 1.00f, 1f);

        [Header("Timing")]
        [Min(0.05f)] public float fadeTime = 0.4f;
        [Min(0.5f)] public float holdTime = 3f;
        [Tooltip("Show the current task again after this many seconds without a new objective (0 = never).")]
        [Min(0f)] public float remindAfter = 120f;
        public AudioSource scrollAudio;

        [Header("Recall")]
        public bool enableRecallInput = true;

        public string CurrentObjectiveKey { get; private set; } = "";
        public string CurrentHeaderKey { get; private set; } = "";
        public string CurrentObjective => Localization.Get(CurrentObjectiveKey);
        public int LitGlyphs { get; private set; }
        public bool ScrollVisible => scrollGroup != null && scrollGroup.alpha > 0.01f;

        Coroutine m_Scroll;
        bool m_Danger;
        float m_LastShown;
        InputAction m_Recall;

        void Awake()
        {
            if (scrollGroup != null)
            {
                scrollGroup.alpha = 0f;
                scrollGroup.interactable = false;
                scrollGroup.blocksRaycasts = false;
            }
            SetGlyphs(0);
        }

        void OnEnable()
        {
            Localization.Changed += Refresh;
            if (enableRecallInput)
            {
                m_Recall = new InputAction("Recall Task", InputActionType.Button);
                m_Recall.AddBinding("<XRController>{LeftHand}/secondaryButton"); // Y
                m_Recall.AddBinding("<XRController>{LeftHand}/menuButton");
                m_Recall.AddBinding("<Keyboard>/f");
                m_Recall.performed += OnRecallPerformed;
                m_Recall.Enable();
            }
        }

        void OnDisable()
        {
            Localization.Changed -= Refresh;
            if (m_Recall != null)
            {
                m_Recall.performed -= OnRecallPerformed;
                m_Recall.Dispose();
                m_Recall = null;
            }
        }

        void Update()
        {
            if (remindAfter <= 0f || string.IsNullOrEmpty(CurrentObjectiveKey) || !InGame()) return;
            if (!ScrollVisible && Time.time - m_LastShown > remindAfter && (taskScroll == null || taskScroll.InHolster)) Remind();
        }

        // ------------------------------------------------------------ wired in the scene

        /// GameStateManager.onGameStarted
        public void OnGameStarted() => Show("hud.header.new", ObjStart, false);

        /// PuzzleController.onProgress (number of correctly filled sockets).
        /// Lights the glyph of each god whose amulet lies in its socket – not simply the first N glyphs
        /// (bug 09.11: laying Sobek first lit Anubis).
        public void OnPuzzleProgress(int correct)
        {
            SetGlyphsFromPuzzle();
            if (correct > 0 && correct < glyphSlots.Length) Show("hud.header.altar", ObjPlace, false);
        }

        /// <summary>Is the glyph of <paramref name="god"/> lit on the task scroll?</summary>
        public bool IsGlyphLit(GodSymbol god)
        {
            for (int i = 0; i < glyphSlots.Length && i < glyphGods.Length; i++)
                if (glyphGods[i] == god) return (m_LitMask & (1 << i)) != 0;
            return false;
        }

        /// PuzzleController.onMistake
        public void OnPuzzleMistake()
        {
            SetGlyphs(0);
            Show("hud.header.mistake", ObjMistake, true);
        }

        /// PuzzleController.onWarning – a god lies in a foreign socket, the grace period runs (red notification)
        public void OnPuzzleWarning() => Show("hud.header.warning", ObjWarning, true);

        /// PuzzleController.onWarningCleared – the wrong god was taken back in time
        public void OnPuzzleWarningCleared()
        {
            SetGlyphsFromPuzzle();
            Show("hud.header.appeased", ObjPlace, false);
        }

        /// PuzzleController.onReset
        public void OnPuzzleReset() => SetGlyphs(0);

        /// PuzzleController.onSolved
        public void OnPuzzleSolved()
        {
            SetGlyphs(glyphSlots.Length);
            Show("hud.header.door", ObjSolved, false);
        }

        /// Artifact XRGrabInteractable.firstSelectEntered
        public void OnArtifactTaken() => Show("hud.header.covenant", ObjDone, false);

        /// Y / menu button on the left controller or F on the keyboard: present the task scroll (or the notification).
        public void Recall()
        {
            if (string.IsNullOrEmpty(CurrentObjectiveKey) || !InGame()) return;
            if (taskScroll != null) taskScroll.TogglePresent();
            else Remind();
        }

        /// The notification with the current task (reminder timer, or no task scroll in the scene).
        public void Remind()
        {
            if (string.IsNullOrEmpty(CurrentObjectiveKey) || !InGame()) return;
            Show("hud.header.current", CurrentObjectiveKey, false);
        }

        // ------------------------------------------------------------ internals

        void OnRecallPerformed(InputAction.CallbackContext _) => Recall();

        static bool InGame()
        {
            var gsm = GameStateManager.Instance;
            return gsm == null || gsm.State != GameState.MainMenu;
        }

        void Show(string headerKey, string objectiveKey, bool danger)
        {
            CurrentHeaderKey = headerKey;
            CurrentObjectiveKey = objectiveKey;
            m_Danger = danger;
            m_LastShown = Time.time;
            Refresh();
            if (scrollGroup == null) return;

            if (!isActiveAndEnabled) { scrollGroup.alpha = 1f; return; }
            if (m_Scroll != null) StopCoroutine(m_Scroll);
            m_Scroll = StartCoroutine(ScrollRoutine());
        }

        void Refresh()
        {
            if (scrollHeader != null)
            {
                scrollHeader.text = Localization.Get(CurrentHeaderKey);
                scrollHeader.color = m_Danger ? headerDanger : headerNormal;
            }
            if (scrollText != null) scrollText.text = Localization.Get(CurrentObjectiveKey);
            if (scrollTint != null) scrollTint.color = m_Danger ? tintDanger : tintNormal;
            if (sheetText != null) sheetText.text = Localization.Get(CurrentObjectiveKey);
            if (sheetProgress != null) sheetProgress.text = Localization.Format("hud.scroll.progress", LitGlyphs);
        }

        IEnumerator ScrollRoutine()
        {
            if (scrollFollower != null && scrollGroup.alpha < 0.01f) scrollFollower.SnapToGaze();
            if (scrollAudio != null) scrollAudio.Play();

            for (float t = scrollGroup.alpha * fadeTime; t < fadeTime; t += Time.deltaTime)
            {
                float k = t / fadeTime;
                scrollGroup.alpha = k;
                if (scrollPanel != null) scrollPanel.localScale = new Vector3(1f, Mathf.Lerp(0.55f, 1f, k), 1f); // "unrolls"
                yield return null;
            }
            scrollGroup.alpha = 1f;
            if (scrollPanel != null) scrollPanel.localScale = Vector3.one;

            yield return new WaitForSeconds(holdTime);

            for (float t = 0f; t < fadeTime; t += Time.deltaTime)
            {
                scrollGroup.alpha = 1f - t / fadeTime;
                yield return null;
            }
            scrollGroup.alpha = 0f;
            m_LastShown = Time.time;
            m_Scroll = null;
        }

        int m_LitMask;

        /// <summary>All glyphs dark (0) or all lit (glyphSlots.Length) – mistake, reset, solved.</summary>
        void SetGlyphs(int lit) => SetGlyphMask(lit >= glyphSlots.Length ? (1 << glyphSlots.Length) - 1 : 0);

        void SetGlyphsFromPuzzle()
        {
            if (puzzle == null) puzzle = FindFirstObjectByType<PuzzleController>();
            int mask = 0;
            if (puzzle != null)
                for (int i = 0; i < glyphSlots.Length && i < glyphGods.Length; i++)
                    if (puzzle.IsGodPlaced(glyphGods[i])) mask |= 1 << i;
            SetGlyphMask(mask);
        }

        void SetGlyphMask(int mask)
        {
            m_LitMask = mask;
            int count = 0;
            for (int i = 0; i < glyphSlots.Length; i++)
            {
                bool lit = (mask & (1 << i)) != 0;
                if (lit) count++;
                if (glyphSlots[i] != null) glyphSlots[i].color = lit ? glyphLit : glyphDim;
            }
            LitGlyphs = count;
            if (sheetProgress != null) sheetProgress.text = Localization.Format("hud.scroll.progress", LitGlyphs);
        }
    }
}
