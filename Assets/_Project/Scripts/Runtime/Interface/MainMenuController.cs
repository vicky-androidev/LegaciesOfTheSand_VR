using System.Collections;
using Legacies.Atmosphere;
using Legacies.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Legacies.Interface
{
    /// <summary>
    /// Sprint 5 – start menu carved into the basalt "Stele of the Covenant" in the start corridor (world-space canvas,
    /// operated with the controller ray).
    /// "Begin the Rite": the inscriptions fade, the black candles gutter out one after another (the flames shrink and
    /// tremble, their light dims), the stele sinks into the floor and only then
    /// <see cref="GameStateManager.StartGame"/> unlocks the player – the start of the game is a small ritual.
    /// Put on the MainMenu root (parent of the stele mesh, candles and MenuCanvas).
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        [Header("Canvas")]
        public CanvasGroup canvasGroup;
        public GameObject mainPanel;
        public GameObject optionsPanel;

        [Header("Buttons")]
        public Button beginButton;
        public Button optionsButton;
        public Button leaveButton;
        public Button backButton;

        [Header("Candles")]
        [Tooltip("Flame meshes, in the order they go out.")]
        public Transform[] candleFlames;
        [Tooltip("Candle lights – each dims together with the flames on the same stand (same parent).")]
        public Light[] candleLights;
        [Tooltip("How long one flame takes to gutter out.")]
        [Min(0.1f)] public float candleFade = 1.6f;
        [Tooltip("Delay between consecutive flames.")]
        [Min(0f)] public float candleStagger = 0.45f;

        [Header("Sinking stele")]
        [Tooltip("What sinks into the floor (normally this object).")]
        public Transform stele;
        [Min(0.1f)] public float sinkDepth = 2.4f;
        [Min(0.05f)] public float fadeDuration = 0.8f;
        [Tooltip("Seconds after the candles start guttering before the stone begins to move.")]
        [Min(0f)] public float sinkDelay = 1.2f;
        [Min(0.1f)] public float sinkDuration = 3f;
        public AudioSource sinkAudio;
        [Tooltip("Other objects turned off when the rite begins.")]
        public GameObject[] disableOnBegin;

        public bool IsBeginning { get; private set; }

        void Awake()
        {
            if (stele == null) stele = transform;
            if (beginButton != null) beginButton.onClick.AddListener(Begin);
            if (optionsButton != null) optionsButton.onClick.AddListener(ShowOptions);
            if (leaveButton != null) leaveButton.onClick.AddListener(Leave);
            if (backButton != null) backButton.onClick.AddListener(ShowMain);
            ShowMain();
        }

        void Start()
        {
            // Menu skipped (GameStateManager.initialState = Playing) → the stele is not needed.
            var gsm = GameStateManager.Instance;
            if (gsm != null && gsm.State != GameState.MainMenu) stele.gameObject.SetActive(false);
        }

        public void ShowMain()
        {
            if (mainPanel != null) mainPanel.SetActive(true);
            if (optionsPanel != null) optionsPanel.SetActive(false);
        }

        public void ShowOptions()
        {
            if (mainPanel != null) mainPanel.SetActive(false);
            if (optionsPanel != null) optionsPanel.SetActive(true);
        }

        public void Leave()
        {
            if (GameStateManager.Instance != null) GameStateManager.Instance.QuitGame();
        }

        public void Begin()
        {
            if (IsBeginning) return;
            IsBeginning = true;
            StartCoroutine(BeginRoutine());
        }

        IEnumerator BeginRoutine()
        {
            // 1. The inscriptions stop reacting and fade into the stone
            if (canvasGroup != null)
            {
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
                for (float t = 0f; t < fadeDuration; t += Time.deltaTime)
                {
                    canvasGroup.alpha = 1f - t / fadeDuration;
                    yield return null;
                }
                canvasGroup.alpha = 0f;
            }

            // 2. The candles gutter out one by one (runs in parallel with the sinking)
            foreach (var go in disableOnBegin)
                if (go != null) go.SetActive(false);
            StartCoroutine(GutterCandles());
            yield return new WaitForSeconds(sinkDelay);

            // 3. Stone grinds, the stele sinks into the floor
            if (sinkAudio != null) sinkAudio.Play();
            Vector3 from = stele.position;
            Vector3 to = from + Vector3.down * sinkDepth;
            for (float t = 0f; t < sinkDuration; t += Time.deltaTime)
            {
                stele.position = Vector3.LerpUnclamped(from, to, Mathf.SmoothStep(0f, 1f, t / sinkDuration));
                yield return null;
            }
            stele.position = to;

            // 4. Unlock the player first, then remove the stele (deactivating stops these coroutines)
            if (GameStateManager.Instance != null) GameStateManager.Instance.StartGame();
            stele.gameObject.SetActive(false);
        }

        IEnumerator GutterCandles()
        {
            int n = candleFlames != null ? candleFlames.Length : 0;
            var flameScale = new Vector3[n];
            for (int i = 0; i < n; i++)
                if (candleFlames[i] != null) flameScale[i] = candleFlames[i].localScale;

            int m = candleLights != null ? candleLights.Length : 0;
            var lightBase = new float[m];
            for (int j = 0; j < m; j++)
            {
                if (candleLights[j] == null) continue;
                var pulse = candleLights[j].GetComponent<LightPulse>();
                if (pulse != null) pulse.enabled = false; // it would keep resetting the intensity
                lightBase[j] = candleLights[j].intensity;
            }

            float total = candleFade + candleStagger * Mathf.Max(0, n - 1);
            for (float t = 0f; t <= total; t += Time.deltaTime)
            {
                for (int i = 0; i < n; i++)
                {
                    var f = candleFlames[i];
                    if (f == null || !f.gameObject.activeSelf) continue;
                    float k = Mathf.Clamp01((t - i * candleStagger) / candleFade);
                    if (k >= 1f) { f.gameObject.SetActive(false); continue; }
                    // The flame trembles harder as it dies, then shrinks to a spark
                    float tremble = 1f + Mathf.Sin(t * 37f + i * 2.3f) * 0.18f * k;
                    float life = 1f - k * k;
                    f.localScale = new Vector3(flameScale[i].x * Mathf.Lerp(1f, 0.35f, k),
                                               flameScale[i].y * life * tremble,
                                               flameScale[i].z * Mathf.Lerp(1f, 0.35f, k));
                }

                for (int j = 0; j < m; j++)
                {
                    var l = candleLights[j];
                    if (l == null) continue;
                    float sum = 0f; int count = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (candleFlames[i] == null || candleFlames[i].parent != l.transform.parent) continue;
                        sum += 1f - Mathf.Clamp01((t - i * candleStagger) / candleFade);
                        count++;
                    }
                    float remaining = count > 0 ? sum / count : 1f - Mathf.Clamp01(t / total);
                    l.intensity = lightBase[j] * remaining * (1f + Mathf.Sin(t * 23f + j) * 0.08f);
                    if (remaining <= 0f) l.enabled = false;
                }
                yield return null;
            }
        }
    }
}
