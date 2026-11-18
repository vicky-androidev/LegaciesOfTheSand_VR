using System.Collections.Generic;
using System.IO;
using System.Linq;
using Legacies.Player;
using Legacies.Puzzle;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Input modes of SanctuaryScene (<see cref="InputModeManager"/> on the XR Origin):
    ///  • VR controllers when a headset is connected,
    ///  • otherwise keyboard &amp; mouse (<see cref="DesktopPlayerController"/>: point-and-click through an invisible
    ///    XRRayInteractor "Desktop Interactor" under the Main Camera),
    ///  • XR Device Simulator as a separate test mode (the simulator object is INACTIVE in the scene and not EditorOnly).
    /// Idempotent. Also called by SanctuaryRig.Apply, so full rebuilds keep it.
    /// Includes a Play Mode test of the keyboard &amp; mouse mode (take an amulet with the mouse, put it into its socket).
    /// </summary>
    [InitializeOnLoad]
    public static class SanctuaryInputMode
    {
        const string k_PendingFile = "UserSettings/Legacies.InstallInputMode.pending";
        const string k_TestFlag = "Legacies.DesktopTest.Running";
        const string k_TestLog = "Logs/LegaciesDesktopTest.txt";
        const string k_InteractorName = "Desktop Interactor";

        static SanctuaryInputMode()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;

            // One-shot remote trigger: install + keyboard/mouse test + full verify after the next compilation.
            if (!File.Exists(k_PendingFile) || Application.isBatchMode) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
                File.Delete(k_PendingFile);
                if (!SanctuaryLighting.OpenSanctuaryScene()) return;
                Apply();
                SanctuaryLighting.SaveActiveScene();
                SessionState.SetBool("Legacies.DesktopTest.ThenVerify", true);
                RunDesktopTest();
            };
        }

        // ------------------------------------------------------------------ menu

        [MenuItem("Legacies/Input/Install Headset ↔ Keyboard Switching", priority = 300)]
        static void InstallMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            Apply();
            SanctuaryLighting.SaveActiveScene();
        }

        const string k_MenuAuto = "Legacies/Input/Mode: Auto (headset → controllers, else keyboard & mouse)";
        const string k_MenuControllers = "Legacies/Input/Mode: Force VR Controllers";
        const string k_MenuKeyboard = "Legacies/Input/Mode: Force Keyboard & Mouse";
        const string k_MenuSimulator = "Legacies/Input/Mode: Force XR Device Simulator";

        [MenuItem(k_MenuAuto, priority = 320)] static void ModeAuto() => SetMode(InputMode.Auto);
        [MenuItem(k_MenuControllers, priority = 321)] static void ModeControllers() => SetMode(InputMode.Controllers);
        [MenuItem(k_MenuKeyboard, priority = 322)] static void ModeKeyboard() => SetMode(InputMode.Keyboard);
        [MenuItem(k_MenuSimulator, priority = 323)] static void ModeSimulator() => SetMode(InputMode.Simulator);
        [MenuItem(k_MenuAuto, true)] static bool VAuto() => Check(InputMode.Auto, k_MenuAuto);
        [MenuItem(k_MenuControllers, true)] static bool VControllers() => Check(InputMode.Controllers, k_MenuControllers);
        [MenuItem(k_MenuKeyboard, true)] static bool VKeyboard() => Check(InputMode.Keyboard, k_MenuKeyboard);
        [MenuItem(k_MenuSimulator, true)] static bool VSimulator() => Check(InputMode.Simulator, k_MenuSimulator);

        static bool Check(InputMode m, string path)
        {
            var mgr = Object.FindFirstObjectByType<InputModeManager>(FindObjectsInactive.Include);
            Menu.SetChecked(path, mgr != null && mgr.mode == m);
            return !EditorApplication.isPlaying;
        }

        static void SetMode(InputMode m)
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            var mgr = Object.FindFirstObjectByType<InputModeManager>(FindObjectsInactive.Include);
            if (mgr == null) { Apply(); mgr = Object.FindFirstObjectByType<InputModeManager>(FindObjectsInactive.Include); }
            mgr.mode = m;
            Record(mgr);
            SanctuaryLighting.SaveActiveScene();
            SetupState.Log($"Input mode set to {m}.");
        }

        // ------------------------------------------------------------------ apply

        public static void Apply()
        {
            var origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (origin == null) { SetupState.Log("Input mode: XR Origin not found – nothing installed.", true); return; }
            var cam = origin.Camera != null ? origin.Camera : origin.GetComponentInChildren<Camera>(true);

            var mgr = origin.GetComponent<InputModeManager>();
            if (mgr == null) mgr = origin.gameObject.AddComponent<InputModeManager>();

            // XR Device Simulator: inactive in the scene, enabled only by the manager (Simulator mode)
            var sim = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(b => b != null && b.GetType().Name == "XRDeviceSimulator")?.gameObject;
            if (sim != null)
            {
                if (sim.CompareTag("EditorOnly")) sim.tag = "Untagged";
                sim.SetActive(false);
                Record(sim);
            }

            // Desktop: invisible ray interactor through the mouse cursor + hold point
            var interactor = EnsureDesktopInteractor(cam, out var hold);
            var desktop = origin.GetComponent<DesktopPlayerController>();
            if (desktop == null) desktop = origin.gameObject.AddComponent<DesktopPlayerController>();
            desktop.viewCamera = cam;
            desktop.interactor = interactor;
            desktop.holdPoint = hold;
            desktop.enabled = false; // the manager enables it
            Record(desktop);

            // I – controls panel of the keyboard & mouse mode
            var help = origin.GetComponent<DesktopControlsHelp>();
            if (help == null) help = origin.gameObject.AddComponent<DesktopControlsHelp>();
            help.toggleKey = UnityEngine.InputSystem.Key.I;
            help.headerFont = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/_Project/Art/Fonts/Cinzel SemiBold SDF.asset");
            help.bodyFont = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/_Project/Art/Fonts/Cormorant Garamond Medium SDF.asset");
            Record(help);

            var vignettes = origin.GetComponentsInChildren<TunnelingVignetteController>(true).Select(v => v.gameObject).Distinct().ToArray();

            mgr.deviceSimulator = sim;
            mgr.desktopController = desktop;
            mgr.keyboardOnly = origin.GetComponentsInChildren<KeyboardMoveProvider>(true).Cast<Behaviour>().ToArray();
            mgr.vrOnlyObjects = vignettes;
            Record(mgr);
            EditorSceneManager.MarkSceneDirty(origin.gameObject.scene);

            SetupState.Log($"Input mode: InputModeManager on '{origin.name}' (mode {mgr.mode}; F2 keyboard ↔ controllers, F3 keyboard ↔ simulator); " +
                           $"desktop interactor under '{(cam != null ? cam.name : "?")}'; simulator '{(sim != null ? sim.name : "none")}' inactive; " +
                           $"walking: {mgr.keyboardOnly.Length}; VR-only objects: {vignettes.Length}.");
        }

        static XRRayInteractor EnsureDesktopInteractor(Camera cam, out Transform hold)
        {
            hold = null;
            if (cam == null) return null;
            var t = cam.transform.Find(k_InteractorName);
            GameObject go;
            if (t == null)
            {
                go = new GameObject(k_InteractorName);
                go.SetActive(false); // inactive before adding components – the manager / desktop controller enable it
                go.transform.SetParent(cam.transform, false);
            }
            else go = t.gameObject;
            go.SetActive(false);

            var ray = go.GetComponent<XRRayInteractor>();
            if (ray == null) ray = go.AddComponent<XRRayInteractor>();
            ray.interactionLayers = ~InteractionLayerMask.GetMask("Teleport"); // everything except the teleport floor
            ray.raycastMask = ~0;
            ray.maxRaycastDistance = 3.5f;
            ray.useForceGrab = true;
            ray.enableUIInteraction = true;
            ray.raycastTriggerInteraction = QueryTriggerInteraction.Ignore;
            ray.rayOriginTransform = go.transform;

            var h = go.transform.Find("HoldPoint");
            if (h == null)
            {
                h = new GameObject("HoldPoint").transform;
                h.SetParent(go.transform, false);
            }
            h.localPosition = new Vector3(0f, 0f, 0.6f);
            h.localRotation = Quaternion.identity;
            ray.attachTransform = h;
            hold = h;
            Record(ray);
            return ray;
        }

        static void Record(Object o)
        {
            EditorUtility.SetDirty(o);
            if (PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o);
        }

        // ------------------------------------------------------------------ Play Mode test: keyboard & mouse

        [MenuItem("Legacies/Input/Test Keyboard & Mouse Mode (Play Mode)", priority = 340)]
        public static void RunDesktopTest()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            SessionState.SetString(InputModeManager.EditorOverrideKey, InputMode.Keyboard.ToString());
            SessionState.SetBool(k_TestFlag, true);
            Directory.CreateDirectory("Logs");
            File.WriteAllText(k_TestLog, $"Keyboard & mouse test {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}{System.Environment.NewLine}");
            SetupState.Log("Keyboard & mouse test: entering Play Mode…");
            EditorApplication.EnterPlaymode();
        }

        static double s_Start = -1;
        static int s_Step, s_Errors;
        static Amulet s_Amulet;
        static AmuletSocket s_Socket;
        static readonly List<string> s_Results = new List<string>();

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (!SessionState.GetBool(k_TestFlag, false)) return;
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                s_Start = EditorApplication.timeSinceStartup;
                s_Step = 0; s_Errors = 0; s_Results.Clear();
                Application.logMessageReceived -= OnLog;
                Application.logMessageReceived += OnLog;
                EditorApplication.update -= Tick;
                EditorApplication.update += Tick;
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseBool(k_TestFlag);
                SessionState.EraseString(InputModeManager.EditorOverrideKey);
                Application.logMessageReceived -= OnLog;
                int fails = s_Results.Count(r => r.Contains("✖"));
                SetupState.Log($"Keyboard & mouse test: {s_Results.Count - fails} ✔ / {fails} ✖, console errors {s_Errors}. Details: {Path.GetFullPath(k_TestLog)}",
                    fails > 0 || s_Errors > 0);
                if (SessionState.GetBool("Legacies.DesktopTest.ThenVerify", false))
                {
                    SessionState.EraseBool("Legacies.DesktopTest.ThenVerify");
                    EditorApplication.delayCall += () => EditorApplication.ExecuteMenuItem("Legacies/Setup/Verify SanctuaryScene in Play Mode");
                }
            }
        }

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (condition != null && condition.StartsWith(SetupState.LogPrefix)) return;
            s_Errors++;
            Write($"  console {type}: {condition}");
        }

        static void Write(string line)
        {
            try { File.AppendAllText(k_TestLog, line + System.Environment.NewLine); } catch { /* ignore */ }
        }

        static void Result(bool ok, string what)
        {
            var line = $"{(ok ? "✔" : "✖")} {what}";
            s_Results.Add(line);
            Write(line);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
            double t = EditorApplication.timeSinceStartup - s_Start;
            try
            {
                var mgr = InputModeManager.Instance;
                var desk = mgr != null ? mgr.desktopController : null;
                switch (s_Step)
                {
                    case 0 when t > 2.0:
                    {
                        s_Step = 1;
                        Result(mgr != null && mgr.Decided && mgr.ActiveMode == InputMode.Keyboard, $"mode = {mgr?.ActiveMode} ({mgr?.Reason})");
                        Result(desk != null && desk.isActiveAndEnabled, "DesktopPlayerController enabled");
                        var help = desk != null ? desk.GetComponent<DesktopControlsHelp>() : null;
                        if (help != null)
                        {
                            help.SetShown(true);
                            var panel = GameObject.Find("Desktop Controls Help");
                            var title = panel != null ? panel.GetComponentInChildren<TMPro.TMP_Text>() : null;
                            Result(help.IsShown && panel != null && panel.activeInHierarchy && title != null && title.text.Length > 0,
                                $"I – controls panel shows ('{title?.text}')");
                            help.SetShown(false);
                        }
                        else Result(false, "DesktopControlsHelp missing on the XR Origin");
                        Result(desk != null && desk.interactor != null && desk.interactor.gameObject.activeInHierarchy, "Desktop Interactor active");
                        Result(mgr != null && (mgr.deviceSimulator == null || !mgr.deviceSimulator.activeInHierarchy), "XR Device Simulator off");
                        Result(mgr != null && mgr.keyboardOnly.All(b => b != null && b.enabled), "WASD walking (KeyboardMoveProvider) on");
                        var tpd = desk != null ? desk.viewCamera.GetComponents<Behaviour>().FirstOrDefault(b => b.GetType().Name == "TrackedPoseDriver") : null;
                        Result(tpd == null || !tpd.enabled, "headset pose driver off (camera follows the mouse)");
                        Result(Mathf.Abs(desk.viewCamera.transform.position.y - desk.transform.position.y - SanctuaryRig.EyeHeight) < 0.05f,
                            $"eye height {desk.viewCamera.transform.position.y - desk.transform.position.y:0.00} m");

                        var gsm = Legacies.Core.GameStateManager.Instance;
                        if (gsm != null && gsm.State == Legacies.Core.GameState.MainMenu) gsm.StartGame(); // menu buttons: check by hand

                        // pick the amulet of the first socket and stand in front of it
                        var puzzle = Object.FindFirstObjectByType<PuzzleController>();
                        s_Socket = puzzle.sockets.First(s => s != null);
                        s_Amulet = Object.FindObjectsByType<Amulet>(FindObjectsSortMode.None).First(a => a.symbol == s_Socket.expected);
                        StandBefore(desk, s_Amulet.transform.position, 0.9f);
                        desk.aimAtCentre = true;
                        desk.LookAt(s_Amulet.transform.position);
                        break;
                    }
                    case 1 when t > 2.7:
                        s_Step = 2;
                        Result(desk.HoveringGrabbable, $"cursor over '{s_Amulet.name}' highlights it (hover)");
                        desk.ToggleGrab();
                        break;
                    case 2 when t > 3.5:
                        s_Step = 3;
                        Result(desk.IsHolding && (Object)desk.interactor.firstInteractableSelected == s_Amulet.Grab, $"LMB took '{s_Amulet.name}'");
                        StandBefore(desk, s_Socket.transform.position, 1.1f);
                        desk.LookAt(s_Socket.transform.position);
                        break;
                    case 3 when t > 4.3:
                        s_Step = 4;
                        desk.ToggleGrab(); // put down where the cursor points – onto the socket
                        break;
                    case 4 when t > 5.8:
                        s_Step = 5;
                        Result(!desk.IsHolding, "LMB put it down");
                        Result(s_Socket.Current == s_Amulet, $"amulet snapped into its socket ({s_Socket.expected})");
                        Result(s_Errors == 0, $"no console errors ({s_Errors})");
                        desk.aimAtCentre = false;
                        EditorApplication.update -= Tick;
                        EditorApplication.ExitPlaymode();
                        break;
                }
            }
            catch (System.Exception e)
            {
                Result(false, "exception: " + e.Message);
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode();
            }
        }

        /// <summary>Puts the player on the floor <paramref name="distance"/> m in front of a point, facing it.</summary>
        static void StandBefore(DesktopPlayerController desk, Vector3 target, float distance)
        {
            var flat = new Vector3(-target.x, 0f, 0f); // step towards the middle of the hall
            if (flat.sqrMagnitude < 0.01f) flat = Vector3.back;
            var dirToPlayer = (flat.normalized * 0.6f + Vector3.back * 0.8f).normalized;
            var pos = new Vector3(target.x, desk.transform.position.y, target.z) + dirToPlayer * distance;
            var cc = desk.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            desk.transform.position = pos;
            if (cc != null) cc.enabled = true;
        }
    }
}
