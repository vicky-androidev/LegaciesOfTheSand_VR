using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using InputDevice = UnityEngine.XR.InputDevice;

namespace Legacies.Player
{
    /// <summary>How the player controls the game.</summary>
    public enum InputMode
    {
        /// <summary>Headset connected → VR controllers, otherwise keyboard and mouse (XR Device Simulator).</summary>
        Auto = 0,
        /// <summary>Always the VR controllers (even if no headset was detected).</summary>
        Controllers = 1,
        /// <summary>Always keyboard and mouse (point-and-click) – XR is stopped even when a headset is connected.</summary>
        Keyboard = 2,
        /// <summary>XR Device Simulator: simulated headset and hands driven by keyboard/mouse – to test VR interactions.</summary>
        Simulator = 3,
    }

    /// <summary>
    /// Chooses between VR controllers and keyboard control.
    ///
    /// Why it is needed: the XR Device Simulator removes the real headset from the Input System as soon as it is enabled
    /// (removeOtherHMDDevices), so it must never run together with a real headset. The simulator object is therefore
    /// kept inactive in the scene and only this component switches it on.
    ///
    /// <b>Auto</b> (default): at start the component waits up to <see cref="headsetWaitSeconds"/> for a real headset.
    /// Found → VR controllers. Not found → XR is stopped and the keyboard &amp; mouse mode starts
    /// (<see cref="DesktopPlayerController"/>: point-and-click with the mouse cursor; <see cref="KeyboardMoveProvider"/>: WASD).
    /// If the headset is disconnected during the game, the keyboard mode starts after <see cref="disconnectGraceSeconds"/>.
    ///
    /// Forcing: the <see cref="mode"/> field in the Inspector, the command line of a build (-vr / -keyboard / -simulator),
    /// or during the game <see cref="switchKey"/> (F2: keyboard ↔ VR controllers – also picks up a headset plugged in after
    /// the start; without a headset it stays on the keyboard) and <see cref="simulatorKey"/> (F3: keyboard ↔ XR Device Simulator).
    ///
    /// Put on the XR Origin (XR Rig). Fields: the inactive "XR Device Simulator" object, the DesktopPlayerController,
    /// the walking behaviours (KeyboardMoveProvider) and the VR-only objects (tunneling vignette).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-1000)] // decide before the rig and the simulator wake up
    [AddComponentMenu("Legacies/Player/Input Mode Manager (headset ↔ keyboard)")]
    public class InputModeManager : MonoBehaviour
    {
        [Tooltip("Auto: headset connected → controllers, otherwise keyboard.\nControllers / Keyboard: forced.")]
        public InputMode mode = InputMode.Auto;

        [Tooltip("The 'XR Device Simulator' object (keep it INACTIVE in the scene – this component enables it).")]
        public GameObject deviceSimulator;

        [Tooltip("Keyboard & mouse controller (point-and-click). Enabled only in the Keyboard mode.")]
        public DesktopPlayerController desktopController;

        [Tooltip("WASD walking (KeyboardMoveProvider) – on in the Keyboard and Simulator modes.")]
        public Behaviour[] keyboardOnly = Array.Empty<Behaviour>();

        [Tooltip("Objects that exist only with a headset (tunneling vignette) – hidden in the Keyboard mode.")]
        public GameObject[] vrOnlyObjects = Array.Empty<GameObject>();

        [Header("Detection")]
        [Tooltip("How long to wait at start for the headset to appear after OpenXR has started.")]
        [Min(0f)] public float headsetWaitSeconds = 2f;

        [Tooltip("How long the headset may be gone (cable, Link, sleep) before Auto switches to the keyboard.")]
        [Min(0f)] public float disconnectGraceSeconds = 2f;

        [Header("Switching during the game")]
        [Tooltip("Toggles keyboard ↔ VR controllers (the game window must have focus). None = off.")]
        public Key switchKey = Key.F2;
        [Tooltip("Toggles keyboard ↔ XR Device Simulator. None = off.")]
        public Key simulatorKey = Key.F3;

        [Tooltip("Short hint in the game window (monitor) after every change of mode.")]
        public bool showHints = true;

        [Header("Events")]
        public UnityEvent onControllersMode = new UnityEvent();
        public UnityEvent onKeyboardMode = new UnityEvent();
        public UnityEvent onSimulatorMode = new UnityEvent();

        public static InputModeManager Instance { get; private set; }
        /// <summary>SessionState key the editor self-test uses to force a mode for one Play session.</summary>
        public const string EditorOverrideKey = "Legacies.InputModeOverride";

        /// <summary>True when the VR controllers are in use.</summary>
        public bool UsingControllers => ActiveMode == InputMode.Controllers;
        /// <summary>The mode actually running (never Auto).</summary>
        public InputMode ActiveMode { get; private set; } = InputMode.Auto;
        /// <summary>False until the first decision has been made (first frames after start).</summary>
        public bool Decided { get; private set; }
        /// <summary>Why the current mode was chosen (shown in the hint and the Play Mode report).</summary>
        public string Reason { get; private set; } = "";
        public string HeadsetName { get; private set; } = "";

