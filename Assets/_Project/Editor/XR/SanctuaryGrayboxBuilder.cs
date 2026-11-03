using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Legacies.Traps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Builds SanctuaryScene: XR rig (Sprint 1) + graybox of the hidden sanctuary of Osiris (Sprint 2).
    /// Interior 8 x 8 m, 3.2 m ceiling, a 1 x 1 m crack in the ceiling lets a shaft of sunlight fall on
    /// the altar with the Rysunek Pośrednika. Units are metres; the room is centred on the world origin.
    /// </summary>
    public static class SanctuaryGrayboxBuilder
    {
        const string k_MeshFolder = "Assets/_Project/Art/Meshes/Generated";

        // Room dimensions (metres)
        const float H = 3.2f;          // ceiling height – low and oppressive
        const float Half = 4f;         // interior half-size (8 x 8)
        const float T = 0.4f;          // wall thickness
        const float DoorW = 1.6f, DoorH = 2.4f;
        const float CorridorLen = 2.5f;

        static readonly Vector3 k_PlayerStart = new Vector3(0f, 0f, -2.6f);

        const StaticEditorFlags k_Static =
            StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
            StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic;

        static SanctuaryMaterialSet M;

        [MenuItem("Legacies/Sanctuary/Rebuild SanctuaryScene (graybox)", priority = 100)]
        static void RebuildMenu()
        {
            if (!EditorUtility.DisplayDialog("Rebuild SanctuaryScene",
                    "The scene will be regenerated from code. Manual changes in SanctuaryScene will be lost. Continue?",
                    "Rebuild", "Cancel")) return;
            SanctuaryMaterials.ConfigureTextureImporters();
            Build(SanctuaryMaterials.CreateOrUpdate());
        }

        public static void Build(SanctuaryMaterialSet materials)
        {
            M = materials;
            PrepareMeshFolder();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var xr = Group("XR", null);
            var env = Group("Environment", null);
            var props = Group("Props", null);
            var lighting = Group("Lighting", null);

            var floors = BuildShell(env);
            BuildColumns(Group("Columns", env));
            BuildRubble(Group("Rubble", env));
            BuildPedestal(Group("Pedestal_Altar", props));
            BuildStatue(Group("Statue_Osiris", props));
            BuildFrescoes(Group("Frescoes", props));
            var braziers = BuildBraziers(Group("Braziers", props));
            BuildCurtain(Group("BandageCurtain", props));
            BuildDartSlots(Group("Traps_DartSlots", props));
            BuildLighting(lighting, braziers);
            ConfigureEnvironment();
            BuildXR(xr, floors);

            XRProjectConfigurator.EnsureFolder(Path.GetDirectoryName(SetupState.ScenePath));
            if (!EditorSceneManager.SaveScene(scene, SetupState.ScenePath))
                throw new Exception("Could not save " + SetupState.ScenePath);
            AddSceneToBuild();
            AssetDatabase.SaveAssets();
            SetupState.Log($"SanctuaryScene saved: {SetupState.ScenePath} ({CountObjects(scene)} GameObjects).");
        }

        // ================================================================== shell

        static List<GameObject> BuildShell(Transform env)
        {
            var floorG = Group("Floor", env);
            var wallG = Group("Walls", env);
            var ceilG = Group("Ceiling", env);
            float outer = Half + T;                     // 4.4
            float wallZ = Half + T / 2f;                // 4.2
            float corrStart = -outer;                   // -4.4
            float corrEnd = corrStart - CorridorLen;    // -6.9
            float corrHalf = DoorW / 2f;                // 0.8

            var floors = new List<GameObject>
            {
                Box("Floor_Chamber", floorG, new Vector3(0, -0.1f, 0), new Vector3(outer * 2, 0.2f, outer * 2), M.Floor),
                Box("Floor_Corridor", floorG, new Vector3(0, -0.1f, (corrStart + corrEnd - T) / 2f),
                    new Vector3(DoorW + 2 * T, 0.2f, CorridorLen + T), M.Floor),
            };

            // Chamber walls
            Box("Wall_North", wallG, new Vector3(0, H / 2, wallZ), new Vector3(outer * 2, H, T), M.Sandstone);
            Box("Wall_East", wallG, new Vector3(wallZ, H / 2, 0), new Vector3(T, H, Half * 2), M.Sandstone);
            Box("Wall_West", wallG, new Vector3(-wallZ, H / 2, 0), new Vector3(T, H, Half * 2), M.Sandstone);
            float sideW = outer - corrHalf; // 3.6
            Box("Wall_South_Left", wallG, new Vector3(-(corrHalf + sideW / 2), H / 2, -wallZ), new Vector3(sideW, H, T), M.Sandstone);
            Box("Wall_South_Right", wallG, new Vector3(corrHalf + sideW / 2, H / 2, -wallZ), new Vector3(sideW, H, T), M.Sandstone);
            Box("Wall_South_Lintel", wallG, new Vector3(0, (DoorH + H) / 2, -wallZ), new Vector3(DoorW, H - DoorH, T), M.Basalt);

            // Entrance corridor (sealed at the far end – future puzzle exit)
            float corrMidZ = (corrStart + corrEnd) / 2f;
            Box("Corridor_Wall_Left", wallG, new Vector3(-(corrHalf + T / 2), DoorH / 2, corrMidZ), new Vector3(T, DoorH, CorridorLen), M.Sandstone);
            Box("Corridor_Wall_Right", wallG, new Vector3(corrHalf + T / 2, DoorH / 2, corrMidZ), new Vector3(T, DoorH, CorridorLen), M.Sandstone);
            Box("Corridor_SealedDoor", wallG, new Vector3(0, DoorH / 2, corrEnd - T / 2), new Vector3(DoorW + 2 * T, DoorH, T), M.Basalt);
            var corrCeil = Box("Corridor_Ceiling", ceilG, new Vector3(0, DoorH + 0.15f, (corrStart + corrEnd - T) / 2f),
                new Vector3(DoorW + 2 * T, 0.3f, CorridorLen + T), M.SandstoneCeiling);
            corrCeil.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.TwoSided;

            // Ceiling slab with a 1 x 1 m crack above the altar (the only daylight in the tomb)
            const float hole = 0.5f, slab = 0.3f;
            float cy = H + slab / 2;
            float depth = outer - hole; // 3.9
            var ceil = new[]
            {
                Box("Ceiling_North", ceilG, new Vector3(0, cy, hole + depth / 2), new Vector3(outer * 2, slab, depth), M.SandstoneCeiling),
                Box("Ceiling_South", ceilG, new Vector3(0, cy, -(hole + depth / 2)), new Vector3(outer * 2, slab, depth), M.SandstoneCeiling),
                Box("Ceiling_East", ceilG, new Vector3(hole + depth / 2, cy, 0), new Vector3(depth, slab, hole * 2), M.SandstoneCeiling),
                Box("Ceiling_West", ceilG, new Vector3(-(hole + depth / 2), cy, 0), new Vector3(depth, slab, hole * 2), M.SandstoneCeiling),
            };
            foreach (var c in ceil) c.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.TwoSided;
            // broken edge of the crack
            Box("Ceiling_CrackChunk", ceilG, new Vector3(0.38f, H - 0.06f, 0.42f), new Vector3(0.35f, 0.16f, 0.3f), M.SandstoneCeiling,
                new Vector3(8, 25, -12), collider: false);

            return floors;
        }

        // ================================================================== columns

        struct ColumnDef { public string Name; public float X, Z, Broken; public Vector3 FallDir; }

        static void BuildColumns(Transform parent)
        {
            const float colX = 3.35f, diam = 0.55f;
            var defs = new[]
            {
                new ColumnDef { Name = "Column_W1_Intact", X = -colX, Z = 2.6f },
                new ColumnDef { Name = "Column_W2_Broken", X = -colX, Z = 0f, Broken = 1.4f, FallDir = new Vector3(1, 0, -0.4f) },
                new ColumnDef { Name = "Column_W3_Stump", X = -colX, Z = -2.6f, Broken = 0.6f, FallDir = new Vector3(1, 0, 0.6f) },
                new ColumnDef { Name = "Column_E1_Broken", X = colX, Z = 2.6f, Broken = 2.1f, FallDir = new Vector3(-1, 0, -0.3f) },
                new ColumnDef { Name = "Column_E2_Intact", X = colX, Z = 0f },
                new ColumnDef { Name = "Column_E3_Fallen", X = colX, Z = -2.6f, Broken = 0.9f },
            };

            foreach (var d in defs)
            {
                var col = Group(d.Name, parent);
                col.localPosition = new Vector3(d.X, 0, d.Z);
                Box("Plinth", col, new Vector3(0, 0.08f, 0), new Vector3(0.8f, 0.16f, 0.8f), M.Column);
                if (d.Broken <= 0f)
                {
                    float shaftH = H - 0.16f - 0.22f;
                    Cylinder("Shaft", col, new Vector3(0, 0.16f + shaftH / 2, 0), diam, shaftH, M.Column);
                    Box("Capital", col, new Vector3(0, H - 0.11f, 0), new Vector3(0.8f, 0.22f, 0.8f), M.Column);
                }
                else
                {
                    Cylinder("Shaft_Broken", col, new Vector3(0, 0.16f + d.Broken / 2, 0), diam, d.Broken, M.Column);
                    Box("BreakShard", col, new Vector3(0.05f, 0.16f + d.Broken + 0.02f, -0.03f), new Vector3(0.42f, 0.16f, 0.36f), M.Column,
                        new Vector3(14, 30, -9), collider: false);
                    if (d.FallDir != Vector3.zero)
                    {
                        var dir = d.FallDir.normalized;
                        float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                        Cylinder("FallenDrum", col, dir * 0.9f + new Vector3(0, diam / 2, 0), diam, 0.6f, M.Column,
                            new Vector3(0, yaw, 90));
                    }
                }
            }

            // The great fallen shaft of E3 lying across the east aisle
            Cylinder("FallenShaft_E3", parent, new Vector3(2.35f, 0.275f, -2.2f), diam, 1.7f, M.Column, new Vector3(0, 35, 90));
        }

        static void BuildRubble(Transform parent)
        {
            var rng = new System.Random(1234);
            var spots = new[] { new Vector3(-3.0f, 0, 0.3f), new Vector3(-2.9f, 0, -2.3f), new Vector3(2.9f, 0, 2.3f),
                                new Vector3(2.7f, 0, -1.8f), new Vector3(1.2f, 0, 1.9f), new Vector3(-0.4f, 0, -3.6f) };
            int i = 0;
            foreach (var s in spots)
            {
                int n = 2 + rng.Next(3);
                for (int k = 0; k < n; k++)
                {
                    float sx = 0.08f + (float)rng.NextDouble() * 0.22f;
                    var size = new Vector3(sx, sx * (0.5f + (float)rng.NextDouble() * 0.5f), sx * (0.7f + (float)rng.NextDouble() * 0.5f));
                    var pos = s + new Vector3((float)rng.NextDouble() * 0.6f - 0.3f, size.y * 0.4f, (float)rng.NextDouble() * 0.6f - 0.3f);
                    var rot = new Vector3(rng.Next(-20, 20), rng.Next(0, 360), rng.Next(-20, 20));
                    Box($"Rubble_{i++:00}", parent, pos, size, M.Column, rot, collider: false);
                }
            }
        }

        // ================================================================== props

        static void BuildPedestal(Transform p)
        {
            Box("Plinth", p, new Vector3(0, 0.09f, 0), new Vector3(1.3f, 0.18f, 1.3f), M.Basalt);
            Box("Shaft", p, new Vector3(0, 0.18f + 0.41f, 0), new Vector3(0.72f, 0.82f, 0.72f), M.Basalt);
            Box("Top", p, new Vector3(0, 1.065f, 0), new Vector3(0.98f, 0.13f, 0.98f), M.Basalt);
            Cylinder("Cradle_Ring", p, new Vector3(0, 1.15f, 0), 0.3f, 0.04f, M.Bronze);

            var anchor = new GameObject("ArtifactSocket_Anchor").transform; // future XRSocketInteractor
            anchor.SetParent(p, false);
            anchor.localPosition = new Vector3(0, 1.31f, 0);

            var artifact = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            artifact.name = "Artifact_RysunekPosrednika_Placeholder";
            artifact.transform.SetParent(p, false);
            artifact.transform.localPosition = new Vector3(0, 1.31f, 0);
            artifact.transform.localScale = Vector3.one * 0.28f;
            artifact.transform.localRotation = Quaternion.Euler(0, 180, 0);
            artifact.GetComponent<Renderer>().sharedMaterial = M.Artifact;
            // not static: it will be grabbed in a later sprint
        }

        static void BuildStatue(Transform p)
        {
            Box("Base", p, new Vector3(0, 0.25f, 3.45f), new Vector3(1.3f, 0.5f, 0.9f), M.Basalt);
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body_Mummiform";
            body.transform.SetParent(p, false);
            body.transform.localPosition = new Vector3(0, 1.5f, 3.45f);
            body.transform.localScale = new Vector3(0.62f, 1.0f, 0.48f);
            body.GetComponent<Renderer>().sharedMaterial = M.Basalt;
            MakeStatic(body);
            Cylinder("Crown_Atef", p, new Vector3(0, 2.62f, 3.45f), 0.26f, 0.42f, M.Basalt, collider: false);
            var top = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            top.name = "Crown_Top";
            top.transform.SetParent(p, false);
            top.transform.localPosition = new Vector3(0, 2.86f, 3.45f);
            top.transform.localScale = Vector3.one * 0.18f;
            top.GetComponent<Renderer>().sharedMaterial = M.Bronze;
            Object.DestroyImmediate(top.GetComponent<Collider>());
            MakeStatic(top);
            Box("Crook", p, new Vector3(-0.06f, 1.75f, 3.2f), new Vector3(0.5f, 0.07f, 0.1f), M.Bronze, new Vector3(0, 0, 28), collider: false);
            Box("Flail", p, new Vector3(0.06f, 1.75f, 3.2f), new Vector3(0.5f, 0.07f, 0.1f), M.Bronze, new Vector3(0, 0, -28), collider: false);
        }

        static void BuildFrescoes(Transform p)
        {
            float z = Half - 0.015f;
            Box("Fresco_North_Left", p, new Vector3(-2.3f, 1.75f, z), new Vector3(1.6f, 1.7f, 0.03f), M.Fresco, collider: false);
            Box("Fresco_North_Right", p, new Vector3(2.3f, 1.75f, z), new Vector3(1.6f, 1.7f, 0.03f), M.Fresco, collider: false);
            Box("Fresco_South_Left", p, new Vector3(-2.5f, 1.75f, -z), new Vector3(1.6f, 1.7f, 0.03f), M.Fresco, collider: false);
            Box("Fresco_South_Right", p, new Vector3(2.5f, 1.75f, -z), new Vector3(1.6f, 1.7f, 0.03f), M.Fresco, collider: false);
        }

        static Transform[] BuildBraziers(Transform p)
        {
            var result = new List<Transform>();
            foreach (var x in new[] { -1.7f, 1.7f })
            {
                var b = Group(x < 0 ? "Brazier_L" : "Brazier_R", p);
                b.localPosition = new Vector3(x, 0, 1.2f);
                Cylinder("Stand", b, new Vector3(0, 0.45f, 0), 0.14f, 0.9f, M.Bronze);
                Cylinder("Bowl", b, new Vector3(0, 0.93f, 0), 0.5f, 0.07f, M.Bronze);
                var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                flame.name = "Flame_Placeholder";
                flame.transform.SetParent(b, false);
                flame.transform.localPosition = new Vector3(0, 1.02f, 0);
                flame.transform.localScale = new Vector3(0.22f, 0.16f, 0.22f);
                var r = flame.GetComponent<Renderer>();
                r.sharedMaterial = M.Flame;
                r.shadowCastingMode = ShadowCastingMode.Off;
                Object.DestroyImmediate(flame.GetComponent<Collider>());
                result.Add(b);
            }
            return result.ToArray();
        }

        static void BuildCurtain(Transform p)
        {
            // Strips of rotten bandages hanging in the doorway (lore: "zasłony ze sparciałych bandaży")
            var rng = new System.Random(77);
            int i = 0;
            for (float x = -0.66f; x <= 0.67f; x += 0.22f)
            {
                float len = 1.3f + (float)rng.NextDouble() * 1.0f;
                var strip = Box($"Bandage_{i++:00}", p, new Vector3(x, DoorH - 0.02f - len / 2, -Half - 0.05f),
                    new Vector3(0.16f, len, 0.012f), M.Linen,
                    new Vector3(rng.Next(-4, 4), rng.Next(-10, 10), rng.Next(-3, 3)), collider: false);
                strip.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        static void BuildDartSlots(Transform p)
        {
            // Narrow slits at chest/hip height in the side walls, aimed across the altar approach.
            int i = 0;
            foreach (var side in new[] { -1f, 1f })
            foreach (var z in new[] { -1.3f, 1.3f })
            foreach (var y in new[] { 1.0f, 1.45f })
            {
                string wall = side < 0 ? "W" : "E";
                var slot = Box($"DartSlot_{wall}_{i++:00}", p, new Vector3(side * (Half - 0.005f), y, z),
                    new Vector3(0.03f, 0.06f, 0.32f), M.DartSlot, collider: false);
                var spawn = new GameObject("SpawnPoint").transform;
                spawn.SetParent(p, false);
                spawn.position = new Vector3(side * (Half - 0.06f), y, z);
                spawn.rotation = Quaternion.LookRotation(new Vector3(-side, 0, 0));
                spawn.SetParent(slot.transform, true);
                var ds = slot.AddComponent<DartSlot>();
                ds.spawnPoint = spawn;
                ds.trapGroup = "PedestalTrial";
            }
        }

        // ================================================================== lighting

        static void BuildLighting(Transform p, Transform[] braziers)
        {
            var sun = NewLight("Sun_ThroughCeilingCrack", p, LightType.Directional, new Color(1f, 0.93f, 0.8f), 2.2f);
            sun.transform.rotation = Quaternion.Euler(82f, -25f, 0f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 1f;

            foreach (var b in braziers)
            {
                var l = NewLight(b.name + "_Light", p, LightType.Point, new Color(1f, 0.56f, 0.25f), 2.6f);
                l.transform.position = b.position + new Vector3(0, 1.25f, 0);
                l.range = 6.5f;
            }

            var glow = NewLight("Artifact_Glow", p, LightType.Point, new Color(0.4f, 0.65f, 1f), 0.9f);
            glow.transform.position = new Vector3(0, 1.35f, 0);
            glow.range = 2.2f;

            var fill = NewLight("Corridor_Fill", p, LightType.Point, new Color(1f, 0.7f, 0.45f), 0.45f);
            fill.transform.position = new Vector3(0, 1.9f, -5.6f);
            fill.range = 3.2f;
        }

        static Light NewLight(string name, Transform parent, LightType type, Color color, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.intensity = intensity;
            l.shadows = LightShadows.None; // Quest budget: only the sun casts shadows
            l.lightmapBakeType = LightmapBakeType.Realtime;
            return l;
        }

        static void ConfigureEnvironment()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.11f, 0.09f, 0.07f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.035f;
            RenderSettings.fogColor = new Color(0.16f, 0.12f, 0.08f);
            RenderSettings.reflectionIntensity = 0.25f;
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            RenderSettings.sun = sun;
        }

        // ================================================================== XR rig (Sprint 1)

        static void BuildXR(Transform xr, List<GameObject> floors)
        {
            // Interaction manager (XRI would create one at runtime, but an explicit one is clearer)
            new GameObject("XR Interaction Manager", typeof(XRInteractionManager)).transform.SetParent(xr, false);

            var originPrefab = FindSamplePrefab("XR Origin (XR Rig).prefab", "Starter Assets");
            if (originPrefab == null) throw new Exception("XR Origin (XR Rig) prefab not found – Starter Assets sample missing.");
            var origin = (GameObject)PrefabUtility.InstantiatePrefab(originPrefab, xr.gameObject.scene);
            origin.transform.SetParent(xr, false);
            origin.transform.SetPositionAndRotation(k_PlayerStart, Quaternion.identity);
            SetupState.Log("XR Origin (XR Rig) placed at " + k_PlayerStart + " from " + AssetDatabase.GetAssetPath(originPrefab));

            AddTunnelingVignette(origin);

            var simPrefab = FindSamplePrefab("XR Device Simulator.prefab", "XR Device Simulator");
            if (simPrefab != null)
            {
                var sim = (GameObject)PrefabUtility.InstantiatePrefab(simPrefab, xr.gameObject.scene);
                sim.transform.SetParent(xr, false);
                sim.tag = "EditorOnly"; // stripped from builds – simulator is for the Editor only
            }
            else SetupState.Log("XR Device Simulator prefab not found – simulator not added.", true);

            // Teleportation on the floor (Interaction Layer 'Teleport' = the one the Starter rig's teleport ray uses)
            int mask = InteractionLayerMask.GetMask("Teleport");
            if (mask == 0) mask = 1 << 31;
            foreach (var f in floors)
            {
                var area = f.AddComponent<TeleportationArea>();
                area.interactionLayers = mask;
            }
        }

        static void AddTunnelingVignette(GameObject origin)
        {
            var cam = origin.GetComponentInChildren<Camera>(true);
            var prefab = FindSamplePrefab("TunnelingVignette.prefab", "Starter Assets");
            if (cam == null || prefab == null) { SetupState.Log("Tunneling vignette not added (camera or prefab missing).", true); return; }

            var vignette = (GameObject)PrefabUtility.InstantiatePrefab(prefab, origin.scene);
            vignette.transform.SetParent(cam.transform, false);
            var controller = vignette.GetComponentInChildren<TunnelingVignetteController>(true);
            if (controller == null) { SetupState.Log("TunnelingVignetteController not found on the vignette prefab.", true); return; }

            controller.locomotionVignetteProviders.Clear();
            foreach (var lp in origin.GetComponentsInChildren<LocomotionProvider>(true))
            {
                if (!DerivesFrom(lp.GetType(), "ContinuousMoveProvider", "ContinuousTurnProvider", "TwoHandedGrabMoveProvider")) continue;
                controller.locomotionVignetteProviders.Add(new LocomotionVignetteProvider { locomotionProvider = lp, enabled = true });
            }
            EditorUtility.SetDirty(controller);
            SetupState.Log($"Comfort: tunneling vignette on Main Camera, driven by {controller.locomotionVignetteProviders.Count} locomotion providers.");
        }

        static bool DerivesFrom(Type t, params string[] names)
        {
            for (; t != null; t = t.BaseType)
                if (names.Contains(t.Name)) return true;
            return false;
        }

        static GameObject FindSamplePrefab(string fileName, string sampleFolder)
        {
            return AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Samples" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileName(p) == fileName && p.Contains("/" + sampleFolder + "/"))
                .OrderByDescending(p => p, StringComparer.Ordinal) // newest XRI version folder first
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .FirstOrDefault(g => g != null);
        }

        // ================================================================== primitives with metre-based UVs

        static Transform Group(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            if (parent != null) t.SetParent(parent, false);
            return t;
        }

        static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat,
                              Vector3? euler = null, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Place(go, name, parent, pos, size, euler);
            ApplyMetreUVs(go, size, false);
            Finish(go, mat, collider);
            return go;
        }

        static GameObject Cylinder(string name, Transform parent, Vector3 pos, float diameter, float height, Material mat,
                                   Vector3? euler = null, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var scale = new Vector3(diameter, height / 2f, diameter); // Unity cylinder is 2 m tall
            Place(go, name, parent, pos, scale, euler);
            ApplyMetreUVs(go, scale, true);
            Finish(go, mat, collider);
            return go;
        }

        static void Place(GameObject go, string name, Transform parent, Vector3 pos, Vector3 scale, Vector3? euler)
        {
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
            go.transform.localScale = scale;
        }

        static void Finish(GameObject go, Material mat, bool collider)
        {
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            MakeStatic(go);
        }

        static void MakeStatic(GameObject go) => GameObjectUtility.SetStaticEditorFlags(go, k_Static);

        /// <summary>
        /// Replaces the primitive's mesh with a copy whose UVs are expressed in world metres (box projection,
        /// cylindrical for cylinder sides) so textures keep a constant texel density on stretched primitives.
        /// </summary>
        static void ApplyMetreUVs(GameObject go, Vector3 scale, bool cylinder)
        {
            var mf = go.GetComponent<MeshFilter>();
            var mesh = Object.Instantiate(mf.sharedMesh); // fresh primitive -> still the built-in mesh
            mesh.name = $"{go.transform.parent?.name}_{go.name}_uv";

            var offset = go.transform.position;
            var v = mesh.vertices; var n = mesh.normals; var uv0 = mesh.uv;
            var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var p = Vector3.Scale(v[i], scale) + offset;
                var an = new Vector3(Mathf.Abs(n[i].x), Mathf.Abs(n[i].y), Mathf.Abs(n[i].z));
                if (cylinder && an.y < 0.5f) uv[i] = new Vector2(uv0[i].x * Mathf.PI * scale.x, p.y);
                else if (an.x >= an.y && an.x >= an.z) uv[i] = new Vector2(p.z, p.y);
                else if (an.y >= an.z) uv[i] = new Vector2(p.x, p.z);
                else uv[i] = new Vector2(p.x, p.y);
            }
            mesh.uv = uv;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            var path = AssetDatabase.GenerateUniqueAssetPath($"{k_MeshFolder}/{Sanitize(mesh.name)}.asset");
            AssetDatabase.CreateAsset(mesh, path);
            mf.sharedMesh = mesh;
        }

        static string Sanitize(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_').ToArray());

        static void PrepareMeshFolder()
        {
            if (AssetDatabase.IsValidFolder(k_MeshFolder)) AssetDatabase.DeleteAsset(k_MeshFolder);
            XRProjectConfigurator.EnsureFolder(k_MeshFolder);
        }

        static void AddSceneToBuild()
        {
            var list = EditorBuildSettings.scenes.Where(s => s.path != SetupState.ScenePath).ToList();
            list.Insert(0, new EditorBuildSettingsScene(SetupState.ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        static int CountObjects(Scene scene) =>
            scene.GetRootGameObjects().Sum(r => r.GetComponentsInChildren<Transform>(true).Length);
    }
}
