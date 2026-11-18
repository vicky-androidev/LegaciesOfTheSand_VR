using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Stages 1-3 of the setup (compiled only when OpenXR + XRI 3.x are installed):
    ///   xr_config → scene → verify (10 s of Play Mode with the XR Device Simulator) → done.
    /// Writes Logs/LegaciesSetupReport.md with the configuration and every Console error/warning seen in Play Mode.
    /// </summary>
    [InitializeOnLoad]
    public static class LegaciesXRPipeline
    {
        static double k_VerifySeconds => SanctuarySelfTest.Duration;
        const string k_PlayStarted = "#PLAY_STARTED";
        const string k_PlayFinished = "#PLAY_FINISHED";
        const string k_StarterAssetsType = "UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets.DynamicMoveProvider";

        static bool s_Busy;
        static bool s_LogHooked;
        static double s_PlayStart = -1;
        static int s_PlayStartFrame;
        static double s_NextTry;
        static int s_WaitForSamplesAttempts;
        static readonly object s_FileLock = new object();

        static LegaciesXRPipeline()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (Application.isBatchMode) return;

            if (SetupState.Stage == SetupState.StageVerify) HookLogs();

            EditorApplication.delayCall += () =>
            {
                var stage = SetupState.Stage;
                if (stage == SetupState.StageVerify && EditorApplication.isPlaying) BeginVerifyTimer();
                else if (stage == SetupState.StageXRConfig || stage == SetupState.StageScene || stage == SetupState.StageVerify) Resume();
            };
        }

        // ------------------------------------------------------------------ menu

        [MenuItem("Legacies/Setup/Re-apply XR Configuration (after installing Android module)", priority = 11)]
        static void ReapplyXRMenu()
        {
            XRProjectConfigurator.ConfigureLoaders();
            XRProjectConfigurator.ConfigureOpenXRFeatures();
            XRProjectConfigurator.ConfigurePlayerSettings();
            XRProjectConfigurator.EnsureTeleportInteractionLayer();
        }

        [MenuItem("Legacies/Setup/Verify SanctuaryScene in Play Mode", priority = 10)]
        static void VerifyMenu()
        {
            ClearPlayLog();
            SetupState.Stage = SetupState.StageVerify;
            Resume();
        }

        // ------------------------------------------------------------------ state machine

        public static void Resume()
        {
            if (s_Busy) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { Defer(1.0); return; }
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            var stage = SetupState.Stage;
            if (EditorUtility.scriptCompilationFailed)
            {
                SetupState.Log("Scripts have compile errors – fix them, then use Legacies > Setup > Continue Interrupted Setup.", true);
                WriteReport(new PlayLogSummary(), "Stopped: script compilation failed.");
                return;
            }

            s_Busy = true;
            try
            {
                switch (stage)
                {
                    case SetupState.StageXRConfig: RunXRConfig(); break;
                    case SetupState.StageScene: RunScene(); break;
                    case SetupState.StageVerify: StartVerify(); break;
                }
            }
            catch (Exception e)
            {
                SetupState.Log($"FAILED at stage '{stage}': {e}", true);
                SetupState.Stage = SetupState.FailedPrefix + stage;
                WriteReport(new PlayLogSummary(), $"Stopped with an exception at stage '{stage}': {e.Message}");
            }
            finally { s_Busy = false; }
        }

        static void Defer(double seconds)
        {
            s_NextTry = EditorApplication.timeSinceStartup + seconds;
            EditorApplication.update -= DeferredTick;
            EditorApplication.update += DeferredTick;
        }

        static void DeferredTick()
        {
            if (EditorApplication.timeSinceStartup < s_NextTry) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { s_NextTry = EditorApplication.timeSinceStartup + 0.5; return; }
            EditorApplication.update -= DeferredTick;
            Resume();
        }

        // ------------------------------------------------------------------ stage: xr_config (Sprint 1)

        static void RunXRConfig()
        {
            SetupState.Log("— Sprint 1: XR Plug-in Management / OpenXR / XRI —");
            XRProjectConfigurator.ConfigureLoaders();
            XRProjectConfigurator.ConfigureOpenXRFeatures();
            XRProjectConfigurator.ConfigurePlayerSettings();
            XRProjectConfigurator.EnsureTeleportInteractionLayer();
            bool imported = XRProjectConfigurator.ImportXRISamples();

            SetupState.Stage = SetupState.StageScene;
            if (imported)
            {
                SetupState.Log("Samples imported – waiting for their scripts to compile…");
                AssetDatabase.Refresh();
            }
            Defer(imported ? 3.0 : 0.2); // a domain reload (if any) will resume us via [InitializeOnLoad]
        }

        // ------------------------------------------------------------------ stage: scene (Sprint 1 + 2)

        static void RunScene()
        {
            // Starter Assets scripts must be compiled before the XR Origin prefab is instantiated.
            if (XRProjectConfigurator.FindType(k_StarterAssetsType) == null && s_WaitForSamplesAttempts++ < 20)
            {
                SetupState.Log("Starter Assets scripts not compiled yet – waiting…");
                AssetDatabase.Refresh();
                Defer(3.0);
                return;
            }

            SetupState.Log("— Sprint 2: textures, materials, graybox of the Osiris sanctuary —");
            SanctuaryMaterials.ConfigureTextureImporters();
            var mats = SanctuaryMaterials.CreateOrUpdate();
            SanctuaryGrayboxBuilder.Build(mats);

            ClearPlayLog();
            SetupState.Stage = SetupState.StageVerify;
            Defer(0.5);
        }

        // ------------------------------------------------------------------ stage: verify

        static void StartVerify()
        {
            var playLog = File.Exists(SetupState.PlayLogFile) ? File.ReadAllText(SetupState.PlayLogFile) : "";
            if (playLog.Contains(k_PlayFinished)) { Finish(); return; } // domain reloaded on exit: just finalise

            var active = EditorSceneManager.GetActiveScene();
            if (active.path != SetupState.ScenePath)
            {
                if (active.isDirty) EditorSceneManager.SaveScene(active);
                EditorSceneManager.OpenScene(SetupState.ScenePath, OpenSceneMode.Single);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(SetupState.PlayLogFile));
            File.WriteAllText(SetupState.PlayLogFile, "");
            HookLogs();
            SetupState.Log($"Entering Play Mode for {k_VerifySeconds:0} s (XR Device Simulator): console check + puzzle self-test…");
            // the self-test drives the simulated hands → run it in the XR Device Simulator mode
            SessionState.SetString(Legacies.Player.InputModeManager.EditorOverrideKey, "Simulator");
            EditorApplication.EnterPlaymode();
        }

        static void ClearPlayLog()
        {
            if (File.Exists(SetupState.PlayLogFile)) File.Delete(SetupState.PlayLogFile);
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (SetupState.Stage != SetupState.StageVerify) return;
            if (change == PlayModeStateChange.EnteredPlayMode) { HookLogs(); BeginVerifyTimer(); }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                var playLog = File.Exists(SetupState.PlayLogFile) ? File.ReadAllText(SetupState.PlayLogFile) : "";
                if (playLog.Contains(k_PlayStarted)) Finish();
            }
        }

        static void BeginVerifyTimer()
        {
            if (s_PlayStart > 0) return;
            s_PlayStart = EditorApplication.timeSinceStartup;
            s_PlayStartFrame = Time.frameCount;
            SanctuarySelfTest.Reset();
            AppendPlayLog(k_PlayStarted);
            EditorApplication.update -= VerifyTick;
            EditorApplication.update += VerifyTick;
        }

        static void VerifyTick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= VerifyTick; return; }
            double elapsed = EditorApplication.timeSinceStartup - s_PlayStart;
            SanctuarySelfTest.Tick(elapsed, AppendPlayLog);
            if (elapsed < k_VerifySeconds) return;
            EditorApplication.update -= VerifyTick;

            // Runtime facts gathered while the scene is running
            var loader = XRGeneralSettings.Instance != null && XRGeneralSettings.Instance.Manager != null
                ? XRGeneralSettings.Instance.Manager.activeLoader : null;
            AppendPlayLog($"#INFO XR loader active: {(loader != null ? loader.name : "none – no headset/OpenXR runtime, XR Device Simulator drives the rig")}");
            AppendPlayLog($"#INFO Average editor FPS: {(Time.frameCount - s_PlayStartFrame) / elapsed:0.0}");
            var behaviours = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            bool sim = behaviours.Any(b => b != null && (b.GetType().Name == "XRDeviceSimulator" || b.GetType().Name == "XRInteractionSimulator"));
            AppendPlayLog($"#INFO XR Device Simulator running: {sim}");
            var cam = Camera.main;
            if (cam != null) AppendPlayLog($"#INFO Main Camera world position: {cam.transform.position}");
            var origin = behaviours.FirstOrDefault(b => b != null && b.GetType().Name == "XROrigin");
            AppendPlayLog($"#INFO XR Origin present: {origin != null}");
            var im = Legacies.Player.InputModeManager.Instance;
            if (im == null) AppendPlayLog("#INFO SELFTEST ✖ InputModeManager missing (Legacies > Input > Install Headset ↔ Keyboard Switching)");
            else
            {
                var walk = im.keyboardOnly != null && im.keyboardOnly.Any(b => b != null && b.enabled);
                bool desk = im.desktopController != null && im.desktopController.enabled;
                bool consistent = im.Decided && (im.ActiveMode == Legacies.Player.InputMode.Simulator ? sim && walk && !desk
                                : im.ActiveMode == Legacies.Player.InputMode.Keyboard ? !sim && walk && desk
                                : !sim && !walk && !desk);
                AppendPlayLog($"#INFO SELFTEST {(consistent ? "✔" : "✖")} input mode {im.mode}: {im.ActiveMode} " +
                              $"({im.Reason}); simulator {sim}, WASD {walk}, mouse controller {desk}");
            }
            AppendPlayLog(k_PlayFinished);

            EditorApplication.ExitPlaymode();
        }

        static void Finish()
        {
            SessionState.EraseString(Legacies.Player.InputModeManager.EditorOverrideKey);
            UnhookLogs();
            s_PlayStart = -1;
            var summary = PlayLogSummary.Read(SetupState.PlayLogFile);
            SetupState.Stage = SetupState.StageDone;
            WriteReport(summary, null);

            string verdict = summary.Errors.Count == 0 && summary.Exceptions.Count == 0
                ? "✔ SanctuaryScene runs without errors"
                : $"✖ {summary.Errors.Count + summary.Exceptions.Count} error(s) in Play Mode";
            SetupState.Log($"{verdict}; warnings: {summary.Warnings.Count}. Report: {Path.GetFullPath(SetupState.ReportFile)}",
                summary.Errors.Count + summary.Exceptions.Count > 0);

            EditorApplication.delayCall += () =>
            {
                if (EditorSceneManager.GetActiveScene().path != SetupState.ScenePath)
                    EditorSceneManager.OpenScene(SetupState.ScenePath, OpenSceneMode.Single);
                var sv = SceneView.lastActiveSceneView;
                if (sv != null) sv.LookAt(new Vector3(0, 1.4f, -0.5f), Quaternion.Euler(28, 20, 0), 7.5f);
            };
        }

        // ------------------------------------------------------------------ console capture

        static void HookLogs()
        {
            if (s_LogHooked) return;
            Application.logMessageReceivedThreaded += OnLog;
            s_LogHooked = true;
        }

        static void UnhookLogs()
        {
            Application.logMessageReceivedThreaded -= OnLog;
            s_LogHooked = false;
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (condition != null && condition.StartsWith(SetupState.LogPrefix)) return;
            var firstFrame = (stackTrace ?? "").Split('\n').FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))?.Trim() ?? "";
            AppendPlayLog($"{type}\t{(condition ?? "").Replace('\n', ' ').Replace('\r', ' ')}\t{firstFrame}");
        }

        static void AppendPlayLog(string line)
        {
            lock (s_FileLock)
            {
                try { File.AppendAllText(SetupState.PlayLogFile, line + Environment.NewLine); }
                catch { /* ignore */ }
            }
        }

        // ------------------------------------------------------------------ report

        sealed class PlayLogSummary
        {
            public readonly List<string> Errors = new List<string>();
            public readonly List<string> Exceptions = new List<string>();
            public readonly List<string> Warnings = new List<string>();
            public readonly List<string> Info = new List<string>();
            public bool Ran;

            public static PlayLogSummary Read(string path)
            {
                var s = new PlayLogSummary();
                if (!File.Exists(path)) return s;
                foreach (var line in File.ReadAllLines(path))
                {
                    if (line.StartsWith(k_PlayStarted)) { s.Ran = true; continue; }
                    if (line.StartsWith("#INFO ")) { s.Info.Add(line.Substring(6)); continue; }
                    if (line.StartsWith("#")) continue;
                    var parts = line.Split('\t');
                    if (parts.Length < 2) continue;
                    var msg = parts[1] + (parts.Length > 2 && parts[2].Length > 0 ? $"  ⟶ {parts[2]}" : "");
                    switch (parts[0])
                    {
                        case "Error": case "Assert": s.Errors.Add(msg); break;
                        case "Exception": s.Exceptions.Add(msg); break;
                        case "Warning": s.Warnings.Add(msg); break;
                    }
                }
                return s;
            }
        }

        static void WriteReport(PlayLogSummary play, string abortReason)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Legacies of the Sand VR — Sprint 1–4 setup report");
            sb.AppendLine($"_Generated {DateTime.Now:yyyy-MM-dd HH:mm:ss}, Unity {Application.unityVersion}_");
            sb.AppendLine();
            if (abortReason != null) { sb.AppendLine($"> **{abortReason}**"); sb.AppendLine(); }

            sb.AppendLine("## Project");
            var rp = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline : GraphicsSettings.defaultRenderPipeline;
            sb.AppendLine($"- Render pipeline: {(rp != null ? rp.name : "Built-in")} (quality level '{QualitySettings.names[QualitySettings.GetQualityLevel()]}')");
            sb.AppendLine($"- Color space: {PlayerSettings.colorSpace}; Active input handling: {XRProjectConfigurator.ActiveInputHandling()}");
            foreach (var p in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
                         .Where(p => p.name.StartsWith("com.unity.xr") || p.name == "com.unity.inputsystem" || p.name == "com.unity.render-pipelines.universal")
                         .OrderBy(p => p.name))
                sb.AppendLine($"- Package `{p.name}` {p.version}");

            sb.AppendLine();
            sb.AppendLine("## XR");
            foreach (var g in XRProjectConfigurator.Groups)
            {
                sb.AppendLine($"- **{g}** loaders: {XRProjectConfigurator.LoaderNames(XRProjectConfigurator.GetManager(g))}");
                sb.AppendLine($"  - OpenXR features: {XRProjectConfigurator.EnabledFeatureNames(g)}");
            }
            sb.AppendLine($"- Interaction Layer 31: '{XRProjectConfigurator.InteractionLayerName(31)}'");
            var samples = Directory.Exists("Assets/Samples") ? Directory.GetDirectories("Assets/Samples", "*", SearchOption.AllDirectories)
                .Where(d => XRProjectConfigurator.SampleNames.Contains(Path.GetFileName(d))).Select(d => d.Replace('\\', '/')) : Enumerable.Empty<string>();
            foreach (var s in samples) sb.AppendLine($"- Sample imported: `{s}`");

            sb.AppendLine();
            sb.AppendLine("## Scene");
            sb.AppendLine($"- Path: `{SetupState.ScenePath}` (exists: {File.Exists(SetupState.ScenePath)}); build index 0: " +
                          $"{EditorBuildSettings.scenes.FirstOrDefault()?.path}");
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path == SetupState.ScenePath)
            {
                foreach (var root in scene.GetRootGameObjects())
                    sb.AppendLine($"- `{root.name}`: {string.Join(", ", root.transform.Cast<Transform>().Select(c => c.name))}");
                var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
                sb.AppendLine($"- Lights: {string.Join(", ", lights.Select(l => $"{l.name} ({l.type}, {l.lightmapBakeType})"))}");
                var probes = LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.count : 0;
                sb.AppendLine($"- Baked lighting: {LightmapSettings.lightmaps.Length} lightmap(s), {probes} baked light probes" +
                              (LightmapSettings.lightmaps.Length == 0 ? " – NOT BAKED YET (Legacies > Sprint 3-4 > Bake Lighting)" : ""));
                var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
                sb.AppendLine($"- Mesh renderers: {renderers.Length}; materials: {string.Join(", ", renderers.SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.name).Distinct().OrderBy(n => n))}");
            }

            if (File.Exists(SetupState.CompileLogFile))
            {
                sb.AppendLine();
                sb.AppendLine("## Compile errors during setup");
                foreach (var l in File.ReadAllLines(SetupState.CompileLogFile).Distinct()) sb.AppendLine($"- {l}");
            }

            sb.AppendLine();
            sb.AppendLine("## Play Mode check (XR Device Simulator)");
            if (!play.Ran) sb.AppendLine("- Play Mode check did not run.");
            foreach (var i in play.Info) sb.AppendLine($"- {i}");
            sb.AppendLine($"- Errors: **{play.Errors.Count}**, exceptions: **{play.Exceptions.Count}**, warnings: **{play.Warnings.Count}**");
            AppendGrouped(sb, "Errors", play.Errors);
            AppendGrouped(sb, "Exceptions", play.Exceptions);
            AppendGrouped(sb, "Warnings", play.Warnings);

            sb.AppendLine();
            sb.AppendLine("## Progress log");
            sb.AppendLine("```");
            if (File.Exists(SetupState.ProgressLog)) sb.AppendLine(File.ReadAllText(SetupState.ProgressLog).TrimEnd());
            sb.AppendLine("```");

            Directory.CreateDirectory(Path.GetDirectoryName(SetupState.ReportFile));
            File.WriteAllText(SetupState.ReportFile, sb.ToString());
        }

        static void AppendGrouped(StringBuilder sb, string title, List<string> items)
        {
            if (items.Count == 0) return;
            sb.AppendLine($"### {title}");
            foreach (var g in items.GroupBy(x => x).OrderByDescending(g => g.Count()).Take(40))
                sb.AppendLine($"- ({g.Count()}×) {g.Key}");
        }
    }
}