        static readonly List<InputDevice> s_Hmds = new List<InputDevice>();

        Coroutine m_Routine;
        float m_HintUntil;
        string m_Hint;
        GUIStyle m_HintStyle;

        static XRManagerSettings Manager =>
            XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;

        /// <summary>OpenXR (or another XR loader) is initialised and running.</summary>
        public static bool XRRunning => Manager != null && Manager.activeLoader != null;

        // ------------------------------------------------------------------ lifecycle

        void Awake()
        {
            Instance = this;
            mode = ReadCommandLine(mode);
#if UNITY_EDITOR
            // Play Mode self-test (Legacies → Setup → Verify) asks for a specific mode
            var forced = UnityEditor.SessionState.GetString(EditorOverrideKey, "");
            if (!string.IsNullOrEmpty(forced) && Enum.TryParse(forced, out InputMode o)) mode = o;
#endif
            // The simulator must not run before the decision: when enabled it removes the real headset.
            if (deviceSimulator != null && deviceSimulator.activeSelf) deviceSimulator.SetActive(false);
            if (desktopController != null) desktopController.enabled = false;
            SetKeyboardBehaviours(false);

            InputDevices.deviceConnected += OnDeviceConnected;
            InputDevices.deviceDisconnected += OnDeviceDisconnected;

            Run(InitialDecision());
        }

        void OnDestroy()
        {
            InputDevices.deviceConnected -= OnDeviceConnected;
            InputDevices.deviceDisconnected -= OnDeviceDisconnected;
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (!Decided) return;
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (switchKey != Key.None && keyboard[switchKey].wasPressedThisFrame)
            {
                if (UsingControllers) { mode = InputMode.Keyboard; Run(EnterKeyboard($"{switchKey} pressed")); }
                else { mode = InputMode.Controllers; Run(EnterControllers($"{switchKey} pressed", true, fallBackToKeyboard: true)); }
            }
            else if (simulatorKey != Key.None && keyboard[simulatorKey].wasPressedThisFrame)
            {
                if (ActiveMode == InputMode.Simulator) { mode = InputMode.Keyboard; Run(EnterKeyboard($"{simulatorKey} pressed")); }
                else { mode = InputMode.Simulator; Run(EnterSimulator($"{simulatorKey} pressed")); }
            }
        }

        // ------------------------------------------------------------------ public API

        /// <summary>Change the mode from code / UI (e.g. a comfort menu). Auto re-detects the headset.</summary>
        public void SetMode(InputMode newMode)
        {
            mode = newMode;
            Run(InitialDecision());
        }

        public void SetModeAuto() => SetMode(InputMode.Auto);
        public void SetModeControllers() => SetMode(InputMode.Controllers);
        public void SetModeKeyboard() => SetMode(InputMode.Keyboard);
        public void SetModeSimulator() => SetMode(InputMode.Simulator);

        /// <summary>A real (not simulated) headset is reported by the XR input subsystem.</summary>
        public bool HeadsetPresent()
        {
            if (!XRRunning) return false;
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.HeadMounted, s_Hmds);
            foreach (var d in s_Hmds)
            {
                if (!d.isValid) continue;
                HeadsetName = d.name;
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ decisions

        IEnumerator InitialDecision()
        {
            Decided = false;
            var target = mode;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (target == InputMode.Auto) target = InputMode.Controllers; // standalone Quest: there is no keyboard
#endif
            switch (target)
            {
                case InputMode.Keyboard:
                    yield return EnterKeyboard("forced keyboard mode");
                    yield break;
                case InputMode.Controllers:
                    yield return EnterControllers("forced controllers mode", true, fallBackToKeyboard: false);
                    yield break;
                case InputMode.Simulator:
                    yield return EnterSimulator("forced XR Device Simulator mode");
                    yield break;
            }

            if (!XRRunning)
            {
                yield return EnterKeyboard("no headset (OpenXR runtime not running)");
                yield break;
            }

            float t = 0f;
            while (t < headsetWaitSeconds && !HeadsetPresent())
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }

            if (HeadsetPresent()) yield return EnterControllers($"headset detected: {HeadsetName}", false, false);
            else yield return EnterKeyboard("OpenXR is running but no headset was found");
        }

