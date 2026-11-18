using System;
using System.Linq;
using Legacies.Core;
using Legacies.Doors;
using Legacies.Interface;
using Legacies.Lore;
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
    ///     the notification switches live to Polish; the task scroll waits rolled up behind the right shoulder, a hand
    ///     takes it from the holster, F presents it unrolled and puts it back; amulets: 4 gods glow, the seal doesn't,
    ///  0. Sprint 3-4: eye height of the XR camera; keyboard locomotion (W held for 0.6 s) moves the body
    ///     and drives the tunneling vignette,
    ///  1. player is moved to the altar,
    ///  2. the Pharaoh's seal (wrong amulet) goes into socket 1 → dart trap → hit → vignette + respawn, puzzle reset,
    ///  3. the four correct amulets go into their sockets → puzzle solved → monolith door sinks into the floor,
    ///  4. Sprint 4: the Teleportation Provider moves the player through the open door into the Vault,
    ///  5. Sprint 5: HUD followed the puzzle (mistake → red scroll, solved → 4 glyphs lit); the Rysunek Pośrednika is
    ///     taken with the right hand → game state Completed.
    ///  6. Sprint 6: a god in a foreign socket → warning (grace period), taken back in time → no darts; the Pharaoh's seal →
    ///     ordinary sand and the darts at once; red sand / stirring dart slits / red seal; correct gods → blue sparks ×4,
    ///     golden seal, sandfall, every fire wavers in the breath of the vault, the Rysunek awakens (Animator); sockets refuse
    ///     a lore scroll; taking the Rysunek stops its levitation and starts the ending (fade → title).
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
        static double s_Ready;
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
                        s_Step = 11;
                        s_Ready = t;
                        log($"#INFO SELFTEST menu phase took {t - 0.4:0.0} s (text fade, candles guttering, stele sinking)");
                        var gsm = GameStateManager.Instance;
                        var menu = Object.FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
                        var keyboard = Object.FindFirstObjectByType<KeyboardMoveProvider>();
                        bool playing = gsm != null && gsm.State == GameState.Playing && !gsm.MovementLocked;
                        bool steleGone = menu != null && !menu.gameObject.activeInHierarchy;
                        bool unlocked = keyboard != null && keyboard.leftHandMoveInput.bypass == null;
                        log($"#INFO SELFTEST {(playing && steleGone && unlocked ? "✔" : "✖")} rite begun: state {gsm?.State}, stele sunk and removed, walking unlocked");
                        break;
                    }

                    // ---------------------------------------------------------- Sprint 5: notification + task scroll
                    case 11 when t > s_Ready + 0.8:
                    {
                        s_Step = 12;
                        var hud = Object.FindFirstObjectByType<ObjectiveHud>();
                        bool toast = hud != null && hud.ScrollVisible && hud.CurrentObjectiveKey == ObjectiveHud.ObjStart &&
                                     hud.scrollText != null && hud.scrollText.text == Localization.Get(ObjectiveHud.ObjStart, Language.English);
                        log($"#INFO SELFTEST {(toast ? "✔" : "✖")} notification shows the first objective: \"{hud?.scrollText?.text}\" (hold {hud?.holdTime:0} s)");

                        // Polish: the visible notification and the scroll sheet switch live
                        Localization.Current = Language.Polish;
                        string pl = hud != null && hud.scrollText != null ? hud.scrollText.text : "";
                        bool polish = pl == Localization.Get(ObjectiveHud.ObjStart, Language.Polish) && pl.Contains("amulety") &&
                                      hud.sheetText != null && hud.sheetText.text == pl;
                        log($"#INFO SELFTEST {(polish ? "✔" : "✖")} language → Polski (notification + scroll sheet): \"{pl}\"");
                        Localization.Current = Language.English;

                        var scroll = hud != null ? hud.taskScroll : null;
                        if (scroll == null) { log("#INFO SELFTEST ✖ task scroll not found"); s_Step = 14; break; }
                        var cam = Camera.main;
                        var local = cam != null ? Quaternion.Inverse(Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f)) * (scroll.holster.transform.position - cam.transform.position) : Vector3.zero;
                        log($"#INFO SELFTEST {(scroll.InHolster && scroll.Openness < 0.05f && local.x > 0.05f && local.z < -0.05f ? "✔" : "✖")} task scroll rolled up behind the right shoulder " +
                            $"(in holster {scroll.InHolster}, offset from the head x {local.x:0.00} / y {local.y:0.00} / z {local.z:0.00} m)");
                        var reach = scroll.grabCollider != null ? scroll.grabCollider.size : Vector3.zero;
                        log($"#INFO SELFTEST {(reach.x >= 0.39f && reach.y >= 0.44f && scroll.hoverHapticAmplitude > 0f ? "✔" : "✖")} holster reach {reach.x * 100f:0} × {reach.y * 100f:0} × {reach.z * 100f:0} cm, " +
                            $"continuous vibration while pointed at ({scroll.hoverHapticAmplitude:0.00} every {scroll.hoverHapticInterval:0.00} s)");

                        // A hand takes it: the holster lets go, the scroll belongs to the hand
                        var grab = scroll.GetComponent<XRGrabInteractable>();
                        var left = Object.FindObjectsByType<NearFarInteractor>(FindObjectsSortMode.None).FirstOrDefault(n => n.handedness == InteractorHandedness.Left);
                        bool layerOk = left != null && (left.interactionLayers & grab.interactionLayers) != 0 && (scroll.holster.interactionLayers & grab.interactionLayers) != 0;
                        bool altarRefuses = Object.FindObjectsByType<AmuletSocket>(FindObjectsSortMode.None).All(a => (a.Socket.interactionLayers & grab.interactionLayers) == 0);
                        if (left != null)
                        {
                            grab.interactionManager.SelectEnter((IXRSelectInteractor)left, (IXRSelectInteractable)grab);
                            bool taken = scroll.IsHeld && !scroll.InHolster;
                            grab.interactionManager.SelectExit((IXRSelectInteractor)left, (IXRSelectInteractable)grab);
                            log($"#INFO SELFTEST {(taken && layerOk && altarRefuses ? "✔" : "✖")} left hand takes the scroll from the holster (taken {taken}; " +
                                $"layer '{InteractionLayerMask.LayerToName(30)}' shared by hands + holster {layerOk}, altar sockets can't take it {altarRefuses})");
                        }

                        // Y / F: present the unrolled scroll in front of the eyes
                        hud.Recall();
                        log("#INFO SELFTEST step S: 'F' – the task scroll is presented");
                        break;
                    }

                    case 12 when t > s_Ready + 2.0:
                    {
                        s_Step = 13;
                        var hud = Object.FindFirstObjectByType<ObjectiveHud>();
                        var scroll = hud.taskScroll;
                        var cam = Camera.main;
                        float dist = cam != null ? Vector3.Distance(cam.transform.position, scroll.sheetCanvas.position) : -1f;
                        bool open = scroll.IsPresenting && scroll.Openness > 0.95f && hud.sheetText.text == Localization.Get(ObjectiveHud.ObjStart, Language.English) &&
                                    hud.sheetProgress != null && hud.sheetProgress.text.Contains("0 / 4");
                        log($"#INFO SELFTEST {(open ? "✔" : "✖")} scroll unrolled in front of the player ({scroll.Openness:P0}, {dist:0.00} m): \"{hud.sheetText.text}\" · \"{hud.sheetProgress?.text}\"");
                        var glyph = hud.glyphSlots.FirstOrDefault() as TMPro.TMP_Text;
                        bool glyphOk = glyph != null && glyph.font != null && glyph.font.HasCharacter(glyph.text[0]);
                        log($"#INFO SELFTEST {(glyphOk ? "✔" : "✖")} Covenant hieroglyphs render on the sheet (font {glyph?.font?.name})");
                        hud.Recall(); // F again: roll up and back over the shoulder
                        break;
                    }

                    case 13 when t > s_Ready + 3.4:
                    {
                        s_Step = 2;
                        s_M = t + 0.2;
                        var scroll = Object.FindFirstObjectByType<ObjectiveHud>()?.taskScroll;
                        log($"#INFO SELFTEST {(scroll != null && scroll.InHolster && scroll.Openness < 0.05f ? "✔" : "✖")} 'F' again – scroll rolled up and back behind the shoulder");
                        break;
                    }

                    case 14:
                    {
                        s_Step = 2;
                        s_M = t + 0.2;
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
                        var glyphTexts = Object.FindObjectsByType<Amulet>(FindObjectsSortMode.None).Select(a => a.transform.Find("Glyph")?.GetComponent<TMPro.TMP_Text>()).Where(x => x != null).ToArray();
                        int rendered = glyphTexts.Count(x => x.font != null && x.text.Length > 0 && x.font.HasCharacter(x.text[0]));
                        log($"#INFO SELFTEST {(glows.Length == 5 && godGlow == 4 && sealGlow == 0 && glyphs == 5 && rendered == 5 ? "✔" : "✖")} amulets: {godGlow} gods glow, Pharaoh's seal {(sealGlow == 0 ? "does not" : "DOES")}, {glyphs} hieroglyphs inlaid ({rendered} found in the font)");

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
                        CheckRayReach(log);
                        CheckGlowMaterials(log);
                        SanctuaryFeedback.SelfTestWarningStart(log);
                        var pull = Object.FindFirstObjectByType<KeyboardGrabDistance>();
                        log($"#INFO SELFTEST {(pull != null && pull.Installed ? "✔" : "✖")} keyboard push / pull of a far-held object (= / −) installed on both hands");
                        break;
                    }

                    case 5 when t > 2.0 + s_M:
                    {
                        s_Step = 6;
                        SanctuaryFeedback.SelfTestWarningClear(log);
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
                        SanctuaryFeedback.SelfTestAfterMistake(log);

                        // Last socket first: its own glyph must light up, not the leftmost one (bug 09.11)
                        var order = Sockets().Reverse().ToArray();
                        if (order.Length > 0)
                        {
                            Place(order[0], Amulets().FirstOrDefault(a => a.symbol == order[0].expected));
                            var hudG = Object.FindFirstObjectByType<ObjectiveHud>();
                            bool own = hudG != null && hudG.LitGlyphs == 1 && hudG.IsGlyphLit(order[0].expected);
                            log($"#INFO SELFTEST {(own ? "✔" : "✖")} first amulet laid = {order[0].expected}: HUD lights the {order[0].expected} glyph only (lit {hudG?.LitGlyphs})");
                        }
                        foreach (var s in order.Skip(1))
                            Place(s, Amulets().FirstOrDefault(a => a.symbol == s.expected));
                        log("#INFO SELFTEST step 3: correct amulets placed, right to left (" + string.Join(", ", order.Select(s => s.expected)) + ")");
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
                        SanctuaryFeedback.SelfTestAfterSolve(log);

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
                        var hl = artifact.GetComponent<HoverHighlight>();
                        var amat = artifact.GetComponent<Renderer>()?.sharedMaterial;
                        bool hlOk = hl != null && hl.renderers != null && hl.renderers.Length > 0 && amat != null && amat.IsKeywordEnabled("_EMISSION");
                        log($"#INFO SELFTEST {(hlOk ? "✔" : "✖")} Rysunek Pośrednika has a hover highlight on its emissive lines");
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
                        SanctuaryFeedback.SelfTestAfterTaken(log);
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

        /// <summary>
        /// Can a hand ray actually reach every grabbable? A physics ray from 1 m in front of and 0.6 m above each
        /// amulet / scroll / the Rysunek must hit that object first (nothing in the way, a collider on it).
        /// </summary>
        static void CheckRayReach(Action<string> log)
        {
            Physics.SyncTransforms();
            var targets = Object.FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Exclude)
                .Where(g => g.GetComponent<Amulet>() != null || g.GetComponent<LoreScroll>() != null || g.name == "Artifact_RysunekPosrednika")
                .ToArray();
            var blocked = new System.Collections.Generic.List<string>();
            foreach (var g in targets)
            {
                var cols = g.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger).ToArray();
                if (cols.Length == 0) { blocked.Add(g.name + " (no collider)"); continue; }
                var b = cols[0].bounds;
                foreach (var c in cols.Skip(1)) b.Encapsulate(c.bounds);
                var target = b.center;
                var side = new Vector3(-target.x, 0f, 0f);
                var dir = side.sqrMagnitude > 0.25f ? side.normalized : Vector3.back;  // towards the hall axis / the entrance
                var from = target + dir * 1.0f + Vector3.up * 0.6f;
                bool hit = Physics.Raycast(from, (target - from).normalized, out var info, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                var who = hit ? info.collider.GetComponentInParent<XRGrabInteractable>() : null;
                if (who != g) blocked.Add($"{g.name} (hit {(hit ? info.collider.name : "nothing")})");
            }
            log($"#INFO SELFTEST {(blocked.Count == 0 ? "✔" : "✖")} hand ray reaches {targets.Length - blocked.Count}/{targets.Length} grabbables" +
                (blocked.Count > 0 ? ": blocked " + string.Join("; ", blocked) : ""));
        }

        /// <summary>MaterialPropertyBlock glows need the _EMISSION keyword on the material (URP strips it from black emission).</summary>
        static void CheckGlowMaterials(Action<string> log)
        {
            var rs = Amulets().Select(a => a.GetComponent<Renderer>())
                .Concat(Object.FindObjectsByType<LoreScroll>(FindObjectsInactive.Exclude).SelectMany(l => l.hoverRenderers ?? new Renderer[0]))
                .Where(r => r != null && r.sharedMaterial != null).Select(r => r.sharedMaterial).Distinct().ToArray();
            var off = rs.Where(m => !m.IsKeywordEnabled("_EMISSION")).Select(m => m.name).ToArray();
            log($"#INFO SELFTEST {(off.Length == 0 ? "✔" : "✖")} glow materials keep _EMISSION ({rs.Length - off.Length}/{rs.Length})" +
                (off.Length > 0 ? ": missing on " + string.Join(", ", off) : ""));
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
