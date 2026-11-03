using System;
using System.Linq;
using Legacies.Doors;
using Legacies.Player;
using Legacies.Puzzle;
using Legacies.Traps;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// End-to-end check run automatically during the Play Mode verification:
    ///  0. Sprint 3-4: eye height of the XR camera; keyboard locomotion (W held for 0.6 s) moves the body
    ///     and drives the tunneling vignette,
    ///  1. player is moved to the altar,
    ///  2. the Pharaoh's seal (wrong amulet) goes into socket 1 → dart trap → hit → vignette + respawn, puzzle reset,
    ///  3. the four correct amulets go into their sockets → puzzle solved → monolith door sinks into the floor,
    ///  4. Sprint 4: the Teleportation Provider moves the player through the open door into the Vault.
    /// Uses the real XRI interaction manager and locomotion providers, exactly as a player would.
    /// </summary>
    public static class SanctuarySelfTest
    {
        public const double Duration = 19.5;
        static readonly Vector3 k_VaultTeleportTarget = new Vector3(0f, 0f, 18.6f);

        static int s_Step;
        static Vector3 s_KeyboardStart;

        sealed class ConstantInput : IXRInputValueReader<Vector2>
        {
            readonly Vector2 m_Value;
            public ConstantInput(Vector2 value) => m_Value = value;
            public Vector2 ReadValue() => m_Value;
            public bool TryReadValue(out Vector2 value) { value = m_Value; return true; }
        }

        public static void Reset() => s_Step = 0;

        public static void Tick(double t, Action<string> log)
        {
            try
            {
                switch (s_Step)
                {
                    // ---------------------------------------------------------- Sprint 3-4: camera + keyboard locomotion
                    case 0 when t > 0.4:
                    {
                        s_Step = 1;
                        var origin = Object.FindFirstObjectByType<XROrigin>();
                        if (origin == null || origin.Camera == null) { log("#INFO SELFTEST ✖ XR Origin / camera not found"); break; }
                        float eye = origin.Camera.transform.position.y - origin.transform.position.y;
                        log($"#INFO SELFTEST {(Mathf.Abs(eye - SanctuaryRig.EyeHeight) < 0.05f ? "✔" : "✖")} eye height {eye:0.00} m above the floor " +
                            $"(target {SanctuaryRig.EyeHeight:0.00}; tracking origin {origin.RequestedTrackingOriginMode}, near/far {origin.Camera.nearClipPlane}/{origin.Camera.farClipPlane})");

                        var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
                        int mixed = lights.Count(l => l.lightmapBakeType == LightmapBakeType.Mixed);
                        var sun = lights.FirstOrDefault(l => l.type == LightType.Directional);
                        bool lightsOk = lights.Length > 0 && mixed == lights.Length && sun != null && sun.shadows != LightShadows.None;
                        log($"#INFO SELFTEST {(lightsOk ? "✔" : "✖")} {mixed}/{lights.Length} lights real-time (Mixed); sun '{sun?.name}' shadows {sun?.shadows}, intensity {sun?.intensity:0.0}");

                        var sim = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).FirstOrDefault(b => b != null && b.GetType().Name == "XRDeviceSimulator");
                        int panels = sim != null ? sim.GetComponentsInChildren<Canvas>(true).Length : 0;
                        log($"#INFO SELFTEST {(panels == 0 ? "✔" : "✖")} XR Device Simulator controls panel not shown at start ({panels} canvas)");

                        var vig = Object.FindFirstObjectByType<TunnelingVignetteController>();
                        if (vig != null)
                            log($"#INFO SELFTEST {(vig.defaultParameters.apertureSize >= SanctuaryRig.VignetteAperture - 0.01f ? "✔" : "✖")} vignette aperture {vig.defaultParameters.apertureSize:0.00}, feathering {vig.defaultParameters.featheringEffect:0.00}");

                        var keyboard = Object.FindFirstObjectByType<KeyboardMoveProvider>();
                        if (keyboard == null) { log("#INFO SELFTEST ✖ KeyboardMoveProvider not found"); break; }
                        s_KeyboardStart = origin.transform.position;
                        keyboard.leftHandMoveInput.bypass = new ConstantInput(Vector2.up);
                        log("#INFO SELFTEST step 0: keyboard 'W' held for 0.6 s (KeyboardMoveProvider)");
                        break;
                    }

                    case 1 when t > 1.0:
                    {
                        s_Step = 2;
                        var origin = Object.FindFirstObjectByType<XROrigin>();
                        var keyboard = Object.FindFirstObjectByType<KeyboardMoveProvider>();
                        var vignette = Object.FindFirstObjectByType<TunnelingVignetteController>();
                        if (origin == null || keyboard == null) break;

                        bool moving = keyboard.locomotionState == LocomotionState.Moving;
                        bool registered = vignette != null && vignette.locomotionVignetteProviders.Any(p => p.locomotionProvider == keyboard && p.enabled);
                        keyboard.leftHandMoveInput.bypass = null;

                        var d = origin.transform.position - s_KeyboardStart;
                        float walked = new Vector2(d.x, d.z).magnitude;
                        log($"#INFO SELFTEST {(walked > 0.4f ? "✔" : "✖")} keyboard locomotion moved the rig {walked:0.00} m (speed {keyboard.moveSpeed} m/s)");
                        log($"#INFO SELFTEST {(moving && registered ? "✔" : "✖")} tunneling vignette driven by keyboard movement (state {keyboard.locomotionState}, registered {registered})");
                        break;
                    }

                    // ---------------------------------------------------------- puzzle (Sprint 2)
                    case 2 when t > 1.3:
                    {
                        s_Step = 3;
                        var player = Object.FindFirstObjectByType<PlayerTrapResponse>();
                        if (player == null) { log("#INFO SELFTEST ✖ PlayerTrapResponse not found on the XR Origin"); s_Step = 99; return; }
                        player.transform.SetPositionAndRotation(new Vector3(0f, 0f, 11.2f), Quaternion.identity);
                        log("#INFO SELFTEST step 1: player moved to the Altar of the Covenant (z = 11.2)");
                        break;
                    }

                    case 3 when t > 2.0:
                    {
                        s_Step = 4;
                        var socket0 = Sockets().FirstOrDefault();
                        var seal = Amulets().FirstOrDefault(a => a.symbol == GodSymbol.PharaohSeal);
                        Place(socket0, seal);
                        log($"#INFO SELFTEST step 2: wrong amulet (Pharaoh's seal) placed into socket expecting {socket0?.expected}");
                        break;
                    }

                    case 4 when t > 7.5:
                    {
                        s_Step = 5;
                        var puzzle = Object.FindFirstObjectByType<PuzzleController>();
                        var trap = Object.FindFirstObjectByType<DartTrap>();
                        var resp = Object.FindFirstObjectByType<PlayerTrapResponse>();
                        bool socketsEmpty = Sockets().All(s => s.Current == null);
                        log($"#INFO SELFTEST {(puzzle.MistakeCount == 1 ? "✔" : "✖")} mistake registered (count {puzzle.MistakeCount})");
                        log($"#INFO SELFTEST {(trap.DartsFired > 0 ? "✔" : "✖")} dart trap fired {trap.DartsFired} darts");
                        log($"#INFO SELFTEST {(resp.HitCount > 0 ? "✔" : "✖")} player hit by darts {resp.HitCount}× ; player now at z = {resp.transform.position.z:0.00} (respawn point z = 1.5)");
                        log($"#INFO SELFTEST {(socketsEmpty ? "✔" : "✖")} sockets emptied and amulets returned after the mistake");

                        foreach (var s in Sockets())
                            Place(s, Amulets().FirstOrDefault(a => a.symbol == s.expected));
                        log("#INFO SELFTEST step 3: correct amulets placed (" + string.Join(", ", Sockets().Select(s => s.expected)) + ")");
                        break;
                    }

                    case 5 when t > 17.0:
                    {
                        s_Step = 6;
                        var p = Object.FindFirstObjectByType<PuzzleController>();
                        var door = Object.FindFirstObjectByType<MonolithDoor>();
                        log($"#INFO SELFTEST {(p.IsSolved ? "✔" : "✖")} puzzle solved");
                        log($"#INFO SELFTEST {(door.IsOpen ? "✔" : "✖")} monolith door open (progress {door.Progress:P0}, slab y = {door.slab.localPosition.y:0.00})");

                        // ------------------------------------------------------ Sprint 4: teleportation
                        var teleport = Object.FindFirstObjectByType<TeleportationProvider>();
                        if (teleport == null) { log("#INFO SELFTEST ✖ TeleportationProvider not found"); break; }
                        teleport.QueueTeleportRequest(new TeleportRequest
                        {
                            destinationPosition = k_VaultTeleportTarget,
                            destinationRotation = Quaternion.identity,
                            matchOrientation = MatchOrientation.TargetUpAndForward,
                            requestTime = Time.time,
                        });
                        log($"#INFO SELFTEST step 4: teleport request into the Vault (z = {k_VaultTeleportTarget.z:0.0})");
                        break;
                    }

                    case 6 when t > Duration - 0.5:
                    {
                        s_Step = 7;
                        var origin = Object.FindFirstObjectByType<XROrigin>();
                        var pos = origin != null ? origin.transform.position : Vector3.zero;
                        bool ok = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(k_VaultTeleportTarget.x, k_VaultTeleportTarget.z)) < 0.3f;
                        log($"#INFO SELFTEST {(ok ? "✔" : "✖")} player teleported through the open monolith door into the Vault (z = {pos.z:0.00})");
                        break;
                    }
                }
            }
            catch (Exception e)
            {
                log("#INFO SELFTEST ✖ exception: " + e.Message);
                s_Step = 99;
            }
        }

        static AmuletSocket[] Sockets()
        {
            var p = Object.FindFirstObjectByType<PuzzleController>();
            return p != null && p.sockets != null ? p.sockets : new AmuletSocket[0];
        }

        static Amulet[] Amulets() => Object.FindObjectsByType<Amulet>(FindObjectsSortMode.None);

        static void Place(AmuletSocket socket, Amulet amulet)
        {
            if (socket == null || amulet == null) return;
            var mgr = socket.Socket.interactionManager;
            mgr.SelectEnter((IXRSelectInteractor)socket.Socket, (IXRSelectInteractable)amulet.Grab);
        }
    }
}
