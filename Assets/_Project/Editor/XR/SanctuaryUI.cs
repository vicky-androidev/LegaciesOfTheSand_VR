using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Legacies.Core;
using Legacies.Interface;
using Legacies.Puzzle;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Transformers;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Sprint 5 – user interface, entirely in world space and operated with the controller ray (TOR 5):
    ///
    ///  • Start menu: the basalt "Stele of the Covenant" in the start corridor, 1.35 m in front of the player's eyes,
    ///    with glowing blue engraved lines like the Rysunek Pośrednika and two black ritual candles. World-space canvas
    ///    (1 × 1.3 m) + Tracked Device Graphic Raycaster. "Begin the Rite" → candles gutter out, the stele sinks.
    ///    Settings: snap turn step, comfort vignette, language (English / Polish).
    ///  • HUD: the task scroll behind the right shoulder (ShoulderHolster + XRSocketInteractor, interaction layer
    ///    "TaskScroll") – taken with the hand it unrolls and shows the objective and the four Covenant hieroglyphs
    ///    (puzzle progress); Y / F presents it. Plus a short notification papyrus when the objective changes.
    ///  • Fonts (OFL): Cinzel SemiBold (titles), Cormorant Garamond Medium / Medium Italic (text), Noto Sans Egyptian
    ///    Hieroglyphs (10 signs remapped to the Private Use Area U+E000…, TMP does not find code points above U+FFFF)
    ///    → dynamic TMP font assets in Art/Fonts.
    ///  • Amulets: idle blue glow for the four gods (not for the Pharaoh's seal), hover/held highlight, the god's
    ///    hieroglyph inlaid on top.
    ///  • Input: EventSystem with the XR UI Input Module; UI interaction on the Near-Far interactors, off on the
    ///    teleport ray. GameStateManager locks walking/teleport while the menu is open.
    ///  • Story: PuzzleController / artifact (XRGrabInteractable) → HUD and game state (persistent events).
    ///
    /// Idempotent: removes what it built before and builds again. Called by SanctuaryGrayboxBuilder after every rebuild.
    /// </summary>
    public static class SanctuaryUI
    {
        const string k_UIFolder = "Assets/_Project/Art/UI";
        const string k_TexFolder = k_UIFolder + "/Textures";
        const string k_MatFolder = k_UIFolder + "/Materials";
        const string k_FontFolder = "Assets/_Project/Art/Fonts";

        const string k_RootName = "Interface";
        const string k_OldWristName = "WristPapyrus"; // removed in Sprint 5 v2 (covered the view)

        // Stele in the start corridor (player starts at z -8.8 looking +Z, eyes at 1.7 m)
        static readonly Vector3 k_StelePos = new Vector3(0f, 0f, -7.3f);
        const float SteleW = 1.3f, SteleH = 2.25f, SteleD = 0.32f;

        // Palette
        static readonly Color Gold = new Color(0.83f, 0.69f, 0.38f, 1f);
        static readonly Color Sand = new Color(0.89f, 0.81f, 0.62f, 1f);
        static readonly Color Glow = new Color(0.30f, 0.55f, 1.00f, 1f);
        static readonly Color Ink = new Color(0.17f, 0.10f, 0.04f, 1f);
        static readonly Color InkFaded = new Color(0.36f, 0.20f, 0.06f, 1f);

        // Hieroglyphs (Gardiner) in LegaciesHieroglyphs-PUA.ttf: E000 E15 jackal (Anubis), E001 E23 lion (Sekhmet),
        // E002 E20 Set animal, E003 I3 crocodile (Sobek), E004 N5 sun (Ra – the Pharaoh), E005 Eye of Horus, E006 ankh,
        // E007 scarab, E008 djed, E009 was-sceptre
        static readonly Dictionary<GodSymbol, int> k_GodGlyph = new Dictionary<GodSymbol, int>
        {
            { GodSymbol.Anubis, 0xE000 }, { GodSymbol.Sekhmet, 0xE001 }, { GodSymbol.Set, 0xE002 },
            { GodSymbol.Sobek, 0xE003 }, { GodSymbol.PharaohSeal, 0xE004 },
        };
        static readonly GodSymbol[] k_CovenantOrder = { GodSymbol.Anubis, GodSymbol.Sekhmet, GodSymbol.Set, GodSymbol.Sobek };
        static readonly string[] k_GodKeys = { "god.anubis", "god.sekhmet", "god.set", "god.sobek" };
        // Eye of Horus · ankh · scarab · ankh · Eye of Horus
        static readonly string k_Ornament = string.Join("  ", new[] { 0xE005, 0xE006, 0xE007, 0xE006, 0xE005 }.Select(char.ConvertFromUtf32));
        static readonly uint[] k_GlyphFontChars = { 0xE000, 0xE001, 0xE002, 0xE003, 0xE004, 0xE005, 0xE006, 0xE007, 0xE008, 0xE009, 0x20 };

        const string k_ScrollLayer = "TaskScroll";
        const int k_ScrollLayerIndex = 30;

        /// <summary>Left over from earlier Sprint 5 iterations – deleted on the next build.</summary>
        static readonly string[] k_Obsolete =
        {
            "Assets/_Project/Scripts/Runtime/Interface/WristHudVisibility.cs",
            "Assets/_Project/Art/UI/Textures/T_UI_Papyrus.png",
            "Assets/_Project/Art/Fonts/Egyptian Hieroglyphs SDF.asset",
            "Assets/_Project/Art/Fonts/NotoSansEgyptianHieroglyphs-Subset.ttf",
            "Assets/_Project/Art/UI/Materials/MT_EgyptianHieroglyphsSDF_Halo.mat",
        };

        const string k_LatinChars =
            " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
            "ĄĆĘŁŃÓŚŹŻąćęłńóśźż°·–—‘’“”„…";

        static Sprite s_Slab, s_ButtonSlab, s_ButtonFrame, s_PapyrusWide, s_Sheet, s_Seal, s_Ankh, s_Line;
        static TMP_FontAsset s_TitleFont, s_BodyFont, s_ItalicFont, s_GlyphFont;
        static readonly Dictionary<string, Material> s_Materials = new Dictionary<string, Material>();

        // ------------------------------------------------------------------ menu

        [MenuItem("Legacies/Sprint 5/Build Menu and HUD (world-space UI)", priority = 300)]
        static void BuildMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            Apply();
            SanctuaryLighting.SaveActiveScene();
            FrameStele();
        }

        [MenuItem("Legacies/Sprint 5/Start Game In Menu (default)", priority = 311)]
        static void StartInMenu() => SetInitialState(GameState.MainMenu);

        [MenuItem("Legacies/Sprint 5/Skip Start Menu (quick tests)", priority = 312)]
        static void SkipMenu() => SetInitialState(GameState.Playing);

        [MenuItem("Legacies/Sprint 5/Language: English", priority = 330)]
        static void LanguageEnglish() { Localization.Current = Language.English; SetupState.Log("Sprint 5: language → English (PlayerPrefs)."); }

        [MenuItem("Legacies/Sprint 5/Language: Polski", priority = 331)]
        static void LanguagePolish() { Localization.Current = Language.Polish; SetupState.Log("Sprint 5: language → Polish (PlayerPrefs)."); }

        static void SetInitialState(GameState state)
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            var gsm = Object.FindFirstObjectByType<GameStateManager>(FindObjectsInactive.Include);
            if (gsm == null) { EditorUtility.DisplayDialog("Legacies", "Build the menu first (Legacies → Sprint 5 → Build Menu and HUD).", "OK"); return; }
            gsm.initialState = state;
            EditorUtility.SetDirty(gsm);
            SanctuaryLighting.SaveActiveScene();
            SetupState.Log($"Sprint 5: game starts in state {state}.");
        }

        static void FrameStele()
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv != null) sv.LookAt(k_StelePos + new Vector3(0f, 1.5f, -0.4f), Quaternion.Euler(8f, 0f, 0f), 2.6f);
        }

        // ------------------------------------------------------------------ apply

        public static void Apply()
        {
            var origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (origin == null) throw new Exception("XR Origin (XR Rig) not found – build SanctuaryScene first.");
            var cam = origin.Camera != null ? origin.Camera : origin.GetComponentInChildren<Camera>(true);
            var puzzle = Object.FindFirstObjectByType<PuzzleController>(FindObjectsInactive.Include);

            PrepareAssets();
            RemovePrevious(origin, puzzle);

            var root = new GameObject(k_RootName).transform;
            var eventSystem = EnsureEventSystem(root);
            int uiInteractors = ConfigureInteractors(origin);

            var gsm = new GameObject("GameState").AddComponent<GameStateManager>();
            gsm.transform.SetParent(root, false);

            var menu = BuildStele(root, cam, origin);
            var hudRoot = new GameObject("HUD").transform;
            hudRoot.SetParent(root, false);
            var hud = hudRoot.gameObject.AddComponent<ObjectiveHud>();
            var scroll = BuildObjectiveScroll(hudRoot, cam, hud);
            int scrollMask = EnsureInteractionLayer(k_ScrollLayerIndex, k_ScrollLayer);
            var task = BuildTaskScroll(hudRoot, origin, cam, hud, scrollMask);
            foreach (var nf in origin.GetComponentsInChildren<NearFarInteractor>(true))
            {
                nf.interactionLayers = nf.interactionLayers.value | scrollMask; // hands can take the scroll
                Record(nf);
            }

            // Game state: lock walking + teleport while the menu is open, hide the HUD
            gsm.initialState = GameState.MainMenu;
            gsm.movesLockedInMenu = origin.GetComponentsInChildren<ContinuousMoveProvider>(true);
            gsm.disabledInMenu = origin.GetComponentsInChildren<TeleportationProvider>(true).Cast<Behaviour>().ToArray();
            gsm.hiddenInMenu = new[] { scroll, task.gameObject, task.holster.gameObject };

            // Events
            UnityEventTools.AddPersistentListener(gsm.onGameStarted, new UnityAction(hud.OnGameStarted));
            int wired = 1;
            if (puzzle != null)
            {
                UnityEventTools.AddPersistentListener(puzzle.onProgress, new UnityAction<int>(hud.OnPuzzleProgress));
                UnityEventTools.AddPersistentListener(puzzle.onMistake, new UnityAction(hud.OnPuzzleMistake));
                UnityEventTools.AddPersistentListener(puzzle.onReset, new UnityAction(hud.OnPuzzleReset));
                UnityEventTools.AddPersistentListener(puzzle.onSolved, new UnityAction(hud.OnPuzzleSolved));
                UnityEventTools.AddPersistentListener(puzzle.onSolved, new UnityAction(gsm.MarkPuzzleSolved));
                EditorUtility.SetDirty(puzzle);
                wired += 5;
            }
            else SetupState.Log("Sprint 5: PuzzleController not found – HUD not connected to the puzzle.", true);

            var artifact = SetupArtifact();
            if (artifact != null)
            {
                UnityEventTools.AddVoidPersistentListener(artifact.firstSelectEntered, hud.OnArtifactTaken);
                UnityEventTools.AddVoidPersistentListener(artifact.firstSelectEntered, gsm.CompleteGame);
                EditorUtility.SetDirty(artifact);
                wired += 2;
            }

            int amulets = SetupAmulets();

            SetLayerRecursively(menu.GetComponentInChildren<Canvas>(true).gameObject, LayerMask.NameToLayer("UI"));
            SetLayerRecursively(scroll, LayerMask.NameToLayer("UI"));
            SetLayerRecursively(task.sheetCanvas.gameObject, LayerMask.NameToLayer("UI"));

            EditorUtility.SetDirty(gsm);
            EditorUtility.SetDirty(hud);
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            AssetDatabase.SaveAssets();

            SetupState.Log($"Sprint 5 UI: start menu on the Stele of the Covenant (z {k_StelePos.z}), world-space canvas + Tracked Device Graphic Raycaster; " +
                           $"EventSystem '{eventSystem.name}' with XR UI Input Module; UI ray on {uiInteractors} interactor(s); task scroll behind the right shoulder " +
                           $"(layer '{k_ScrollLayer}' = {scrollMask}) + 3 s notification; " +
                           $"{wired} event links; artifact grabbable: {artifact != null}; {amulets} amulets with glow + hieroglyph; " +
                           $"fonts: {s_TitleFont.name} / {s_BodyFont.name} / {s_ItalicFont.name} / {(s_GlyphFont != null ? s_GlyphFont.name : "no hieroglyph font")}; " +
                           $"languages: English, Polski (current: {Localization.Current}).");
        }

        // ------------------------------------------------------------------ cleanup (idempotency)

        static void RemovePrevious(XROrigin origin, PuzzleController puzzle)
        {
            foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                if (go.name == k_RootName) Object.DestroyImmediate(go);
            foreach (var t in origin.GetComponentsInChildren<Transform>(true).Where(t => t != null && (t.name == k_OldWristName || t.name == "ScrollHolster")).ToArray())
                if (t != null) Object.DestroyImmediate(t.gameObject);

            if (puzzle != null)
            {
                Prune(puzzle.onProgress); Prune(puzzle.onMistake); Prune(puzzle.onReset); Prune(puzzle.onSolved);
            }
            var artifact = FindArtifact();
            var grab = artifact != null ? artifact.GetComponent<XRGrabInteractable>() : null;
            if (grab != null) { Prune(grab.firstSelectEntered); Prune(grab.selectEntered); }
        }

        /// <summary>Removes listeners pointing at destroyed objects or at the UI built by this class.</summary>
        static void Prune(UnityEventBase ev)
        {
            if (ev == null) return;
            for (int i = ev.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                var target = ev.GetPersistentTarget(i);
                if (target == null || target is ObjectiveHud || target is GameStateManager)
                    UnityEventTools.RemovePersistentListener(ev, i);
            }
        }

        // ------------------------------------------------------------------ XR UI input

        static EventSystem EnsureEventSystem(Transform root)
        {
            var es = Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include);
            if (es == null)
            {
                es = new GameObject("EventSystem").AddComponent<EventSystem>();
                es.transform.SetParent(root, false);
            }
            foreach (var m in es.GetComponents<BaseInputModule>())
                if (!(m is XRUIInputModule)) Object.DestroyImmediate(m);
            var xr = es.GetComponent<XRUIInputModule>();
            if (xr == null) xr = es.gameObject.AddComponent<XRUIInputModule>();
            xr.enableXRInput = true;
            EditorUtility.SetDirty(xr);
            return es;
        }

        /// <summary>Hand rays (Near-Far) click the UI; the teleport arc must not.</summary>
        static int ConfigureInteractors(XROrigin origin)
        {
            int count = 0;
            foreach (var nf in origin.GetComponentsInChildren<NearFarInteractor>(true))
            {
                nf.enableUIInteraction = true;
                Record(nf);
                count++;
            }
            foreach (var ray in origin.GetComponentsInChildren<XRRayInteractor>(true))
            {
                bool teleport = ray.name.IndexOf("Teleport", StringComparison.OrdinalIgnoreCase) >= 0;
                ray.enableUIInteraction = !teleport;
                Record(ray);
                if (!teleport) count++;
            }
            return count;
        }

        // ------------------------------------------------------------------ start menu: the Stele of the Covenant

        static MainMenuController BuildStele(Transform root, Camera cam, XROrigin origin)
        {
            var stele = new GameObject("MainMenu_SteleOfTheCovenant").transform;
            stele.SetParent(root, false);
            stele.localPosition = k_StelePos;

            var basalt = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/M_Basalt.mat");
            var flameMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/M_Flame_Placeholder.mat");
            var candleMat = CandleMaterial();

            // Stone: plinth, slab, cornice. Not static – it moves (lit by light probes).
            Prop(PrimitiveType.Cube, "Plinth", stele, new Vector3(0, 0.08f, 0), new Vector3(SteleW + 0.22f, 0.16f, SteleD + 0.18f), basalt, true);
            Prop(PrimitiveType.Cube, "Slab", stele, new Vector3(0, 0.16f + SteleH / 2f, 0), new Vector3(SteleW, SteleH, SteleD), basalt, true);
            Prop(PrimitiveType.Cube, "Cornice", stele, new Vector3(0, 0.16f + SteleH + 0.06f, 0), new Vector3(SteleW + 0.16f, 0.12f, SteleD + 0.1f), basalt, false);

            // Two black ritual candles on stone stands (west goes out first)
            var flames = new List<Transform>();
            var lights = new List<Light>();
            foreach (float side in new[] { -1f, 1f })
            {
                var stand = new GameObject(side < 0 ? "Candles_W" : "Candles_E").transform;
                stand.SetParent(stele, false);
                stand.localPosition = new Vector3(side * 0.92f, 0f, -0.12f);
                Prop(PrimitiveType.Cube, "Stand", stand, new Vector3(0, 0.45f, 0), new Vector3(0.22f, 0.9f, 0.22f), basalt, true);
                for (int i = 0; i < 2; i++)
                {
                    float h = i == 0 ? 0.24f : 0.15f;
                    var off = new Vector3((i == 0 ? -0.04f : 0.05f) * side, 0f, i == 0 ? 0.02f : -0.04f);
                    Prop(PrimitiveType.Cylinder, "Candle_" + i, stand, off + new Vector3(0, 0.9f + h / 2f, 0), new Vector3(0.055f, h / 2f, 0.055f), candleMat, false);
                    var flame = Prop(PrimitiveType.Sphere, "Flame_" + i, stand, off + new Vector3(0, 0.9f + h + 0.03f, 0), new Vector3(0.03f, 0.05f, 0.03f), flameMat, false);
                    flame.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                    flames.Add(flame.transform);
                }
                var lightGo = new GameObject("CandleLight");
                lightGo.transform.SetParent(stand, false);
                lightGo.transform.localPosition = new Vector3(0, 1.2f, -0.05f);
                var l = lightGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.55f, 0.25f);
                l.intensity = 0.7f;
                l.range = 1.6f;
                l.shadows = LightShadows.None;
                l.lightmapBakeType = LightmapBakeType.Mixed; // same as every other light (self-test checks it)
                var pulse = lightGo.AddComponent<Legacies.Atmosphere.LightPulse>();
                pulse.mode = Legacies.Atmosphere.LightPulse.Mode.Flicker;
                pulse.amplitude = 0.12f;
                pulse.speed = 4f;
                lights.Add(l);
            }

            // ---- world-space canvas on the face of the slab (1000 × 1300 units = 1.0 × 1.3 m)
            var canvas = WorldCanvas("MenuCanvas", stele, new Vector2(1000, 1300), 0.001f, cam, true);
            var ct = (RectTransform)canvas.transform;
            ct.localPosition = new Vector3(0f, 1.45f, -SteleD / 2f - 0.012f);
            var group = canvas.GetComponent<CanvasGroup>();

            Img("Engraving", ct, s_Slab, Vector2.zero, new Vector2(1000, 1300), Color.white);
            Img("Seal", ct, s_Seal, new Vector2(0, 478), new Vector2(150, 150), new Color(Glow.r, Glow.g, Glow.b, 0.9f));
            Label("Title", ct, "LEGACIES", s_TitleFont, Halo(s_TitleFont), 100, Gold, new Vector2(0, 335), new Vector2(940, 120), 10, false);
            Label("Title2", ct, "OF THE SAND", s_TitleFont, Halo(s_TitleFont), 52, Gold, new Vector2(0, 252), new Vector2(940, 70), 16, false);
            Img("Divider_L", ct, s_Line, new Vector2(-250, 192), new Vector2(230, 16), new Color(Glow.r, Glow.g, Glow.b, 0.75f));
            Img("Divider_R", ct, s_Line, new Vector2(250, 192), new Vector2(230, 16), new Color(Glow.r, Glow.g, Glow.b, 0.75f));
            if (s_GlyphFont != null)
                Label("Ornament", ct, k_Ornament, s_GlyphFont, Halo(s_GlyphFont), 44, new Color(0.55f, 0.75f, 1f, 1f), new Vector2(0, 188), new Vector2(300, 60), 0, false);
            else
                Img("Ankh", ct, s_Ankh, new Vector2(0, 190), new Vector2(30, 45), Gold);
            Label("Subtitle", ct, "menu.subtitle", s_TitleFont, Carved(s_TitleFont), 30, Sand, new Vector2(0, 136), new Vector2(920, 50), 6);
            var epigraph = Label("Epigraph", ct, "menu.epigraph", s_ItalicFont, Carved(s_ItalicFont), 36,
                new Color(Sand.r, Sand.g, Sand.b, 0.75f), new Vector2(0, 52), new Vector2(880, 110), 0);
            epigraph.lineSpacing = -4;

            // Main panel
            var main = Panel("Panel_Main", ct);
            var begin = MenuButton("Btn_BeginTheRite", main, "menu.begin", new Vector2(0, -100));
            var settings = MenuButton("Btn_Settings", main, "menu.settings", new Vector2(0, -240));
            var leave = MenuButton("Btn_LeaveTheTomb", main, "menu.leave", new Vector2(0, -380));

            // Settings panel
            var opt = Panel("Panel_Settings", ct);
            Label("Header", opt, "settings.title", s_TitleFont, Halo(s_TitleFont), 40, Gold, new Vector2(0, -22), new Vector2(800, 60), 10);
            var turn = MenuButton("Btn_SnapTurn", opt, "", new Vector2(0, -110), 700f, 96f);
            var veil = MenuButton("Btn_ComfortVignette", opt, "", new Vector2(0, -215), 700f, 96f);
            var lang = MenuButton("Btn_Language", opt, "", new Vector2(0, -320), 700f, 96f);
            var back = MenuButton("Btn_Back", opt, "settings.back", new Vector2(0, -430), 420f, 96f);
            var comfort = stele.gameObject.AddComponent<ComfortOptions>(); // on the always-active root: saved settings apply at start
            comfort.snapTurn = origin.GetComponentInChildren<SnapTurnProvider>(true);
            comfort.vignette = origin.GetComponentInChildren<TunnelingVignetteController>(true);
            comfort.turnButton = turn;
            comfort.turnLabel = turn.GetComponentInChildren<TMP_Text>(true);
            comfort.vignetteButton = veil;
            comfort.vignetteLabel = veil.GetComponentInChildren<TMP_Text>(true);
            comfort.languageButton = lang;
            comfort.languageLabel = lang.GetComponentInChildren<TMP_Text>(true);
            comfort.turnLabel.text = Localization.Format("settings.turn", "45");
            comfort.vignetteLabel.text = Localization.Get("settings.vignette.on");
            comfort.languageLabel.text = Localization.Get("settings.language");
            opt.gameObject.SetActive(false);

            Label("Footer", ct, "menu.footer", s_TitleFont, null, 22, new Color(0.62f, 0.72f, 0.9f, 0.6f), new Vector2(0, -505), new Vector2(860, 40), 4);

            var menu = stele.gameObject.AddComponent<MainMenuController>();
            menu.canvasGroup = group;
            menu.mainPanel = main.gameObject;
            menu.optionsPanel = opt.gameObject;
            menu.beginButton = begin;
            menu.optionsButton = settings;
            menu.leaveButton = leave;
            menu.backButton = back;
            menu.stele = stele;
            menu.candleFlames = flames.ToArray();
            menu.candleLights = lights.ToArray();
            menu.disableOnBegin = new GameObject[0];
            return menu;
        }

        static RectTransform Panel(string name, RectTransform parent) => NewRect(name, parent, Vector2.zero, new Vector2(1000, 1300));

        static Button MenuButton(string name, RectTransform parent, string key, Vector2 pos, float width = 640f, float height = 112f)
        {
            var size = new Vector2(width, height);
            var rt = NewRect(name, parent, pos, size);
            var slab = rt.gameObject.AddComponent<Image>();
            slab.sprite = s_ButtonSlab;
            slab.type = Image.Type.Sliced;
            slab.color = Color.white;
            slab.raycastTarget = true; // the only raycast target: the ray hits the slab

            var frame = Img("Frame", rt, s_ButtonFrame, Vector2.zero, size, Color.white, Image.Type.Sliced);
            var label = Label("Label", rt, key, s_TitleFont, Carved(s_TitleFont), height > 100f ? 38 : 32, Gold, new Vector2(0, 2), size - new Vector2(60, 0), 6);

            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = frame;
            button.transition = Selectable.Transition.ColorTint;
            var c = button.colors;
            c.normalColor = new Color(0.62f, 0.50f, 0.28f, 0.55f);   // dim carved gold
            c.highlightedColor = new Color(0.40f, 0.68f, 1.00f, 1f);  // the ray wakes the blue glow
            c.pressedColor = new Color(0.85f, 0.93f, 1.00f, 1f);
            c.selectedColor = c.normalColor;                           // VR: no "stuck" selected state after a click
            c.disabledColor = new Color(0.3f, 0.3f, 0.3f, 0.3f);
            c.colorMultiplier = 1f;
            c.fadeDuration = 0.12f;
            button.colors = c;
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            var hover = rt.gameObject.AddComponent<ButtonHoverGlow>();
            hover.label = label;
            hover.normalColor = Gold;
            return button;
        }

        // ------------------------------------------------------------------ HUD: objective scroll

        static GameObject BuildObjectiveScroll(Transform hudRoot, Camera cam, ObjectiveHud hud)
        {
            // Short notification: 820 × 220 units at 0.0008 = 66 × 18 cm, ~1.25 m in front of the eyes, below eye level
            var canvas = WorldCanvas("ObjectiveScroll", hudRoot, new Vector2(820, 220), 0.0008f, cam, false);
            var ct = (RectTransform)canvas.transform;
            ct.position = k_StelePos + new Vector3(0, 1.5f, -0.3f);
            var follower = canvas.gameObject.AddComponent<GazeFollower>();
            follower.head = cam != null ? cam.transform : null;

            var panel = NewRect("Panel", ct, Vector2.zero, new Vector2(820, 220));
            var paper = Img("Papyrus", panel, s_PapyrusWide, Vector2.zero, new Vector2(820, 220), Color.white);
            var ankhColor = new Color(InkFaded.r, InkFaded.g, InkFaded.b, 0.7f);
            Img("Ankh_L", panel, s_Ankh, new Vector2(-352, 10), new Vector2(34, 51), ankhColor);
            Img("Ankh_R", panel, s_Ankh, new Vector2(352, 10), new Vector2(34, 51), ankhColor);
            var header = Label("Header", panel, "hud.header.new", s_TitleFont, null, 28, InkFaded, new Vector2(0, 62), new Vector2(620, 40), 6);
            Object.DestroyImmediate(header.GetComponent<LocalizedText>()); // driven by ObjectiveHud
            var text = Label("Objective", panel, "obj.start", s_BodyFont, null, 38, Ink, new Vector2(0, 2), new Vector2(620, 90), 0);
            Object.DestroyImmediate(text.GetComponent<LocalizedText>());
            Label("Hint", panel, "hud.hint.scroll", s_ItalicFont, null, 22, new Color(InkFaded.r, InkFaded.g, InkFaded.b, 0.75f), new Vector2(0, -68), new Vector2(660, 30), 0);

            hud.scrollGroup = canvas.GetComponent<CanvasGroup>();
            hud.scrollPanel = panel;
            hud.scrollFollower = follower;
            hud.scrollHeader = header;
            hud.scrollText = text;
            hud.scrollTint = paper;
            return canvas.gameObject;
        }

        // ------------------------------------------------------------------ HUD: the task scroll behind the shoulder

        /// <summary>
        /// Two wooden rollers with bronze caps + a papyrus sheet (world-space canvas 900 × 600 at 0.0004 = 36 × 24 cm inside a
        /// RectMask2D). Lives in the ScrollHolster socket behind the right shoulder; TaskScroll unrolls it in the hand.
        /// </summary>
        static TaskScroll BuildTaskScroll(Transform hudRoot, XROrigin origin, Camera cam, ObjectiveHud hud, int scrollMask)
        {
            const float rodLen = 0.27f, rodDia = 0.03f, capDia = 0.044f;
            var wood = WoodMaterial();
            var bronze = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/M_Bronze_Aged.mat");

            // ---- holster behind the right shoulder (follows the body, not the head)
            var holsterGo = new GameObject("ScrollHolster");
            holsterGo.transform.SetParent(origin.transform, false);
            var follow = holsterGo.AddComponent<ShoulderHolster>();
            follow.head = cam != null ? cam.transform : null;
            if (cam != null) holsterGo.transform.position = cam.transform.position + follow.offset;
            var zone = holsterGo.AddComponent<SphereCollider>();
            zone.isTrigger = true;
            zone.radius = 0.16f;
            var socket = holsterGo.AddComponent<XRSocketInteractor>();
            socket.interactionLayers = scrollMask;      // only the scroll fits, never an amulet
            socket.showInteractableHoverMeshes = false;
            socket.recycleDelayTime = 0.5f;

            // ---- the scroll
            var root = new GameObject("TaskScroll");
            root.transform.SetParent(hudRoot, false);
            root.transform.SetPositionAndRotation(holsterGo.transform.position, holsterGo.transform.rotation);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.None;
            var box = root.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3(0.22f, 0.30f, 0.22f);

            var attach = new GameObject("Attach").transform;  // the hand closes on the lower half of the held roller
            attach.SetParent(root.transform, false);
            attach.localPosition = new Vector3(0f, -0.06f, 0f);

            Transform Roller(string name)
            {
                var r = new GameObject(name).transform;
                r.SetParent(root.transform, false);
                Prop(PrimitiveType.Cylinder, "Rod", r, Vector3.zero, new Vector3(rodDia, rodLen / 2f, rodDia), wood, false);
                Prop(PrimitiveType.Cylinder, "Cap_Top", r, new Vector3(0, rodLen / 2f + 0.008f, 0), new Vector3(capDia, 0.008f, capDia), bronze, false);
                Prop(PrimitiveType.Cylinder, "Cap_Bottom", r, new Vector3(0, -rodLen / 2f - 0.008f, 0), new Vector3(capDia, 0.008f, capDia), bronze, false);
                Prop(PrimitiveType.Sphere, "Knob_Top", r, new Vector3(0, rodLen / 2f + 0.024f, 0), Vector3.one * 0.022f, bronze, false);
                Prop(PrimitiveType.Sphere, "Knob_Bottom", r, new Vector3(0, -rodLen / 2f - 0.024f, 0), Vector3.one * 0.022f, bronze, false);
                foreach (var mr in r.GetComponentsInChildren<MeshRenderer>()) mr.shadowCastingMode = ShadowCastingMode.Off;
                return r;
            }
            var held = Roller("Roller_Held");
            var free = Roller("Roller_Free");
            free.localPosition = new Vector3(0.032f, 0f, 0f);
            var freeGrip = free.gameObject.AddComponent<BoxCollider>();   // the second hand takes the free roller
            freeGrip.size = new Vector3(0.06f, rodLen, 0.06f);

            // ---- the sheet
            var canvas = WorldCanvas("Sheet", root.transform, new Vector2(900, 600), 0.0004f, cam, false);
            var ct = (RectTransform)canvas.transform;
            ct.localPosition = new Vector3(0.016f, 0f, 0.002f);
            var window = NewRect("Window", ct, Vector2.zero, new Vector2(900, 600));
            var mask = window.gameObject.AddComponent<RectMask2D>();
            mask.softness = new Vector2Int(24, 0);
            var content = NewRect("Content", window, Vector2.zero, new Vector2(900, 600));
            Img("Papyrus", content, s_Sheet, Vector2.zero, new Vector2(900, 600), Color.white);
            Label("Title", content, "hud.scroll.title", s_TitleFont, null, 40, InkFaded, new Vector2(0, 222), new Vector2(760, 56), 10);
            var objective = Label("Objective", content, "obj.start", s_BodyFont, null, 50, Ink, new Vector2(0, 118), new Vector2(760, 140), 0);
            Object.DestroyImmediate(objective.GetComponent<LocalizedText>()); // driven by ObjectiveHud
            Img("Divider", content, s_Line, new Vector2(0, 30), new Vector2(620, 16), new Color(InkFaded.r, InkFaded.g, InkFaded.b, 0.55f));

            var slots = new Graphic[k_CovenantOrder.Length];
            for (int i = 0; i < k_CovenantOrder.Length; i++)
            {
                float x = -270f + i * 180f;
                if (s_GlyphFont != null)
                    slots[i] = Label("Glyph_" + k_CovenantOrder[i], content, char.ConvertFromUtf32(k_GodGlyph[k_CovenantOrder[i]]), s_GlyphFont, null, 118,
                        hud.glyphDim, new Vector2(x, -70), new Vector2(170, 130), 0, false);
                else
                    slots[i] = Img("Glyph_" + k_CovenantOrder[i], content, s_Seal, new Vector2(x, -70), new Vector2(100, 100), hud.glyphDim);
                Label("Name_" + k_CovenantOrder[i], content, k_GodKeys[i], s_TitleFont, null, 28, InkFaded, new Vector2(x, -160), new Vector2(178, 40), 3);
            }
            var progress = Label("Progress", content, "", s_ItalicFont, null, 32, InkFaded, new Vector2(0, -222), new Vector2(760, 44), 0, false);
            progress.text = Localization.Format("hud.scroll.progress", 0);
            var group = canvas.GetComponent<CanvasGroup>();

            // ---- interaction
            var grab = root.AddComponent<XRGrabInteractable>();
            grab.interactionLayers = scrollMask;          // altar sockets (Default) can never take it from the hand
            grab.selectMode = InteractableSelectMode.Multiple; // second hand stretches the sheet
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.throwOnDetach = false;
            grab.useDynamicAttach = false;
            grab.attachTransform = attach;
            var transformer = root.AddComponent<XRGeneralGrabTransformer>();
            transformer.allowTwoHandedRotation = XRGeneralGrabTransformer.TwoHandedRotationMode.FirstHandOnly;

            var scroll = root.AddComponent<TaskScroll>();
            scroll.holster = socket;
            scroll.heldRoller = held;
            scroll.freeRoller = free;
            scroll.sheetCanvas = ct;
            scroll.sheetWindow = window;
            scroll.sheetContent = content;
            scroll.sheetGroup = group;
            scroll.grabCollider = box;
            scroll.head = cam != null ? cam.transform : null;
            scroll.sheetWidth = 900f * 0.0004f;

            socket.startingSelectedInteractable = grab;

            hud.taskScroll = scroll;
            hud.sheetText = objective;
            hud.sheetProgress = progress;
            hud.glyphSlots = slots;

            EditorUtility.SetDirty(socket);
            EditorUtility.SetDirty(grab);
            return scroll;
        }

        /// <summary>Names an XRI interaction layer (like XRProjectConfigurator does for "Teleport") and returns its mask.</summary>
        internal static int EnsureInteractionLayer(int index, string name)
        {
            try
            {
                var type = XRProjectConfigurator.FindType("UnityEngine.XR.Interaction.Toolkit.InteractionLayerSettings");
                var instance = type?.GetProperty("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy)?.GetValue(null);
                if (instance != null)
                {
                    const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                    var current = type.GetMethod("GetLayerNameAt", f)?.Invoke(instance, new object[] { index }) as string;
                    if (!string.Equals(current, name, StringComparison.Ordinal))
                    {
                        type.GetMethod("SetLayerNameAt", f)?.Invoke(instance, new object[] { index, name });
                        if (instance is Object o) EditorUtility.SetDirty(o);
                        AssetDatabase.SaveAssets();
                        SetupState.Log($"Interaction Layer {index} set to '{name}' (was '{current}').");
                    }
                }
            }
            catch (Exception e) { SetupState.Log($"Could not name interaction layer {index}: {e.Message}", true); }
            int mask = InteractionLayerMask.GetMask(name);
            return mask != 0 ? mask : 1 << index;
        }

        static Material WoodMaterial()
        {
            const string path = "Assets/_Project/Art/Materials/M_Scroll_Wood.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader) { name = "M_Scroll_Wood" };
            var c = new Color(0.30f, 0.18f, 0.09f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.3f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // ------------------------------------------------------------------ amulets

        /// <summary>Idle glow for the four gods, hover/held highlight for all, the god's hieroglyph inlaid on top.</summary>
        static int SetupAmulets()
        {
            int count = 0;
            foreach (var amulet in Object.FindObjectsByType<Amulet>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var r = amulet.GetComponent<Renderer>();
                if (r == null) continue;
                bool god = amulet.symbol != GodSymbol.PharaohSeal;

                // Emission is driven per renderer by AmuletGlow → the material only needs the keyword, base black
                var mat = r.sharedMaterial;
                if (mat != null)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                    EditorUtility.SetDirty(mat);
                }

                var glow = amulet.GetComponent<AmuletGlow>();
                if (glow == null) glow = amulet.gameObject.AddComponent<AmuletGlow>();
                glow.target = r;
                glow.idleGlow = god;
                glow.glowColor = god ? Glow : new Color(1f, 0.78f, 0.35f, 1f);
                EditorUtility.SetDirty(glow);

                foreach (Transform child in amulet.transform.Cast<Transform>().ToArray())
                    if (child.name == "Glyph") Object.DestroyImmediate(child.gameObject);
                if (s_GlyphFont != null && k_GodGlyph.TryGetValue(amulet.symbol, out int cp))
                {
                    // Lies on the top face. The disc is scaled (0.11, 0.01, 0.11); rotated 90° the text's X/Y both
                    // map to the 0.11 axes, so it is not distorted: fontSize 6.5 ≈ 0.65 units ≈ 7 cm.
                    var go = new GameObject("Glyph", typeof(RectTransform));
                    go.transform.SetParent(amulet.transform, false);
                    go.transform.localPosition = new Vector3(0f, 1.08f, 0f);
                    go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    var tmp = go.AddComponent<TextMeshPro>();
                    tmp.font = s_GlyphFont;
                    tmp.text = char.ConvertFromUtf32(cp);
                    tmp.fontSize = 6.5f;
                    tmp.alignment = TextAlignmentOptions.Center;
                    tmp.textWrappingMode = TextWrappingModes.NoWrap;
                    tmp.color = god ? new Color(0.95f, 0.80f, 0.45f, 0.95f) : new Color(0.30f, 0.17f, 0.05f, 0.95f);
                    tmp.rectTransform.sizeDelta = new Vector2(1f, 1f);
                    var mr = go.GetComponent<MeshRenderer>();
                    if (mr != null) mr.shadowCastingMode = ShadowCastingMode.Off;
                }
                count++;
            }
            return count;
        }

        // ------------------------------------------------------------------ artifact

        static GameObject FindArtifact() =>
            Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Select(t => t.gameObject).FirstOrDefault(g => g.name == "Artifact_RysunekPosrednika");

        /// <summary>
        /// The Rysunek Pośrednika can be taken with the hand. Kinematic, no gravity: let go of it and it hangs in the
        /// air – the Drawing obeys the Knowledge, not the sand.
        /// </summary>
        static XRGrabInteractable SetupArtifact()
        {
            var artifact = FindArtifact();
            if (artifact == null) { SetupState.Log("Sprint 5: Artifact_RysunekPosrednika not found – end of the game not connected.", true); return null; }
            GameObjectUtility.SetStaticEditorFlags(artifact, 0);

            var rb = artifact.GetComponent<Rigidbody>();
            if (rb == null) rb = artifact.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            var grab = artifact.GetComponent<XRGrabInteractable>();
            if (grab == null) grab = artifact.AddComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.Kinematic;
            grab.throwOnDetach = false;
            grab.useDynamicAttach = true;
            EditorUtility.SetDirty(rb);
            return grab;
        }

        // ------------------------------------------------------------------ assets

        static void PrepareAssets()
        {
            XRProjectConfigurator.EnsureFolder(k_TexFolder);
            XRProjectConfigurator.EnsureFolder(k_MatFolder);

            s_Slab = SpriteAt("T_UI_MenuSlab", Vector4.zero);
            s_ButtonSlab = SpriteAt("T_UI_ButtonSlab", new Vector4(16, 16, 16, 16));
            s_ButtonFrame = SpriteAt("T_UI_ButtonFrame", new Vector4(34, 26, 34, 26));
            s_PapyrusWide = SpriteAt("T_UI_PapyrusWide", Vector4.zero);
            s_Sheet = SpriteAt("T_UI_ScrollSheet", Vector4.zero);
            s_Seal = SpriteAt("T_UI_Seal", Vector4.zero);
            s_Ankh = SpriteAt("T_UI_Ankh", Vector4.zero);
            s_Line = SpriteAt("T_UI_GlowLine", Vector4.zero);

            // Fonts (SIL Open Font License, see Art/Fonts/OFL-*.txt)
            var fallback = TMP_Settings.defaultFontAsset != null
                ? TMP_Settings.defaultFontAsset
                : AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            s_TitleFont = EnsureFontAsset("Cinzel-SemiBold.ttf", "Cinzel SemiBold SDF", k_LatinChars, null, 56) ?? fallback;
            s_BodyFont = EnsureFontAsset("CormorantGaramond-Medium.ttf", "Cormorant Garamond Medium SDF", k_LatinChars, null, 56) ?? fallback;
            s_ItalicFont = EnsureFontAsset("CormorantGaramond-MediumItalic.ttf", "Cormorant Garamond Medium Italic SDF", k_LatinChars, null, 56) ?? s_BodyFont;
            foreach (var path in k_Obsolete)
                if (AssetDatabase.LoadMainAssetAtPath(path) != null && AssetDatabase.DeleteAsset(path))
                    SetupState.Log("Removed obsolete " + path);
            s_GlyphFont = EnsureFontAsset("LegaciesHieroglyphs-PUA.ttf", "Legacies Hieroglyphs SDF", null, k_GlyphFontChars, 64);
            if (s_TitleFont == null) throw new Exception("No TextMesh Pro font found – import TMP Essential Resources (Window → TextMeshPro).");
            s_Materials.Clear();
        }

        /// <summary>
        /// Dynamic SDF font asset next to the .ttf (created once), pre-filled with the characters the game uses
        /// (Latin + Polish diacritics, or the hieroglyphs). Dynamic: any other character is added on demand.
        /// </summary>
        static TMP_FontAsset EnsureFontAsset(string ttf, string assetName, string chars, uint[] codepoints, int samplingSize)
        {
            string assetPath = $"{k_FontFolder}/{assetName}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null)
            {
                bool complete = (string.IsNullOrEmpty(chars) || existing.HasCharacters(chars)) &&
                                (codepoints == null || codepoints.All(cp => existing.HasCharacter((int)cp)));
                if (complete) return existing;
                SetupState.Log($"Font asset {assetPath} lacks characters – recreating it.", true);
                AssetDatabase.DeleteAsset(assetPath);
            }

            string ttfPath = $"{k_FontFolder}/{ttf}";
            if (!File.Exists(ttfPath)) { SetupState.Log($"Font file missing: {ttfPath}", true); return null; }
            AssetDatabase.ImportAsset(ttfPath, ImportAssetOptions.ForceSynchronousImport);
            var font = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
            if (font == null) { SetupState.Log($"Could not load font {ttfPath}", true); return null; }

            var fa = TMP_FontAsset.CreateFontAsset(font, samplingSize, samplingSize / 8, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            if (fa == null) { SetupState.Log($"TMP could not create a font asset from {ttfPath}", true); return null; }
            fa.name = assetName;
            AssetDatabase.CreateAsset(fa, assetPath);
            if (fa.atlasTextures != null && fa.atlasTextures.Length > 0 && fa.atlasTextures[0] != null)
            {
                fa.atlasTextures[0].name = assetName + " Atlas";
                AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
            }
            fa.material.name = assetName + " Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);

            string missing = "";
            if (!string.IsNullOrEmpty(chars)) fa.TryAddCharacters(chars, out missing);
            uint[] missingCps = null;
            if (codepoints != null) fa.TryAddCharacters(codepoints, out missingCps);
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            SetupState.Log($"Font asset created: {assetPath} ({fa.characterTable.Count} characters" +
                           $"{(string.IsNullOrEmpty(missing) ? "" : ", missing: " + missing)}{(missingCps != null && missingCps.Length > 0 ? $", missing code points: {missingCps.Length}" : "")}).");
            return fa;
        }

        /// <summary>Title look: soft blue halo, like the lines on the Rysunek Pośrednika.</summary>
        static Material Halo(TMP_FontAsset font) => FontMaterial(font, "Halo", m =>
        {
            m.EnableKeyword("UNDERLAY_ON");
            m.SetColor("_UnderlayColor", new Color(0.30f, 0.55f, 1f, 0.55f));
            m.SetFloat("_UnderlayOffsetX", 0f);
            m.SetFloat("_UnderlayOffsetY", 0f);
            m.SetFloat("_UnderlayDilate", 0.35f);
            m.SetFloat("_UnderlaySoftness", 0.6f);
        });

        /// <summary>Inscription look: dark inner shadow = letters chiselled into the stone.</summary>
        static Material Carved(TMP_FontAsset font) => FontMaterial(font, "Carved", m =>
        {
            m.EnableKeyword("UNDERLAY_ON");
            m.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.85f));
            m.SetFloat("_UnderlayOffsetX", 0.5f);
            m.SetFloat("_UnderlayOffsetY", -0.5f);
            m.SetFloat("_UnderlayDilate", 0.1f);
            m.SetFloat("_UnderlaySoftness", 0.25f);
        });

        static Material FontMaterial(TMP_FontAsset font, string style, Action<Material> setup)
        {
            string name = $"MT_{font.name.Replace(" ", "")}_{style}";
            if (s_Materials.TryGetValue(name, out var cached) && cached != null) return cached;

            string path = $"{k_MatFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(font.material) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = font.material.shader;
                mat.CopyPropertiesFromMaterial(font.material);
            }
            setup(mat);
            EditorUtility.SetDirty(mat);
            s_Materials[name] = mat;
            return mat;
        }

        static Sprite SpriteAt(string name, Vector4 border)
        {
            string path = $"{k_TexFolder}/{name}.png";
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                ti = AssetImporter.GetAtPath(path) as TextureImporter;
            }
            if (ti == null) throw new Exception("UI texture missing: " + path);
            bool changed = ti.textureType != TextureImporterType.Sprite || ti.spriteBorder != border || !ti.mipmapEnabled;
            if (changed)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.spriteBorder = border;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = true;          // world-space UI: mipmaps stop shimmering at a distance in the headset
                ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 2;
                ti.maxTextureSize = 1024;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new Exception("Could not load sprite " + path);
            return sprite;
        }

        static Material CandleMaterial()
        {
            const string path = "Assets/_Project/Art/Materials/M_Candle_Black.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader) { name = "M_Candle_Black" };
            var c = new Color(0.025f, 0.022f, 0.022f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.45f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // ------------------------------------------------------------------ UI helpers

        static Canvas WorldCanvas(string name, Transform parent, Vector2 size, float scale, Camera cam, bool interactive)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * scale;
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            if (interactive)
            {
                var raycaster = go.AddComponent<TrackedDeviceGraphicRaycaster>();
                raycaster.ignoreReversedGraphics = true; // the ray can't click through the back of the stele
            }
            return canvas;
        }

        static RectTransform NewRect(string name, Transform parent, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        static Image Img(string name, Transform parent, Sprite sprite, Vector2 pos, Vector2 size, Color color, Image.Type type = Image.Type.Simple)
        {
            var img = NewRect(name, parent, pos, size).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = type;
            img.color = color;
            img.raycastTarget = false; // decoration: never in the way of the ray (also cheaper)
            return img;
        }

        /// <summary>
        /// TMP label. If <paramref name="keyOrText"/> is a Localization key (and <paramref name="localized"/>), the label gets a
        /// <see cref="LocalizedText"/> and shows the English text in the editor; otherwise the text is used as is.
        /// </summary>
        static TextMeshProUGUI Label(string name, Transform parent, string keyOrText, TMP_FontAsset font, Material mat, float size, Color color,
                                     Vector2 pos, Vector2 box, float spacing, bool localized = true)
        {
            var tmp = NewRect(name, parent, pos, box).gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = font;
            if (mat != null) tmp.fontSharedMaterial = mat;
            bool isKey = localized && Localization.Has(keyOrText);
            tmp.text = isKey ? Localization.Get(keyOrText, Language.English) : keyOrText;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = FontStyles.Normal;
            tmp.characterSpacing = spacing;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            if (isKey) tmp.gameObject.AddComponent<LocalizedText>().key = keyOrText;
            return tmp;
        }

        static GameObject Prop(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool collider)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static void SetLayerRecursively(GameObject go, int layer)
        {
            if (go == null || layer < 0) return;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        static void Record(Object o)
        {
            EditorUtility.SetDirty(o);
            if (PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o);
        }
    }
}
