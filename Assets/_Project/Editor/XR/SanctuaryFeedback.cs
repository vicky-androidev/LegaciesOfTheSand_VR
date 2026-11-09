using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Legacies.Animations;
using Legacies.Core;
using Legacies.Doors;
using Legacies.FX;
using Legacies.Interactions;
using Legacies.Lore;
using Legacies.Puzzle;
using Legacies.Traps;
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
    /// Sprint 6 – animations, particle feedback and the first new interaction of the Sanctuary.
    ///
    /// Animation (Animator Controllers in Art/Animation)
    ///  • AC_RysunekPosrednika on Pedestal_Altar/Artifact_Levitation: layer Float (Dormant → Awakening → Awakened, trigger
    ///    "Awaken" from MonolithDoor.onOpening) + layer Spin (one turn per 30 s × float "SpinSpeed").
    ///  • AC_CovenantSeal on Doors/MonolithDoor/Slab: 1D Blend Tree on "Progress" (0–4 rays of the bronze seal light up
    ///    blue, one per god on the altar), trigger "Mistake" (red flare), bool "Solved" (golden flare).
    /// Particles (URP Particles/Unlit, prefabs in Prefabs/FX, all Play On Awake off, World space, Facing billboards,
    /// max on-screen size 20 % of the view)
    ///  • sockets: beckoning motes (held amulet near), accept (blue sparks + gold dust + ring), reject (blood-red sand),
    ///  • dart slits: sand trickles during the 0.6 s wind-up (the player's cue), puff when the darts fly,
    ///  • monolith door: sand pours from the lintel and dust rolls along the floor while it sinks,
    ///  • Rysunek Pośrednika: sand off the cradle while it rises, an aura of the Knowledge, a burst when taken,
    ///  • Djed recall: gold swirl where an amulet vanishes and where it reappears.
    /// Interaction (XR Interaction Toolkit)
    ///  • Djed of Return – custom XRI interactable <see cref="RitualLever"/>: lift the tilted pillar upright → every
    ///    amulet not in a hand returns to its table (<see cref="AmuletRecall"/>). Stands by itself once solved.
    ///  • Sockets: <see cref="AmuletOnlyFilter"/> (hover/select filter), ghost preview of the amulet (hover meshes),
    ///    <see cref="SocketFeedback"/> (particles + haptics).
    ///  • Amulets: dynamic attach (taken where the hand touches them) + 0.15 s ease into the socket.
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

        public const string ArtifactName = "Artifact_RysunekPosrednika";
        public const string LevitationName = "Artifact_Levitation";
        public const string DjedName = "Djed_OfReturn";

        // Palette of the Sanctuary
        static readonly Color k_Knowledge = new Color(0.30f, 0.55f, 1.00f);
        static readonly Color k_KnowledgeWhite = new Color(0.75f, 0.88f, 1.00f);
        static readonly Color k_Gold = new Color(1.00f, 0.78f, 0.42f);
        static readonly Color k_GoldDeep = new Color(0.85f, 0.58f, 0.25f);
        static readonly Color k_Blood = new Color(0.55f, 0.07f, 0.04f);
        static readonly Color k_BloodBright = new Color(1.00f, 0.25f, 0.12f);
        static readonly Color k_Sand = new Color(0.80f, 0.68f, 0.50f);
        static readonly Color k_SandDark = new Color(0.62f, 0.50f, 0.34f);

        /// <summary>Order in which the seal's rays light up: upper-left, upper-right, lower-right, lower-left (clockwise).</summary>
        static readonly int[] k_RayOrder = { 1, 0, 3, 2 };

        // ------------------------------------------------------------------ menu

        [MenuItem("Legacies/Sprint 6/Build Animations, Particles and the Djed (feedback)", priority = 340)]
        static void BuildMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            Apply();
            SanctuaryLighting.SaveActiveScene();
            int problems = Validate(false);
            EditorUtility.DisplayDialog("Legacies – Sprint 6",
                problems == 0
                    ? "Animations, particle feedback and the Djed of Return are set up in SanctuaryScene.\n\nNo re-bake needed. Run Legacies → Setup → Verify SanctuaryScene in Play Mode to test it end-to-end."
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
            public Material additive, ring, sand, dust, ghost, ghostBlocked, sealBronze, sealPlate, djed;
            public ParticleFeedback socketBeckon, socketAccept, socketReject, dartDust, doorSandfall,
                                    artifactAura, artifactAwaken, artifactTaken, recallVanish, recallAppear;
            public AnimatorController artifactController, sealController;
        }

        public static void Apply()
        {
            foreach (var f in new[] { k_VfxTex, k_VfxMat, k_FxPrefabs, k_AnimArtifact, k_AnimSeal })
                XRProjectConfigurator.EnsureFolder(f);

            var puzzle = Object.FindFirstObjectByType<PuzzleController>(FindObjectsInactive.Include);
            var trap = Object.FindFirstObjectByType<DartTrap>(FindObjectsInactive.Include);
            var door = Object.FindFirstObjectByType<MonolithDoor>(FindObjectsInactive.Include);
            if (puzzle == null || door == null)
            {
                SetupState.Log("Sprint 6: PuzzleController or MonolithDoor not found – rebuild the scene first (Legacies → Sanctuary → Rebuild).", true);
                return;
            }

            var a = new FxAssets();
            CreateMaterials(a);
            CreateParticlePrefabs(a, trap != null ? trap.windUp : 0.6f, door.openDuration);
            a.artifactController = CreateArtifactController();
            a.sealController = CreateSealController();

            // Re-run safe: drop this builder's old listeners (and broken ones) once, then wire everything again
            Prune(puzzle.onMistake); Prune(puzzle.onSolved); Prune(door.onOpening);

            int sockets = SetupSockets(puzzle, a);
            int slits = SetupDartTrap(puzzle, trap, a);
            SetupDoor(door, a);
            bool seal = SetupSeal(puzzle, door, a);
            bool artifact = SetupArtifact(door, a);
            bool djed = SetupDjed(puzzle, a);
            int amulets = SetupPreciseGrab();

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            SetupState.Log($"Sprint 6: {sockets} sockets with filter + ghost preview + particles/haptics; {slits} dart slits with sand; " +
                           $"door sandfall; seal animator {(seal ? "on" : "MISSING")}; Rysunek levitation {(artifact ? "on" : "MISSING")}; " +
                           $"Djed of Return {(djed ? "on" : "MISSING")}; {amulets} amulets with dynamic attach.");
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
            a.sealBronze = CopyEmissive(bronze, "M_Seal_Bronze", null);
            a.sealPlate = CopyEmissive(plate, "M_Seal_GodPlate", null);
            a.djed = CopyEmissive(bronze, "M_Djed_GildedBronze", new Color(0.66f, 0.48f, 0.22f));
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
            if (shader == null) SetupState.Log($"Sprint 6: shader '{shaderName}' not found (is URP installed?).", true);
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
        static Material CopyEmissive(Material source, string name, Color? baseColor)
        {
            string path = $"{k_Mat}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = source != null ? new Material(source) { name = name } : new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else if (source != null) m.CopyPropertiesFromMaterial(source);
            if (baseColor.HasValue && m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor.Value);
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

        static readonly Vector3 k_Up = new Vector3(-90f, 0f, 0f);   // cone / box emit along +Z → rotated to point up
        static readonly Vector3 k_Flat = new Vector3(90f, 0f, 0f);  // circle (XY plane) → lying flat (XZ)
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
            // --- Altar socket: "the altar is listening" – motes circle up while a held amulet hovers over the plate
            a.socketBeckon = SavePrefab("FX_SocketBeckon",
                new Fx { name = "Motes_Beckon", mat = a.additive, loop = true, duration = 2f, rate = 9f, life = V(1.6f, 2.4f), speed = V(0f, 0f),
                         size = V(0.007f, 0.015f), c0 = k_Knowledge, c1 = k_Gold, shape = ParticleSystemShapeType.Circle, radius = 0.13f,
                         thickness = 0.2f, shapeRot = k_Flat, velocity = new Vector3(0f, 0.07f, 0f), orbitalY = 1.1f, radial = -0.02f,
                         noise = 0.03f, fadeIn = 0.25f, fadeOut = 0.6f, max = 30 });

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

            // --- False seal: blood-red sand bursts out of the socket, embers of the gods' wrath, a red ring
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

            // --- Dart slit: sand trickles out during the wind-up, a puff when the darts leave (shape = the 26 cm slit)
            a.dartDust = SavePrefab("FX_DartSlitDust",
                new Fx { name = "Sand_Trickle", mat = a.sand, duration = dartWindUp + 0.05f, rate = 16f, burst = 10, burstTime = dartWindUp,
                         life = V(0.8f, 1.3f), speed = V(0.05f, 0.25f), size = V(0.008f, 0.02f), c0 = A(k_Sand, 0.9f), c1 = k_SandDark, gravity = 0.9f,
                         shape = ParticleSystemShapeType.Box, box = new Vector3(0.26f, 0.025f, 0.01f), drag = 0.5f, fadeIn = 0.05f, fadeOut = 0.7f, max = 30 });

            // --- Monolith door: sand pours from the lintel while the slab sinks, dust rolls into the hall at the floor
            float pour = Mathf.Max(1f, doorDuration - 0.5f);
            a.doorSandfall = SavePrefab("FX_DoorSandfall",
                new Fx { name = "Sand_Fall", mat = a.sand, duration = pour, rate = 70f, rateCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.6f, 0.6f), new Keyframe(1f, 0.15f)),
                         life = V(0.8f, 0.95f), speed = V(0f, 0f), size = V(0.01f, 0.028f), c0 = k_Sand, c1 = k_SandDark, gravity = 1f,
                         shape = ParticleSystemShapeType.Box, box = new Vector3(2.9f, 0.02f, 0.08f), noise = 0.05f, fadeIn = 0.05f, fadeOut = 0.85f, max = 160 },
                new Fx { name = "Dust_Cloud", mat = a.dust, pos = new Vector3(0f, -3.85f, -0.1f), duration = pour, rate = 3f, life = V(2.6f, 3.6f),
                         speed = V(0.05f, 0.18f), size = V(0.35f, 0.75f), c0 = A(k_Sand, 0.16f), c1 = A(k_SandDark, 0.12f), gravity = -0.01f,
                         shape = ParticleSystemShapeType.Box, box = new Vector3(2.7f, 0.05f, 0.1f), shapeRot = new Vector3(0f, 180f, 0f),
                         fadeIn = 0.3f, fadeOut = 0.6f, sizeFrom = 0.6f, sizeTo = 1.4f, max = 14 });

            // --- Rysunek Pośrednika: aura of the Knowledge (local space – follows the floating ball)
            a.artifactAura = SavePrefab("FX_ArtifactAura",
                new Fx { name = "Motes_Knowledge", mat = a.additive, loop = true, duration = 3f, rate = 7f, life = V(2.4f, 3.4f), speed = V(0f, 0f),
                         size = V(0.006f, 0.013f), c0 = k_Knowledge, c1 = k_KnowledgeWhite, localSim = true, shape = ParticleSystemShapeType.Sphere,
                         radius = 0.22f, thickness = 0f, orbitalY = 0.5f, radial = 0.015f, noise = 0.02f, fadeIn = 0.3f, fadeOut = 0.6f, max = 28 });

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

            // --- Djed recall: gold swirl out (vanish) and in (appear on the table)
            a.recallVanish = SavePrefab("FX_RecallVanish",
                new Fx { name = "Swirl_Gold", mat = a.additive, burst = 26, life = V(0.6f, 1.0f), speed = V(0f, 0f), size = V(0.01f, 0.022f),
                         c0 = k_Gold, c1 = k_GoldDeep, shape = ParticleSystemShapeType.Sphere, radius = 0.1f, velocity = new Vector3(0f, 0.35f, 0f),
                         orbitalY = 3.5f, radial = 0.35f, drag = 0.5f, fadeIn = 0.05f, fadeOut = 0.5f, max = 32 },
                new Fx { name = "Sand_Gold", mat = a.sand, burst = 18, life = V(0.6f, 1.0f), speed = V(0.3f, 0.7f), size = V(0.006f, 0.014f),
                         c0 = k_Gold, c1 = k_Sand, gravity = 0.6f, shape = ParticleSystemShapeType.Cone, angle = 35f, radius = 0.05f, shapeRot = k_Up,
                         fadeIn = 0.02f, fadeOut = 0.7f, max = 24 });
            a.recallAppear = SavePrefab("FX_RecallAppear",
                new Fx { name = "Swirl_In", mat = a.additive, burst = 26, life = V(0.5f, 0.6f), speed = V(0f, 0f), size = V(0.01f, 0.02f),
                         c0 = k_Gold, c1 = k_KnowledgeWhite, shape = ParticleSystemShapeType.Sphere, radius = 0.28f, thickness = 0f,
                         orbitalY = 3f, radial = -0.45f, fadeIn = 0.1f, fadeOut = 0.6f, sizeTo = 0.4f, max = 32 },
                new Fx { name = "Ring_Gold", mat = a.ring, burst = 1, life = V(0.5f, 0.5f), speed = V(0f, 0f), size = V(0.3f, 0.3f), c0 = k_Gold, c1 = k_Gold,
                         shapeOn = false, render = ParticleSystemRenderMode.HorizontalBillboard, fadeIn = 0.05f, fadeOut = 0.4f, sizeFrom = 1.4f, sizeTo = 0.3f, max = 2 });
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

        static void LocalPosition(AnimationClip clip, string path, AnimationCurve y, float length)
        {
            Bind(clip, path, typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0f, length, 0f));
            Bind(clip, path, typeof(Transform), "m_LocalPosition.y", y);
            Bind(clip, path, typeof(Transform), "m_LocalPosition.z", AnimationCurve.Constant(0f, length, 0f));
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
        /// AC_RysunekPosrednika. Paths are relative to Artifact_Levitation: "Float" bobs / rises, "Float/Spin" turns.
        /// </summary>
        static AnimatorController CreateArtifactController()
        {
            // Dormant: lifts 2 cm off the cradle and settles again (6 s). Never below 4 mm – it would sink into the ring.
            var dormant = Clip(k_AnimArtifact, "AN_Rysunek_Dormant");
            LocalPosition(dormant, "Float", Ease(0f, 0.004f, 3f, 0.024f, 6f, 0.004f), 6f);
            FinishClip(dormant, true);

            // Awakening: rises 16 cm in 4 s (ease in-out) – plays while the monolith door sinks
            var awaken = Clip(k_AnimArtifact, "AN_Rysunek_Awakening");
            LocalPosition(awaken, "Float", Ease(0f, 0.004f, 4f, 0.16f), 4f);
            FinishClip(awaken, false);

            // Awakened: hovers higher with a slower, wider bob (5 s)
            var awakened = Clip(k_AnimArtifact, "AN_Rysunek_Awakened");
            LocalPosition(awakened, "Float", Ease(0f, 0.16f, 2.5f, 0.19f, 5f, 0.16f), 5f);
            FinishClip(awakened, true);

            // Spin: one full turn of the engraved ball in 30 s (linear, loops seamlessly 360° = 0°)
            var spin = Clip(k_AnimArtifact, "AN_Rysunek_Spin");
            Bind(spin, "Float/Spin", typeof(Transform), "localEulerAnglesRaw.x", AnimationCurve.Constant(0f, 30f, 0f));
            Bind(spin, "Float/Spin", typeof(Transform), "localEulerAnglesRaw.y", AnimationCurve.Linear(0f, 0f, 30f, 360f));
            Bind(spin, "Float/Spin", typeof(Transform), "localEulerAnglesRaw.z", AnimationCurve.Constant(0f, 30f, 0f));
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

            // Mistake: one flare of blood red (no strobing), then the seal goes dark
            var red = new Color(0.9f, 0.1f, 0.05f);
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

            var sProgress = ctrl.CreateBlendTreeInController("Progress", out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Progress";
            tree.useAutomaticThresholds = false;
            for (int n = 0; n <= 4; n++) tree.AddChild(progressClips[n], n);
            foreach (var blend in ctrl.parameters.Where(x => x.name == "Blend").ToArray()) ctrl.RemoveParameter(blend); // added by CreateBlendTreeInController

            var sm = ctrl.layers[0].stateMachine;
            var sMistake = sm.AddState("Mistake", new Vector3(550f, 0f));
            var sSolved = sm.AddState("Solved", new Vector3(550f, 120f));
            sMistake.motion = mistake;
            sSolved.motion = solved;
            sm.defaultState = sProgress;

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

        // ================================================================== scene: sockets, trap, door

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
                EditorUtility.SetDirty(fb);
                n++;
            }
            return n;
        }

        static int SetupDartTrap(PuzzleController puzzle, DartTrap trap, FxAssets a)
        {
            if (trap == null) return 0;
            var slots = trap.slots != null && trap.slots.Length > 0 ? trap.slots : trap.GetComponentsInChildren<DartSlot>(true);
            var parent = slots.Length > 0 && slots[0] != null ? slots[0].transform.parent : trap.transform; // DartSlots group – unscaled
            foreach (var old in parent.Cast<Transform>().Where(c => c.name.StartsWith(a.dartDust.name)).ToArray()) Object.DestroyImmediate(old.gameObject);
            var systems = new List<ParticleSystem>();
            int i = 0;
            foreach (var slot in slots)
            {
                if (slot == null) continue;
                var from = slot.spawnPoint != null ? slot.spawnPoint : slot.transform;
                // the slot box itself is scaled (3 × 6 × 32 cm) – so the effect hangs from the group, not from the slot
                var fx = PlaceFx(a.dartDust, parent, from.position, from.rotation);
                fx.name = $"FX_DartSlitDust_{i++:00}";
                systems.AddRange(fx.GetComponentsInChildren<ParticleSystem>(true));
            }

            // One ParticleFeedback that plays every slit at once
            var allT = trap.transform.Find("FX_DartTrapDust");
            if (allT == null)
            {
                allT = new GameObject("FX_DartTrapDust").transform;
                allT.SetParent(trap.transform, false);
            }
            var all = allT.GetComponent<ParticleFeedback>();
            if (all == null) all = allT.gameObject.AddComponent<ParticleFeedback>();
            all.systems = systems.ToArray();
            EditorUtility.SetDirty(all);

            UnityEventTools.AddPersistentListener(puzzle.onMistake, new UnityAction(all.Play));
            EditorUtility.SetDirty(puzzle);
            return systems.Count;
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

            // Pedestal_Altar / Artifact_Levitation (Animator) / Float (bob, rise) / Spin (turn) / Artifact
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

        // ================================================================== scene: Djed of Return

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            GameObjectUtility.SetStaticEditorFlags(go, 0);
            return go;
        }

        static bool SetupDjed(PuzzleController puzzle, FxAssets a)
        {
            var sockets = puzzle.GetComponentsInChildren<AmuletSocket>(true);
            if (sockets.Length == 0) return false;
            var altar = sockets[0].transform.parent != null && sockets[0].transform.parent.parent != null ? sockets[0].transform.parent.parent : puzzle.transform;
            var dais = altar.Find("Altar_Dais");
            float daisTop = dais != null ? dais.GetComponent<Renderer>().bounds.max.y : 0.15f;
            float z = sockets.Average(s => s.transform.position.z);
            float x = sockets.Average(s => s.transform.position.x);

            var old = altar.Find(DjedName);
            if (old != null) Object.DestroyImmediate(old.gameObject);

            // Root on the dais, between the 2nd and 3rd socket – in the middle of the altar, below the seal of the door
            var root = new GameObject(DjedName);
            root.transform.SetParent(altar, true);
            root.transform.position = new Vector3(x, daisTop, z);
            GameObjectUtility.SetStaticEditorFlags(root, 0);

            Prim(PrimitiveType.Cube, "Hinge_Block", root.transform, new Vector3(0f, 0.05f, 0f), new Vector3(0.34f, 0.1f, 0.2f), a.djed);
            Prim(PrimitiveType.Cylinder, "Hinge_Axle", root.transform, new Vector3(0f, 0.1f, 0f), new Vector3(0.05f, 0.19f, 0.05f), a.djed)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

            // The Djed pillar (handle): shaft, four capital bands, crown – upright along +Y of the pivot
            var pivot = new GameObject("Pivot").transform;
            pivot.SetParent(root.transform, false);
            pivot.localPosition = new Vector3(0f, 0.1f, 0f);
            GameObjectUtility.SetStaticEditorFlags(pivot.gameObject, 0);
            Prim(PrimitiveType.Cylinder, "Shaft", pivot, new Vector3(0f, 0.45f, 0f), new Vector3(0.1f, 0.45f, 0.1f), a.djed);
            for (int i = 0; i < 4; i++)
                Prim(PrimitiveType.Cylinder, $"Capital_Band_{i}", pivot, new Vector3(0f, 0.66f + i * 0.06f, 0f), new Vector3(0.22f, 0.0175f, 0.22f), a.djed);
            Prim(PrimitiveType.Cylinder, "Crown", pivot, new Vector3(0f, 0.9f, 0f), new Vector3(0.16f, 0.025f, 0.16f), a.djed);
            var col = pivot.gameObject.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.47f, 0f);
            col.size = new Vector3(0.24f, 0.95f, 0.24f);

            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            var lever = root.AddComponent<RitualLever>();
            lever.handle = pivot;
            lever.restAngle = -55f;   // leans towards the player (−Z), its crown at about hand height
            lever.raisedAngle = 0f;
            lever.interactionLayers = InteractionLayerMaskDefault();
            pivot.localRotation = Quaternion.AngleAxis(lever.restAngle, Vector3.right);

            var hl = root.AddComponent<HoverHighlight>();
            hl.renderers = pivot.GetComponentsInChildren<Renderer>(true);
            hl.emissionBoost = 1f;
            hl.addColor = k_Gold;
            hl.addIntensity = 0.9f;

            var recall = puzzle.GetComponent<AmuletRecall>();
            if (recall == null) recall = puzzle.gameObject.AddComponent<AmuletRecall>();
            recall.puzzle = puzzle;
            recall.vanishFxPrefab = a.recallVanish;
            recall.appearFxPrefab = a.recallAppear;

            UnityEventTools.AddPersistentListener(lever.onRaised, new UnityAction(recall.Recall));
            UnityEventTools.AddPersistentListener(puzzle.onSolved, new UnityAction(lever.RaiseAndLock));
            EditorUtility.SetDirty(lever);
            EditorUtility.SetDirty(recall);
            EditorUtility.SetDirty(puzzle);
            return true;
        }

        static UnityEngine.XR.Interaction.Toolkit.InteractionLayerMask InteractionLayerMaskDefault() =>
            UnityEngine.XR.Interaction.Toolkit.InteractionLayerMask.GetMask("Default");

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

        // ================================================================== helpers

        /// <summary>Removes persistent listeners of this builder (and broken ones) so a re-run does not duplicate them.</summary>
        static void Prune(UnityEventBase ev)
        {
            if (ev == null) return;
            for (int i = ev.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                var t = ev.GetPersistentTarget(i);
                if (t == null || t is ParticleFeedback || t is ArtifactLevitation || t is RitualLever || t is AmuletRecall)
                    UnityEventTools.RemovePersistentListener(ev, i);
            }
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
            Check(sealCtrl != null && sealCtrl.layers[0].stateMachine.states.Length == 3 && sealCtrl.parameters.Length == 3,
                  "Seal of the Covenant: Animator with AC_CovenantSeal (Progress blend tree, Mistake, Solved; 3 parameters)");
            Check(door.slab != null && door.slab.GetComponent<CovenantSealAnimator>() != null, "Seal: CovenantSealAnimator drives Progress / Mistake / Solved");
            var lev = FindByName(LevitationName);
            var levAnim = lev != null ? lev.GetComponent<Animator>() : null;
            var levCtrl = levAnim != null ? levAnim.runtimeAnimatorController as AnimatorController : null;
            Check(levCtrl != null && levCtrl.layers.Length == 2 && levCtrl.layers[0].stateMachine.states.Length == 3,
                  "Rysunek Pośrednika: Animator with AC_RysunekPosrednika (Float: Dormant/Awakening/Awakened + Spin layer)");
            var art = FindByName(ArtifactName);
            Check(art != null && lev != null && art.IsChildOf(lev), "Rysunek Pośrednika sits under Artifact_Levitation/Float/Spin");
            Check(HasListener(door.onOpening, typeof(ArtifactLevitation), nameof(ArtifactLevitation.Awaken)), "MonolithDoor.onOpening → ArtifactLevitation.Awaken");

            // Particles
            var allFx = Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include);
            Check(allFx.Length > 0 && allFx.All(p => !p.main.playOnAwake), $"{allFx.Length} particle systems, none plays on awake");
            Check(allFx.All(p => { var r = p.GetComponent<ParticleSystemRenderer>(); return r != null && r.sharedMaterial != null && r.sharedMaterial.shader.name.StartsWith("Universal Render Pipeline"); }),
                  "every particle system has a URP material");
            Check(allFx.All(p => p.GetComponent<ParticleSystemRenderer>().maxParticleSize <= 0.25f), "particles never cover more than 25 % of the view (VR comfort)");
            Check(allFx.All(p => p.main.maxParticles <= 200), "particle counts capped (≤ 200 per system)");
            Check(HasListener(puzzle.onMistake, typeof(ParticleFeedback), nameof(ParticleFeedback.Play)), "PuzzleController.onMistake → dart slit sand");
            Check(HasListener(door.onOpening, typeof(ParticleFeedback), nameof(ParticleFeedback.Play)), "MonolithDoor.onOpening → sandfall");

            // Interaction
            var sockets = puzzle.GetComponentsInChildren<AmuletSocket>(true);
            Check(sockets.Length == 4 && sockets.All(s => s.GetComponent<AmuletOnlyFilter>() != null), "4 sockets with AmuletOnlyFilter");
            Check(sockets.All(s => { var f = s.GetComponent<SocketFeedback>(); return f != null && f.acceptFx != null && f.rejectFx != null && f.beckonFx != null; }),
                  "sockets: SocketFeedback with beckon / accept / reject effects");
            Check(sockets.All(s => { var x = s.GetComponent<XRSocketInteractor>(); return x.showInteractableHoverMeshes && x.interactableHoverMeshMaterial != null; }),
                  "sockets show the ghost of the amulet (hover meshes)");
            var lever = Object.FindFirstObjectByType<RitualLever>(FindObjectsInactive.Include);
            Check(lever != null && lever.handle != null && lever.colliders.Count + lever.GetComponentsInChildren<Collider>(true).Length > 0, "Djed of Return: RitualLever with a handle and a collider");
            Check(lever != null && HasListener(lever.onRaised, typeof(AmuletRecall), nameof(AmuletRecall.Recall)), "Djed.onRaised → AmuletRecall.Recall");
            Check(HasListener(puzzle.onSolved, typeof(RitualLever), nameof(RitualLever.RaiseAndLock)), "PuzzleController.onSolved → Djed stands by itself");
            var amulets = Object.FindObjectsByType<Amulet>(FindObjectsInactive.Include);
            Check(amulets.Length > 0 && amulets.All(m => m.Grab != null ? m.Grab.useDynamicAttach : m.GetComponent<XRGrabInteractable>().useDynamicAttach),
                  "amulets use dynamic attach (precise grab)");

            // Lighting stays valid
            var added = new List<GameObject>();
            if (lever != null) added.AddRange(lever.GetComponentsInChildren<Transform>(true).Select(t => t.gameObject));
            if (lev != null) added.AddRange(lev.GetComponentsInChildren<Transform>(true).Select(t => t.gameObject));
            added.AddRange(allFx.Select(p => p.gameObject));
            Check(added.Where(g => g.GetComponent<Light>() == null).All(g => GameObjectUtility.GetStaticEditorFlags(g) == 0), "nothing added in Sprint 6 is static (no re-bake needed)");
            return fails;
        }

        // ================================================================== Play Mode self-test hooks (SanctuarySelfTest)

        static string Mark(bool ok) => ok ? "✔" : "✖";

        static Vector3 s_SobekHome;

        /// <summary>Step 1: knock Sobek's amulet off its table and raise the Djed → recall.</summary>
        public static void SelfTestRaiseDjed(Action<string> log)
        {
            var lever = Object.FindFirstObjectByType<RitualLever>();
            var recall = Object.FindFirstObjectByType<AmuletRecall>();
            var sobek = Object.FindObjectsByType<Amulet>(FindObjectsInactive.Exclude).FirstOrDefault(m => m.symbol == GodSymbol.Sobek);
            if (lever == null || recall == null || sobek == null) { log("#INFO SELFTEST ✖ Sprint 6: Djed of Return / AmuletRecall / Sobek amulet not found"); return; }
            s_SobekHome = sobek.transform.position;
            var lost = new Vector3(-3.6f, 0.3f, 9.5f); // dropped behind a column
            var rb = sobek.GetComponent<Rigidbody>();
            if (rb != null) { rb.position = lost; rb.linearVelocity = Vector3.zero; }
            sobek.transform.position = lost;
            recall.Recall();          // the recall itself (deterministic timing)
            lever.RaiseAutomatically(); // and the lever animation (its onRaised recall is ignored while busy / nothing is away)
            log("#INFO SELFTEST step 1b (Sprint 6): Sobek's amulet dropped behind a column, the Djed of Return is raised");
        }

        /// <summary>Step 2 (before the wrong amulet): the recall brought Sobek home.</summary>
        public static void SelfTestAfterRecall(Action<string> log)
        {
            var recall = Object.FindFirstObjectByType<AmuletRecall>();
            var sobek = Object.FindObjectsByType<Amulet>(FindObjectsInactive.Exclude).FirstOrDefault(m => m.symbol == GodSymbol.Sobek);
            float off = sobek != null ? Vector3.Distance(sobek.transform.position, s_SobekHome) : 99f;
            log($"#INFO SELFTEST {Mark(recall != null && recall.RecallCount >= 1 && recall.TotalMoved >= 1 && off < 0.05f)} Sprint 6: the Djed recalled the lost amulet " +
                $"to its table (recalls {recall?.RecallCount}, amulets moved {recall?.TotalMoved}, {off * 100f:0.0} cm from home)");
        }

        /// <summary>After the mistake: reject effect, dart slit sand, red seal flare; the Djed is back at rest.</summary>
        public static void SelfTestAfterMistake(Action<string> log)
        {
            int rejects = Object.FindObjectsByType<SocketFeedback>(FindObjectsInactive.Exclude).Sum(f => f.RejectCount);
            var trapDust = GameObject.Find("FX_DartTrapDust");
            var dust = trapDust != null ? trapDust.GetComponent<ParticleFeedback>() : null;
            var seal = Object.FindFirstObjectByType<CovenantSealAnimator>();
            var lever = Object.FindFirstObjectByType<RitualLever>();
            log($"#INFO SELFTEST {Mark(rejects >= 1)} Sprint 6: false seal → blood-red sand at the socket (reject effects {rejects})");
            log($"#INFO SELFTEST {Mark(dust != null && dust.PlayCount >= 1)} Sprint 6: sand trickled from the dart slits during the wind-up ({dust?.PlayCount ?? 0}×, {dust?.systems?.Length ?? 0} slits)");
            log($"#INFO SELFTEST {Mark(seal != null && seal.MistakesShown >= 1)} Sprint 6: the Seal of the Covenant flared red (Animator trigger Mistake ×{seal?.MistakesShown})");
            log($"#INFO SELFTEST {Mark(lever != null && lever.RaiseCount >= 1 && !lever.IsRaised && lever.Raised01 < 0.05f)} Sprint 6: the Djed was raised ({lever?.RaiseCount}×) and sank back to rest by itself");
        }

        /// <summary>After the solution: accept effects ×4, golden seal, sandfall, the Rysunek awakens, the Djed stands locked.</summary>
        public static void SelfTestAfterSolve(Action<string> log)
        {
            int accepts = Object.FindObjectsByType<SocketFeedback>(FindObjectsInactive.Exclude).Sum(f => f.AcceptCount);
            var seal = Object.FindFirstObjectByType<CovenantSealAnimator>();
            bool sealSolved = seal != null && seal.Animator.GetBool(CovenantSealAnimator.SolvedId) && seal.Animator.GetCurrentAnimatorStateInfo(0).IsName("Solved");
            var door = Object.FindFirstObjectByType<MonolithDoor>();
            var sand = door != null ? door.GetComponentsInChildren<ParticleFeedback>(true).FirstOrDefault(f => f.name.StartsWith("FX_DoorSandfall")) : null;
            var lev = Object.FindFirstObjectByType<ArtifactLevitation>();
            bool awake = lev != null && lev.IsAwakened && (lev.IsInState("Awakened") || lev.IsInState("Awakening"));
            var lever = Object.FindFirstObjectByType<RitualLever>();
            log($"#INFO SELFTEST {Mark(accepts >= 4)} Sprint 6: blue sparks at every correct god (accept effects {accepts})");
            log($"#INFO SELFTEST {Mark(sealSolved)} Sprint 6: the Seal of the Covenant is in its golden Solved state (progress {seal?.TargetProgress}/4)");
            log($"#INFO SELFTEST {Mark(sand != null && sand.PlayCount >= 1)} Sprint 6: sand poured from the lintel while the door sank");
            log($"#INFO SELFTEST {Mark(awake)} Sprint 6: the Rysunek Pośrednika awoke and rises (Animator trigger Awaken)");
            log($"#INFO SELFTEST {Mark(lever != null && lever.IsLocked)} Sprint 6: the Djed stands upright by itself and is locked");

            // Filter: an altar socket must refuse a lore scroll
            var socket = Object.FindFirstObjectByType<AmuletOnlyFilter>();
            var scroll = Object.FindFirstObjectByType<LoreScroll>();
            var scrollGrab = scroll != null ? scroll.GetComponent<XRGrabInteractable>() : null;
            var socketXr = socket != null ? socket.GetComponent<XRSocketInteractor>() : null;
            if (socket != null && scrollGrab != null && socketXr != null)
                log($"#INFO SELFTEST {Mark(!socket.Process((UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor)socketXr, (UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)scrollGrab))} Sprint 6: an altar socket refuses a lore scroll (AmuletOnlyFilter)");
            else
                log($"#INFO SELFTEST {Mark(socket != null)} Sprint 6: AmuletOnlyFilter on the sockets (no lore scroll in the scene to test against)");
        }

        /// <summary>After the Rysunek is taken: animator stopped, burst played.</summary>
        public static void SelfTestAfterTaken(Action<string> log)
        {
            var lev = Object.FindFirstObjectByType<ArtifactLevitation>();
            bool ok = lev != null && lev.IsTaken && !lev.Animator.enabled && lev.takenFx != null && lev.takenFx.PlayCount >= 1;
            log($"#INFO SELFTEST {Mark(ok)} Sprint 6: taking the Rysunek stops its levitation and releases a burst of the Knowledge");
        }
    }
}
