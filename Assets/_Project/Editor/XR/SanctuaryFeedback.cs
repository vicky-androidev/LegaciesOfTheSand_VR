using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Legacies.Animations;
using Legacies.Atmosphere;
using Legacies.Core;
using Legacies.Doors;
using Legacies.FX;
using Legacies.Interactions;
using Legacies.Interface;
using Legacies.Lore;
using Legacies.Puzzle;
using Legacies.Traps;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Sprint 6 – animations, particle feedback and interaction feedback of the Sanctuary (+ the ending).
    ///
    /// Animation (Animator Controllers in Art/Animation)
    ///  • AC_Fire on every torch / brazier light (FireFlicker): Burn loop (light, flame height, sway) and Gust – when the
    ///    monolith door opens, a wave of air (AirGust) makes every fire duck, bend away from the door and flare.
    ///  • AC_RysunekPosrednika on Pedestal_Altar/Artifact_Levitation: layer Float (Dormant: hovers 3–8 cm with a sway →
    ///    Awakening → Awakened, trigger "Awaken" from MonolithDoor.onOpening) + layer Spin (12 s a turn × "SpinSpeed").
    ///  • AC_CovenantSeal on Doors/MonolithDoor/Slab: Blend Tree "Progress" (rays light up blue per god), Warning (red
    ///    throb, faster as the grace period runs out), Mistake (red flare), Solved (golden flare).
    /// Particles (URP Particles/Unlit, prefabs in Prefabs/FX, Play On Awake off, Facing billboards, ≤ 20 % of the view)
    ///  • sockets: sand vortex while a held amulet is near (the same for every amulet), accept (blue sparks + gold dust
    ///    + ring), reject (blood-red sand: a god in a foreign socket), settle (ordinary sand: the Pharaoh's seal),
    ///  • dart slits: sand trickles while the gods are restless (grace period) and during the wind-up, a puff on firing,
    ///  • monolith door: a curtain of sand + two thick streams from the lintel, small drifting dust puffs, dust at the floor,
    ///  • Rysunek Pośrednika: sand off the cradle while it rises, an aura of the Knowledge, a burst when taken.
    /// Interaction (XR Interaction Toolkit)
    ///  • Sockets: AmuletOnlyFilter, ghost preview of the amulet (hover meshes), SocketFeedback (particles + haptics).
    ///  • Amulets: dynamic attach + 0.15 s ease into the socket. Grace period for a wrong god (PuzzleController).
    ///  • 09.11: the Djed of Return lever is removed (scene object, AmuletRecall, RitualLever and its assets).
    /// Ending: fade to black (Legacies/ScreenFade) → the title in the void (EndingSequence on GameStateManager.onGameCompleted).
    /// Nothing new is static, so the lightmaps stay valid – no re-bake needed.
    /// Idempotent. Called by SanctuaryGrayboxBuilder after every rebuild; menu: Legacies → Sprint 6.
    /// </summary>
    public static class SanctuaryFeedback
    {
        const string k_VfxTex = "Assets/_Project/Art/VFX/Textures";
        const string k_VfxMat = "Assets/_Project/Art/VFX/Materials";
        const string k_Mat = "Assets/_Project/Art/Materials";
        const string k_FxPrefabs = "Assets/_Project/Prefabs/FX";
        const string k_AnimArtifact = "Assets/_Project/Art/Animation/RysunekPosrednika";
        const string k_AnimSeal = "Assets/_Project/Art/Animation/CovenantSeal";
        const string k_AnimFire = "Assets/_Project/Art/Animation/Fire";
        const string k_Fonts = "Assets/_Project/Art/Fonts";
        const string k_UIMat = "Assets/_Project/Art/UI/Materials";

        public const string ArtifactName = "Artifact_RysunekPosrednika";
        public const string LevitationName = "Artifact_Levitation";
        const int k_UILayer = 5;

        /// <summary>Removed on 09.11 together with the Djed of Return lever.</summary>
        static readonly string[] k_Obsolete =
        {
            "Assets/_Project/Scripts/Runtime/Interactions/RitualLever.cs",
            "Assets/_Project/Scripts/Runtime/Puzzle/AmuletRecall.cs",
            "Assets/_Project/Prefabs/FX/FX_RecallVanish.prefab",
            "Assets/_Project/Prefabs/FX/FX_RecallAppear.prefab",
            "Assets/_Project/Art/Materials/M_Djed_GildedBronze.mat",
        };

        // Palette of the Sanctuary
        static readonly Color k_Knowledge = new Color(0.30f, 0.55f, 1.00f);
        static readonly Color k_KnowledgeWhite = new Color(0.75f, 0.88f, 1.00f);
        static readonly Color k_Gold = new Color(1.00f, 0.78f, 0.42f);
        static readonly Color k_GoldDeep = new Color(0.85f, 0.58f, 0.25f);
        static readonly Color k_Blood = new Color(0.55f, 0.07f, 0.04f);
        static readonly Color k_BloodBright = new Color(1.00f, 0.25f, 0.12f);
        static readonly Color k_Sand = new Color(0.80f, 0.68f, 0.50f);
        static readonly Color k_SandLight = new Color(0.90f, 0.79f, 0.60f);
        static readonly Color k_SandDark = new Color(0.62f, 0.50f, 0.34f);
        static readonly Color k_TitleGold = new Color(0.83f, 0.69f, 0.38f);

        /// <summary>Order in which the seal's rays light up: upper-left, upper-right, lower-right, lower-left (clockwise).</summary>
        static readonly int[] k_RayOrder = { 1, 0, 3, 2 };

        // ------------------------------------------------------------------ menu

        [MenuItem("Legacies/Sprint 6/Build Animations, Particles and Ending (feedback)", priority = 340)]
        static void BuildMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            Apply();
            SanctuaryLighting.SaveActiveScene();
            int problems = Validate(false);
            EditorUtility.DisplayDialog("Legacies – Sprint 6",
                problems == 0
                    ? "Fire, levitation, the Covenant seal, particle feedback, the grace period and the ending are set up in SanctuaryScene.\n\nNo re-bake needed. Run Legacies → Setup → Verify SanctuaryScene in Play Mode to test it end-to-end."
                    : $"Set up with {problems} problem(s) – see the Console / Logs/LegaciesSetupReport.md.",
                "OK");
        }

        [MenuItem("Legacies/Sprint 6/Validate Sprint 6 Setup", priority = 341)]
        static void ValidateMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            int problems = Validate(true);
            EditorUtility.DisplayDialog("Legacies – Sprint 6", problems == 0 ? "All Sprint 6 checks passed ✔" : $"{problems} check(s) failed ✖ – see the Console.", "OK");
        }

        // ------------------------------------------------------------------ build

        sealed class FxAssets
        {
            public Material additive, ring, sand, dust, ghost, ghostBlocked, sealBronze, sealPlate, screenFade;
            public ParticleFeedback socketBeckon, socketAccept, socketReject, socketSettle, dartDust, dartWarning, doorSandfall,
                                    artifactAura, artifactAwaken, artifactTaken;
            public AnimatorController artifactController, sealController, fireController;
        }

        public static void Apply()
        {
            foreach (var f in new[] { k_VfxTex, k_VfxMat, k_FxPrefabs, k_AnimArtifact, k_AnimSeal, k_AnimFire })
                XRProjectConfigurator.EnsureFolder(f);

            var puzzle = Object.FindFirstObjectByType<PuzzleController>(FindObjectsInactive.Include);
            var trap = Object.FindFirstObjectByType<DartTrap>(FindObjectsInactive.Include);
            var door = Object.FindFirstObjectByType<MonolithDoor>(FindObjectsInactive.Include);
            if (puzzle == null || door == null)
            {
                SetupState.Log("Sprint 6: PuzzleController or MonolithDoor not found – rebuild the scene first (Legacies → Sanctuary → Rebuild).", true);
                return;
            }

            RemoveDjed(puzzle);

            var a = new FxAssets();
            CreateMaterials(a);
            CreateParticlePrefabs(a, trap != null ? trap.windUp : 0.6f, door.openDuration);
            a.artifactController = CreateArtifactController();
            a.sealController = CreateSealController();
            a.fireController = CreateFireController();

            // Re-run safe: drop this builder's old listeners (and broken ones) once, then wire everything again
            Prune(puzzle.onMistake); Prune(puzzle.onSolved); Prune(door.onOpening);
            Clear(puzzle.onWarning); Clear(puzzle.onWarningCleared);

            int sockets = SetupSockets(puzzle, a);
            int slits = SetupDartTrap(puzzle, trap, a);
            SetupDoor(door, a);
            bool seal = SetupSeal(puzzle, door, a);
            bool artifact = SetupArtifact(door, a);
            int fires = SetupFires(door, a);
            int amulets = SetupPreciseGrab();
            SetupWarningHud(puzzle);
            bool ending = SetupEnding(a);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            SetupState.Log($"Sprint 6: {sockets} sockets (filter, ghost, particles, haptics); grace period {puzzle.graceSeconds:0.#} s; {slits} dart slits with sand; " +
                           $"door sandfall; seal animator {(seal ? "on" : "MISSING")}; Rysunek levitation {(artifact ? "on" : "MISSING")}; " +
                           $"{fires} fires with AC_Fire + air gust; {amulets} amulets with dynamic attach; ending {(ending ? "on" : "MISSING")}.");
        }

        // ================================================================== removal of the Djed (09.11)

        static void RemoveDjed(PuzzleController puzzle)
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(x => x != null && x.name == "Djed_OfReturn").ToArray())
                Object.DestroyImmediate(t.gameObject);
            foreach (var mb in puzzle.GetComponents<MonoBehaviour>())
                if (mb != null && mb.GetType().Name == "AmuletRecall") Object.DestroyImmediate(mb, true);
            foreach (var path in k_Obsolete)
                if (AssetDatabase.LoadMainAssetAtPath(path) != null && AssetDatabase.DeleteAsset(path))
                    SetupState.Log("Sprint 6: removed obsolete " + path);
        }

        // ================================================================== textures & materials

        static void CreateMaterials(FxAssets a)
        {
            var softDot = MakeTexture("T_FX_SoftDot", 64, r => Mathf.Pow(1f - Mathf.SmoothStep(0f, 1f, r), 1.6f));
            var grain = MakeTexture("T_FX_Grain", 32, r => 1f - Mathf.SmoothStep(0.45f, 1f, r));
            var ring = MakeTexture("T_FX_Ring", 128, r => Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.07f, 2f)) + 0.12f * Mathf.Exp(-Mathf.Pow((r - 0.55f) / 0.12f, 2f)));

            const string particles = "Universal Render Pipeline/Particles/Unlit";
            a.additive = Transparent(Mat(k_VfxMat, "M_FX_Knowledge_Additive", particles), softDot, Color.white, true);
            a.ring = Transparent(Mat(k_VfxMat, "M_FX_Ring_Additive", particles), ring, Color.white, true);
            a.sand = Transparent(Mat(k_VfxMat, "M_FX_SandGrain", particles), grain, Color.white, false);
            a.dust = Transparent(Mat(k_VfxMat, "M_FX_Dust", particles), softDot, Color.white, false);

            const string unlit = "Universal Render Pipeline/Unlit";
            a.ghost = Transparent(Mat(k_VfxMat, "M_FX_SocketGhost", unlit), null, new Color(k_Knowledge.r, k_Knowledge.g, k_Knowledge.b, 0.28f), false);
            a.ghostBlocked = Transparent(Mat(k_VfxMat, "M_FX_SocketGhost_Blocked", unlit), null, new Color(0.8f, 0.15f, 0.1f, 0.22f), false);

            var bronze = AssetDatabase.LoadAssetAtPath<Material>($"{k_Mat}/M_Bronze_Aged.mat");
            var plate = AssetDatabase.LoadAssetAtPath<Material>($"{k_Mat}/M_SocketPlate_Glow.mat");
            // bronze caps of the hint scrolls glow on hover – the keyword must stay on (self-test 09.11: it was lost)
            SanctuaryInteraction.PrepareEmission(bronze);
            a.sealBronze = CopyEmissive(bronze, "M_Seal_Bronze");
            a.sealPlate = CopyEmissive(plate, "M_Seal_GodPlate");

            a.screenFade = Mat(k_Mat, "M_ScreenFade", "Legacies/ScreenFade");
            a.screenFade.SetColor("_Color", new Color(0f, 0f, 0f, 0f));
            EditorUtility.SetDirty(a.screenFade);
        }

        /// <summary>White texture whose alpha is f(r), r = 0 in the centre … 1 at the edge. Written once.</summary>
        static Texture2D MakeTexture(string name, int size, Func<float, float> alpha)
        {
            string path = $"{k_VfxTex}/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = new Vector2((x + 0.5f - half) / half, (y + 0.5f - half) / half).magnitude;
                byte al = (byte)Mathf.RoundToInt(Mathf.Clamp01(r >= 1f ? 0f : alpha(r)) * 255f);
                px[y * size + x] = new Color32(255, 255, 255, al);
            }
            tex.SetPixels32(px);
            File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.sRGBTexture = true;
            imp.textureCompression = TextureImporterCompression.Uncompressed; // tiny, and no block artefacts on soft gradients
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material Mat(string folder, string name, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) SetupState.Log($"Sprint 6: shader '{shaderName}' not found.", true);
            string path = $"{folder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader != null ? shader : Shader.Find("Sprites/Default")) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else if (shader != null && m.shader != shader) m.shader = shader;
            return m;
        }

        /// <summary>
        /// URP transparent surface set from script (the same values the URP material inspector writes):
        /// additive = SrcAlpha·One (light, no sorting needed), otherwise alpha blend. No soft particles – the URP asset
        /// has the depth texture off (Sprint 3 optimisation).
        /// </summary>
        static Material Transparent(Material m, Texture tex, Color color, bool additive)
        {
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_SoftParticlesEnabled", 0f);
            m.SetFloat("_CameraFadingEnabled", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_ALPHAMODULATE_ON");
            m.DisableKeyword("_SOFTPARTICLES_ON");
            m.DisableKeyword("_FADING_ON");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Own copy of a level material with a working _EMISSION keyword, so only these renderers glow.</summary>
        static Material CopyEmissive(Material source, string name)
        {
            string path = $"{k_Mat}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = source != null ? new Material(source) { name = name } : new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else if (source != null) m.CopyPropertiesFromMaterial(source);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
            SanctuaryInteraction.PrepareEmission(m); // keyword on, near-black, RealtimeEmissive (no effect on the bake)
            return m;
        }

        // ================================================================== particle systems

        /// <summary>Everything one Particle System of an effect needs. Units: metres, seconds.</summary>
        sealed class Fx
        {
            public string name;
            public Material mat;
            public Vector3 pos;
            public bool loop;
            public float duration = 1f;
            public float rate;
            public AnimationCurve rateCurve;
            public int burst;
            public float burstTime;
            public Vector2 life = new Vector2(0.8f, 1.2f), speed = new Vector2(0.2f, 0.5f), size = new Vector2(0.01f, 0.02f);
            public Color c0 = Color.white, c1 = Color.white;
            public float gravity;
            public int max = 48;
            public bool localSim;
            // shape
            public bool shapeOn = true;
            public ParticleSystemShapeType shape = ParticleSystemShapeType.Sphere;
            public float radius = 0.05f, angle = 25f, thickness = 1f;
            public Vector3 shapeRot, box = Vector3.one;
            // motion
            public float drag, noise, noiseFreq = 1.5f;
            public Vector3 velocity;
            public float orbitalY, radial;
            // look over lifetime
            public float sizeFrom = 1f, sizeTo = 1f, fadeIn = 0.08f, fadeOut = 0.6f;
            public ParticleSystemRenderMode render = ParticleSystemRenderMode.Billboard;
            public float stretch;
        }

        static readonly Vector3 k_Up = new Vector3(-90f, 0f, 0f);       // cone / box emit along +Z → rotated to point up
        static readonly Vector3 k_Flat = new Vector3(90f, 0f, 0f);      // circle (XY plane) → lying flat (XZ)
        static readonly Vector3 k_Back = new Vector3(0f, 180f, 0f);     // box emits along −Z (from the door into the hall)
        static Vector2 V(float a, float b) => new Vector2(a, b);
        static Color A(Color c, float alpha) => new Color(c.r, c.g, c.b, alpha);

        static ParticleSystem Build(Fx s, Transform parent)
        {
            var go = new GameObject(s.name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = s.pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = Mathf.Max(0.05f, s.duration);
            main.loop = s.loop;
            main.playOnAwake = false;
            main.prewarm = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(s.life.x, s.life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(s.speed.x, s.speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(s.size.x, s.size.y);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(s.c0, s.c1);
            main.gravityModifier = s.gravity;
            main.simulationSpace = s.localSim ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = s.max;
            main.stopAction = ParticleSystemStopAction.None;
            main.cullingMode = ParticleSystemCullingMode.Automatic;

            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = s.rateCurve != null ? new ParticleSystem.MinMaxCurve(s.rate, s.rateCurve) : new ParticleSystem.MinMaxCurve(s.rate);
            em.rateOverDistance = 0f;
            em.SetBursts(s.burst > 0
                ? new[] { new ParticleSystem.Burst(Mathf.Min(s.burstTime, main.duration), (short)s.burst) }
                : new ParticleSystem.Burst[0]);

            var sh = ps.shape;
            sh.enabled = s.shapeOn;
            sh.shapeType = s.shape;
            sh.radius = s.radius;
            sh.angle = s.angle;
            sh.radiusThickness = s.thickness;
            sh.rotation = s.shapeRot;
            sh.scale = s.box;

            if (s.velocity != Vector3.zero || s.orbitalY != 0f || s.radial != 0f)
            {
                var vol = ps.velocityOverLifetime;
                vol.enabled = true;
                vol.space = ParticleSystemSimulationSpace.Local;
                vol.x = s.velocity.x; vol.y = s.velocity.y; vol.z = s.velocity.z;
                vol.orbitalX = 0f; vol.orbitalY = s.orbitalY; vol.orbitalZ = 0f;
                vol.radial = s.radial;
            }
            if (s.drag > 0f)
            {
                var lim = ps.limitVelocityOverLifetime;
                lim.enabled = true;
                lim.limit = 100f;
                lim.dampen = 0f;
                lim.drag = s.drag;
                lim.multiplyDragByParticleSize = false;
                lim.multiplyDragByParticleVelocity = true;
            }
            if (s.noise > 0f)
            {
                var n = ps.noise;
                n.enabled = true;
                n.strength = s.noise;
                n.frequency = s.noiseFreq;
                n.scrollSpeed = 0.3f;
                n.damping = true;
                n.quality = ParticleSystemNoiseQuality.Low;
            }

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            float fin = Mathf.Clamp(s.fadeIn, 0.02f, 0.5f), fout = Mathf.Clamp(s.fadeOut, fin + 0.02f, 0.98f);
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fin), new GradientAlphaKey(1f, fout), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);

            if (!Mathf.Approximately(s.sizeFrom, 1f) || !Mathf.Approximately(s.sizeTo, 1f))
            {
                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                float m = Mathf.Max(s.sizeFrom, s.sizeTo);
                sol.size = new ParticleSystem.MinMaxCurve(m, AnimationCurve.EaseInOut(0f, s.sizeFrom / m, 1f, s.sizeTo / m));
            }

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = s.mat;
            r.renderMode = s.stretch > 0f ? ParticleSystemRenderMode.Stretch : s.render;
            r.alignment = ParticleSystemRenderSpace.Facing; // faces the eye position – does not swim when the head rolls
            r.allowRoll = false;
            if (s.stretch > 0f)
            {
                r.lengthScale = s.stretch;
                r.velocityScale = 0.04f;
                r.cameraVelocityScale = 0f; // head movement in VR must not smear the sparks
            }
            r.minParticleSize = 0f;
            r.maxParticleSize = 0.2f;       // never more than 20 % of the view, even right in front of the eyes
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.sortMode = ParticleSystemSortMode.None;
            GameObjectUtility.SetStaticEditorFlags(go, 0);
            return ps;
        }

        static ParticleFeedback SavePrefab(string name, params Fx[] systems)
        {
            var root = new GameObject(name);
            foreach (var s in systems) Build(s, root.transform);
            var fb = root.AddComponent<ParticleFeedback>();
            fb.systems = root.GetComponentsInChildren<ParticleSystem>(true);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{k_FxPrefabs}/{name}.prefab");
            Object.DestroyImmediate(root);
            return prefab.GetComponent<ParticleFeedback>();
        }

        static void CreateParticlePrefabs(FxAssets a, float dartWindUp, float doorDuration)
        {
            // --- Altar socket: "the altar is listening" – a vortex of sand whirls up while a held amulet hovers over it.
            //     Identical for every amulet (the Pharaoh's seal too): the altar gives nothing away before you commit.
            a.socketBeckon = SavePrefab("FX_SocketBeckon",
                new Fx { name = "Sand_Vortex", mat = a.sand, loop = true, duration = 2f, rate = 55f, life = V(1.0f, 1.6f), speed = V(0f, 0f),
                         size = V(0.008f, 0.02f), c0 = k_SandLight, c1 = k_Sand, shape = ParticleSystemShapeType.Circle, radius = 0.17f,
                         thickness = 0.15f, shapeRot = k_Flat, velocity = new Vector3(0f, 0.16f, 0f), orbitalY = 4.5f, radial = -0.08f,
                         noise = 0.04f, fadeIn = 0.15f, fadeOut = 0.7f, sizeTo = 0.6f, max = 100 },
                new Fx { name = "Dust_Swirl", mat = a.dust, loop = true, duration = 2f, rate = 6f, life = V(1.2f, 1.8f), speed = V(0f, 0f),
                         size = V(0.05f, 0.1f), c0 = A(k_Sand, 0.18f), c1 = A(k_SandDark, 0.14f), shape = ParticleSystemShapeType.Circle, radius = 0.12f,
                         shapeRot = k_Flat, velocity = new Vector3(0f, 0.08f, 0f), orbitalY = 3f, fadeIn = 0.25f, fadeOut = 0.6f,
                         sizeFrom = 0.6f, sizeTo = 1.4f, max = 14 },
                new Fx { name = "Motes_Knowledge", mat = a.additive, loop = true, duration = 2f, rate = 5f, life = V(1.5f, 2.2f), speed = V(0f, 0f),
                         size = V(0.006f, 0.012f), c0 = k_Knowledge, c1 = k_Gold, shape = ParticleSystemShapeType.Circle, radius = 0.14f,
                         shapeRot = k_Flat, velocity = new Vector3(0f, 0.1f, 0f), orbitalY = 2.5f, fadeIn = 0.25f, fadeOut = 0.6f, max = 14 });

            // --- Correct god laid down: blue sparks of the Knowledge, a ring of gold dust, a ring of light on the plate
            a.socketAccept = SavePrefab("FX_SocketAccept",
                new Fx { name = "Sparks_Knowledge", mat = a.additive, burst = 32, life = V(0.6f, 1.2f), speed = V(0.5f, 1.3f), size = V(0.008f, 0.018f),
                         c0 = k_Knowledge, c1 = k_KnowledgeWhite, gravity = -0.12f, shape = ParticleSystemShapeType.Cone, angle = 30f, radius = 0.08f,
                         shapeRot = k_Up, drag = 1.8f, noise = 0.2f, noiseFreq = 2f, stretch = 2.2f, fadeIn = 0.05f, fadeOut = 0.5f, sizeTo = 0.3f },
                new Fx { name = "Dust_Gold", mat = a.dust, burst = 22, life = V(1.0f, 1.6f), speed = V(0.12f, 0.3f), size = V(0.02f, 0.04f),
                         c0 = A(k_Gold, 0.75f), c1 = A(k_GoldDeep, 0.6f), gravity = -0.02f, shape = ParticleSystemShapeType.Circle, radius = 0.14f,
                         thickness = 0f, shapeRot = k_Flat, drag = 2.5f, fadeIn = 0.1f, fadeOut = 0.5f, sizeFrom = 0.6f, sizeTo = 1.3f, max = 32 },
                new Fx { name = "Ring_Covenant", mat = a.ring, pos = new Vector3(0f, 0.005f, 0f), burst = 1, life = V(0.8f, 0.8f), speed = V(0f, 0f),
                         size = V(0.2f, 0.2f), c0 = k_Knowledge, c1 = k_KnowledgeWhite, shapeOn = false, render = ParticleSystemRenderMode.HorizontalBillboard,
                         fadeIn = 0.05f, fadeOut = 0.3f, sizeFrom = 0.5f, sizeTo = 1.8f, max = 2 });

            // --- A god in a foreign socket (the warning): blood-red sand bursts out, embers of the gods' wrath, a red ring
            a.socketReject = SavePrefab("FX_SocketReject",
                new Fx { name = "Sand_Blood", mat = a.sand, burst = 42, life = V(0.7f, 1.3f), speed = V(0.6f, 1.5f), size = V(0.008f, 0.022f),
                         c0 = k_Blood, c1 = new Color(0.62f, 0.2f, 0.1f), gravity = 1.1f, shape = ParticleSystemShapeType.Cone, angle = 55f, radius = 0.08f,
                         shapeRot = k_Up, drag = 1.2f, fadeIn = 0.02f, fadeOut = 0.7f, sizeTo = 0.8f, max = 64 },
                new Fx { name = "Embers_Wrath", mat = a.additive, burst = 14, life = V(0.4f, 0.8f), speed = V(0.8f, 1.8f), size = V(0.006f, 0.014f),
                         c0 = k_BloodBright, c1 = new Color(1f, 0.45f, 0.2f), gravity = 0.3f, shape = ParticleSystemShapeType.Cone, angle = 40f,
                         radius = 0.06f, shapeRot = k_Up, drag = 1.5f, stretch = 2.5f, max = 20 },
                new Fx { name = "Ring_Wrath", mat = a.ring, pos = new Vector3(0f, 0.005f, 0f), burst = 1, life = V(0.5f, 0.5f), speed = V(0f, 0f),
                         size = V(0.22f, 0.22f), c0 = new Color(0.9f, 0.12f, 0.06f), c1 = new Color(0.9f, 0.12f, 0.06f), shapeOn = false,
                         render = ParticleSystemRenderMode.HorizontalBillboard, fadeIn = 0.03f, fadeOut = 0.3f, sizeFrom = 0.6f, sizeTo = 1.6f, max = 2 });

            // --- The Pharaoh's seal: ordinary sand, as if the altar accepted it – the darts answer a heartbeat later
            a.socketSettle = SavePrefab("FX_SocketSettle",
                new Fx { name = "Sand_Settle", mat = a.sand, burst = 30, life = V(0.6f, 1.1f), speed = V(0.15f, 0.45f), size = V(0.008f, 0.02f),
                         c0 = k_SandLight, c1 = k_Sand, gravity = 0.8f, shape = ParticleSystemShapeType.Circle, radius = 0.12f, thickness = 0f,
                         shapeRot = k_Flat, drag = 1.5f, fadeIn = 0.02f, fadeOut = 0.7f, max = 40 },
                new Fx { name = "Dust_Settle", mat = a.dust, burst = 6, life = V(1.0f, 1.6f), speed = V(0.05f, 0.15f), size = V(0.06f, 0.12f),
                         c0 = A(k_Sand, 0.2f), c1 = A(k_SandDark, 0.15f), gravity = -0.01f, shape = ParticleSystemShapeType.Circle, radius = 0.1f,
                         shapeRot = k_Flat, fadeIn = 0.1f, fadeOut = 0.5f, sizeFrom = 0.6f, sizeTo = 1.5f, max = 8 });

            // --- Dart slit: sand trickles out during the wind-up, a puff when the darts leave (shape = the 26 cm slit)
            a.dartDust = SavePrefab("FX_DartSlitDust",
                new Fx { name = "Sand_Trickle", mat = a.sand, duration = dartWindUp + 0.05f, rate = 16f, burst = 10, burstTime = dartWindUp,
                         life = V(0.8f, 1.3f), speed = V(0.05f, 0.25f), size = V(0.008f, 0.02f), c0 = A(k_Sand, 0.9f), c1 = k_SandDark, gravity = 0.9f,
                         shape = ParticleSystemShapeType.Box, box = new Vector3(0.26f, 0.025f, 0.01f), drag = 0.5f, fadeIn = 0.05f, fadeOut = 0.7f, max = 30 });
            // … and a thin trickle all through the grace period: the mechanism in the walls is stirring
            a.dartWarning = SavePrefab("FX_DartSlitWarning",
                new Fx { name = "Sand_Stirring", mat = a.sand, loop = true, duration = 1f, rate = 8f, life = V(0.8f, 1.2f), speed = V(0.02f, 0.12f),
                         size = V(0.007f, 0.016f), c0 = A(k_Sand, 0.9f), c1 = k_SandDark, gravity = 0.9f, shape = ParticleSystemShapeType.Box,
                         box = new Vector3(0.26f, 0.025f, 0.01f), fadeIn = 0.05f, fadeOut = 0.7f, max = 16 });

            // --- Monolith door: a curtain of sand + two thick streams from the lintel, drifting dust puffs, dust at the floor
            float pour = Mathf.Max(1f, doorDuration - 0.5f);
            var fade = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.6f, 0.7f), new Keyframe(1f, 0.25f));
            a.doorSandfall = SavePrefab("FX_DoorSandfall",
                new Fx { name = "Sand_Curtain", mat = a.sand, duration = pour, rate = 190f, rateCurve = fade, life = V(0.8f, 0.95f), speed = V(0f, 0f),
                         size = V(0.012f, 0.034f), c0 = k_Sand, c1 = k_SandDark, gravity = 1f, shape = ParticleSystemShapeType.Box,
                         box = new Vector3(2.9f, 0.02f, 0.1f), noise = 0.06f, fadeIn = 0.05f, fadeOut = 0.85f, max = 200 },
                new Fx { name = "Sand_Stream_W", mat = a.sand, pos = new Vector3(-1.38f, 0f, 0f), duration = pour, rate = 45f, rateCurve = fade,
                         life = V(0.8f, 0.95f), speed = V(0f, 0.05f), size = V(0.015f, 0.04f), c0 = k_SandLight, c1 = k_Sand, gravity = 1f,
                         shape = ParticleSystemShapeType.Box, box = new Vector3(0.12f, 0.02f, 0.06f), fadeIn = 0.05f, fadeOut = 0.85f, max = 60 },
                new Fx { name = "Sand_Stream_E", mat = a.sand, pos = new Vector3(1.38f, 0f, 0f), duration = pour, rate = 45f, rateCurve = fade,
                         life = V(0.8f, 0.95f), speed = V(0f, 0.05f), size = V(0.015f, 0.04f), c0 = k_SandLight, c1 = k_Sand, gravity = 1f,
                         shape = ParticleSystemShapeType.Box, box = new Vector3(0.12f, 0.02f, 0.06f), fadeIn = 0.05f, fadeOut = 0.85f, max = 60 },
                new Fx { name = "Dust_Puffs", mat = a.dust, pos = new Vector3(0f, -0.1f, 0f), duration = pour, rate = 9f, life = V(1.6f, 2.6f),
                         speed = V(0.04f, 0.16f), size = V(0.12f, 0.3f), c0 = A(k_Sand, 0.2f), c1 = A(k_SandDark, 0.14f), gravity = 0.04f,
                         shape = ParticleSystemShapeType.Box, box = new Vector3(2.8f, 0.05f, 0.1f), shapeRot = k_Back, noise = 0.05f, noiseFreq = 0.6f,
                         fadeIn = 0.2f, fadeOut = 0.55f, sizeFrom = 0.5f, sizeTo = 1.6f, max = 30 },
                new Fx { name = "Dust_Cloud", mat = a.dust, pos = new Vector3(0f, -3.85f, -0.1f), duration = pour, rate = 5f, life = V(2.6f, 3.6f),
                         speed = V(0.05f, 0.18f), size = V(0.35f, 0.8f), c0 = A(k_Sand, 0.16f), c1 = A(k_SandDark, 0.12f), gravity = -0.01f,
                         shape = ParticleSystemShapeType.Box, box = new Vector3(2.7f, 0.05f, 0.1f), shapeRot = k_Back,
                         fadeIn = 0.3f, fadeOut = 0.6f, sizeFrom = 0.6f, sizeTo = 1.4f, max = 20 });

            // --- Rysunek Pośrednika: aura of the Knowledge (local space – follows the floating ball)
            a.artifactAura = SavePrefab("FX_ArtifactAura",
                new Fx { name = "Motes_Knowledge", mat = a.additive, loop = true, duration = 3f, rate = 7f, life = V(2.4f, 3.4f), speed = V(0f, 0f),
                         size = V(0.006f, 0.013f), c0 = k_Knowledge, c1 = k_KnowledgeWhite, localSim = true, shape = ParticleSystemShapeType.Sphere,
                         radius = 0.22f, thickness = 0f, orbitalY = 0.8f, radial = 0.015f, noise = 0.02f, fadeIn = 0.3f, fadeOut = 0.6f, max = 28 });

            // --- … sand slides off its cradle while it rises (4 s, as long as the Awakening clip)
            a.artifactAwaken = SavePrefab("FX_ArtifactAwaken",
                new Fx { name = "Sand_Pour", mat = a.sand, duration = 4f, rate = 14f, life = V(0.6f, 1.0f), speed = V(0.02f, 0.08f), size = V(0.006f, 0.014f),
                         c0 = k_Sand, c1 = A(k_Gold, 0.9f), gravity = 0.8f, shape = ParticleSystemShapeType.Circle, radius = 0.12f, thickness = 0.3f,
                         shapeRot = k_Flat, fadeIn = 0.05f, fadeOut = 0.7f, max = 40 },
                new Fx { name = "Sparks_Rise", mat = a.additive, duration = 4f, rate = 6f, life = V(1.2f, 1.8f), speed = V(0.05f, 0.15f), size = V(0.006f, 0.012f),
                         c0 = k_Knowledge, c1 = k_KnowledgeWhite, gravity = -0.05f, shape = ParticleSystemShapeType.Circle, radius = 0.15f,
                         shapeRot = k_Flat, fadeIn = 0.2f, fadeOut = 0.6f, max = 20 });

            // --- … and flashes when the player takes it
            a.artifactTaken = SavePrefab("FX_ArtifactTaken",
                new Fx { name = "Burst_Knowledge", mat = a.additive, burst = 40, life = V(0.5f, 1.0f), speed = V(0.6f, 1.6f), size = V(0.008f, 0.018f),
                         c0 = k_Knowledge, c1 = k_KnowledgeWhite, shape = ParticleSystemShapeType.Sphere, radius = 0.14f, thickness = 0f,
                         drag = 2.2f, stretch = 1.8f, fadeIn = 0.03f, fadeOut = 0.5f, max = 48 });
        }

        /// <summary>Fresh instance of an FX prefab under <paramref name="parent"/> (an old one with the same name is replaced).</summary>
        static ParticleFeedback PlaceFx(ParticleFeedback prefab, Transform parent, Vector3 worldPos, Quaternion worldRot)
        {
            for (var old = parent.Find(prefab.name); old != null; old = parent.Find(prefab.name)) Object.DestroyImmediate(old.gameObject);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject, parent);
            go.transform.SetPositionAndRotation(worldPos, worldRot);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            return go.GetComponent<ParticleFeedback>();
        }

        // ================================================================== animation clips & controllers

        static AnimationClip Clip(string folder, string name)
        {
            string path = $"{folder}/{name}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip { name = name, frameRate = 30f };
                AssetDatabase.CreateAsset(clip, path);
            }
            else clip.ClearCurves();
            return clip;
        }

        static void FinishClip(AnimationClip clip, bool loop)
        {
            var settings = AnimationUtility.GetAnimationClipSettings(clip); // after the curves – stopTime is taken from them
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
        }

        static void Bind(AnimationClip clip, string path, Type type, string property, AnimationCurve curve) =>
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, type, property), curve);

        /// <summary>Keys with flat tangents – between two keys the value eases in and out like a sine.</summary>
        static AnimationCurve Ease(params float[] timeValue)
        {
            var keys = new Keyframe[timeValue.Length / 2];
            for (int i = 0; i < keys.Length; i++) keys[i] = new Keyframe(timeValue[i * 2], timeValue[i * 2 + 1], 0f, 0f);
            return new AnimationCurve(keys);
        }

        /// <summary>Keys with smooth (clamped auto) tangents – an irregular, organic line through the values (fire).</summary>
        static AnimationCurve Organic(params float[] timeValue)
        {
            var c = new AnimationCurve();
            for (int i = 0; i + 1 < timeValue.Length; i += 2) c.AddKey(timeValue[i], timeValue[i + 1]);
            for (int i = 0; i < c.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(c, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(c, i, AnimationUtility.TangentMode.ClampedAuto);
            }
            return c;
        }

        static void LocalPosition(AnimationClip clip, string path, AnimationCurve y, float length)
        {
            Bind(clip, path, typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0f, length, 0f));
            Bind(clip, path, typeof(Transform), "m_LocalPosition.y", y);
            Bind(clip, path, typeof(Transform), "m_LocalPosition.z", AnimationCurve.Constant(0f, length, 0f));
        }

        static void LocalEuler(AnimationClip clip, string path, AnimationCurve x, AnimationCurve y, AnimationCurve z)
        {
            Bind(clip, path, typeof(Transform), "localEulerAnglesRaw.x", x);
            Bind(clip, path, typeof(Transform), "localEulerAnglesRaw.y", y);
            Bind(clip, path, typeof(Transform), "localEulerAnglesRaw.z", z);
        }

        static AnimatorController NewController(string path)
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null) AssetDatabase.DeleteAsset(path);
            return AnimatorController.CreateAnimatorControllerAtPath(path);
        }

        static AnimatorStateTransition Transition(AnimatorState from, AnimatorState to, float duration, bool exitTime)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = exitTime;
            if (exitTime) t.exitTime = 1f;
            t.hasFixedDuration = true;
            t.duration = duration;
            return t;
        }

        /// <summary>
        /// AC_RysunekPosrednika. Paths are relative to Artifact_Levitation: "Float" bobs / rises / sways, "Float/Spin" turns.
        /// </summary>
        static AnimatorController CreateArtifactController()
        {
            // Dormant: hovers 3–8 cm above the cradle and sways ±2.5° (4 s) – clearly levitating, never touching the ring
            var dormant = Clip(k_AnimArtifact, "AN_Rysunek_Dormant");
            LocalPosition(dormant, "Float", Ease(0f, 0.03f, 2f, 0.08f, 4f, 0.03f), 4f);
            LocalEuler(dormant, "Float", Ease(0f, 2.5f, 2f, -2.5f, 4f, 2.5f), AnimationCurve.Constant(0f, 4f, 0f), Ease(0f, -1.5f, 2f, 1.5f, 4f, -1.5f));
            FinishClip(dormant, true);

            // Awakening: rises to 20 cm in 4 s (ease in-out) – plays while the monolith door sinks
            var awaken = Clip(k_AnimArtifact, "AN_Rysunek_Awakening");
            LocalPosition(awaken, "Float", Ease(0f, 0.055f, 4f, 0.20f), 4f);
            LocalEuler(awaken, "Float", AnimationCurve.Constant(0f, 4f, 0f), AnimationCurve.Constant(0f, 4f, 0f), AnimationCurve.Constant(0f, 4f, 0f));
            FinishClip(awaken, false);

            // Awakened: hovers there, bobbing 6 cm with a wider sway (4 s)
            var awakened = Clip(k_AnimArtifact, "AN_Rysunek_Awakened");
            LocalPosition(awakened, "Float", Ease(0f, 0.20f, 2f, 0.26f, 4f, 0.20f), 4f);
            LocalEuler(awakened, "Float", Ease(0f, 3f, 2f, -3f, 4f, 3f), AnimationCurve.Constant(0f, 4f, 0f), Ease(0f, -2f, 2f, 2f, 4f, -2f));
            FinishClip(awakened, true);

            // Spin: one full turn of the engraved ball in 12 s (linear, loops seamlessly 360° = 0°)
            var spin = Clip(k_AnimArtifact, "AN_Rysunek_Spin");
            LocalEuler(spin, "Float/Spin", AnimationCurve.Constant(0f, 12f, 0f), AnimationCurve.Linear(0f, 0f, 12f, 360f), AnimationCurve.Constant(0f, 12f, 0f));
            FinishClip(spin, true);

            var ctrl = NewController($"{k_AnimArtifact}/AC_RysunekPosrednika.controller");
            ctrl.AddParameter("Awaken", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "SpinSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            ctrl.AddLayer("Spin");
            var layers = ctrl.layers;
            layers[0].name = "Float";
            layers[1].defaultWeight = 1f;
            ctrl.layers = layers;

            var sm = ctrl.layers[0].stateMachine;
            var sDormant = sm.AddState("Dormant", new Vector3(300f, 0f));
            var sAwakening = sm.AddState("Awakening", new Vector3(300f, 100f));
            var sAwakened = sm.AddState("Awakened", new Vector3(300f, 200f));
            sDormant.motion = dormant; sAwakening.motion = awaken; sAwakened.motion = awakened;
            sm.defaultState = sDormant;
            Transition(sDormant, sAwakening, 0.6f, false).AddCondition(AnimatorConditionMode.If, 0f, "Awaken");
            Transition(sAwakening, sAwakened, 0.25f, true);

            var sSpin = ctrl.layers[1].stateMachine.AddState("Spin", new Vector3(300f, 0f));
            sSpin.motion = spin;
            sSpin.speedParameterActive = true;
            sSpin.speedParameter = "SpinSpeed";
            ctrl.layers[1].stateMachine.defaultState = sSpin;

            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        static readonly string[] k_SealParts =
        {
            "Seal_Covenant",
            "Seal_Ray_0", "Seal_Ray_1", "Seal_Ray_2", "Seal_Ray_3",
            "Seal_GodPlate_0", "Seal_GodPlate_1", "Seal_GodPlate_2", "Seal_GodPlate_3",
        };

        static void Emission(AnimationClip clip, string path, AnimationCurve r, AnimationCurve g, AnimationCurve b)
        {
            Bind(clip, path, typeof(MeshRenderer), "material._EmissionColor.r", r);
            Bind(clip, path, typeof(MeshRenderer), "material._EmissionColor.g", g);
            Bind(clip, path, typeof(MeshRenderer), "material._EmissionColor.b", b);
            Bind(clip, path, typeof(MeshRenderer), "material._EmissionColor.a", AnimationCurve.Constant(0f, Mathf.Max(r.keys.Last().time, 0.5f), 1f));
        }

        static void EmissionConst(AnimationClip clip, string path, Color c) =>
            Emission(clip, path, AnimationCurve.Constant(0f, 0.5f, c.r), AnimationCurve.Constant(0f, 0.5f, c.g), AnimationCurve.Constant(0f, 0.5f, c.b));

        /// <summary>Emission over time through the given (time, colour) keys, linear in between.</summary>
        static void EmissionKeys(AnimationClip clip, string path, params (float t, Color c)[] keys)
        {
            AnimationCurve Ch(Func<Color, float> f)
            {
                var c = new AnimationCurve(keys.Select(k => new Keyframe(k.t, f(k.c))).ToArray());
                for (int i = 0; i < c.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(c, i, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(c, i, AnimationUtility.TangentMode.Linear);
                }
                return c;
            }
            Emission(clip, path, Ch(c => c.r), Ch(c => c.g), Ch(c => c.b));
        }

        /// <summary>
        /// AC_CovenantSeal – Animator on the Slab, paths = its children. Emission is animated through the renderer
        /// ("material._EmissionColor"), which Unity applies as a MaterialPropertyBlock: no material instances.
        /// </summary>
        static AnimatorController CreateSealController()
        {
            var dim = new Color(0.015f, 0.02f, 0.03f);
            var ray = k_Knowledge * 2.2f;
            var plate = k_Knowledge * 1.4f;
            var red = new Color(0.9f, 0.1f, 0.05f);

            var progressClips = new AnimationClip[5];
            for (int n = 0; n <= 4; n++)
            {
                var clip = Clip(k_AnimSeal, $"AN_Seal_{n}");
                EmissionConst(clip, "Seal_Covenant", n == 0 ? dim : k_Knowledge * (0.15f + 0.17f * n));
                for (int i = 0; i < 4; i++)
                {
                    bool lit = Array.IndexOf(k_RayOrder, i) < n;
                    EmissionConst(clip, $"Seal_Ray_{i}", lit ? ray : dim);
                    EmissionConst(clip, $"Seal_GodPlate_{i}", lit ? plate : dim);
                }
                FinishClip(clip, true);
                progressClips[n] = clip;
            }

            // Warning: the whole seal throbs red (0.8 s; the state speed "Urgency" makes it faster towards the end)
            var warning = Clip(k_AnimSeal, "AN_Seal_Warning");
            foreach (var part in k_SealParts)
                EmissionKeys(warning, part, (0f, red * 0.35f), (0.4f, red * 2.2f), (0.8f, red * 0.35f));
            FinishClip(warning, true);

            // Mistake: one flare of blood red (no strobing), then the seal goes dark
            var mistake = Clip(k_AnimSeal, "AN_Seal_Mistake");
            foreach (var part in k_SealParts)
                EmissionKeys(mistake, part, (0f, red * 1.5f), (0.25f, red * 3f), (1.8f, dim));
            FinishClip(mistake, false);

            // Solved: blue → golden flare → steady gold while the door sinks
            var solved = Clip(k_AnimSeal, "AN_Seal_Solved");
            foreach (var part in k_SealParts)
            {
                bool isPlate = part.StartsWith("Seal_GodPlate");
                EmissionKeys(solved, part, (0f, isPlate ? plate : ray), (0.6f, k_Gold * 5f), (3.5f, k_Gold * (isPlate ? 1.2f : 1.6f)));
            }
            FinishClip(solved, false);

            var ctrl = NewController($"{k_AnimSeal}/AC_CovenantSeal.controller");
            ctrl.AddParameter("Progress", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Mistake", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Solved", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Warning", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "Urgency", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

            var sProgress = ctrl.CreateBlendTreeInController("Progress", out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Progress";
            tree.useAutomaticThresholds = false;
            for (int n = 0; n <= 4; n++) tree.AddChild(progressClips[n], n);
            foreach (var blend in ctrl.parameters.Where(x => x.name == "Blend").ToArray()) ctrl.RemoveParameter(blend); // added by CreateBlendTreeInController

            var sm = ctrl.layers[0].stateMachine;
            var sWarning = sm.AddState("Warning", new Vector3(550f, -120f));
            var sMistake = sm.AddState("Mistake", new Vector3(550f, 0f));
            var sSolved = sm.AddState("Solved", new Vector3(550f, 120f));
            sWarning.motion = warning;
            sWarning.speedParameterActive = true;
            sWarning.speedParameter = "Urgency";
            sMistake.motion = mistake;
            sSolved.motion = solved;
            sm.defaultState = sProgress;

            Transition(sProgress, sWarning, 0.15f, false).AddCondition(AnimatorConditionMode.If, 0f, "Warning");
            Transition(sWarning, sProgress, 0.4f, false).AddCondition(AnimatorConditionMode.IfNot, 0f, "Warning");
            var any = sm.AddAnyStateTransition(sMistake);
            any.hasExitTime = false;
            any.hasFixedDuration = true;
            any.duration = 0.05f;
            any.canTransitionToSelf = false;
            any.AddCondition(AnimatorConditionMode.If, 0f, "Mistake");
            Transition(sMistake, sProgress, 0.4f, true);
            Transition(sProgress, sSolved, 0.25f, false).AddCondition(AnimatorConditionMode.If, 0f, "Solved");

            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        /// <summary>
        /// AC_Fire – on every fire light. The clips animate FireFlicker's multipliers (path "" = the light itself), so one
        /// controller fits torches and braziers of every size and brightness.
        /// </summary>
        static AnimatorController CreateFireController()
        {
            var t = typeof(FireFlicker);

            // Burn: ±8 % light (as Sprint 3), the flame stretches and squats, sways a little; irregular keys = no visible beat
            var burn = Clip(k_AnimFire, "AN_Fire_Burn");
            Bind(burn, "", t, "flicker", Organic(0f, 1f, 0.25f, 0.94f, 0.5f, 1.05f, 0.8f, 0.97f, 1.1f, 1.08f, 1.4f, 0.92f, 1.75f, 1.03f,
                                                  2.1f, 0.95f, 2.45f, 1.06f, 2.75f, 0.97f, 3f, 1f));
            Bind(burn, "", t, "height", Organic(0f, 1f, 0.3f, 1.07f, 0.7f, 0.95f, 1.0f, 1.04f, 1.5f, 0.93f, 1.9f, 1.06f, 2.4f, 0.97f, 3f, 1f));
            Bind(burn, "", t, "lean", Organic(0f, 0f, 0.8f, 3f, 1.6f, -2f, 2.3f, 2.5f, 3f, 0f));
            Bind(burn, "", t, "drift", Organic(0f, 0f, 1f, 0.25f, 2f, -0.2f, 3f, 0f));
            FinishClip(burn, true);

            // Gust: the flame ducks and bends away from the door (28°), flares up, wavers and settles in 2.6 s.
            // The light dips to 55 % and rises to 130 % – a few slow waves, nowhere near a strobe.
            var gust = Clip(k_AnimFire, "AN_Fire_Gust");
            Bind(gust, "", t, "flicker", Organic(0f, 1f, 0.15f, 0.55f, 0.35f, 1.3f, 0.6f, 0.7f, 0.9f, 1.18f, 1.3f, 0.85f, 1.8f, 1.07f, 2.6f, 1f));
            Bind(gust, "", t, "height", Organic(0f, 1f, 0.15f, 0.6f, 0.4f, 1.25f, 0.8f, 0.85f, 1.3f, 1.1f, 2.6f, 1f));
            Bind(gust, "", t, "lean", Organic(0f, 0f, 0.2f, 28f, 0.6f, 12f, 1.0f, 20f, 1.6f, 6f, 2.6f, 0f));
            Bind(gust, "", t, "drift", Organic(0f, 0f, 0.2f, 1f, 0.8f, 0.4f, 1.4f, 0.7f, 2.6f, 0f));
            FinishClip(gust, false);

            var ctrl = NewController($"{k_AnimFire}/AC_Fire.controller");
            ctrl.AddParameter("Gust", AnimatorControllerParameterType.Trigger);
            var sm = ctrl.layers[0].stateMachine;
            var sBurn = sm.AddState("Burn", new Vector3(300f, 0f));
            var sGust = sm.AddState("Gust", new Vector3(300f, 120f));
            sBurn.motion = burn;
            sGust.motion = gust;
            sm.defaultState = sBurn;
            Transition(sBurn, sGust, 0.12f, false).AddCondition(AnimatorConditionMode.If, 0f, "Gust");
            Transition(sGust, sBurn, 0.4f, true);
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        // ================================================================== scene: sockets, trap, door, HUD

        static int SetupSockets(PuzzleController puzzle, FxAssets a)
        {
            int n = 0;
            foreach (var socket in puzzle.GetComponentsInChildren<AmuletSocket>(true))
            {
                var go = socket.gameObject;
                if (go.GetComponent<AmuletOnlyFilter>() == null) go.AddComponent<AmuletOnlyFilter>();
                var fb = go.GetComponent<SocketFeedback>();
                if (fb == null) fb = go.AddComponent<SocketFeedback>();

                // Ghost preview: the held amulet's mesh is drawn where it will lie (blue), red when the socket is taken
                var xr = socket.GetComponent<XRSocketInteractor>();
                xr.showInteractableHoverMeshes = true;
                xr.interactableHoverMeshMaterial = a.ghost;
                xr.interactableCantHoverMeshMaterial = a.ghostBlocked;
                xr.interactableHoverScale = 1f;
                EditorUtility.SetDirty(xr);

                var t = socket.transform;
                var plate = t.position + Vector3.down * 0.022f; // top of the socket plate
                fb.beckonFx = PlaceFx(a.socketBeckon, t, plate, Quaternion.identity);
                fb.acceptFx = PlaceFx(a.socketAccept, t, plate, Quaternion.identity);
                fb.rejectFx = PlaceFx(a.socketReject, t, plate, Quaternion.identity);
                fb.settleFx = PlaceFx(a.socketSettle, t, plate, Quaternion.identity);
                EditorUtility.SetDirty(fb);
                n++;
            }
            if (puzzle.graceSeconds <= 0f) puzzle.graceSeconds = 4f;
            EditorUtility.SetDirty(puzzle);
            return n;
        }

        /// <summary>One ParticleFeedback under the trap that plays the same effect at all 12 slits at once.</summary>
        static ParticleFeedback SlitGroup(DartTrap trap, Transform slotsParent, DartSlot[] slots, ParticleFeedback prefab, string groupName)
        {
            foreach (var old in slotsParent.Cast<Transform>().Where(c => c.name.StartsWith(prefab.name)).ToArray()) Object.DestroyImmediate(old.gameObject);
            var systems = new List<ParticleSystem>();
            int i = 0;
            foreach (var slot in slots)
            {
                if (slot == null) continue;
                var from = slot.spawnPoint != null ? slot.spawnPoint : slot.transform;
                // the slot box itself is scaled (3 × 6 × 32 cm) – so the effect hangs from the group, not from the slot
                var fx = PlaceFx(prefab, slotsParent, from.position, from.rotation);
                fx.name = $"{prefab.name}_{i++:00}";
                systems.AddRange(fx.GetComponentsInChildren<ParticleSystem>(true));
            }

            var groupT = trap.transform.Find(groupName);
            if (groupT == null)
            {
                groupT = new GameObject(groupName).transform;
                groupT.SetParent(trap.transform, false);
            }
            var group = groupT.GetComponent<ParticleFeedback>();
            if (group == null) group = groupT.gameObject.AddComponent<ParticleFeedback>();
            group.systems = systems.ToArray();
            EditorUtility.SetDirty(group);
            return group;
        }

        static int SetupDartTrap(PuzzleController puzzle, DartTrap trap, FxAssets a)
        {
            if (trap == null) return 0;
            var slots = trap.slots != null && trap.slots.Length > 0 ? trap.slots : trap.GetComponentsInChildren<DartSlot>(true);
            var parent = slots.Length > 0 && slots[0] != null ? slots[0].transform.parent : trap.transform; // DartSlots group – unscaled

            var dust = SlitGroup(trap, parent, slots, a.dartDust, "FX_DartTrapDust");
            var stirring = SlitGroup(trap, parent, slots, a.dartWarning, "FX_DartTrapWarning");

            UnityEventTools.AddPersistentListener(puzzle.onMistake, new UnityAction(stirring.Stop));
            UnityEventTools.AddPersistentListener(puzzle.onMistake, new UnityAction(dust.Play));
            UnityEventTools.AddPersistentListener(puzzle.onWarning, new UnityAction(stirring.Play));
            UnityEventTools.AddPersistentListener(puzzle.onWarningCleared, new UnityAction(stirring.Stop));
            EditorUtility.SetDirty(puzzle);
            return dust.systems.Length;
        }

        static void SetupDoor(MonolithDoor door, FxAssets a)
        {
            var stone = door.slab != null ? door.slab.Find("SlabStone") : null;
            var b = stone != null ? stone.GetComponent<Renderer>().bounds : new Bounds(new Vector3(0f, 2.15f, 16.5f), new Vector3(3.3f, 4.3f, 0.5f));
            // falls from the lintel's lower edge (top of the 4 m opening), just in front of the slab's face
            var pos = new Vector3(b.center.x, 4.0f - 0.02f, b.min.z - 0.12f);
            var fx = PlaceFx(a.doorSandfall, door.transform, pos, Quaternion.identity);
            UnityEventTools.AddPersistentListener(door.onOpening, new UnityAction(fx.Play));
            EditorUtility.SetDirty(door);
        }

        /// <summary>The red notification of the grace period (Sprint 5 HUD).</summary>
        static void SetupWarningHud(PuzzleController puzzle)
        {
            var hud = Object.FindFirstObjectByType<ObjectiveHud>(FindObjectsInactive.Include);
            if (hud == null) return;
            UnityEventTools.AddPersistentListener(puzzle.onWarning, new UnityAction(hud.OnPuzzleWarning));
            UnityEventTools.AddPersistentListener(puzzle.onWarningCleared, new UnityAction(hud.OnPuzzleWarningCleared));
            EditorUtility.SetDirty(puzzle);
        }

        static bool SetupSeal(PuzzleController puzzle, MonolithDoor door, FxAssets a)
        {
            var slab = door.slab;
            if (slab == null) return false;
            int found = 0;
            foreach (var part in k_SealParts)
            {
                var t = slab.Find(part);
                var r = t != null ? t.GetComponent<MeshRenderer>() : null;
                if (r == null) { SetupState.Log($"Sprint 6: seal part {part} not found on the Slab.", true); continue; }
                r.sharedMaterial = part.StartsWith("Seal_GodPlate") ? a.sealPlate : a.sealBronze;
                EditorUtility.SetDirty(r);
                found++;
            }

            var animator = slab.GetComponent<Animator>();
            if (animator == null) animator = slab.gameObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = a.sealController;
            animator.applyRootMotion = false;
            animator.updateMode = AnimatorUpdateMode.Normal;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // only material properties – cheap, and the seal is seen from afar
            var bridge = slab.GetComponent<CovenantSealAnimator>();
            if (bridge == null) bridge = slab.gameObject.AddComponent<CovenantSealAnimator>();
            bridge.puzzle = puzzle;
            EditorUtility.SetDirty(animator);
            EditorUtility.SetDirty(bridge);
            return found == k_SealParts.Length;
        }

        // ================================================================== scene: fires

        static int SetupFires(MonolithDoor door, FxAssets a)
        {
            var fires = new List<FireFlicker>();
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (light.type != LightType.Point || light.name.Contains("Candle")) continue; // the stele's candles gutter on their own
                var pulse = light.GetComponent<LightPulse>();
                var existing = light.GetComponent<FireFlicker>();
                if (existing == null && (pulse == null || pulse.mode != LightPulse.Mode.Flicker)) continue; // not a fire (e.g. Artifact_Glow)
                if (pulse != null) Object.DestroyImmediate(pulse);

                var fire = existing != null ? existing : light.gameObject.AddComponent<FireFlicker>();
                var animator = light.GetComponent<Animator>();
                if (animator == null) animator = light.gameObject.AddComponent<Animator>();
                animator.runtimeAnimatorController = a.fireController;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // no renderer on the light – would count as "invisible"

                // "Torch_W_Light" ↔ the prop "Torch_W" with its Flame_Placeholder
                string propName = light.name.EndsWith("_Light") ? light.name.Substring(0, light.name.Length - "_Light".Length) : light.name;
                var prop = FindByName(propName);
                var flame = prop != null ? prop.Find("Flame_Placeholder") : null;
                if (flame != null)
                {
                    // static batching would freeze the mesh – keep only the GI flags
                    var flags = GameObjectUtility.GetStaticEditorFlags(flame.gameObject) & ~StaticEditorFlags.BatchingStatic;
                    GameObjectUtility.SetStaticEditorFlags(flame.gameObject, flags);
                }
                fire.flame = flame;
                EditorUtility.SetDirty(fire);
                EditorUtility.SetDirty(animator);
                fires.Add(fire);
            }

            var gust = door.GetComponent<AirGust>();
            if (gust == null) gust = door.gameObject.AddComponent<AirGust>();
            gust.origin = door.slab != null ? door.slab : door.transform;
            gust.fires = fires.ToArray();
            EditorUtility.SetDirty(gust);
            UnityEventTools.AddPersistentListener(door.onOpening, new UnityAction(gust.Blow));
            EditorUtility.SetDirty(door);
            return fires.Count;
        }

        // ================================================================== scene: Rysunek Pośrednika

        static Transform FindByName(string name) =>
            Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).FirstOrDefault(t => t.name == name);

        static Transform Child(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t != null) return t;
            t = new GameObject(name).transform;
            t.SetParent(parent, false);
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            return t;
        }

        static bool SetupArtifact(MonolithDoor door, FxAssets a)
        {
            var artifact = FindByName(ArtifactName);
            if (artifact == null) { SetupState.Log("Sprint 6: Artifact_RysunekPosrednika not found.", true); return false; }

            // Pedestal_Altar / Artifact_Levitation (Animator) / Float (bob, rise, sway) / Spin (turn) / Artifact
            Transform lev;
            if (artifact.parent != null && artifact.parent.name == "Spin" && artifact.parent.parent != null && artifact.parent.parent.parent != null &&
                artifact.parent.parent.parent.name == LevitationName)
                lev = artifact.parent.parent.parent;
            else
            {
                var pedestal = artifact.parent;
                lev = Child(pedestal, LevitationName);
                lev.localPosition = artifact.localPosition;
                lev.localRotation = Quaternion.identity;
            }
            var floatT = Child(lev, "Float");
            var spinT = Child(floatT, "Spin");
            floatT.localPosition = Vector3.zero;
            spinT.localPosition = Vector3.zero;
            spinT.localRotation = Quaternion.identity;
            artifact.SetParent(spinT, true);
            artifact.localPosition = Vector3.zero;
            GameObjectUtility.SetStaticEditorFlags(lev.gameObject, 0);

            // The blue glow rises with the ball (direct light is real-time, so moving it needs no re-bake)
            var glow = FindByName("Artifact_Glow");
            if (glow != null && glow.parent != floatT) glow.SetParent(floatT, true);

            var animator = lev.GetComponent<Animator>();
            if (animator == null) animator = lev.gameObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = a.artifactController;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            var grab = artifact.GetComponent<XRGrabInteractable>();
            if (grab != null)
            {
                grab.retainTransformParent = false; // let go of it → it hangs where it was released, not back on the spinning pivot
                EditorUtility.SetDirty(grab);
            }

            var levitation = lev.GetComponent<ArtifactLevitation>();
            if (levitation == null) levitation = lev.gameObject.AddComponent<ArtifactLevitation>();
            levitation.artifact = grab;
            levitation.awakenedSpinSpeed = 1.8f;
            float ballRadius = 0.5f * artifact.lossyScale.y;
            levitation.auraFx = PlaceFx(a.artifactAura, floatT, floatT.position, Quaternion.identity);
            levitation.awakenFx = PlaceFx(a.artifactAwaken, lev, lev.position + Vector3.down * ballRadius, Quaternion.identity);
            levitation.takenFx = PlaceFx(a.artifactTaken, lev, lev.position, Quaternion.identity);
            EditorUtility.SetDirty(levitation);
            EditorUtility.SetDirty(animator);

            UnityEventTools.AddPersistentListener(door.onOpening, new UnityAction(levitation.Awaken));
            EditorUtility.SetDirty(door);
            return grab != null;
        }

        // ================================================================== amulets: precise grab

        static int SetupPreciseGrab()
        {
            int n = 0;
            foreach (var amulet in Object.FindObjectsByType<Amulet>(FindObjectsInactive.Include))
            {
                var grab = amulet.GetComponent<XRGrabInteractable>();
                if (grab == null) continue;
                grab.useDynamicAttach = true;        // taken exactly where the hand touches it – no jump into the palm
                grab.matchAttachPosition = true;
                grab.matchAttachRotation = true;
                grab.snapToColliderVolume = true;
                grab.attachEaseInTime = 0.15f;       // slides into the socket instead of teleporting there
                EditorUtility.SetDirty(grab);
                n++;
            }
            return n;
        }

        // ================================================================== ending

        static TextMeshProUGUI EndLabel(string name, Transform parent, string keyOrText, TMP_FontAsset font, Material mat, float size,
                                        Color color, float y, float height, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = k_UILayer;
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(1500f, height);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            if (mat != null) tmp.fontSharedMaterial = mat;
            bool isKey = Localization.Has(keyOrText);
            tmp.text = isKey ? Localization.Get(keyOrText, Language.English) : keyOrText;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.characterSpacing = spacing;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            if (isKey) go.AddComponent<LocalizedText>().key = keyOrText;
            return tmp;
        }

        static readonly string[] k_EndingLabels = { "Ornament", "Title", "Title2", "Subtitle", "Gods", "Thanks" };

        static bool SetupEnding(FxAssets a)
        {
            var gsm = Object.FindFirstObjectByType<GameStateManager>(FindObjectsInactive.Include);
            var cam = Camera.main != null ? Camera.main : Object.FindFirstObjectByType<Camera>(FindObjectsInactive.Include);
            if (gsm == null || cam == null) { SetupState.Log("Sprint 6: GameStateManager or Main Camera not found – ending skipped.", true); return false; }

            var interfaceRoot = FindByName("Interface");
            var parent = interfaceRoot != null ? interfaceRoot : gsm.transform.parent;
            var old = parent != null ? parent.Find("Ending") : null;
            // Keep what was added to the title by hand (e.g. Btn_Exit, 17.11): moved aside, re-attached to the new canvas
            var keep = new List<Transform>();
            var oldTitle = old != null ? old.Find("EndingTitle") : null;
            if (oldTitle != null)
                foreach (Transform c in oldTitle.Cast<Transform>().ToArray())
                    if (!k_EndingLabels.Contains(c.name)) { c.SetParent(null, false); keep.Add(c); }
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var oldFade = cam.transform.Find("EndingFade");
            if (oldFade != null) Object.DestroyImmediate(oldFade.gameObject);

            var root = new GameObject("Ending");
            root.transform.SetParent(parent, false);
            var ending = root.AddComponent<EndingSequence>();
            ending.viewCamera = cam;
            ending.titleLayer = k_UILayer;

            // Fade: an inside-out sphere 30 cm around the eyes, drawn last and over everything
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "EndingFade";
            Object.DestroyImmediate(sphere.GetComponent<Collider>());
            sphere.transform.SetParent(cam.transform, false);
            sphere.transform.localPosition = Vector3.zero;
            sphere.transform.localScale = Vector3.one * 0.6f;
            var sr = sphere.GetComponent<MeshRenderer>();
            sr.sharedMaterial = a.screenFade;
            sr.shadowCastingMode = ShadowCastingMode.Off;
            sr.receiveShadows = false;
            sr.lightProbeUsage = LightProbeUsage.Off;
            sr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            sr.enabled = false;
            GameObjectUtility.SetStaticEditorFlags(sphere, 0);
            ending.fadeSphere = sr;

            // Title in the void: world-space canvas 1600 × 900 units × 0.0012 = 1.9 × 1.1 m (placed at 2.4 m when shown)
            var canvasGo = new GameObject("EndingTitle", typeof(RectTransform));
            canvasGo.layer = k_UILayer;
            canvasGo.transform.SetParent(root.transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            var crt = (RectTransform)canvasGo.transform;
            crt.sizeDelta = new Vector2(1600f, 900f);
            crt.localScale = Vector3.one * 0.0012f;
            var group = canvasGo.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = true;     // buttons on the title (Btn_Exit) must take the controllers' rays
            group.blocksRaycasts = true;
            var raycaster = canvasGo.AddComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>();
            raycaster.ignoreReversedGraphics = true;
            var exitHandler = canvasGo.AddComponent<GameExitHandler>();

            var titleFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>($"{k_Fonts}/Cinzel SemiBold SDF.asset");
            var italicFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>($"{k_Fonts}/Cormorant Garamond Medium Italic SDF.asset");
            var glyphFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>($"{k_Fonts}/Legacies Hieroglyphs SDF.asset");
            var titleHalo = AssetDatabase.LoadAssetAtPath<Material>($"{k_UIMat}/MT_CinzelSemiBoldSDF_Halo.mat");
            var glyphHalo = AssetDatabase.LoadAssetAtPath<Material>($"{k_UIMat}/MT_LegaciesHieroglyphsSDF_Halo.mat");
            string ornament = string.Join("  ", new[] { 0xE005, 0xE006, 0xE007, 0xE006, 0xE005 }.Select(char.ConvertFromUtf32)); // Eye · ankh · scarab
            string gods = string.Join("   ", new[] { 0xE000, 0xE001, 0xE002, 0xE003 }.Select(char.ConvertFromUtf32));             // the four gods

            if (glyphFont != null) EndLabel("Ornament", canvasGo.transform, ornament, glyphFont, glyphHalo, 64, new Color(0.55f, 0.75f, 1f), 300f, 90f, 0f);
            EndLabel("Title", canvasGo.transform, "LEGACIES", titleFont, titleHalo, 170, k_TitleGold, 160f, 190f, 12f);
            EndLabel("Title2", canvasGo.transform, "OF THE SAND", titleFont, titleHalo, 86, k_TitleGold, 30f, 110f, 18f);
            EndLabel("Subtitle", canvasGo.transform, "end.subtitle", italicFont, null, 56, k_SandLight, -100f, 90f, 0f);
            if (glyphFont != null) EndLabel("Gods", canvasGo.transform, gods, glyphFont, glyphHalo, 54, new Color(0.55f, 0.75f, 1f, 0.85f), -210f, 80f, 0f);
            EndLabel("Thanks", canvasGo.transform, "end.thanks", titleFont, null, 34, A(k_SandLight, 0.7f), -320f, 60f, 10f);

            foreach (var c in keep)
            {
                c.SetParent(canvasGo.transform, false);
                foreach (var t in c.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = k_UILayer;
                // buttons that quit the game pointed at the GameExitHandler of the old canvas → point them at the new one
                foreach (var button in c.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                {
                    bool wasExit = false;
                    for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
                        if (button.onClick.GetPersistentTarget(i) == null && button.onClick.GetPersistentMethodName(i) == nameof(GameExitHandler.QuitGame))
                        {
                            UnityEventTools.RemovePersistentListener(button.onClick, i);
                            wasExit = true;
                        }
                    if (wasExit) UnityEventTools.AddPersistentListener(button.onClick, new UnityAction(exitHandler.QuitGame));
                    EditorUtility.SetDirty(button);
                }
            }

            ending.titleCanvas = canvas;
            ending.titleGroup = group;
            canvasGo.SetActive(false);
            EditorUtility.SetDirty(ending);

            for (int i = gsm.onGameCompleted.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                var t = gsm.onGameCompleted.GetPersistentTarget(i);
                if (t == null || t is EndingSequence) UnityEventTools.RemovePersistentListener(gsm.onGameCompleted, i);
            }
            UnityEventTools.AddPersistentListener(gsm.onGameCompleted, new UnityAction(ending.Play));
            EditorUtility.SetDirty(gsm);
            return a.screenFade != null && a.screenFade.shader != null && a.screenFade.shader.name == "Legacies/ScreenFade";
        }

        // ================================================================== helpers

        /// <summary>Removes persistent listeners of this builder (and broken ones) so a re-run does not duplicate them.</summary>
        static void Prune(UnityEventBase ev)
        {
            if (ev == null) return;
            for (int i = ev.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                var t = ev.GetPersistentTarget(i);
                if (t == null || t is ParticleFeedback || t is ArtifactLevitation || t is AirGust)
                    UnityEventTools.RemovePersistentListener(ev, i);
            }
        }

        /// <summary>Events owned entirely by Sprint 6 (onWarning / onWarningCleared): rebuilt from scratch.</summary>
        static void Clear(UnityEventBase ev)
        {
            if (ev == null) return;
            for (int i = ev.GetPersistentEventCount() - 1; i >= 0; i--) UnityEventTools.RemovePersistentListener(ev, i);
        }

        static bool HasListener(UnityEventBase ev, Type targetType, string method)
        {
            if (ev == null) return false;
            for (int i = 0; i < ev.GetPersistentEventCount(); i++)
            {
                var t = ev.GetPersistentTarget(i);
                if (t != null && targetType.IsInstanceOfType(t) && ev.GetPersistentMethodName(i) == method) return true;
            }
            return false;
        }

        // ================================================================== validation (edit mode)

        /// <summary>Checks the Sprint 6 setup of the open scene. Returns the number of failed checks.</summary>
        public static int Validate(bool logPasses)
        {
            int fails = 0;
            void Check(bool ok, string what)
            {
                if (!ok) fails++;
                if (!ok || logPasses) SetupState.Log($"Sprint 6 check {(ok ? "✔" : "✖")} {what}", !ok);
            }

            var puzzle = Object.FindFirstObjectByType<PuzzleController>(FindObjectsInactive.Include);
            var door = Object.FindFirstObjectByType<MonolithDoor>(FindObjectsInactive.Include);
            Check(puzzle != null && door != null, "PuzzleController and MonolithDoor in the scene");
            if (puzzle == null || door == null) return fails;

            // Animation
            var seal = door.slab != null ? door.slab.GetComponent<Animator>() : null;
            var sealCtrl = seal != null ? seal.runtimeAnimatorController as AnimatorController : null;
            Check(sealCtrl != null && sealCtrl.layers[0].stateMachine.states.Length == 4 && sealCtrl.parameters.Length == 5,
                  "Seal of the Covenant: AC_CovenantSeal (Progress blend tree, Warning, Mistake, Solved; 5 parameters)");
            Check(door.slab != null && door.slab.GetComponent<CovenantSealAnimator>() != null, "Seal: CovenantSealAnimator drives the parameters");
            var lev = FindByName(LevitationName);
            var levAnim = lev != null ? lev.GetComponent<Animator>() : null;
            var levCtrl = levAnim != null ? levAnim.runtimeAnimatorController as AnimatorController : null;
            Check(levCtrl != null && levCtrl.layers.Length == 2 && levCtrl.layers[0].stateMachine.states.Length == 3,
                  "Rysunek Pośrednika: AC_RysunekPosrednika (Float: Dormant/Awakening/Awakened + Spin layer)");
            var art = FindByName(ArtifactName);
            Check(art != null && lev != null && art.IsChildOf(lev), "Rysunek Pośrednika sits under Artifact_Levitation/Float/Spin");
            Check(HasListener(door.onOpening, typeof(ArtifactLevitation), nameof(ArtifactLevitation.Awaken)), "MonolithDoor.onOpening → ArtifactLevitation.Awaken");
            var fires = Object.FindObjectsByType<FireFlicker>(FindObjectsInactive.Include);
            Check(fires.Length >= 8 && fires.All(f => { var an = f.GetComponent<Animator>(); return an != null && an.runtimeAnimatorController != null && f.GetComponent<LightPulse>() == null; }),
                  $"{fires.Length} fire lights animated by AC_Fire (LightPulse removed)");
            Check(fires.Count(f => f.flame != null) >= fires.Length - 1, $"{fires.Count(f => f.flame != null)}/{fires.Length} fires drive their flame mesh");
            Check(HasListener(door.onOpening, typeof(AirGust), nameof(AirGust.Blow)), "MonolithDoor.onOpening → AirGust.Blow (the fires waver)");

            // Particles
            var allFx = Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include);
            Check(allFx.Length > 0 && allFx.All(p => !p.main.playOnAwake), $"{allFx.Length} particle systems, none plays on awake");
            Check(allFx.All(p => { var r = p.GetComponent<ParticleSystemRenderer>(); return r != null && r.sharedMaterial != null && r.sharedMaterial.shader.name.StartsWith("Universal Render Pipeline"); }),
                  "every particle system has a URP material");
            Check(allFx.All(p => p.GetComponent<ParticleSystemRenderer>().maxParticleSize <= 0.25f), "particles never cover more than 25 % of the view (VR comfort)");
            Check(allFx.All(p => p.main.maxParticles <= 200), "particle counts capped (≤ 200 per system)");
            Check(HasListener(puzzle.onMistake, typeof(ParticleFeedback), nameof(ParticleFeedback.Play)), "PuzzleController.onMistake → dart slit sand");
            Check(HasListener(puzzle.onWarning, typeof(ParticleFeedback), nameof(ParticleFeedback.Play)), "PuzzleController.onWarning → sand stirs in the dart slits");
            Check(HasListener(door.onOpening, typeof(ParticleFeedback), nameof(ParticleFeedback.Play)), "MonolithDoor.onOpening → sandfall");

            // Interaction
            var sockets = puzzle.GetComponentsInChildren<AmuletSocket>(true);
            Check(sockets.Length == 4 && sockets.All(s => s.GetComponent<AmuletOnlyFilter>() != null), "4 sockets with AmuletOnlyFilter");
            Check(sockets.All(s => { var f = s.GetComponent<SocketFeedback>(); return f != null && f.acceptFx != null && f.rejectFx != null && f.beckonFx != null && f.settleFx != null; }),
                  "sockets: SocketFeedback with beckon / accept / reject / settle effects");
            Check(sockets.All(s => { var x = s.GetComponent<XRSocketInteractor>(); return x.showInteractableHoverMeshes && x.interactableHoverMeshMaterial != null; }),
                  "sockets show the ghost of the amulet (hover meshes)");
            Check(puzzle.graceSeconds >= 3f && puzzle.graceSeconds <= 5f, $"grace period for a wrong god: {puzzle.graceSeconds:0.#} s (Pharaoh's seal: none)");
            Check(HasListener(puzzle.onWarning, typeof(ObjectiveHud), nameof(ObjectiveHud.OnPuzzleWarning)), "PuzzleController.onWarning → red HUD notification");
            Check(FindByName("Djed_OfReturn") == null && AssetDatabase.LoadMainAssetAtPath(k_Obsolete[0]) == null, "the Djed of Return lever is removed");
            var amulets = Object.FindObjectsByType<Amulet>(FindObjectsInactive.Include);
            Check(amulets.Length > 0 && amulets.All(m => m.Grab != null ? m.Grab.useDynamicAttach : m.GetComponent<XRGrabInteractable>().useDynamicAttach),
                  "amulets use dynamic attach (precise grab)");

            // Ending
            var ending = Object.FindFirstObjectByType<EndingSequence>(FindObjectsInactive.Include);
            var gsm = Object.FindFirstObjectByType<GameStateManager>(FindObjectsInactive.Include);
            Check(ending != null && ending.fadeSphere != null && ending.titleCanvas != null && ending.fadeSphere.sharedMaterial != null &&
                  ending.fadeSphere.sharedMaterial.shader.name == "Legacies/ScreenFade", "ending: fade sphere (Legacies/ScreenFade) + title canvas");
            Check(gsm != null && HasListener(gsm.onGameCompleted, typeof(EndingSequence), nameof(EndingSequence.Play)), "GameStateManager.onGameCompleted → EndingSequence.Play");

            // Lighting stays valid
            var added = new List<GameObject>();
            if (lev != null) added.AddRange(lev.GetComponentsInChildren<Transform>(true).Select(t => t.gameObject));
            added.AddRange(allFx.Select(p => p.gameObject));
            Check(added.Where(g => g.GetComponent<Light>() == null).All(g => GameObjectUtility.GetStaticEditorFlags(g) == 0), "nothing added in Sprint 6 is static (no re-bake needed)");
            return fails;
        }

        // ================================================================== Play Mode self-test hooks (SanctuarySelfTest)

        static string Mark(bool ok) => ok ? "✔" : "✖";

        static AmuletSocket SocketOf(GodSymbol god) =>
            Object.FindObjectsByType<AmuletSocket>(FindObjectsInactive.Exclude).FirstOrDefault(s => s.expected == god);

        static Amulet AmuletOf(GodSymbol god) =>
            Object.FindObjectsByType<Amulet>(FindObjectsInactive.Exclude).FirstOrDefault(m => m.symbol == god);

        /// <summary>Step 1: Sekhmet laid into Sobek's socket → the gods grow restless (grace period, no darts yet).</summary>
        public static void SelfTestWarningStart(Action<string> log)
        {
            var socket = SocketOf(GodSymbol.Sobek);
            var sekhmet = AmuletOf(GodSymbol.Sekhmet);
            if (socket == null || sekhmet == null || socket.Socket == null) { log("#INFO SELFTEST ✖ Sprint 6: Sobek's socket / Sekhmet's amulet not found"); return; }
            socket.Socket.interactionManager.SelectEnter((IXRSelectInteractor)socket.Socket, (IXRSelectInteractable)sekhmet.Grab);
            var puzzle = Object.FindFirstObjectByType<PuzzleController>();
            log($"#INFO SELFTEST {Mark(puzzle != null && puzzle.IsWarning && puzzle.MistakeCount == 0)} Sprint 6: Sekhmet in Sobek's socket → warning, " +
                $"{puzzle?.graceSeconds:0.#} s of grace, no darts yet");
        }

        /// <summary>Step 2 (0.7 s later): the player takes Sekhmet back → warning cleared, still no mistake.</summary>
        public static void SelfTestWarningClear(Action<string> log)
        {
            var puzzle = Object.FindFirstObjectByType<PuzzleController>();
            var socket = SocketOf(GodSymbol.Sobek);
            var sekhmet = AmuletOf(GodSymbol.Sekhmet);
            if (puzzle == null || socket == null || sekhmet == null) return;
            bool stillWarning = puzzle.IsWarning;
            if (socket.Socket.hasSelection)
                socket.Socket.interactionManager.SelectExit((IXRSelectInteractor)socket.Socket, socket.Socket.firstInteractableSelected);
            sekhmet.ReturnHome();
            log($"#INFO SELFTEST {Mark(stillWarning && !puzzle.IsWarning && puzzle.MistakeCount == 0 && puzzle.WarningCount == 1)} Sprint 6: the wrong god taken back " +
                $"within the grace period → the gods are appeased, no darts (mistakes {puzzle.MistakeCount})");
        }

        /// <summary>After the mistake: warning/reject/settle effects, dart slit sand, the seal's red states.</summary>
        public static void SelfTestAfterMistake(Action<string> log)
        {
            var feedback = Object.FindObjectsByType<SocketFeedback>(FindObjectsInactive.Exclude);
            int rejects = feedback.Sum(f => f.RejectCount), settles = feedback.Sum(f => f.SettleCount);
            var dust = GameObject.Find("FX_DartTrapDust")?.GetComponent<ParticleFeedback>();
            var stirring = GameObject.Find("FX_DartTrapWarning")?.GetComponent<ParticleFeedback>();
            var seal = Object.FindFirstObjectByType<CovenantSealAnimator>();
            log($"#INFO SELFTEST {Mark(rejects >= 1)} Sprint 6: a god in a foreign socket → blood-red sand (reject effects {rejects})");
            log($"#INFO SELFTEST {Mark(settles >= 1)} Sprint 6: the Pharaoh's seal → only ordinary sand, then the darts at once (settle effects {settles})");
            log($"#INFO SELFTEST {Mark(stirring != null && stirring.PlayCount >= 1 && dust != null && dust.PlayCount >= 1)} Sprint 6: sand stirred in the dart slits during " +
                $"the warning ({stirring?.PlayCount ?? 0}×) and poured during the wind-up ({dust?.PlayCount ?? 0}×, {dust?.systems?.Length ?? 0} slits)");
            log($"#INFO SELFTEST {Mark(seal != null && seal.WarningsShown >= 1 && seal.MistakesShown >= 1)} Sprint 6: the Seal of the Covenant throbbed red during " +
                $"the warning (×{seal?.WarningsShown}) and flared at the mistake (×{seal?.MistakesShown})");
        }

        /// <summary>After the solution: accept effects ×4, golden seal, sandfall, the fires waver, the Rysunek awakens.</summary>
        public static void SelfTestAfterSolve(Action<string> log)
        {
            int accepts = Object.FindObjectsByType<SocketFeedback>(FindObjectsInactive.Exclude).Sum(f => f.AcceptCount);
            var seal = Object.FindFirstObjectByType<CovenantSealAnimator>();
            bool sealSolved = seal != null && seal.Animator.GetBool(CovenantSealAnimator.SolvedId) && seal.Animator.GetCurrentAnimatorStateInfo(0).IsName("Solved");
            var door = Object.FindFirstObjectByType<MonolithDoor>();
            var sand = door != null ? door.GetComponentsInChildren<ParticleFeedback>(true).FirstOrDefault(f => f.name.StartsWith("FX_DoorSandfall")) : null;
            var lev = Object.FindFirstObjectByType<ArtifactLevitation>();
            bool awake = lev != null && lev.IsAwakened && (lev.IsInState("Awakened") || lev.IsInState("Awakening"));
            var fires = Object.FindObjectsByType<FireFlicker>(FindObjectsInactive.Exclude);
            int gusted = fires.Count(f => f.GustCount >= 1);
            log($"#INFO SELFTEST {Mark(accepts >= 4)} Sprint 6: blue sparks at every correct god (accept effects {accepts})");
            log($"#INFO SELFTEST {Mark(sealSolved)} Sprint 6: the Seal of the Covenant is in its golden Solved state (progress {seal?.TargetProgress}/4)");
            log($"#INFO SELFTEST {Mark(sand != null && sand.PlayCount >= 1)} Sprint 6: sand poured from the lintel while the door sank");
            log($"#INFO SELFTEST {Mark(fires.Length > 0 && gusted == fires.Length)} Sprint 6: the breath of the vault reached every fire (AC_Fire Gust {gusted}/{fires.Length})");
            log($"#INFO SELFTEST {Mark(awake)} Sprint 6: the Rysunek Pośrednika awoke and rises (Animator trigger Awaken)");

            // Filter: an altar socket must refuse a lore scroll
            var socket = Object.FindFirstObjectByType<AmuletOnlyFilter>();
            var scroll = Object.FindFirstObjectByType<LoreScroll>();
            var scrollGrab = scroll != null ? scroll.GetComponent<XRGrabInteractable>() : null;
            var socketXr = socket != null ? socket.GetComponent<XRSocketInteractor>() : null;
            if (socket != null && scrollGrab != null && socketXr != null)
                log($"#INFO SELFTEST {Mark(!socket.Process((IXRSelectInteractor)socketXr, (IXRSelectInteractable)scrollGrab))} Sprint 6: an altar socket refuses a lore scroll (AmuletOnlyFilter)");
            else
                log($"#INFO SELFTEST {Mark(socket != null)} Sprint 6: AmuletOnlyFilter on the sockets (no lore scroll in the scene to test against)");
        }

        /// <summary>After the Rysunek is taken: animator stopped, burst played, the ending started.</summary>
        public static void SelfTestAfterTaken(Action<string> log)
        {
            var lev = Object.FindFirstObjectByType<ArtifactLevitation>();
            bool ok = lev != null && lev.IsTaken && !lev.Animator.enabled && lev.takenFx != null && lev.takenFx.PlayCount >= 1;
            log($"#INFO SELFTEST {Mark(ok)} Sprint 6: taking the Rysunek stops its levitation and releases a burst of the Knowledge");
            var ending = Object.FindFirstObjectByType<EndingSequence>();
            log($"#INFO SELFTEST {Mark(ending != null && ending.IsPlaying)} Sprint 6: the ending has begun (fade to black → LEGACIES OF THE SAND in {ending?.delay:0.#} s)");
        }
    }
}
