using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Legacies.Atmosphere;
using Legacies.Doors;
using Legacies.Player;
using Legacies.Puzzle;
using Legacies.Traps;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Builds SanctuaryScene (graybox v2). Everything lies on the +Z "passage axis":
    ///
    ///   Start corridor (z -11 … -0.6, 2.4 × 3.2 m, daylight from a collapsed ceiling)
    ///   → Main puzzle hall (10 m wide, 16 m long, 6 m high, z 0 … 16)
    ///       puzzle zone = north end: Altar of the Covenant (4 amulet sockets) + dart slits in the side walls
    ///   → Monolith door in the 1 m thick north wall (z 16 … 17), sinks into the floor when the puzzle is solved
    ///   → Vault (7.5 × 7.5 × 4.5 m, z 17 … 24.5) with the Rysunek Pośrednika on its pedestal.
    /// Sprint 5: the start menu stands in the corridor (Stele of the Covenant, z -7.3), HUD on the wrist + objective scroll.
    ///
    /// Units are metres. Re-running regenerates the whole scene.
    /// </summary>
    public static class SanctuaryGrayboxBuilder
    {
        const string k_MeshFolder = "Assets/_Project/Art/Meshes/Generated";
        const string k_DartPrefab = "Assets/_Project/Prefabs/Traps/Dart.prefab";

        // --- Main hall
        const float HallHalfW = 5f, HallLen = 16f, HallH = 6f, WallT = 0.6f, NorthWallT = 1f;
        // --- Corridor
        const float CorrHalfW = 1.2f, CorrH = 3.2f, CorrLen = 10f, CorrWallT = 0.4f;
        // --- Monolith door opening
        const float DoorHalfW = 1.5f, DoorH = 4f;
        // --- Vault
        const float VaultHalf = 3.75f, VaultH = 4.5f, VaultWallT = 0.6f;

        static float CorrStartZ => -WallT - CorrLen;            // -10.6
        static float VaultZ0 => HallLen + NorthWallT;           // 17
        static float VaultZ1 => VaultZ0 + VaultHalf * 2;        // 24.5
        static float VaultCenterZ => (VaultZ0 + VaultZ1) / 2f;  // 20.75

        static readonly Vector3 k_PlayerStart = new Vector3(0f, 0f, -8.8f);
        static readonly Vector3 k_Respawn = new Vector3(0f, 0f, 1.5f);

        // Sprint 3: dim daylight falling steeply (20° from vertical) towards +Z through holes in the ceilings.
        static readonly Vector3 k_SunEuler = new Vector3(70f, -20f, 0f);

        /// <summary>Openings in the ceilings (world XZ rectangle + height of the ceiling's underside).</summary>
        struct SkyHole { public string Name; public float X0, X1, Z0, Z1, CeilingY; }

        // Each hole is placed so that, with k_SunEuler, its patch of sunlight lands on something meaningful.
        static readonly SkyHole[] k_SkyHoles =
        {
            new SkyHole { Name = "Corridor_Collapse", X0 = -0.5f, X1 = 0.5f, Z0 = -10.1f, Z1 = -9.1f, CeilingY = CorrH },   // on the player's start
            new SkyHole { Name = "Hall_PharaohLure", X0 = 0.12f, X1 = 1.12f, Z0 = 3.79f, Z1 = 4.79f, CeilingY = HallH },    // on the Pharaoh's seal (the decoy!)
            new SkyHole { Name = "Hall_WestCrack", X0 = -2.7f, X1 = -2.25f, Z0 = 8.6f, Z1 = 11.2f, CeilingY = HallH },      // long crack, floor west of the altar
            new SkyHole { Name = "Hall_EastCrack", X0 = 2.0f, X1 = 2.6f, Z0 = 1.0f, Z1 = 1.6f, CeilingY = HallH },          // on the fallen column E1
            new SkyHole { Name = "Vault_Crack", X0 = -0.05f, X1 = 0.85f, Z0 = 19.21f, Z1 = 20.11f, CeilingY = VaultH },     // on the Rysunek Pośrednika
        };

        static IEnumerable<SkyHole> HolesAt(float ceilingY) => k_SkyHoles.Where(h => Mathf.Approximately(h.CeilingY, ceilingY));

        // Correct order on the altar, left → right as seen by the player (facing the door, +Z).
        static readonly GodSymbol[] k_Solution = { GodSymbol.Anubis, GodSymbol.Sekhmet, GodSymbol.Set, GodSymbol.Sobek };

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

            // Sprint 3: the rebuild regenerates every mesh, so the old lightmaps no longer match – bake again.
            if (EditorUtility.DisplayDialog("Bake lighting",
                    "SanctuaryScene was rebuilt. Lights are Baked, so the scene stays dark until lighting is baked (about 1–3 min). Bake now?",
                    "Bake now", "Later"))
                SanctuaryLighting.Bake();
        }

        public static void Build(SanctuaryMaterialSet materials)
        {
            M = materials;
            PrepareMeshFolder();
            var dartPrefab = CreateDartPrefab();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var xr = Group("XR", null);
            var env = Group("Environment", null);
            var puzzleRoot = Group("PuzzleArea", null);
            var doors = Group("Doors", null);
            var vault = Group("Vault", null);
            var lighting = Group("Lighting", null);

            var floors = new List<GameObject>();
            floors.AddRange(BuildCorridor(Group("Corridor", env)));
            var hall = Group("MainHall", env);
            floors.AddRange(BuildHallShell(hall));
            BuildHallColumns(Group("Columns", hall));
            BuildHallDecor(hall);
            var tables = BuildOfferingTables(Group("OfferingTables", hall));

            var puzzle = BuildPuzzle(puzzleRoot, tables, dartPrefab);
            var door = BuildMonolithDoor(doors);
            floors.AddRange(BuildVault(vault));
            BuildLighting(lighting);
            ConfigureEnvironment();

            // Puzzle → door / trap wiring (persistent, visible in the Inspector)
            if (puzzle.controller.onSolved == null) puzzle.controller.onSolved = new UnityEvent();
            if (puzzle.controller.onMistake == null) puzzle.controller.onMistake = new UnityEvent();
            UnityEventTools.AddPersistentListener(puzzle.controller.onSolved, new UnityAction(door.Open));
            UnityEventTools.AddPersistentListener(puzzle.controller.onMistake, new UnityAction(puzzle.trap.Fire));

            BuildXR(xr, floors, puzzle.respawn);

            // Sprint 3 (baked lighting, probes, camera height) + Sprint 4 (locomotion & comfort)
            SanctuaryLighting.Apply();
            SanctuaryRig.Apply(Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>(FindObjectsInactive.Include));

            // Sprint 5: start menu on the Stele of the Covenant + HUD (world-space UI, controller ray)
            SanctuaryUI.Apply();

            // Lore & hint scrolls (LoreScroll): replaces the priest-note placeholders
            SanctuaryScrolls.Apply();
            // Bigger amulets, wider hand rays, glow that survives URP material validation
            SanctuaryInteraction.Apply();
            // Sprint 6: animations (Rysunek levitation, Covenant seal), particle feedback, Djed of Return lever
            SanctuaryFeedback.Apply();

            XRProjectConfigurator.EnsureFolder(Path.GetDirectoryName(SetupState.ScenePath));
            if (!EditorSceneManager.SaveScene(scene, SetupState.ScenePath))
                throw new Exception("Could not save " + SetupState.ScenePath);
            AddSceneToBuild();
            AssetDatabase.SaveAssets();
            SetupState.Log($"SanctuaryScene v2 saved: corridor {CorrLen} m → hall {HallHalfW * 2}×{HallLen}×{HallH} m → monolith door → vault " +
                           $"{VaultHalf * 2}×{VaultHalf * 2}×{VaultH} m ({CountObjects(scene)} GameObjects).");
        }

        // ================================================================== corridor (start zone)

        static IEnumerable<GameObject> BuildCorridor(Transform root)
        {
            var floor = Group("Floor", root);
            var walls = Group("Walls", root);
            var ceil = Group("Ceiling", root);
            float z0 = CorrStartZ, z1 = -WallT, outer = CorrHalfW + CorrWallT;
            float endZ = z0 - CorrWallT; // -11.0

            var f = BoxMinMax("Floor_Corridor", floor, new Vector3(-outer, -0.2f, endZ), new Vector3(outer, 0, z1), M.Floor);

            BoxMinMax("Wall_Corridor_W", walls, new Vector3(-outer, 0, z0), new Vector3(-CorrHalfW, CorrH, z1), M.Sandstone);
            BoxMinMax("Wall_Corridor_E", walls, new Vector3(CorrHalfW, 0, z0), new Vector3(outer, CorrH, z1), M.Sandstone);
            BoxMinMax("CollapsedEntrance", walls, new Vector3(-outer, 0, endZ), new Vector3(outer, CorrH, z0), M.Sandstone);

            // Ceiling with a 1 × 1 m collapse hole above the start – the last daylight the player sees.
            SlabWithHoles("Ceiling_Corridor", ceil, -outer, outer, endZ, z1, CorrH, CorrH + 0.3f, M.SandstoneCeiling, HolesAt(CorrH));

            // Two wall torches light the way to the hall
            var torches = Group("WallTorches", root);
            WallTorch(torches, "Torch_Corridor_W", new Vector3(-(CorrHalfW - 0.15f), 2.2f, -6.5f), -1f);
            WallTorch(torches, "Torch_Corridor_E", new Vector3(CorrHalfW - 0.15f, 2.2f, -3.0f), 1f);

            // Rubble of the collapse (blocks the way back)
            var rubble = Group("Rubble", root);
            var rng = new System.Random(5);
            for (int i = 0; i < 9; i++)
            {
                float s = 0.25f + (float)rng.NextDouble() * 0.45f;
                var pos = new Vector3(-0.9f + (float)rng.NextDouble() * 1.8f, s * 0.4f, -10.45f + (float)rng.NextDouble() * 0.5f);
                Box($"Rubble_{i:00}", rubble, pos, new Vector3(s, s * 0.7f, s * 0.9f), M.Column,
                    new Vector3(rng.Next(-25, 25), rng.Next(0, 360), rng.Next(-25, 25)), collider: s > 0.4f);
            }
            return new[] { f };
        }

        // ================================================================== main hall

        static IEnumerable<GameObject> BuildHallShell(Transform hall)
        {
            var floorG = Group("Floor", hall);
            var wallG = Group("Walls", hall);
            var ceilG = Group("Ceiling", hall);
            float ox = HallHalfW + WallT;        // 5.6
            float zS = -WallT, zN = HallLen + NorthWallT; // -0.6 … 17

            // Floor in 4 chunks along Z (keeps per-object light counts low on Quest)
            var floors = new List<GameObject>();
            float chunk = (zN - zS) / 4f;
            for (int i = 0; i < 4; i++)
                floors.Add(BoxMinMax($"Floor_Hall_{i}", floorG, new Vector3(-ox, -0.2f, zS + i * chunk), new Vector3(ox, 0, zS + (i + 1) * chunk), M.Floor));

            // Side walls (split in two along Z)
            float zMid = (zS + zN) / 2f;
            BoxMinMax("Wall_Hall_W_South", wallG, new Vector3(-ox, 0, zS), new Vector3(-HallHalfW, HallH, zMid), M.Sandstone);
            BoxMinMax("Wall_Hall_W_North", wallG, new Vector3(-ox, 0, zMid), new Vector3(-HallHalfW, HallH, zN), M.Sandstone);
            BoxMinMax("Wall_Hall_E_South", wallG, new Vector3(HallHalfW, 0, zS), new Vector3(ox, HallH, zMid), M.Sandstone);
            BoxMinMax("Wall_Hall_E_North", wallG, new Vector3(HallHalfW, 0, zMid), new Vector3(ox, HallH, zN), M.Sandstone);

            // South wall with the corridor doorway (2.4 × 3.2 m)
            BoxMinMax("Wall_Hall_South_W", wallG, new Vector3(-ox, 0, zS), new Vector3(-CorrHalfW, HallH, 0), M.Sandstone);
            BoxMinMax("Wall_Hall_South_E", wallG, new Vector3(CorrHalfW, 0, zS), new Vector3(ox, HallH, 0), M.Sandstone);
            BoxMinMax("Wall_Hall_South_Lintel", wallG, new Vector3(-CorrHalfW, CorrH, zS), new Vector3(CorrHalfW, HallH, 0), M.Basalt);

            // North wall (1 m thick) with the monolith door opening (3 × 4 m)
            BoxMinMax("Wall_Hall_North_W", wallG, new Vector3(-ox, 0, HallLen), new Vector3(-DoorHalfW, HallH, zN), M.Sandstone);
            BoxMinMax("Wall_Hall_North_E", wallG, new Vector3(DoorHalfW, 0, HallLen), new Vector3(ox, HallH, zN), M.Sandstone);
            BoxMinMax("Wall_Hall_North_Lintel", wallG, new Vector3(-DoorHalfW, DoorH, HallLen), new Vector3(DoorHalfW, HallH, zN), M.Sandstone);

            // Ceiling at 6 m, broken by holes and cracks through which the sun falls into the hall
            SlabWithHoles("Ceiling_Hall", ceilG, -ox, ox, zS, zN, HallH, HallH + 0.4f, M.SandstoneCeiling, HolesAt(HallH));

            return floors;
        }

        struct ColumnDef { public string Name; public float X, Z, Broken; }

        static void BuildHallColumns(Transform parent)
        {
            const float x = 3.4f, diam = 0.8f, plinthH = 0.2f, capitalH = 0.3f;
            var defs = new[]
            {
                new ColumnDef { Name = "Column_W1", X = -x, Z = 2.5f },
                new ColumnDef { Name = "Column_W2_Broken", X = -x, Z = 5.5f, Broken = 2.8f },
                new ColumnDef { Name = "Column_W3", X = -x, Z = 8.5f },
                new ColumnDef { Name = "Column_E1_Fallen", X = x, Z = 2.5f, Broken = 1.2f },
                new ColumnDef { Name = "Column_E2", X = x, Z = 5.5f },
                new ColumnDef { Name = "Column_E3_Broken", X = x, Z = 8.5f, Broken = 3.6f },
            };
            foreach (var d in defs)
            {
                var col = Group(d.Name, parent);
                col.localPosition = new Vector3(d.X, 0, d.Z);
                Box("Plinth", col, new Vector3(0, plinthH / 2, 0), new Vector3(1.1f, plinthH, 1.1f), M.Column);
                if (d.Broken <= 0f)
                {
                    float shaftH = HallH - plinthH - capitalH;
                    Cylinder("Shaft", col, new Vector3(0, plinthH + shaftH / 2, 0), diam, shaftH, M.Column);
                    Box("Capital", col, new Vector3(0, HallH - capitalH / 2, 0), new Vector3(1.1f, capitalH, 1.1f), M.Column);
                }
                else
                {
                    Cylinder("Shaft_Broken", col, new Vector3(0, plinthH + d.Broken / 2, 0), diam, d.Broken, M.Column);
                    Box("BreakShard", col, new Vector3(0.08f, plinthH + d.Broken + 0.03f, -0.05f), new Vector3(0.6f, 0.22f, 0.5f), M.Column,
                        new Vector3(14, 30, -9), collider: false);
                    // the matching capital lies at the foot of the column
                    Box("Capital_Fallen", col, new Vector3(-Mathf.Sign(d.X) * 1.0f, 0.15f, -0.7f), new Vector3(1.1f, 0.3f, 1.1f), M.Column,
                        new Vector3(0, 23, 8));
                }
            }
            // great fallen shaft of E1 lying across the east aisle
            Cylinder("FallenShaft_E1", parent, new Vector3(2.5f, diam / 2, 3.6f), diam, 2.6f, M.Column, new Vector3(0, -30, 90));
        }

        static void BuildHallDecor(Transform hall)
        {
            // Frescoes (future hint panels for the puzzle)
            var fr = Group("Frescoes", hall);
            float wx = HallHalfW - 0.015f;
            foreach (var z in new[] { 4f, 7f })
            {
                Box($"Fresco_W_{z:0}", fr, new Vector3(-wx, 3.0f, z), new Vector3(0.03f, 2.2f, 2.0f), M.Fresco, collider: false);
                Box($"Fresco_E_{z:0}", fr, new Vector3(wx, 3.0f, z), new Vector3(0.03f, 2.2f, 2.0f), M.Fresco, collider: false);
            }
            Box("Fresco_South_W", fr, new Vector3(-3.3f, 3.0f, 0.015f), new Vector3(2.4f, 2.2f, 0.03f), M.Fresco, collider: false);
            Box("Fresco_South_E", fr, new Vector3(3.3f, 3.0f, 0.015f), new Vector3(2.4f, 2.2f, 0.03f), M.Fresco, collider: false);

            // Braziers: two at the entrance, two flanking the puzzle altar
            var br = Group("Braziers", hall);
            foreach (var p in new[] { new Vector3(-2.6f, 0, 0.9f), new Vector3(2.6f, 0, 0.9f), new Vector3(-3.0f, 0, 13.8f), new Vector3(3.0f, 0, 13.8f) })
                Brazier(br, (p.z < 5 ? "Brazier_Entrance_" : "Brazier_Puzzle_") + (p.x < 0 ? "W" : "E"), p);

            // Wall torches
            var torches = Group("WallTorches", hall);
            foreach (var side in new[] { -1f, 1f })
                WallTorch(torches, side < 0 ? "Torch_W" : "Torch_E", new Vector3(side * (HallHalfW - 0.15f), 2.4f, 10f), side);

            // Rubble around the broken columns
            var rubble = Group("Rubble", hall);
            var rng = new System.Random(1234);
            var spots = new[] { new Vector3(-2.9f, 0, 5.0f), new Vector3(2.9f, 0, 8.0f), new Vector3(3.0f, 0, 2.0f), new Vector3(-4.3f, 0, 11.0f), new Vector3(4.2f, 0, 15.2f) };
            int n = 0;
            foreach (var s in spots)
                for (int k = 0, c = 2 + rng.Next(3); k < c; k++)
                {
                    float sx = 0.1f + (float)rng.NextDouble() * 0.3f;
                    var size = new Vector3(sx, sx * (0.5f + (float)rng.NextDouble() * 0.5f), sx * (0.7f + (float)rng.NextDouble() * 0.5f));
                    var pos = s + new Vector3((float)rng.NextDouble() * 0.8f - 0.4f, size.y * 0.4f, (float)rng.NextDouble() * 0.8f - 0.4f);
                    Box($"Rubble_{n++:00}", rubble, pos, size, M.Column, new Vector3(rng.Next(-20, 20), rng.Next(0, 360), rng.Next(-20, 20)), collider: false);
                }
        }

        /// <summary>Offering tables along the side walls + the Pharaoh's stand in the aisle. Returns amulet spots.</summary>
        static Dictionary<GodSymbol, Vector3> BuildOfferingTables(Transform parent)
        {
            var spots = new Dictionary<GodSymbol, Vector3>();
            const float tableH = 0.85f, tx = HallHalfW - 0.3f;
            void Table(string name, float x, float z, GodSymbol amulet)
            {
                Box(name, parent, new Vector3(x, tableH / 2, z), new Vector3(0.5f, tableH, 0.9f), M.Column);
                spots[amulet] = new Vector3(x, tableH + 0.012f, z);
            }
            Table("OfferingTable_W_Front", -tx, 4f, GodSymbol.Sobek);
            Table("OfferingTable_W_Back", -tx, 7f, GodSymbol.Anubis);
            Table("OfferingTable_E_Front", tx, 4f, GodSymbol.Set);
            Table("OfferingTable_E_Back", tx, 7f, GodSymbol.Sekhmet);

            // The decoy sits in plain sight, in the middle of the aisle
            Cylinder("PharaohStand", parent, new Vector3(0, 0.5f, 6f), 0.45f, 1.0f, M.Basalt);
            spots[GodSymbol.PharaohSeal] = new Vector3(0, 1.012f, 6f);
            return spots;
        }

        // ================================================================== puzzle area

        struct PuzzleRefs { public PuzzleController controller; public DartTrap trap; public Transform respawn; }

        static PuzzleRefs BuildPuzzle(Transform root, Dictionary<GodSymbol, Vector3> amuletSpots, DartProjectile dartPrefab)
        {
            var controller = root.gameObject.AddComponent<PuzzleController>();

            // --- Altar of the Covenant: dais + 4 socket pedestals in front of the door
            var altar = Group("SocketAltar", root);
            const float altarZ = 12.85f;
            BoxMinMax("Altar_Dais", altar, new Vector3(-2.6f, 0, 12.4f), new Vector3(2.6f, 0.15f, 13.3f), M.Basalt);
            var sockets = new List<AmuletSocket>();
            float[] xs = { -1.8f, -0.6f, 0.6f, 1.8f };
            for (int i = 0; i < 4; i++)
            {
                var ped = Group($"SocketPedestal_{i + 1}_{k_Solution[i]}", altar);
                ped.localPosition = new Vector3(xs[i], 0, altarZ);
                Box("Pillar", ped, new Vector3(0, 0.15f + 0.475f, 0), new Vector3(0.45f, 0.95f, 0.45f), M.Basalt);
                Box("GlyphPlaque", ped, new Vector3(0, 0.7f, -0.235f), new Vector3(0.3f, 0.3f, 0.02f), M.Fresco, collider: false);
                Cylinder("SocketPlate", ped, new Vector3(0, 1.115f, 0), 0.3f, 0.03f, M.SocketPlate, collider: false);

                var socketGo = new GameObject("Socket");
                socketGo.transform.SetParent(ped, false);
                socketGo.transform.localPosition = new Vector3(0, SanctuaryInteraction.SocketHeight, 0);
                var trigger = socketGo.AddComponent<SphereCollider>();
                trigger.isTrigger = true;
                trigger.radius = SanctuaryInteraction.SocketRadius;
                var xrSocket = socketGo.AddComponent<XRSocketInteractor>();
                xrSocket.interactionLayers = InteractionLayerMask.GetMask("Default");
                var s = socketGo.AddComponent<AmuletSocket>();
                s.expected = k_Solution[i];
                s.controller = controller;
                sockets.Add(s);
            }
            controller.sockets = sockets.ToArray();

            // --- Amulets on the offering tables (4 gods + the Pharaoh's seal decoy)
            var amulets = Group("Amulets", root);
            foreach (var kv in amuletSpots)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = $"Amulet_{kv.Key}";
                go.transform.SetParent(amulets, false);
                go.transform.position = kv.Value + Vector3.up * SanctuaryInteraction.AmuletScale.y;
                go.transform.localScale = SanctuaryInteraction.AmuletScale;
                go.GetComponent<Renderer>().sharedMaterial = M.Amulets[kv.Key];
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.AddComponent<BoxCollider>(); // flat disc must not roll like the default capsule
                var grab = go.AddComponent<XRGrabInteractable>();
                grab.interactionLayers = InteractionLayerMask.GetMask("Default");
                var rb = go.GetComponent<Rigidbody>();
                rb.mass = 0.2f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                go.AddComponent<Amulet>().symbol = kv.Key;
            }

            // --- Priest notes: the hint scrolls are placed by SanctuaryScrolls.Apply() (Legacies → Lore → Build Lore Scrolls)
            Group("PriestNotes", root);

            // --- Dart trap: 12 slits in the side walls around the altar
            var trapGo = Group("DartTrap", root);
            var trap = trapGo.gameObject.AddComponent<DartTrap>();
            trap.dartPrefab = dartPrefab;
            var slotsG = Group("DartSlots", trapGo);
            var slots = new List<DartSlot>();
            int idx = 0;
            foreach (var side in new[] { -1f, 1f })
            foreach (var z in new[] { 11.4f, 12.2f, 13.0f })
            foreach (var y in new[] { 1.1f, 1.6f })
            {
                var slot = Box($"DartSlot_{(side < 0 ? "W" : "E")}_{idx++:00}", slotsG, new Vector3(side * (HallHalfW - 0.005f), y, z),
                    new Vector3(0.03f, 0.06f, 0.32f), M.DartSlot, collider: false);
                var spawn = new GameObject("SpawnPoint").transform;
                spawn.SetParent(slot.transform, false);
                spawn.position = new Vector3(side * (HallHalfW - 0.06f), y, z);
                spawn.rotation = Quaternion.LookRotation(new Vector3(-side, 0, 0));
                var ds = slot.AddComponent<DartSlot>();
                ds.spawnPoint = spawn;
                ds.trapGroup = "AltarOfTheCovenant";
                slots.Add(ds);
            }
            trap.slots = slots.ToArray();

            // --- Where the player wakes up after being poisoned
            var respawn = new GameObject("RespawnPoint").transform;
            respawn.SetParent(root, false);
            respawn.position = k_Respawn;

            SetupState.Log($"Puzzle: {sockets.Count} sockets (solution {string.Join(" → ", k_Solution)}), {amuletSpots.Count} amulets, {slots.Count} dart slits.");
            return new PuzzleRefs { controller = controller, trap = trap, respawn = respawn };
        }

        // ================================================================== monolith door

        static MonolithDoor BuildMonolithDoor(Transform doors)
        {
            var root = Group("MonolithDoor", doors);
            var frame = Group("Frame", root);
            BoxMinMax("Pylon_W", frame, new Vector3(-2.3f, 0, HallLen - 0.6f), new Vector3(-DoorHalfW, 5f, HallLen), M.Basalt);
            BoxMinMax("Pylon_E", frame, new Vector3(DoorHalfW, 0, HallLen - 0.6f), new Vector3(2.3f, 5f, HallLen), M.Basalt);
            BoxMinMax("Cornice", frame, new Vector3(-2.6f, 5f, HallLen - 0.7f), new Vector3(2.6f, 5.5f, HallLen), M.Basalt);

            // Moving part: empty "Slab" (kinematic Rigidbody) with the stone and the covenant seal as children
            var slab = Group("Slab", root);
            var stone = BoxMinMax("SlabStone", slab, new Vector3(-1.65f, 0, HallLen + 0.25f), new Vector3(1.65f, 4.3f, HallLen + 0.75f), M.Basalt);
            float sealZ = HallLen + 0.23f, sealY = 2.3f;
            Cylinder("Seal_Covenant", slab, new Vector3(0, sealY, sealZ), 1.3f, 0.04f, M.Bronze, new Vector3(90, 0, 0), collider: false);
            for (int i = 0; i < 4; i++)
            {
                float a = 45f + i * 90f, r = a * Mathf.Deg2Rad;
                Box($"Seal_Ray_{i}", slab, new Vector3(Mathf.Cos(r) * 1.0f, sealY + Mathf.Sin(r) * 1.0f, sealZ - 0.01f),
                    new Vector3(0.7f, 0.05f, 0.03f), M.Bronze, new Vector3(0, 0, a), collider: false);
                Box($"Seal_GodPlate_{i}", slab, new Vector3(Mathf.Cos(r) * 1.45f, sealY + Mathf.Sin(r) * 1.45f, sealZ - 0.01f),
                    new Vector3(0.22f, 0.22f, 0.03f), M.SocketPlate, new Vector3(0, 0, a), collider: false);
            }
            foreach (var t in slab.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            var body = slab.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            var door = root.gameObject.AddComponent<MonolithDoor>();
            door.slab = slab;
            door.openOffset = new Vector3(0, -4.4f, 0);
            door.openDuration = 7f;
            return door;
        }

        // ================================================================== vault

        static IEnumerable<GameObject> BuildVault(Transform vault)
        {
            var shell = Group("Shell", vault);
            float o = VaultHalf + VaultWallT, z0 = VaultZ0, z1 = VaultZ1, zo = z1 + VaultWallT;

            var floor = BoxMinMax("Floor_Vault", shell, new Vector3(-o, -0.2f, z0), new Vector3(o, 0, zo), M.Floor);
            BoxMinMax("Wall_Vault_W", shell, new Vector3(-o, 0, z0), new Vector3(-VaultHalf, VaultH, z1), M.Sandstone);
            BoxMinMax("Wall_Vault_E", shell, new Vector3(VaultHalf, 0, z0), new Vector3(o, VaultH, z1), M.Sandstone);
            BoxMinMax("Wall_Vault_N", shell, new Vector3(-o, 0, z1), new Vector3(o, VaultH, zo), M.Sandstone);

            // Ceiling with a crack: a shaft of sunlight falls on the Rysunek
            SlabWithHoles("Ceiling_Vault", shell, -o, o, z0, zo, VaultH, VaultH + 0.3f, M.SandstoneCeiling, HolesAt(VaultH));

            var ped = Group("Pedestal_Altar", vault);
            ped.localPosition = new Vector3(0, 0, VaultCenterZ);
            BuildPedestal(ped);

            var statue = Group("Statue_Osiris", vault);
            statue.localPosition = new Vector3(0, 0, VaultZ1 - 0.9f);
            BuildStatue(statue);

            var fr = Group("Frescoes", vault);
            Box("Fresco_Vault_W", fr, new Vector3(-VaultHalf + 0.015f, 2.1f, VaultCenterZ), new Vector3(0.03f, 1.8f, 2.6f), M.Fresco, collider: false);
            Box("Fresco_Vault_E", fr, new Vector3(VaultHalf - 0.015f, 2.1f, VaultCenterZ), new Vector3(0.03f, 1.8f, 2.6f), M.Fresco, collider: false);

            // Two braziers flank Osiris
            var braziers = Group("Braziers", vault);
            Brazier(braziers, "Brazier_Vault_W", new Vector3(-2.5f, 0f, VaultZ1 - 2.1f));
            Brazier(braziers, "Brazier_Vault_E", new Vector3(2.5f, 0f, VaultZ1 - 2.1f));

            BuildCurtain(Group("BandageCurtain", vault), VaultZ0 + 0.25f);
            return new[] { floor };
        }

        static void BuildPedestal(Transform p)
        {
            Box("Plinth", p, new Vector3(0, 0.09f, 0), new Vector3(1.3f, 0.18f, 1.3f), M.Basalt);
            Box("Shaft", p, new Vector3(0, 0.18f + 0.41f, 0), new Vector3(0.72f, 0.82f, 0.72f), M.Basalt);
            Box("Top", p, new Vector3(0, 1.065f, 0), new Vector3(0.98f, 0.13f, 0.98f), M.Basalt);
            Cylinder("Cradle_Ring", p, new Vector3(0, 1.15f, 0), 0.3f, 0.04f, M.Bronze);

            var anchor = new GameObject("ArtifactSocket_Anchor").transform; // future XRSocketInteractor / pickup logic
            anchor.SetParent(p, false);
            anchor.localPosition = new Vector3(0, 1.31f, 0);

            var artifact = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            artifact.name = "Artifact_RysunekPosrednika";
            artifact.transform.SetParent(p, false);
            artifact.transform.localPosition = new Vector3(0, 1.31f, 0);
            artifact.transform.localScale = Vector3.one * 0.28f;
            artifact.transform.localRotation = Quaternion.Euler(0, 180, 0);
            artifact.GetComponent<Renderer>().sharedMaterial = M.Artifact;
        }

        static void BuildStatue(Transform p)
        {
            Box("Base", p, new Vector3(0, 0.25f, 0), new Vector3(1.3f, 0.5f, 0.9f), M.Basalt);
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body_Mummiform";
            body.transform.SetParent(p, false);
            body.transform.localPosition = new Vector3(0, 1.6f, 0);
            body.transform.localScale = new Vector3(0.7f, 1.1f, 0.52f);
            body.GetComponent<Renderer>().sharedMaterial = M.Basalt;
            MakeStatic(body);
            Cylinder("Crown_Atef", p, new Vector3(0, 2.9f, 0), 0.28f, 0.5f, M.Basalt, collider: false);
            var top = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            top.name = "Crown_Top";
            top.transform.SetParent(p, false);
            top.transform.localPosition = new Vector3(0, 3.2f, 0);
            top.transform.localScale = Vector3.one * 0.2f;
            top.GetComponent<Renderer>().sharedMaterial = M.Bronze;
            Object.DestroyImmediate(top.GetComponent<Collider>());
            MakeStatic(top);
            Box("Crook", p, new Vector3(-0.07f, 1.85f, -0.27f), new Vector3(0.55f, 0.07f, 0.1f), M.Bronze, new Vector3(0, 0, 28), collider: false);
            Box("Flail", p, new Vector3(0.07f, 1.85f, -0.27f), new Vector3(0.55f, 0.07f, 0.1f), M.Bronze, new Vector3(0, 0, -28), collider: false);
        }

        static void BuildCurtain(Transform p, float z)
        {
            // Rotten bandages hanging just behind the door – lore: "za zasłonami ze sparciałych bandaży"
            var rng = new System.Random(77);
            int i = 0;
            for (float x = -1.35f; x <= 1.36f; x += 0.27f)
            {
                float len = 2.2f + (float)rng.NextDouble() * 1.3f;
                var strip = Box($"Bandage_{i++:00}", p, new Vector3(x, VaultH - 0.05f - len / 2, z),
                    new Vector3(0.18f, len, 0.012f), M.Linen,
                    new Vector3(rng.Next(-4, 4), rng.Next(-12, 12), rng.Next(-3, 3)), collider: false);
                strip.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        static void WallTorch(Transform parent, string name, Vector3 pos, float side)
        {
            var t = Group(name, parent);
            t.localPosition = pos;
            Cylinder("Stick", t, Vector3.zero, 0.06f, 0.5f, M.Bronze, new Vector3(0, 0, side * 30f), collider: false);
            Flame(t, new Vector3(-side * 0.13f, 0.26f, 0), 0.14f);
        }

        /// <summary>
        /// A horizontal slab (ceiling) from (x0, z0) to (x1, z1) with rectangular holes cut out: split into Z strips at
        /// the hole edges, then each strip into the X intervals between holes. Pieces cast shadows on both sides.
        /// </summary>
        static void SlabWithHoles(string name, Transform parent, float x0, float x1, float z0, float z1, float y0, float y1,
                                  Material mat, IEnumerable<SkyHole> holes)
        {
            var list = holes.ToList();
            var zs = new List<float> { z0, z1 };
            foreach (var h in list)
            {
                if (h.Z0 > z0 && h.Z0 < z1) zs.Add(h.Z0);
                if (h.Z1 > z0 && h.Z1 < z1) zs.Add(h.Z1);
            }
            zs = zs.Distinct().OrderBy(z => z).ToList();

            int index = 0;
            void Piece(float xa, float xb, float za, float zb)
            {
                if (xb - xa < 0.01f || zb - za < 0.01f) return;
                var go = BoxMinMax($"{name}_{index++:00}", parent, new Vector3(xa, y0, za), new Vector3(xb, y1, zb), mat);
                go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.TwoSided;
            }

            for (int k = 0; k < zs.Count - 1; k++)
            {
                float za = zs[k], zb = zs[k + 1], zm = (za + zb) / 2f;
                float x = x0;
                foreach (var h in list.Where(hole => zm > hole.Z0 && zm < hole.Z1).OrderBy(hole => hole.X0))
                {
                    Piece(x, Mathf.Min(h.X0, x1), za, zb);
                    x = Mathf.Max(x, h.X1);
                }
                Piece(x, x1, za, zb);
            }
        }

        static void Brazier(Transform parent, string name, Vector3 pos)
        {
            var b = Group(name, parent);
            b.localPosition = pos;
            Cylinder("Stand", b, new Vector3(0, 0.45f, 0), 0.16f, 0.9f, M.Bronze);
            Cylinder("Bowl", b, new Vector3(0, 0.93f, 0), 0.55f, 0.07f, M.Bronze);
            Flame(b, new Vector3(0, 1.03f, 0), 0.24f);
        }

        static void Flame(Transform parent, Vector3 localPos, float size)
        {
            var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flame.name = "Flame_Placeholder";
            flame.transform.SetParent(parent, false);
            flame.transform.localPosition = localPos;
            flame.transform.localScale = new Vector3(size, size * 0.75f, size);
            var r = flame.GetComponent<Renderer>();
            r.sharedMaterial = M.Flame;
            r.shadowCastingMode = ShadowCastingMode.Off;
            Object.DestroyImmediate(flame.GetComponent<Collider>());
        }

        // ================================================================== lighting

        static void BuildLighting(Transform p)
        {
            // Dim, slightly cold-yellow daylight. It is real-time (Mixed) with real-time shadows, so it only reaches
            // the inside of the sanctuary through the holes and cracks in the ceilings (k_SkyHoles).
            var sun = NewLight("Sun_ThroughCeilingCracks", p, LightType.Directional, new Color(0.86f, 0.88f, 0.70f), 1.4f);
            sun.transform.rotation = Quaternion.Euler(k_SunEuler);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 1f;

            // Warm, flickering fire light. Short ranges so the light does not leak through the 0.6–1 m walls.
            var fire = new Color(1f, 0.52f, 0.2f);
            var corridor = Group("Corridor", p);
            Point("Torch_Corridor_W_Light", corridor, new Vector3(-(CorrHalfW - 0.45f), 2.6f, -6.5f), fire, 1.5f, 4.5f);
            Point("Torch_Corridor_E_Light", corridor, new Vector3(CorrHalfW - 0.45f, 2.6f, -3.0f), fire, 1.5f, 4.5f);

            var hall = Group("MainHall", p);
            Point("Brazier_Entrance_W_Light", hall, new Vector3(-2.6f, 1.35f, 0.9f), fire, 2.2f, 5f);
            Point("Brazier_Entrance_E_Light", hall, new Vector3(2.6f, 1.35f, 0.9f), fire, 2.2f, 5f);
            Point("Torch_W_Light", hall, new Vector3(-(HallHalfW - 0.45f), 2.8f, 10f), fire, 1.6f, 5f);
            Point("Torch_E_Light", hall, new Vector3(HallHalfW - 0.45f, 2.8f, 10f), fire, 1.6f, 5f);
            Point("Brazier_Puzzle_W_Light", hall, new Vector3(-3f, 1.35f, 13.8f), fire, 2.6f, 4.2f);
            Point("Brazier_Puzzle_E_Light", hall, new Vector3(3f, 1.35f, 13.8f), fire, 2.6f, 4.2f);

            var vault = Group("Vault", p);
            Point("Brazier_Vault_W_Light", vault, new Vector3(-2.5f, 1.35f, VaultZ1 - 2.1f), fire, 1.8f, 4f);
            Point("Brazier_Vault_E_Light", vault, new Vector3(2.5f, 1.35f, VaultZ1 - 2.1f), fire, 1.8f, 4f);
            // Mysterious blue glow of the Rysunek Pośrednika – slowly "breathing"
            var glow = Point("Artifact_Glow", vault, new Vector3(0, 1.45f, VaultCenterZ), new Color(0.3f, 0.55f, 1f), 2.2f, 3f);
            var pulse = glow.GetComponent<LightPulse>();
            pulse.mode = LightPulse.Mode.Breathe;
            pulse.amplitude = 0.25f;
            pulse.speed = 0.35f;

            BuildLightShafts(Group("LightShafts", p));
        }

        /// <summary>Visible sun rays: one soft additive cylinder per ceiling hole, from the hole down to the floor.</summary>
        static void BuildLightShafts(Transform parent)
        {
            var mat = LightShaftMaterial();
            if (mat == null) return;
            var dir = Quaternion.Euler(k_SunEuler) * Vector3.forward; // direction the light travels
            foreach (var h in k_SkyHoles)
            {
                var top = new Vector3((h.X0 + h.X1) / 2f, h.CeilingY + 0.15f, (h.Z0 + h.Z1) / 2f);
                float length = top.y / -dir.y;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = $"LightShaft_{h.Name}";
                go.transform.SetParent(parent, false);
                go.transform.position = top + dir * (length / 2f);
                go.transform.rotation = Quaternion.FromToRotation(Vector3.up, -dir);
                go.transform.localScale = new Vector3((h.X1 - h.X0) * 0.95f, length / 2f, (h.Z1 - h.Z0) * 0.95f);
                Object.DestroyImmediate(go.GetComponent<Collider>());
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
        }

        static Material LightShaftMaterial()
        {
            const string path = "Assets/_Project/Art/Materials/M_LightShaft.mat";
            var shader = Shader.Find("Legacies/LightShaft");
            if (shader == null)
            {
                SetupState.Log("Shader 'Legacies/LightShaft' not found (Assets/_Project/Art/Shaders/LightShaft.shader) – visible light shafts skipped.", true);
                return null;
            }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader) { name = "M_LightShaft" };
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            m.SetColor("_Color", new Color(0.9f, 0.92f, 0.75f, 1f));
            m.SetFloat("_Intensity", 0.1f);
            m.SetFloat("_EdgePower", 2.5f);
            m.SetFloat("_BottomFade", 0.45f);
            m.SetFloat("_TopFade", 0.92f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Light Point(string name, Transform parent, Vector3 pos, Color c, float intensity, float range)
        {
            var l = NewLight(name, parent, LightType.Point, c, intensity);
            l.transform.position = pos;
            l.range = range;
            var pulse = l.gameObject.AddComponent<LightPulse>(); // flame flicker by default
            pulse.mode = LightPulse.Mode.Flicker;
            pulse.amplitude = 0.08f;
            pulse.speed = 3f;
            return l;
        }

        static Light NewLight(string name, Transform parent, LightType type, Color color, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.intensity = intensity;
            l.shadows = LightShadows.None;                  // real-time point shadows are too expensive in VR
            l.lightmapBakeType = LightmapBakeType.Mixed;    // real-time direct light + baked bounce (SanctuaryLighting.Apply)
            return l;
        }

        static void ConfigureEnvironment()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.09f, 0.075f, 0.06f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.03f;
            RenderSettings.fogColor = new Color(0.16f, 0.12f, 0.08f);
            RenderSettings.reflectionIntensity = 0.25f;
            RenderSettings.sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
        }

        // ================================================================== dart prefab

        static DartProjectile CreateDartPrefab()
        {
            XRProjectConfigurator.EnsureFolder(Path.GetDirectoryName(k_DartPrefab));
            var root = new GameObject("Dart");
            var dart = root.AddComponent<DartProjectile>();
            dart.speed = 16f;

            GameObject Part(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
            {
                var g = GameObject.CreatePrimitive(type);
                g.name = name;
                g.transform.SetParent(root.transform, false);
                g.transform.localPosition = pos;
                g.transform.localRotation = Quaternion.Euler(euler);
                g.transform.localScale = scale;
                Object.DestroyImmediate(g.GetComponent<Collider>());
                var r = g.GetComponent<Renderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                return g;
            }
            Part(PrimitiveType.Cylinder, "Shaft", new Vector3(0, 0, -0.1f), new Vector3(0.012f, 0.11f, 0.012f), new Vector3(90, 0, 0), M.Linen);
            Part(PrimitiveType.Cylinder, "Tip", new Vector3(0, 0, 0.03f), new Vector3(0.02f, 0.03f, 0.02f), new Vector3(90, 0, 0), M.Bronze);
            Part(PrimitiveType.Cube, "Fletching", new Vector3(0, 0, -0.19f), new Vector3(0.05f, 0.004f, 0.06f), Vector3.zero, M.Linen);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, k_DartPrefab);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<DartProjectile>();
        }

        // ================================================================== XR rig

        static void BuildXR(Transform xr, List<GameObject> floors, Transform respawn)
        {
            new GameObject("XR Interaction Manager", typeof(XRInteractionManager)).transform.SetParent(xr, false);

            var originPrefab = FindSamplePrefab("XR Origin (XR Rig).prefab", "Starter Assets");
            if (originPrefab == null) throw new Exception("XR Origin (XR Rig) prefab not found – Starter Assets sample missing.");
            var origin = (GameObject)PrefabUtility.InstantiatePrefab(originPrefab, xr.gameObject.scene);
            origin.transform.SetParent(xr, false);
            origin.transform.SetPositionAndRotation(k_PlayerStart, Quaternion.identity);
            SetupState.Log("XR Origin (XR Rig) placed at start of the corridor " + k_PlayerStart);

            AddTunnelingVignette(origin);

            var response = origin.AddComponent<PlayerTrapResponse>();
            response.respawnPoint = respawn;
            response.teleportation = origin.GetComponentInChildren<TeleportationProvider>(true);
            response.vignette = origin.GetComponentInChildren<TunnelingVignetteController>(true);

            var simPrefab = FindSamplePrefab("XR Device Simulator.prefab", "XR Device Simulator");
            if (simPrefab != null)
            {
                var sim = (GameObject)PrefabUtility.InstantiatePrefab(simPrefab, xr.gameObject.scene);
                sim.transform.SetParent(xr, false);
                sim.tag = "EditorOnly";
            }
            else SetupState.Log("XR Device Simulator prefab not found – simulator not added.", true);

            int mask = InteractionLayerMask.GetMask("Teleport");
            if (mask == 0) mask = 1 << 31;
            foreach (var f in floors) f.AddComponent<TeleportationArea>().interactionLayers = mask;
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
        }

        static bool DerivesFrom(Type t, params string[] names)
        {
            for (; t != null; t = t.BaseType)
                if (names.Contains(t.Name)) return true;
            return false;
        }

        static GameObject FindSamplePrefab(string fileName, string sampleFolder) =>
            AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Samples" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileName(p) == fileName && p.Contains("/" + sampleFolder + "/"))
                .OrderByDescending(p => p, StringComparer.Ordinal)
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .FirstOrDefault(g => g != null);

        // ================================================================== primitives with metre-based UVs

        static Transform Group(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            if (parent != null) t.SetParent(parent, false);
            return t;
        }

        /// <summary>Axis-aligned box from world-space min/max corners (all groups using it sit at the world origin).</summary>
        static GameObject BoxMinMax(string name, Transform parent, Vector3 min, Vector3 max, Material mat, bool collider = true) =>
            Box(name, parent, (min + max) / 2f, max - min, mat, null, collider);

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
        /// Gives the primitive a mesh copy whose UVs are in world metres (box projection, cylindrical on cylinder
        /// sides) so textures keep a constant texel density on stretched primitives.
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
            SanctuaryLightmapUVs.Generate(mesh); // Sprint 3: non-overlapping UV1 for the lightmapper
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
