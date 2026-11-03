using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Sprint 3 – lighting for VR (stable frame rate on PC VR and Meta Quest), "Baked Indirect" mixed lighting:
    ///  • every light is MIXED: its direct light is real-time (switching a light off or changing its colour is
    ///    visible immediately, flames can flicker), the expensive part – bounced light – is baked into lightmaps;
    ///  • only the sun casts real-time shadows (one shadow map, shared by both eyes); that is what confines the
    ///    daylight to the holes and cracks in the ceilings. Point lights have no real-time shadows (too costly in VR)
    ///    and short ranges instead;
    ///  • static geometry gets proper lightmap UVs; small props are lit by light probes;
    ///  • a Light Probe Group lights everything that moves (amulets, darts, the door slab, controllers);
    ///  • 3 baked reflection probes (corridor / hall / vault) for the bronze and basalt;
    ///  • URP assets: MSAA 4×, no opaque/depth texture copies, no additional-light shadows, HDR off on Quest.
    /// Idempotent: safe to run again. Called by SanctuaryGrayboxBuilder after every rebuild.
    /// </summary>
    public static class SanctuaryLighting
    {
        public const string LightingSettingsPath = "Assets/_Project/Settings/Lighting/SanctuaryLighting.lighting";
        const string k_GeneratedMeshFolder = "Assets/_Project/Art/Meshes/Generated";

        /// <summary>Static objects with a smaller bounding-box diagonal (m) use light probes instead of lightmap space.</summary>
        const float k_SmallObjectDiagonal = 0.6f;

        static double s_BakeStart;

        // ------------------------------------------------------------------ menu

        [MenuItem("Legacies/Sprint 3-4/Apply Lighting Setup only (Sprint 3)", priority = 211)]
        static void ApplyMenu()
        {
            if (!OpenSanctuaryScene()) return;
            Apply();
            SaveActiveScene();
        }

        [MenuItem("Legacies/Sprint 3-4/Bake Lighting", priority = 230)]
        public static void BakeMenu()
        {
            if (!OpenSanctuaryScene()) return;
            Bake();
        }

        [MenuItem("Legacies/Sprint 3-4/Clear Baked Lighting", priority = 231)]
        static void ClearMenu()
        {
            if (Lightmapping.isRunning) Lightmapping.Cancel();
            Lightmapping.Clear();
            SetupState.Log("Baked lighting cleared (lightmaps, probes and reflection cubemaps removed).");
        }

        // ------------------------------------------------------------------ apply

        public static void Apply()
        {
            Lightmapping.lightingSettings = EnsureLightingSettings();

            int mixed = 0;
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                ConfigureLight(light);
                mixed++;
            }

            PrepareStaticGeometry(out int lightmapped, out int probeLit, out int uvGenerated, out int uvChecked);

            var lightingRoot = FindRoot("Lighting") ?? new GameObject("Lighting").transform;
            int probes = BuildLightProbes(lightingRoot);
            BuildReflectionProbes(lightingRoot);
            ConfigureRenderPipelineAssets();

            SetupState.Log($"Sprint 3 lighting: {mixed} mixed light(s) (real-time direct + baked bounce, real-time sun shadows); {lightmapped} static renderers lightmapped, " +
                           $"{probeLit} lit by probes (lightmap UVs: {uvChecked} generated meshes checked, {uvGenerated} updated); {probes} light probes; 3 reflection probes. " +
                           "Run 'Legacies > Sprint 3-4 > Bake Lighting' to bake.");
        }

        static LightingSettings EnsureLightingSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingSettingsPath);
            if (settings == null)
            {
                XRProjectConfigurator.EnsureFolder(Path.GetDirectoryName(LightingSettingsPath));
                settings = new LightingSettings { name = "SanctuaryLighting" };
                AssetDatabase.CreateAsset(settings, LightingSettingsPath);
            }

            settings.bakedGI = true;
            settings.realtimeGI = false;                                 // no Enlighten: too heavy for Quest
            settings.mixedBakeMode = MixedLightingMode.IndirectOnly;     // "Baked Indirect": mixed lights = real-time direct + baked bounce
            settings.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU; // falls back to CPU automatically
            settings.lightmapResolution = 12f;                           // texels per metre – enough for a stone graybox
            settings.lightmapPadding = 4;
            settings.lightmapMaxSize = 2048;
            settings.directionalityMode = LightmapsMode.CombinedDirectional; // keeps the normal-mapped stone relief under baked light
            settings.ao = true;                                          // baked contact shadows in corners and under columns
            settings.aoMaxDistance = 0.8f;
            settings.directSampleCount = 32;
            settings.indirectSampleCount = 256;
            settings.environmentSampleCount = 128;
            settings.maxBounces = 2;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            return settings;
        }

        static void ConfigureLight(Light light)
        {
            light.lightmapBakeType = LightmapBakeType.Mixed;
            if (light.type == LightType.Directional)
            {
                // The sun needs real-time shadows: without them it would light the whole interior through the ceiling.
                light.shadows = LightShadows.Soft;
                light.shadowStrength = 1f;
            }
            else
            {
                // Real-time point-light shadows would render the scene 6 more times per light – not affordable in VR.
                light.shadows = LightShadows.None;
            }
            EditorUtility.SetDirty(light);
        }

        static void PrepareStaticGeometry(out int lightmapped, out int probeLit, out int uvGenerated, out int uvChecked)
        {
            lightmapped = probeLit = uvGenerated = uvChecked = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if ((GameObjectUtility.GetStaticEditorFlags(r.gameObject) & StaticEditorFlags.ContributeGI) == 0) continue;
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;

                var path = AssetDatabase.GetAssetPath(mesh);
                // Generated meshes are copies of Unity's primitives: their built-in UV1 is laid out for a unit cube and
                // gets stretched on long walls/thin slabs, so always replace it with the metre-proportional layout.
                if (path.StartsWith(k_GeneratedMeshFolder, StringComparison.Ordinal))
                {
                    uvChecked++;
                    var before = mesh.uv2;
                    if (SanctuaryLightmapUVs.Generate(mesh) && !before.SequenceEqual(mesh.uv2))
                    {
                        EditorUtility.SetDirty(mesh);
                        uvGenerated++;
                    }
                }

                bool small = r.bounds.size.magnitude < k_SmallObjectDiagonal;
                bool useLightmap = !small && SanctuaryLightmapUVs.HasLightmapUVs(mesh);
                r.receiveGI = useLightmap ? ReceiveGI.Lightmaps : ReceiveGI.LightProbes;
                if (!useLightmap) r.lightProbeUsage = LightProbeUsage.BlendProbes;
                EditorUtility.SetDirty(r);
                if (useLightmap) lightmapped++;
                else probeLit++;
            }
            if (uvGenerated > 0) AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ light probes

        static int BuildLightProbes(Transform parent)
        {
            var old = parent.Find("LightProbes");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var go = new GameObject("LightProbes");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            var group = go.AddComponent<LightProbeGroup>();

            Physics.SyncTransforms();
            var points = new List<Vector3>();

            void AddGrid(float[] xs, float z0, float z1, float dz, float[] ys)
            {
                for (float z = z0; z <= z1 + 1e-3f; z += dz)
                    foreach (var x in xs)
                    foreach (var y in ys)
                    {
                        var p = new Vector3(x, y, z);
                        if (!InsideStaticGeometry(p)) points.Add(p);
                    }
            }

            // Start corridor (2.4 m wide, 3.2 m high)
            AddGrid(new[] { -0.8f, 0f, 0.8f }, -9.5f, -1.0f, 1.7f, new[] { 0.3f, 1.2f, 2.4f });
            // Main hall (10 × 16 × 6 m): denser near the floor and at hand height, where things move
            AddGrid(new[] { -4.2f, -2.1f, 0f, 2.1f, 4.2f }, 0.6f, 15.6f, 1.5f, new[] { 0.3f, 1.2f, 2.2f, 4.0f });
            // Doorway of the monolith door (the moving slab is not static, so probes inside it are kept)
            AddGrid(new[] { -1f, 0f, 1f }, 16.5f, 16.5f, 1f, new[] { 0.3f, 1.2f, 2.4f, 3.5f });
            // Vault (7.5 × 7.5 × 4.5 m)
            AddGrid(new[] { -3f, -1.5f, 0f, 1.5f, 3f }, 17.6f, 24.2f, 1.32f, new[] { 0.3f, 1.2f, 2.2f, 3.6f });
            // Extra ring around the Rysunek Pośrednika (it will be picked up later)
            foreach (var p in new[] { new Vector3(0.8f, 1.6f, 20.75f), new Vector3(-0.8f, 1.6f, 20.75f), new Vector3(0f, 1.6f, 19.95f), new Vector3(0f, 1.6f, 21.55f) })
                if (!InsideStaticGeometry(p)) points.Add(p);

            group.probePositions = points.ToArray(); // the group sits at the world origin → local = world
            return points.Count;
        }

        static bool InsideStaticGeometry(Vector3 p)
        {
            foreach (var c in Physics.OverlapSphere(p, 0.1f, ~0, QueryTriggerInteraction.Ignore))
                if (GameObjectUtility.GetStaticEditorFlags(c.gameObject) != 0) return true;
            return false;
        }

        // ------------------------------------------------------------------ reflection probes

        static void BuildReflectionProbes(Transform parent)
        {
            var old = parent.Find("ReflectionProbes");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject("ReflectionProbes").transform;
            root.SetParent(parent, false);

            // capture point at eye height, box = the room
            Probe(root, "ReflectionProbe_Corridor", new Vector3(0f, 1.6f, -5.8f), new Vector3(0f, 1.6f, -5.8f), new Vector3(2.4f, 3.2f, 10.4f));
            Probe(root, "ReflectionProbe_MainHall", new Vector3(0f, 1.6f, 8f), new Vector3(0f, 3f, 8f), new Vector3(10f, 6f, 17f));
            Probe(root, "ReflectionProbe_Vault", new Vector3(0f, 1.6f, 19.2f), new Vector3(0f, 2.25f, 20.75f), new Vector3(7.5f, 4.5f, 7.5f));
        }

        static void Probe(Transform parent, string name, Vector3 capture, Vector3 boxCenter, Vector3 boxSize)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = capture;
            var rp = go.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Baked;
            rp.center = boxCenter - capture;
            rp.size = boxSize;
            rp.boxProjection = true;
            rp.resolution = 128;
            rp.hdr = true;
            rp.blendDistance = 0.5f;
            rp.importance = 1;
        }

        // ------------------------------------------------------------------ URP assets

        static void ConfigureRenderPipelineAssets()
        {
            var assets = new HashSet<RenderPipelineAsset>();
            if (GraphicsSettings.defaultRenderPipeline != null) assets.Add(GraphicsSettings.defaultRenderPipeline);
            for (int i = 0; i < QualitySettings.count; i++)
            {
                var a = QualitySettings.GetRenderPipelineAssetAt(i);
                if (a != null) assets.Add(a);
            }

            foreach (var asset in assets)
            {
                var so = new SerializedObject(asset);
                bool quest = asset.name.IndexOf("Mobile", StringComparison.OrdinalIgnoreCase) >= 0;
                var changes = new List<string>();
                SetInt(so, "m_MSAA", 4, changes);                               // anti-aliasing is a comfort feature in VR (no edge shimmer)
                SetBool(so, "m_RequireOpaqueTexture", false, changes);          // extra full-screen copy per eye, not used
                SetBool(so, "m_RequireDepthTexture", false, changes);           // same
                SetBool(so, "m_AdditionalLightShadowsSupported", false, changes);
                SetBool(so, "m_MainLightShadowsSupported", true, changes);          // the sun through the ceiling holes
                SetFloat(so, "m_ShadowDistance", 45f, changes);                     // whole sanctuary (36 m): no sunlight leaking far away
                SetInt(so, "m_ShadowCascadeCount", 1, changes);
                SetInt(so, "m_MainLightShadowmapResolution", quest ? 1024 : 2048, changes);
                SetBool(so, "m_SoftShadowsSupported", !quest, changes);
                SetBool(so, "m_MixedLightingSupported", true, changes);
                SetBool(so, "m_ReflectionProbeBlending", true, changes);
                SetBool(so, "m_ReflectionProbeBoxProjection", true, changes);
                SetBool(so, "m_UseSRPBatcher", true, changes);
                if (quest) SetBool(so, "m_SupportsHDR", false, changes);       // HDR doubles bandwidth on the Quest GPU
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
                SetupState.Log($"URP asset '{asset.name}': {(changes.Count > 0 ? string.Join(", ", changes) : "already VR-ready")}");
            }
            AssetDatabase.SaveAssets();
        }

        static void SetInt(SerializedObject so, string prop, int value, List<string> changes)
        {
            var p = so.FindProperty(prop);
            if (p == null || p.intValue == value) return;
            changes.Add($"{prop} {p.intValue}→{value}");
            p.intValue = value;
        }

        static void SetBool(SerializedObject so, string prop, bool value, List<string> changes)
        {
            var p = so.FindProperty(prop);
            if (p == null || p.boolValue == value) return;
            changes.Add($"{prop} {p.boolValue}→{value}");
            p.boolValue = value;
        }

        static void SetFloat(SerializedObject so, string prop, float value, List<string> changes)
        {
            var p = so.FindProperty(prop);
            if (p == null || Mathf.Approximately(p.floatValue, value)) return;
            changes.Add($"{prop} {p.floatValue}→{value}");
            p.floatValue = value;
        }

        // ------------------------------------------------------------------ bake

        public static void Bake()
        {
            if (Lightmapping.isRunning)
            {
                SetupState.Log("A lighting bake is already running.", true);
                return;
            }
            Lightmapping.lightingSettings = EnsureLightingSettings();
            Lightmapping.bakeCompleted -= OnBakeCompleted;
            Lightmapping.bakeCompleted += OnBakeCompleted;
            s_BakeStart = EditorApplication.timeSinceStartup;
            if (Lightmapping.BakeAsync())
                SetupState.Log("Baking lighting… (progress bar in the bottom-right corner of the editor; do not enter Play Mode until it finishes)");
            else
            {
                Lightmapping.bakeCompleted -= OnBakeCompleted;
                SetupState.Log("Lightmapping.BakeAsync() did not start – check the Console / Lighting window.", true);
            }
        }

        static void OnBakeCompleted()
        {
            Lightmapping.bakeCompleted -= OnBakeCompleted;
            SaveActiveScene();
            var probes = LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.count : 0;
            SetupState.Log($"Lighting baked in {EditorApplication.timeSinceStartup - s_BakeStart:0} s: " +
                           $"{LightmapSettings.lightmaps.Length} lightmap(s), {probes} light probes. Scene saved.");
        }

        // ------------------------------------------------------------------ helpers

        public static bool OpenSanctuaryScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Legacies", "Exit Play Mode first.", "OK");
                return false;
            }
            var active = EditorSceneManager.GetActiveScene();
            if (active.path == SetupState.ScenePath) return true;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            EditorSceneManager.OpenScene(SetupState.ScenePath, OpenSceneMode.Single);
            return true;
        }

        public static void SaveActiveScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        static Transform FindRoot(string name)
        {
            foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                if (go.name == name) return go.transform;
            return null;
        }
    }
}
