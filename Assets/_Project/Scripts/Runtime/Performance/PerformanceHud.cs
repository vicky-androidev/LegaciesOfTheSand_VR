using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace Legacies.Performance
{
    /// <summary>
    /// Sprint 8 – a small frame-rate panel in front of the eyes, to check the scene in the headset (or in the editor).
    ///  • F4 – show / hide (hidden at the start). The panel hangs low-left in the view (world-space, 0.7 m away).
    ///  • F5 – measure 10 seconds and write a summary (average FPS, 1 % low, worst frame, draw calls) to the Console and
    ///    to Logs/LegaciesPerformance.log (in a build: persistentDataPath) – numbers for the sprint report.
    /// Shows: FPS and frame time against the display's refresh rate (72 / 90 / 120 Hz in a headset; green = on target,
    /// yellow = close, red = dropped frames), CPU main-thread time, and in the editor / a Development build also draw
    /// calls, batches, SetPass calls, triangles and garbage per frame (ProfilerRecorder).
    /// Builds its own canvas under the camera at runtime – nothing to set up besides the camera. Costs ~0 when hidden.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Performance/Performance HUD")]
    public class PerformanceHud : MonoBehaviour
    {
        public Camera viewCamera;
        public Key toggleKey = Key.F4;
        public Key measureKey = Key.F5;
        public bool showOnStart;
        [Min(1f)] public float measureSeconds = 10f;
        [Tooltip("Panel position in front of the camera (m): x right, y up, z forward.")]
        public Vector3 offset = new Vector3(-0.20f, -0.17f, 0.7f);

        public bool Visible { get; private set; }
        public float TargetHz { get; private set; } = 60f;
        public float SmoothedMs { get; private set; }

        Canvas m_Canvas;
        TextMeshProUGUI m_Text;
        readonly StringBuilder m_Sb = new StringBuilder(256);
        float m_NextRefresh;

        ProfilerRecorder m_MainThread, m_DrawCalls, m_Batches, m_SetPass, m_Triangles, m_Gc;

        // measurement
        readonly List<float> m_Frames = new List<float>(2048);
        long m_DrawCallSum;
        float m_MeasureEnd = -1f;

        static readonly List<XRDisplaySubsystem> s_Displays = new List<XRDisplaySubsystem>();

        void OnEnable()
        {
            m_MainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
            m_DrawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            m_Batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            m_SetPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            m_Triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            m_Gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        }

        void OnDisable()
        {
            m_MainThread.Dispose();
            m_DrawCalls.Dispose();
            m_Batches.Dispose();
            m_SetPass.Dispose();
            m_Triangles.Dispose();
            m_Gc.Dispose();
        }

        void Start()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            SetVisible(showOnStart);
        }

        void Update()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            SmoothedMs = SmoothedMs <= 0f ? ms : Mathf.Lerp(SmoothedMs, ms, 0.1f);

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb[toggleKey].wasPressedThisFrame) Toggle();
                if (kb[measureKey].wasPressedThisFrame) BeginMeasure();
            }

            if (m_MeasureEnd > 0f)
            {
                m_Frames.Add(ms);
                if (m_DrawCalls.Valid) m_DrawCallSum += m_DrawCalls.LastValue;
                if (Time.unscaledTime >= m_MeasureEnd) EndMeasure();
            }

            if (Visible && Time.unscaledTime >= m_NextRefresh)
            {
                m_NextRefresh = Time.unscaledTime + 0.25f;
                Refresh();
            }
        }

        public void Toggle() => SetVisible(!Visible);

        public void SetVisible(bool on)
        {
            Visible = on;
            if (on && m_Canvas == null) Build();
            if (m_Canvas != null) m_Canvas.gameObject.SetActive(on);
            if (on) Refresh();
        }

        // ------------------------------------------------------------------ measuring

        [ContextMenu("Debug/Measure 10 s")]
        public void BeginMeasure()
        {
            m_Frames.Clear();
            m_DrawCallSum = 0;
            m_MeasureEnd = Time.unscaledTime + measureSeconds;
            Debug.Log($"[Performance] Measuring {measureSeconds:0} s – move around as usual…");
        }

        void EndMeasure()
        {
            m_MeasureEnd = -1f;
            if (m_Frames.Count < 2) return;
            var sorted = new List<float>(m_Frames);
            sorted.Sort();
            float sum = 0f;
            foreach (var f in m_Frames) sum += f;
            float avgMs = sum / m_Frames.Count;
            int worstCount = Mathf.Max(1, m_Frames.Count / 100);
            float worstSum = 0f;
            for (int i = sorted.Count - worstCount; i < sorted.Count; i++) worstSum += sorted[i];
            float low1 = 1000f / (worstSum / worstCount);
            float budget = 1000f / TargetHz;
            int dropped = 0;
            foreach (var f in m_Frames) if (f > budget * 1.5f) dropped++;

            var line = $"{System.DateTime.Now:yyyy-MM-dd HH:mm:ss} | {(XRSettings.isDeviceActive ? XRSettings.loadedDeviceName : "no HMD")} | " +
                       $"target {TargetHz:0} Hz ({budget:0.0} ms) | avg {1000f / avgMs:0.0} FPS ({avgMs:0.00} ms) | 1% low {low1:0.0} FPS | " +
                       $"worst {sorted[sorted.Count - 1]:0.0} ms | frames over budget ×1.5: {dropped}/{m_Frames.Count}" +
                       (m_DrawCalls.Valid ? $" | avg draw calls {m_DrawCallSum / m_Frames.Count}" : "");
            Debug.Log("[Performance] " + line);
            try
            {
                var dir = Application.isEditor ? Path.Combine(Application.dataPath, "..", "Logs") : Application.persistentDataPath;
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "LegaciesPerformance.log"), line + System.Environment.NewLine);
            }
            catch { /* the log is a convenience */ }
        }

        // ------------------------------------------------------------------ panel

        void Refresh()
        {
            TargetHz = RefreshRate();
            if (m_Text == null) return;
            float budget = 1000f / TargetHz;
            float fps = SmoothedMs > 0f ? 1000f / SmoothedMs : 0f;
            string col = SmoothedMs <= budget * 1.05f ? "#7CFC7C" : SmoothedMs <= budget * 1.25f ? "#FFD34D" : "#FF6B5A";

            m_Sb.Clear();
            m_Sb.Append("<b><color=").Append(col).Append('>').Append(fps.ToString("0")).Append(" FPS</color></b>  ")
                .Append(SmoothedMs.ToString("0.0")).Append(" ms / ").Append(budget.ToString("0.0")).Append(" ms (")
                .Append(TargetHz.ToString("0")).Append(" Hz)\n");
            if (m_MainThread.Valid)
                m_Sb.Append("CPU main ").Append((m_MainThread.LastValue * 1e-6).ToString("0.0")).Append(" ms\n");
            if (m_DrawCalls.Valid && m_DrawCalls.LastValue > 0)
            {
                m_Sb.Append("Draw calls ").Append(m_DrawCalls.LastValue).Append("  Batches ").Append(m_Batches.LastValue)
                    .Append("  SetPass ").Append(m_SetPass.LastValue).Append('\n')
                    .Append("Triangles ").Append((m_Triangles.LastValue / 1000f).ToString("0.0")).Append("k");
            }
            if (m_Gc.Valid) m_Sb.Append("  GC ").Append(m_Gc.LastValue / 1024).Append(" KB");
            m_Sb.Append(m_MeasureEnd > 0f ? "\n<color=#FFD34D>measuring…</color>" : "\n<size=70%>F4 hide · F5 measure 10 s</size>");
            m_Text.SetText(m_Sb);
        }

        static float RefreshRate()
        {
            SubsystemManager.GetSubsystems(s_Displays);
            foreach (var d in s_Displays)
                if (d != null && d.running && d.TryGetDisplayRefreshRate(out float hz) && hz > 1f) return hz;
            var rr = (float)Screen.currentResolution.refreshRateRatio.value;
            return rr > 1f ? rr : 60f;
        }

        void Build()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            if (viewCamera == null) return;

            var go = new GameObject("PerformanceHud_Canvas");
            go.layer = viewCamera.gameObject.layer;
            go.transform.SetParent(viewCamera.transform, false);
            go.transform.localPosition = offset;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.0005f;

            m_Canvas = go.AddComponent<Canvas>();
            m_Canvas.renderMode = RenderMode.WorldSpace;
            m_Canvas.sortingOrder = 500;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(560f, 200f);

            var bg = new GameObject("Background", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            bg.layer = go.layer;
            bg.transform.SetParent(go.transform, false);
            var bgRt = (RectTransform)bg.transform;
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;
            var img = bg.GetComponent<UnityEngine.UI.Image>();
            img.color = new Color(0.05f, 0.04f, 0.03f, 0.72f);
            img.raycastTarget = false;

            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.layer = go.layer;
            textGo.transform.SetParent(go.transform, false);
            var tRt = (RectTransform)textGo.transform;
            tRt.anchorMin = Vector2.zero;
            tRt.anchorMax = Vector2.one;
            tRt.offsetMin = new Vector2(16f, 10f);
            tRt.offsetMax = new Vector2(-16f, -10f);
            m_Text = textGo.AddComponent<TextMeshProUGUI>();
            m_Text.fontSize = 30f;
            m_Text.color = new Color(0.95f, 0.92f, 0.85f);
            m_Text.raycastTarget = false;
            m_Text.richText = true;
            m_Text.textWrappingMode = TextWrappingModes.NoWrap;
        }
    }
}
