using System;
using System.Linq;
using Legacies.Core;
using Legacies.Doors;
using Legacies.Interface;
using Legacies.Player;
using Legacies.Puzzle;
using Legacies.Traps;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// End-to-end check run automatically during the Play Mode verification:
    ///  M. Sprint 5: the game starts in the menu (walking locked, HUD hidden), the menu is a world-space canvas with a
    ///     Tracked Device Graphic Raycaster facing the player, the XR UI Input Module and the hand rays are set up;
    ///     "Begin the Rite" is pressed → candles gutter out, the stele sinks → player unlocked, objective scroll shown,
    ///     the scroll switches live to Polish, Y / F recalls the task; amulets: 4 gods glow, the Pharaoh's seal doesn't,
    ///  0. Sprint 3-4: eye height of the XR camera; keyboard locomotion (W held for 0.6 s) moves the body
    ///     and drives the tunneling vignette,
    ///  1. player is moved to the altar,
    ///  2. the Pharaoh's seal (wrong amulet) goes into socket 1 → dart trap → hit → vignette + respawn, puzzle reset,
    ///  3. the four correct amulets go into their sockets → puzzle solved → monolith door sinks into the floor,
    ///  4. Sprint 4: the Teleportation Provider moves the player through the open door into the Vault,
    ///  5. Sprint 5: HUD followed the puzzle (mistake → red scroll, solved → 4 glyphs lit); the Rysunek Pośrednika is
    ///     taken with the right hand → game state Completed.
    /// Uses the real XRI interaction manager and locomotion providers, exactly as a player would.
    /// </summary>
    public static class SanctuarySelfTest
    {
        /// <summary>
        /// End of the Sprint 5 menu phase (the candles gutter out and the stele sinks – about 5 s); every later step is
        /// timed from it. Measured at run time, the initial value is only the estimate used before the menu is done.
        /// </summary>
        static double s_M = 6.0;
        public static double Duration => s_M + 21.0;
        static readonly Vector3 k_VaultTeleportTarget = new Vector3(0f, 0f, 18.6f);

        static int s_Step;
        static Language s_Language = Language.English;
        static Vector3 s_KeyboardStart;

        sealed class ConstantInput : IXRInputValueReader<Vector2>
        {
            readonly Vector2 m_Value;
            public ConstantInput(Vector2 value) => m_Value = value;
            public Vector2 ReadValue() => m_Value;
            public bool TryReadValue(out Vector2 value) { value = m_Value; return true; }
        }

        public static void Reset() { s_Step = 0; s_M = 6.0; }

        public static void Tick(double t, Action<string> log)
        {
            try
            {
                switch (s_Step)
                {
                    // ---------------------------------------------------------- Sprint 5: start menu
                    case 0 when t > 0.4:
                    {
                        s_Step = 1;
                        var gsm = GameStateManager.Instance;
                        if (gsm == null) { log("#INFO SELFTEST ✖ GameStateManager not found – run Legacies → Sprint 5 → Build Menu and HUD"); s_Step = 2; break; }
                        if (gsm.State != GameState.MainMenu)
                        {
                            log($"#INFO SELFTEST ✖ game did not start in the menu (state {gsm.State}; initialState {gsm.initialState})");
                            s_Step = 2;
                            break;
                        }

                        var keyboard = Object.FindFirstObjectByType<KeyboardMoveProvider>();
                        bool locked = gsm.MovementLocked && keyboard != null && keyboard.leftHandMoveInput.bypass != null;
                        var teleport = Object.FindFirstObjectByType<TeleportationProvider>(FindObjectsInactive.Include);
                        bool teleportOff = teleport == null || !teleport.enabled;
                        log($"#INFO SELFTEST {(locked && teleportOff ? "✔" : "✖")} start menu open: walking locked (WASD/stick input bypassed), teleport disabled");

                        var hud = Object.FindFirstObjectByType<ObjectiveHud>();
                        bool hudHidden = hud != null && hud.scrollGroup != null && !hud.scrollGroup.gameObject.activeInHierarchy;
                        log($"#INFO SELFTEST {(hudHidden ? "✔" : "✖")} HUD (objective scroll) hidden while the menu is open");

                        var es = EventSystem.current;
                        bool xrModule = es != null && es.GetComponent<XRUIInputModule>() != null && es.GetComponents<BaseInputModule>().Length == 1;
                        log($"#INFO SELFTEST {(xrModule ? "✔" : "✖")} EventSystem uses only the XR UI Input Module");

                        var nearFar = Object.FindObjectsByType<NearFarInteractor>(FindObjectsSortMode.None);
                        int uiRays = nearFar.Count(n => n.enableUIInteraction);
                        bool teleportRayUI = Object.FindObjectsByType<XRRayInteractor>(FindObjectsSortMode.None)
                            .Any(r => r.name.IndexOf("Teleport", StringComparison.OrdinalIgnoreCase) >= 0 && r.enableUIInteraction);
                        log($"#INFO SELFTEST {(uiRays >= 2 && !teleportRayUI ? "✔" : "✖")} UI interaction on {uiRays} hand ray(s) (Near-Far), off on the teleport arc");

                        var menu = Object.FindFirstObjectByType<MainMenuController>();
                        var canvas = menu != null ? menu.GetComponentInChildren<Canvas>() : null;
                        var cam = Camera.main;
                        if (canvas == null || cam == null) { log("#INFO SELFTEST ✖ menu canvas / camera not found"); s_Step = 2; break; }
                        var toCanvas = canvas.transform.position - cam.transform.position;
                        bool worldSpace = canvas.renderMode == RenderMode.WorldSpace && canvas.worldCamera != null;
                        bool raycaster = canvas.GetComponent<TrackedDeviceGraphicRaycaster>() != null;
                        bool facing = Vector3.Dot(canvas.transform.forward, toCanvas.normalized) > 0.9f;
                        log($"#INFO SELFTEST {(worldSpace && raycaster && facing ? "✔" : "✖")} menu = world-space canvas with Tracked Device Graphic Raycaster, " +
                            $"facing the player at {toCanvas.magnitude:0.00} m (size {((RectTransform)canvas.transform).sizeDelta.x * canvas.transform.lossyScale.x:0.00} × " +
                            $"{((RectTransform)canvas.transform).sizeDelta.y * canvas.transform.lossyScale.y:0.00} m)");

                        s_Language = Localization.Current;
                        Localization.Current = Language.English;
                        var settingsLabel = menu.optionsButton.GetComponentInChildren<TMPro.TMP_Text>(true);
                        log($"#INFO SELFTEST {(settingsLabel != null && settingsLabel.text == "SETTINGS" ? "✔" : "✖")} menu buttons: \"{menu.beginButton.GetComponentInChildren<TMPro.TMP_Text>(true)?.text}\", \"{settingsLabel?.text}\"" +
                            $" (font {settingsLabel?.font?.name})");

                        menu.beginButton.onClick.Invoke();
                        log("#INFO SELFTEST step M: 'BEGIN THE RITE' pressed – the candles gutter out, the stele sinks into the floor");
                        break;
                    }

                    case 1 when t > 1.5 && (GameStateManager.Instance == null || GameStateManager.Instance.State != GameState.MainMenu || t > 12.0):
                    {
                        s_Step = 2;
                        s_M = t + 0.3;
                        log($"#INFO SELFTEST menu phase took {t - 0.4:0.0} s (text fade, candles guttering, stele sinking)");
                        var gsm = GameStateManager.Instance;
                        var menu = Object.FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
                        var keyboard = Object.FindFirstObjectByType<KeyboardMoveProvider>();
                        var hud = Object.FindFirstObjectByType<ObjectiveHud>();
                        bool playing = gsm != null && gsm.State == GameState.Playing && !gsm.MovementLocked;
                        bool steleGone = menu != null && !menu.gameObject.activeInHierarchy;
                        bool unlocked = keyboard != null && keyboard.leftHandMoveInput.bypass == null;
                        log($"#INFO SELFTEST {(playing && steleGone && unlocked ? "✔" : "✖")} rite begun: state {gsm?.State}, stele sunk and removed, walking unlocked");
                        bool scroll = hud != null && hud.ScrollVisible && hud.CurrentObjectiveKey == ObjectiveHud.ObjStart &&
                                      hud.scrollText != null && hud.scrollText.text == Localization.Get(ObjectiveHud.ObjStart, Language.English);
                        log($"#INFO SELFTEST {(scroll ? "✔" : "✖")} objective scroll shows the first objective: \"{hud?.scrollText?.text}\"");

                        // Polish: the visible scroll switches live
                        Localization.Current = Language.Polish;
                        string pl = hud != null && hud.scrollText != null ? hud.scrollText.text : "";
                        bool polish = pl == Localization.Get(ObjectiveHud.ObjStart, Language.Polish) && pl.Contains("amulety");
                        log($"#INFO SELFTEST {(polish ? "✔" : "✖")} language → Polski: \"{pl}\"");
                        Localization.Current = Language.English;

                        // Recall (Y / F): the task can be shown again at any time
                        if (hud != null) hud.Recall();
                        bool recall = hud != null && hud.CurrentHeaderKey == "hud.header.current" && hud.ScrollVisible;
                        log($"#INFO SELFTEST {(recall ? "✔" : "✖")} recall (Y / F) shows the current task: \"{hud?.scrollHeader?.text}\"");
                        break;
                    }

                    // ---------------------------------------------------------- Sprint 3-4: camera + keyboard locomotion
                    case 2 when t > 0.4 + s_M:
                    {
                        s_Step = 3;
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

                        var glows = Object.FindObjectsByType<AmuletGlow>(FindObjectsSortMode.None);
                        int godGlow = glows.Count(g => g.idleGlow && g.GetComponent<Amulet>().symbol != GodSymbol.PharaohSeal);
                        int sealGlow = glows.Count(g => g.idleGlow && g.GetComponent<Amulet>().symbol == GodSymbol.PharaohSeal);
                        int glyphs = Object.FindObjectsByType<Amulet>(FindObjectsSortMode.None).Count(a => a.transform.Find("Glyph") != null);
                        log($"#INFO SELFTEST {(glows.Length == 5 && godGlow == 4 && sealGlow == 0 && glyphs == 5 ? "✔" : "✖")} amulets: {godGlow} gods glow, Pharaoh's seal {(sealGlow == 0 ? "does not" : "DOES")}, {glyphs} hieroglyphs inlaid");

                        var keyboard = Object.FindFirstObjectByType<KeyboardMoveProvider>();
                        if (keyboard == null) { log("#INFO SELFTEST ✖ KeyboardMoveProvider not found"); break; }
                        s_KeyboardStart = origin.transform.position;
                        keyboard.leftHandMoveInput.bypass = new ConstantInput(Vector2.up);
                        log("#INFO SELFTEST step 0: keyboard 'W' held for 0.6 s (KeyboardMoveProvider)");
                        break;
                    }

                    case 3 when t > 1.0 + s_M:
                    {
                        s_Step = 4;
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
                    case 4 when t > 1.3 + s_M:
                    {
                        s_Step = 5;
                        var player = Object.FindFirstObjectByType<PlayerTrapResponse>();
                        if (player == null) { log("#INFO SELFTEST ✖ PlayerTrapResponse not found on the XR Origin"); s_Step = 99; return; }
                        player.transform.SetPositionAndRotation(new Vector3(0f, 0f, 11.2f), Quaternion.identity);
                        log("#INFO SELFTEST step 1: player moved to the Altar of the Covenant (z = 11.2)");
                        break;
                    }

                    case 5 when t > 2.0 + s_M:
                    {
                        s_Step = 6;
                        var socket0 = Sockets().FirstOrDefault();
                        var seal = Amulets().FirstOrDefault(a => a.symbol == GodSymbol.PharaohSeal);
                        Place(socket0, seal);
                        log($"#INFO SELFTEST step 2: wrong amulet (Pharaoh's seal) placed into socket expecting {socket0?.expected}");
                        break;
                    }

                    case 6 when t > 7.5 + s_M:
                    {
                        s_Step = 7;
                        var puzzle = Object.FindFirstObjectByType<PuzzleController>();
                        var trap = Object.FindFirstObjectByType<DartTrap>();
                        var resp = Object.FindFirstObjectByType<PlayerTrapResponse>();
                        bool socketsEmpty = Sockets().All(s => s.Current == null);
                        log($"#INFO SELFTEST {(puzzle.MistakeCount == 1 ? "✔" : "✖")} mistake registered (count {puzzle.MistakeCount})");
                        log($"#INFO SELFTEST {(trap.DartsFired > 0 ? "✔" : "✖")} dart trap fired {trap.DartsFired} darts");
                        log($"#INFO SELFTEST {(resp.HitCount > 0 ? "✔" : "✖")} player hit by darts {resp.HitCount}× ; player now at z = {resp.transform.position.z:0.00} (respawn point z = 1.5)");
                        log($"#INFO SELFTEST {(socketsEmpty ? "✔" : "✖")} sockets emptied and amulets returned after the mistake");
                        var hudM = Object.FindFirstObjectByType<ObjectiveHud>();
                        bool hudMistake = hudM != null && hudM.CurrentObjectiveKey == ObjectiveHud.ObjMistake && hudM.LitGlyphs == 0;
                        log($"#INFO SELFTEST {(hudMistake ? "✔" : "✖")} HUD reacted to the mistake: \"{hudM?.CurrentObjective}\", glyphs lit {hudM?.LitGlyphs}");

                        foreach (var s in Sockets())
                            Place(s, Amulets().FirstOrDefault(a => a.symbol == s.expected));
                        log("#INFO SELFTEST step 3: correct amulets placed (" + string.Join(", ", Sockets().Select(s => s.expected)) + ")");
                        break;
                    }

                    case 7 when t > 17.0 + s_M:
                    {
                        s_Step = 8;
                        var p = Object.FindFirstObjectByType<PuzzleController>();
                        var door = Object.FindFirstObjectByType<MonolithDoor>();
                        log($"#INFO SELFTEST {(p.IsSolved ? "✔" : "✖")} puzzle solved");
                        log($"#INFO SELFTEST {(door.IsOpen ? "✔" : "✖")} monolith door open (progress {door.Progress:P0}, slab y = {door.slab.localPosition.y:0.00})");
                        var hudS = Object.FindFirstObjectByType<ObjectiveHud>();
                        bool hudSolved = hudS != null && hudS.LitGlyphs == 4 && hudS.CurrentObjectiveKey == ObjectiveHud.ObjSolved &&
                                         GameStateManager.Instance != null && GameStateManager.Instance.State == GameState.PuzzleSolved;
                        log($"#INFO SELFTEST {(hudSolved ? "✔" : "✖")} HUD: 4 Covenant glyphs lit, objective \"{hudS?.CurrentObjective}\"; game state {GameStateManager.Instance?.State}");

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

                    case 8 when t > 18.2 + s_M:
                    {
                        s_Step = 9;
                        var origin = Object.FindFirstObjectByType<XROrigin>();
                        var pos = origin != null ? origin.transform.position : Vector3.zero;
                        bool ok = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(k_VaultTeleportTarget.x, k_VaultTeleportTarget.z)) < 0.3f;
                        log($"#INFO SELFTEST {(ok ? "✔" : "✖")} player teleported through the open monolith door into the Vault (z = {pos.z:0.00})");

                        // ------------------------------------------------------ Sprint 5: end of the sanctuary
                        var hand = Object.FindObjectsByType<NearFarInteractor>(FindObjectsSortMode.None)
                            .FirstOrDefault(n => n.handedness == InteractorHandedness.Right) ?? Object.FindFirstObjectByType<NearFarInteractor>();
                        var artifact = Object.FindObjectsByType<XRGrabInteractable>(FindObjectsSortMode.None)
                            .FirstOrDefault(g => g.name == "Artifact_RysunekPosrednika");
                        if (hand == null || artifact == null) { log("#INFO SELFTEST ✖ right hand interactor or grabbable Rysunek Pośrednika not found"); break; }
                        hand.interactionManager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)artifact);
                        log("#INFO SELFTEST step 5: the Rysunek Pośrednika is taken with the right hand");
                        break;
                    }

                    case 9 when t > Duration - 0.5:
                    {
                        s_Step = 10;
                        var gsm = GameStateManager.Instance;
                        var hud = Object.FindFirstObjectByType<ObjectiveHud>();
                        bool done = gsm != null && gsm.State == GameState.Completed && hud != null && hud.CurrentObjectiveKey == ObjectiveHud.ObjDone;
                        log($"#INFO SELFTEST {(done ? "✔" : "✖")} game completed: state {gsm?.State}, HUD \"{hud?.CurrentObjective}\"");
                        var artifact = Object.FindObjectsByType<XRGrabInteractable>(FindObjectsSortMode.None).FirstOrDefault(g => g.name == "Artifact_RysunekPosrednika");
                        if (artifact != null && artifact.isSelected)
                            artifact.interactionManager.SelectExit(artifact.firstInteractorSelecting, (IXRSelectInteractable)artifact);
                        Localization.Current = s_Language; // the player's own choice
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
