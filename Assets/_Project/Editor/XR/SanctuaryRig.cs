using System;
using System.Linq;
using Legacies.Player;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Sprint 3 (camera) + Sprint 4 (locomotion & comfort) on the XR Origin (XR Rig) of SanctuaryScene.
    ///
    /// Camera: Tracking Origin = Floor (in a headset the player's real height is used – the only correct choice
    /// for standing VR); Camera Y Offset = 1.7 m, used by the XR Device Simulator and in Device/seated mode.
    /// Near/far clip 0.03 / 60 m (objects can be brought close to the eyes, better depth precision).
    ///
    /// Locomotion (controllers): left stick = smooth move (head-relative, 1.8 m/s walking pace),
    /// right stick forward = teleport arc, right stick left/right = 45° snap turn, right stick back = 180°.
    /// Keyboard: WASD / arrows = <see cref="KeyboardMoveProvider"/>.
    /// Comfort: tunneling vignette on every continuous motion (stick, keyboard, continuous turn, grab move),
    /// snap instead of smooth turning, teleport as an alternative to walking, jumping switched off.
    /// Idempotent: safe to run again. Called by SanctuaryGrayboxBuilder after every rebuild.
    /// </summary>
    public static class SanctuaryRig
    {
        public const float EyeHeight = 1.7f;
        public const float NearClip = 0.03f;
        public const float FarClip = 60f;
        public const float WalkSpeed = 1.8f;
        public const float SnapTurnDegrees = 45f;

        // Tunneling vignette: 1 = no vignette, 0 = fully closed. The Starter Assets default (0.7, feather 0.2) felt too strong.
        // 0.85 / 0.4 started darkening only ~43° from the centre and reached ~30 % opacity at the edge of a
        // headset's view (≈50°) – practically invisible in the HMD, visible only in the wide Game view.
        // 0.8 / 0.3: clear up to ~36°, almost opaque at ~50° – a visible but soft ring in the headset.
        public const float VignetteAperture = 0.8f;
        public const float VignetteFeathering = 0.3f;

        static readonly string[] k_FloorNames =
            { "Floor_Corridor", "Floor_Hall_0", "Floor_Hall_1", "Floor_Hall_2", "Floor_Hall_3", "Floor_Vault" };

        // ------------------------------------------------------------------ menu

        [MenuItem("Legacies/Sprint 3-4/Apply All (lighting + camera + locomotion) and Bake", priority = 200)]
        static void ApplyAllMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            SanctuaryLighting.Apply();
            Apply(FindOrigin());
            SanctuaryLighting.SaveActiveScene();
            SanctuaryLighting.Bake();
        }

        [MenuItem("Legacies/Sprint 3-4/Apply Camera and Locomotion only (Sprint 3 camera + Sprint 4)", priority = 212)]
        static void ApplyRigMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            Apply(FindOrigin());
            SanctuaryLighting.SaveActiveScene();
        }

        static XROrigin FindOrigin() => Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);

        // ------------------------------------------------------------------ apply

        public static void Apply(XROrigin origin)
        {
            if (origin == null) throw new Exception("XR Origin (XR Rig) not found in the active scene.");

            ConfigureCamera(origin);
            ConfigureProviders(origin);
            ConfigureControllerManagers(origin);
            var keyboard = EnsureKeyboardMove(origin);
            int vignetteProviders = ConfigureVignette(origin);
            int areas = EnsureTeleportAreas();
            int simulators = HideSimulatorControlsPanel();

            SetupState.Log($"Sprint 3-4 rig: tracking origin {origin.RequestedTrackingOriginMode}, camera Y offset {origin.CameraYOffset:0.00} m, " +
                           $"clip {NearClip}/{FarClip} m; walk {WalkSpeed} m/s (stick + keyboard '{keyboard.name}'), snap turn {SnapTurnDegrees}°, " +
                           $"jump off; vignette on {vignetteProviders} providers (aperture {VignetteAperture}, feathering {VignetteFeathering}); " +
                           $"teleportation areas: {areas}; simulator controls panel hidden on {simulators} simulator(s).");

            // Headset → controllers, otherwise keyboard (simulator inactive by default, enabled at runtime)
            SanctuaryInputMode.Apply();
        }

        static void ConfigureCamera(XROrigin origin)
        {
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            origin.CameraYOffset = EyeHeight;
            Record(origin);

            // Without an XR runtime (XR Device Simulator) nobody moves the Camera Offset at runtime,
            // so the serialized height is what the simulator uses.
            if (origin.CameraFloorOffsetObject != null)
            {
                var t = origin.CameraFloorOffsetObject.transform;
                var p = t.localPosition;
                p.y = EyeHeight;
                t.localPosition = p;
                Record(t);
            }

            var cam = origin.Camera != null ? origin.Camera : origin.GetComponentInChildren<Camera>(true);
            if (cam != null)
            {
                cam.nearClipPlane = NearClip;
                cam.farClipPlane = FarClip;
                Record(cam);
            }
        }

        static void ConfigureProviders(XROrigin origin)
        {
            foreach (var move in origin.GetComponentsInChildren<ContinuousMoveProvider>(true))
            {
                move.moveSpeed = WalkSpeed;
                move.enableStrafe = true;
                move.enableFly = false;
                Record(move);
            }

            foreach (var snap in origin.GetComponentsInChildren<SnapTurnProvider>(true))
            {
                snap.turnAmount = SnapTurnDegrees;
                snap.enableTurnLeftRight = true;
                snap.enableTurnAround = true;
                snap.delayTime = 0f;
                Record(snap);
            }

            // Comfort: no jumping (sudden vertical acceleration is one of the strongest motion-sickness triggers).
            foreach (var provider in origin.GetComponentsInChildren<LocomotionProvider>(true))
            {
                if (provider.GetType().Name != "JumpProvider") continue;
                if (provider.gameObject.activeSelf)
                {
                    provider.gameObject.SetActive(false);
                    Record(provider.gameObject);
                }
            }
        }

        /// <summary>
        /// Starter Assets ControllerInputActionManager (sample assembly, so set through SerializedObject):
        /// left = smooth move, right = teleport + snap turn.
        /// </summary>
        static void ConfigureControllerManagers(XROrigin origin)
        {
            foreach (var b in origin.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (b == null || b.GetType().Name != "ControllerInputActionManager") continue;
                bool left = b.gameObject.name.IndexOf("Left", StringComparison.OrdinalIgnoreCase) >= 0;
                var so = new SerializedObject(b);
                var motion = so.FindProperty("m_SmoothMotionEnabled");
                var turn = so.FindProperty("m_SmoothTurnEnabled");
                if (motion != null) motion.boolValue = left;
                if (turn != null) turn.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static KeyboardMoveProvider EnsureKeyboardMove(XROrigin origin)
        {
            var keyboard = origin.GetComponentInChildren<KeyboardMoveProvider>(true);
            if (keyboard == null)
            {
                var parent = origin.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Locomotion") ?? origin.transform;
                var go = new GameObject("Keyboard Move (WASD)");
                go.transform.SetParent(parent, false);
                keyboard = go.AddComponent<KeyboardMoveProvider>();
            }
            keyboard.EnsureDefaultBindings();
            keyboard.moveSpeed = WalkSpeed;
            keyboard.enableStrafe = true;
            keyboard.enableFly = false;
            keyboard.forwardSource = null; // = the XR camera → head-relative, like the left stick
            EditorUtility.SetDirty(keyboard);
            return keyboard;
        }

        /// <summary>Every continuous motion fades in the vignette; teleport and snap turn are instant and don't need it.</summary>
        static int ConfigureVignette(XROrigin origin)
        {
            var vignette = origin.GetComponentInChildren<TunnelingVignetteController>(true);
            if (vignette == null)
            {
                SetupState.Log("TunnelingVignetteController not found under the XR Origin – rebuild the scene to add it.", true);
                return 0;
            }

            // Softer vignette: wider opening, softer edge, gentle fade in/out.
            var p = vignette.defaultParameters;
            p.apertureSize = VignetteAperture;
            p.featheringEffect = VignetteFeathering;
            p.easeInTime = 0.3f;
            p.easeOutTime = 0.4f;
            p.easeOutDelayTime = 0f;
            p.vignetteColor = Color.black;
            p.vignetteColorBlend = Color.black;

            var list = vignette.locomotionVignetteProviders;
            list.RemoveAll(e => e == null || e.locomotionProvider == null);
            foreach (var e in list) e.overrideDefaultParameters = false; // every provider uses the default above
            foreach (var lp in origin.GetComponentsInChildren<LocomotionProvider>(true))
            {
                if (!DerivesFrom(lp.GetType(), "ContinuousMoveProvider", "ContinuousTurnProvider", "TwoHandedGrabMoveProvider")) continue;
                var entry = list.FirstOrDefault(e => e.locomotionProvider == lp);
                if (entry == null) list.Add(new LocomotionVignetteProvider { locomotionProvider = lp, enabled = true });
                else entry.enabled = true;
            }
            Record(vignette);
            return list.Count;
        }

        /// <summary>
        /// The XR Device Simulator spawns its key-binding panel ("XR Device Simulator UI") on start. The game should
        /// start clean, so the prefab reference is cleared on the scene's simulator (the simulator itself keeps working).
        /// </summary>
        static int HideSimulatorControlsPanel()
        {
            int count = 0;
            foreach (var b in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (b == null || b.GetType().Name != "XRDeviceSimulator") continue;
                var so = new SerializedObject(b);
                var ui = so.FindProperty("m_DeviceSimulatorUI");
                if (ui == null) continue;
                var prefab = ui.objectReferenceValue as GameObject;
                if (prefab == null) prefab = FindSimulatorPanelPrefab();
                ui.objectReferenceValue = null;
                so.ApplyModifiedPropertiesWithoutUndo();

                // …but it can still be opened on demand with the I key
                var toggle = b.GetComponent<SimulatorHelpToggle>();
                if (toggle == null) toggle = b.gameObject.AddComponent<SimulatorHelpToggle>();
                toggle.panelPrefab = prefab;
                toggle.toggleKey = UnityEngine.InputSystem.Key.I;
                toggle.showOnStart = false;
                EditorUtility.SetDirty(toggle);
                count++;
            }
            return count;
        }

        static GameObject FindSimulatorPanelPrefab() =>
            AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Samples" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => System.IO.Path.GetFileName(p) == "XR Device Simulator UI.prefab")
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .FirstOrDefault(g => g != null);

        static int EnsureTeleportAreas()
        {
            int mask = InteractionLayerMask.GetMask("Teleport");
            if (mask == 0) mask = 1 << 31;
            int count = 0;
            foreach (var col in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (Array.IndexOf(k_FloorNames, col.gameObject.name) < 0) continue;
                var area = col.GetComponent<TeleportationArea>();
                if (area == null) area = col.gameObject.AddComponent<TeleportationArea>();
                area.interactionLayers = mask;
                EditorUtility.SetDirty(area);
                count++;
            }
            return count;
        }

        // ------------------------------------------------------------------ helpers

        static void Record(Object o)
        {
            EditorUtility.SetDirty(o);
            if (PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o);
        }

        static bool DerivesFrom(Type t, params string[] names)
        {
            for (; t != null; t = t.BaseType)
                if (names.Contains(t.Name)) return true;
            return false;
        }
    }
}