        IEnumerator EnterControllers(string reason, bool startXRIfNeeded, bool fallBackToKeyboard)
        {
            // 1) desktop + simulator off FIRST – the simulator would remove the headset that OpenXR is about to add
            SetDesktop(false);
            if (deviceSimulator != null) deviceSimulator.SetActive(false);
            SetKeyboardBehaviours(false);

            // 2) XR on (needed after the keyboard mode stopped it, or for a headset plugged in later)
            if (startXRIfNeeded && !XRRunning && Manager != null)
            {
                yield return Manager.InitializeLoader();
                if (Manager.activeLoader != null) Manager.StartSubsystems();

                float t = 0f;
                while (t < headsetWaitSeconds && !HeadsetPresent())
                {
                    t += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            if (fallBackToKeyboard && !HeadsetPresent())
            {
                mode = InputMode.Keyboard;
                yield return EnterKeyboard("no headset found – connect it (Quest Link / SteamVR) and press " + KeyName());
                yield break;
            }

            SetVrOnly(true);
            ActiveMode = InputMode.Controllers;
            Decided = true;
            Reason = XRRunning ? reason : reason + " – WARNING: no OpenXR runtime / headset, controllers will not respond";
            if (!XRRunning) Debug.LogWarning("[InputMode] Controllers mode forced, but no headset / OpenXR runtime is running.");
            Hint($"VR controllers ({Reason}).  {KeyName()} – keyboard & mouse");
            onControllersMode?.Invoke();
        }

        IEnumerator EnterKeyboard(string reason)
        {
            yield return StopXR();
            if (deviceSimulator != null) deviceSimulator.SetActive(false);
            SetVrOnly(false);
            SetKeyboardBehaviours(true);
            SetDesktop(true);
            if (desktopController == null) Debug.LogWarning("[InputMode] No DesktopPlayerController assigned – no mouse control.");

            ActiveMode = InputMode.Keyboard;
            Decided = true;
            Reason = reason;
            Hint($"Keyboard & mouse ({reason}).  I – controls,  {KeyName()} – VR controllers,  {simulatorKey} – XR Device Simulator");
            onKeyboardMode?.Invoke();
        }

        IEnumerator EnterSimulator(string reason)
        {
            yield return StopXR();
            SetDesktop(false);
            SetVrOnly(true);
            if (deviceSimulator != null) deviceSimulator.SetActive(true);
            else Debug.LogWarning("[InputMode] No XR Device Simulator assigned.");
            SetKeyboardBehaviours(true);

            ActiveMode = InputMode.Simulator;
            Decided = true;
            Reason = reason;
            Hint($"XR Device Simulator ({reason}).  I – simulator controls,  {simulatorKey} – keyboard & mouse");
            onSimulatorMode?.Invoke();
        }

        IEnumerator StopXR()
        {
            // XR off FIRST – the game renders to the monitor and the real headset devices disappear
            if (!XRRunning) yield break;
            Manager.StopSubsystems();
            Manager.DeinitializeLoader();
            yield return null;
        }

        // ------------------------------------------------------------------ hot-plug (Auto only)

        void OnDeviceConnected(InputDevice device)
        {
            if (mode != InputMode.Auto || !Decided || UsingControllers) return;
            if ((device.characteristics & InputDeviceCharacteristics.HeadMounted) == 0) return;
            Run(EnterControllers($"headset connected: {device.name}", false, false));
        }

        void OnDeviceDisconnected(InputDevice device)
        {
            if (mode != InputMode.Auto || !Decided || !UsingControllers) return;
            if ((device.characteristics & InputDeviceCharacteristics.HeadMounted) == 0) return;
            Run(WaitThenFallBack());
        }

        IEnumerator WaitThenFallBack()
        {
            yield return new WaitForSecondsRealtime(disconnectGraceSeconds);
            if (mode == InputMode.Auto && UsingControllers && !HeadsetPresent())
                yield return EnterKeyboard("headset disconnected");
        }

        // ------------------------------------------------------------------ helpers

        void Run(IEnumerator routine)
        {
            if (m_Routine != null) StopCoroutine(m_Routine);
            m_Routine = StartCoroutine(routine);
        }

        void SetDesktop(bool on)
        {
            if (desktopController != null) desktopController.enabled = on;
        }

        void SetVrOnly(bool on)
        {
            if (vrOnlyObjects == null) return;
            foreach (var go in vrOnlyObjects)
                if (go != null) go.SetActive(on);
        }

        void SetKeyboardBehaviours(bool on)
        {
            if (keyboardOnly == null) return;
            foreach (var b in keyboardOnly)
                if (b != null) b.enabled = on;
        }

        static InputMode ReadCommandLine(InputMode fallback)
        {
            foreach (var raw in Environment.GetCommandLineArgs())
            {
                var a = raw.ToLowerInvariant();
                if (a == "-vr" || a == "-controllers") return InputMode.Controllers;
                if (a == "-keyboard" || a == "-novr" || a == "-desktop") return InputMode.Keyboard;
                if (a == "-simulator") return InputMode.Simulator;
                if (a == "-autoinput") return InputMode.Auto;
            }
            return fallback;
        }

        string KeyName() => switchKey == Key.None ? "" : switchKey.ToString();

        void Hint(string text)
        {
            Debug.Log("[InputMode] " + text);
            m_Hint = text;
            m_HintUntil = Time.unscaledTime + 8f;
        }

        void OnGUI()
        {
            if (!showHints || string.IsNullOrEmpty(m_Hint) || Time.unscaledTime > m_HintUntil) return;
            if (m_HintStyle == null)
            {
                m_HintStyle = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.MiddleLeft, wordWrap = true };
                m_HintStyle.padding = new RectOffset(12, 12, 8, 8);
            }
            GUI.Box(new Rect(12, 12, Mathf.Min(900, Screen.width - 24), 64), m_Hint, m_HintStyle);
        }
    }
}
