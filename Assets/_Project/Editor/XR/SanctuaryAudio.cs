using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Legacies.Atmosphere;
using Legacies.Audio;
using Legacies.Doors;
using Legacies.Interface;
using Legacies.Lore;
using Legacies.Puzzle;
using Legacies.Traps;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Sprint 8 – sound of the Sanctuary.
    ///  • Folders Assets/_Project/Audio/&lt;Event&gt; – drop sound files in, the builder turns every folder into a Sound Set
    ///    (Audio/Sets/SS_*.asset: random variation, volume / pitch jitter, 3D settings).
    ///  • Wires the scene: footsteps (XR Origin + FootstepSurface on the floors: sand / stone / tomb), papyrus (every lore
    ///    scroll prefab + the task scroll), the four altar sockets, the dart trap + the Dart prefab, the monolith door, the
    ///    altar's warning, ambience / music, the crackle of all 10 fires (Vefects loops), and three AudioReverbZones
    ///    (stone corridor, stone hall, cave-like tomb).
    /// Idempotent: run it again after adding sounds. Menu: Legacies → Sprint 8.
    /// </summary>
    public static class SanctuaryAudio
    {
        public const string Root = "Assets/_Project/Audio";
        public const string SetsFolder = Root + "/Sets";
        public const string ReportFile = "Logs/LegaciesAudioReport.md";
        const string k_ScrollPrefabs = "Assets/_Project/Prefabs/Scrolls";
        const string k_FireSmall = "Assets/Vefects/Free Fire VFX URP/Audio/SFX_FireSmall_L.wav";
        const string k_FireMedium = "Assets/Vefects/Free Fire VFX URP/Audio/SFX_FireMedium_L.wav";

        sealed class Def
        {
            public string folder, what;
            public bool required;
            public float volume = 0.8f, volumeJitter = 0.1f, pitchJitter = 0.05f, spatial = 1f, min = 1f, max = 20f, doppler;
            public AudioRolloffMode rolloff = AudioRolloffMode.Logarithmic;
            public int priority = 128;
        }

        static readonly Def[] k_Defs =
        {
            new Def { folder = "Footsteps/Sand", what = "steps on sand / grit (start corridor)", required = true, volume = 0.5f, volumeJitter = 0.15f, pitchJitter = 0.07f, min = 1.5f, max = 12f },
            new Def { folder = "Footsteps/Stone", what = "steps on stone slabs (main hall)", required = true, volume = 0.5f, volumeJitter = 0.15f, pitchJitter = 0.06f, min = 1.5f, max = 12f },
            new Def { folder = "Footsteps/Tomb", what = "steps in the tomb (vault) – empty = stone steps, lower", volume = 0.5f, volumeJitter = 0.15f, pitchJitter = 0.06f, min = 1.5f, max = 12f },
            new Def { folder = "Scroll/Pickup", what = "papyrus taken in the hand", required = true, volume = 0.6f, pitchJitter = 0.08f, min = 0.5f, max = 6f },
            new Def { folder = "Scroll/Unroll", what = "papyrus unrolling", required = true, volume = 0.75f, pitchJitter = 0.06f, min = 0.5f, max = 6f },
            new Def { folder = "Scroll/RollUp", what = "papyrus rolling up – empty = unroll sounds, brighter", volume = 0.7f, pitchJitter = 0.06f, min = 0.5f, max = 6f },
            new Def { folder = "Scroll/Drop", what = "a scroll falling on the floor / a table", volume = 0.6f, pitchJitter = 0.1f, min = 0.5f, max = 8f },
            new Def { folder = "Socket/Place", what = "amulet laid in an altar socket", required = true, volume = 0.8f, pitchJitter = 0.05f, min = 0.6f, max = 10f },
            new Def { folder = "Socket/Lift", what = "amulet taken out of a socket – empty = place sound, higher", volume = 0.55f, pitchJitter = 0.06f, min = 0.6f, max = 10f },
            new Def { folder = "Socket/Accept", what = "the right god: a clear tone of the Knowledge", volume = 0.55f, pitchJitter = 0.02f, min = 1f, max = 15f },
            new Def { folder = "Socket/Reject", what = "a god in a foreign socket: a low warning", volume = 0.7f, pitchJitter = 0.03f, min = 1f, max = 15f },
            new Def { folder = "Socket/Beckon", what = "loop: sand hissing while a held amulet hovers", volume = 0.3f, volumeJitter = 0f, pitchJitter = 0.03f, min = 0.4f, max = 5f },
            new Def { folder = "Darts/Whoosh", what = "a dart flying past", required = true, volume = 0.85f, pitchJitter = 0.12f, min = 1f, max = 15f, doppler = 0.6f, priority = 90 },
            new Def { folder = "Darts/Impact", what = "a dart hitting stone", required = true, volume = 0.75f, pitchJitter = 0.1f, min = 1f, max = 15f, priority = 100 },
            new Def { folder = "Darts/HitPlayer", what = "a dart hitting the player (empty = impact, softer)", volume = 0.8f, spatial = 0.5f, min = 1f, max = 6f, priority = 60 },
            new Def { folder = "Darts/Mechanism", what = "the trap's mechanism winding up inside the walls", volume = 0.9f, pitchJitter = 0.04f, min = 2f, max = 20f, priority = 70 },
            new Def { folder = "Darts/Launch", what = "a dart leaving its slit (puff / click)", volume = 0.5f, pitchJitter = 0.1f, min = 1f, max = 12f },
            new Def { folder = "Door/Grind", what = "the stone slab grinding into the floor (~7 s, or a loop)", required = true, volume = 1f, volumeJitter = 0f, pitchJitter = 0.02f, min = 3f, max = 35f, priority = 40 },
            new Def { folder = "Door/Start", what = "the lock of the door giving way (clunk)", volume = 0.9f, pitchJitter = 0.02f, min = 3f, max = 30f, priority = 50 },
            new Def { folder = "Door/End", what = "the slab settling (deep thud)", volume = 1f, pitchJitter = 0.02f, min = 3f, max = 35f, priority = 50 },
            new Def { folder = "Puzzle/Warning", what = "loop: the gods grow restless (low rumble)", volume = 0.5f, volumeJitter = 0f, pitchJitter = 0f, spatial = 0.7f, min = 2f, max = 20f, priority = 60 },
            new Def { folder = "Puzzle/Appeased", what = "the gods are appeased", volume = 0.5f, pitchJitter = 0f, spatial = 0.6f, min = 2f, max = 20f },
            new Def { folder = "Puzzle/Solved", what = "the altar is solved (stinger)", volume = 0.7f, pitchJitter = 0f, spatial = 0.5f, min = 3f, max = 30f, priority = 40 },
            new Def { folder = "Ambience", what = "loop: air of the tomb (wind, room tone)", volume = 0.25f, volumeJitter = 0f, pitchJitter = 0f, spatial = 0f, priority = 20 },
            new Def { folder = "Music", what = "loop: quiet music", volume = 0.3f, volumeJitter = 0f, pitchJitter = 0f, spatial = 0f, priority = 0 },
        };

        // ------------------------------------------------------------------ menu

        [MenuItem("Legacies/Sprint 8/Build Audio (sounds, spatial audio, reverb)", priority = 360)]
        static void BuildMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            var sets = Apply();
            if (sets == null) return;
            SanctuaryLighting.SaveActiveScene();
            int problems = Validate(false);
            int filled = k_Defs.Count(d => !sets[d.folder].IsEmpty);
            EditorUtility.DisplayDialog("Legacies – Sprint 8 (audio)",
                $"Sound sets with sounds: {filled} / {k_Defs.Length}  (folders in {Root}).\n" +
                "The fires crackle already (Vefects loops).\n\n" +
                (problems == 0 ? "All checks passed ✔" : $"{problems} problem(s) – see {ReportFile} (usually: folders still empty).") +
                "\n\nDrop new files into the folders and run this again.", "OK");
        }

        [MenuItem("Legacies/Sprint 8/Validate Audio Setup", priority = 361)]
        static void ValidateMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            int problems = Validate(true);
            EditorUtility.DisplayDialog("Legacies – Sprint 8 (audio)",
                problems == 0 ? "All audio checks passed ✔" : $"{problems} check(s) failed ✖ – see {ReportFile} / the Console.", "OK");
        }

        [MenuItem("Legacies/Sprint 8/Show Audio Folder", priority = 362)]
        static void ShowFolder()
        {
            EnsureFolders();
            var folder = AssetDatabase.LoadAssetAtPath<Object>(Root);
            Selection.activeObject = folder;
            EditorGUIUtility.PingObject(folder);
        }

        // ------------------------------------------------------------------ folders + sets

        static void EnsureFolders()
        {
            XRProjectConfigurator.EnsureFolder(SetsFolder);
            XRProjectConfigurator.EnsureFolder(Root + "/_Originals");
            foreach (var d in k_Defs) XRProjectConfigurator.EnsureFolder($"{Root}/{d.folder}");

            var readme = $"{Root}/_HOW TO ADD SOUNDS.txt";
            if (!File.Exists(readme))
            {
                var sb = new StringBuilder();
                sb.AppendLine("Legacies of the Sand – sounds (Sprint 8)");
                sb.AppendLine();
                sb.AppendLine("1. Put .wav / .ogg / .mp3 files into the folder of the event (several files = random variations).");
                sb.AppendLine("2. A long recording with many sounds (a walk, 13 whooshes…): select it → Legacies → Audio → Split Selected Clips by Silence.");
                sb.AppendLine("3. Legacies → Sprint 8 → Build Audio. Volume / pitch / distance: Audio/Sets/SS_*.asset.");
                sb.AppendLine("4. Keep the licence (CC0 / CC BY) of every file – CREDITS in the sprint doc.");
                sb.AppendLine();
                foreach (var d in k_Defs) sb.AppendLine($"{d.folder,-18} {(d.required ? "*" : " ")} {d.what}");
                sb.AppendLine();
                sb.AppendLine("* = needed for the sprint; the rest is optional.");
                File.WriteAllText(readme, sb.ToString());
                AssetDatabase.ImportAsset(readme);
            }
        }

        static string SetPath(Def d) => $"{SetsFolder}/SS_{d.folder.Replace('/', '_')}.asset";

        static Dictionary<string, SoundSet> BuildSets()
        {
            EnsureFolders();
            var map = new Dictionary<string, SoundSet>();
            foreach (var d in k_Defs)
            {
                var path = SetPath(d);
                var set = AssetDatabase.LoadAssetAtPath<SoundSet>(path);
                if (set == null)
                {
                    set = ScriptableObject.CreateInstance<SoundSet>();
                    set.volume = d.volume;
                    set.volumeJitter = d.volumeJitter;
                    set.pitchJitter = d.pitchJitter;
                    set.spatialBlend = d.spatial;
                    set.minDistance = d.min;
                    set.maxDistance = d.max;
                    set.rolloff = d.rolloff;
                    set.dopplerLevel = d.doppler;
                    set.priority = d.priority;
                    AssetDatabase.CreateAsset(set, path);
                }
                set.clips = AssetDatabase.FindAssets("t:AudioClip", new[] { $"{Root}/{d.folder}" })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .Select(p => AssetDatabase.LoadAssetAtPath<AudioClip>(p))
                    .Where(c => c != null)
                    .ToArray();
                EditorUtility.SetDirty(set);
                map[d.folder] = set;
            }
            AssetDatabase.SaveAssets();
            return map;
        }

        // ------------------------------------------------------------------ scene

        public static Dictionary<string, SoundSet> Apply()
        {
            var sets = BuildSets();
            SoundSet S(string folder) => sets[folder];

            var origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            var door = Object.FindFirstObjectByType<MonolithDoor>(FindObjectsInactive.Include);
            var puzzle = Object.FindFirstObjectByType<PuzzleController>(FindObjectsInactive.Include);
            if (origin == null || door == null || puzzle == null)
            {
                SetupState.Log("Sprint 8: XR Origin, MonolithDoor or PuzzleController not found – open / rebuild SanctuaryScene first.", true);
                EditorUtility.DisplayDialog("Legacies – Sprint 8", "XR Origin, MonolithDoor or PuzzleController not found in the open scene.", "OK");
                return null;
            }

            // --- footsteps
            var steps = GetOrAdd<FootstepAudio>(origin.gameObject);
            steps.head = origin.Camera != null ? origin.Camera.transform : steps.head;
            steps.fallbackSteps = S("Footsteps/Stone");
            EditorUtility.SetDirty(steps);
            int floors = 0;
            floors += Surface("Floor_Corridor", FloorKind.Sand, S("Footsteps/Sand"), 1f, 1f);
            for (int i = 0; i < 4; i++) floors += Surface($"Floor_Hall_{i}", FloorKind.Stone, S("Footsteps/Stone"), 1f, 1f);
            floors += Surface("Floor_Vault", FloorKind.Tomb, S("Footsteps/Tomb"), 0.93f, 1.1f);

            // --- papyrus
            int scrolls = SetupScrolls(sets);

            // --- altar sockets
            int sockets = 0;
            foreach (var socket in Object.FindObjectsByType<AmuletSocket>(FindObjectsInactive.Include))
            {
                var sa = GetOrAdd<SocketAudio>(socket.gameObject);
                sa.place = S("Socket/Place");
                sa.lift = S("Socket/Lift");
                sa.accept = S("Socket/Accept");
                sa.reject = S("Socket/Reject");
                sa.beckon = S("Socket/Beckon");
                sa.loopSource = Source(Child(socket.transform, "BeckonAudio"), loop: true, spatial: 1f, min: 0.4f, max: 5f);
                EditorUtility.SetDirty(sa);
                sockets++;
            }

            // --- dart trap + the Dart prefab
            var trap = Object.FindFirstObjectByType<DartTrap>(FindObjectsInactive.Include);
            bool dartPrefab = false;
            if (trap != null)
            {
                var ta = GetOrAdd<DartTrapAudio>(trap.gameObject);
                ta.windUp = S("Darts/Mechanism");
                ta.launch = S("Darts/Launch");
                EditorUtility.SetDirty(ta);
                dartPrefab = SetupDartPrefab(trap, sets);
            }

            // --- monolith door
            var da = GetOrAdd<DoorAudio>(door.gameObject);
            da.start = S("Door/Start");
            da.grind = S("Door/Grind");
            da.end = S("Door/End");
            da.grindSource = Source(Child(door.slab != null ? door.slab : door.transform, "GrindAudio"), loop: false, spatial: 1f, min: 3f, max: 35f);
            if (door.grindAudio != null) SetupState.Log("Sprint 8: MonolithDoor.grindAudio cleared – DoorAudio plays the grind now (fade-out instead of a hard stop).");
            door.grindAudio = null;
            EditorUtility.SetDirty(da);
            EditorUtility.SetDirty(door);

            // --- the altar as a whole
            var pa = GetOrAdd<PuzzleAudio>(puzzle.gameObject);
            pa.warningLoop = S("Puzzle/Warning");
            pa.appeased = S("Puzzle/Appeased");
            pa.solved = S("Puzzle/Solved");
            var altar = FindByName("SocketAltar");
            pa.altar = altar != null ? altar : puzzle.transform;
            pa.loopSource = Source(Child(pa.altar, "WarningAudio"), loop: true, spatial: 0.7f, min: 2f, max: 20f);
            EditorUtility.SetDirty(pa);

            // --- ambience, music, reverb
            var audioRoot = SceneRoot("Audio");
            var amb = GetOrAdd<AmbienceAudio>(Child(audioRoot, "Ambience").gameObject);
            amb.bed = S("Ambience");
            amb.music = S("Music");
            amb.bedSource = Source(Child(amb.transform, "Bed"), loop: true, spatial: 0f, min: 1f, max: 50f);
            amb.musicSource = Source(Child(amb.transform, "Music"), loop: true, spatial: 0f, min: 1f, max: 50f);
            amb.bedSource.reverbZoneMix = 0f;   // the bed is already a room recording
            amb.musicSource.reverbZoneMix = 0f; // music doesn't echo in the tomb
            amb.musicSource.bypassReverbZones = true;
            amb.musicSource.priority = 0;
            EditorUtility.SetDirty(amb);
            int zones = SetupReverb(Child(audioRoot, "ReverbZones"));

            // --- fires
            int fires = SetupFires();

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            SetupState.Log($"Sprint 8 audio: {floors} floor surfaces, {scrolls} scroll(s), {sockets} socket(s), dart prefab {(dartPrefab ? "✔" : "✖")}, " +
                           $"door, altar, ambience, {zones} reverb zone(s), {fires} fire(s).");
            return sets;
        }

        static int Surface(string objectName, FloorKind kind, SoundSet set, float pitch, float volume)
        {
            int n = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(t => t.name == objectName))
            {
                var s = GetOrAdd<FootstepSurface>(t.gameObject);
                s.kind = kind;
                s.steps = set;
                s.pitchScale = pitch;
                s.volumeScale = volume;
                EditorUtility.SetDirty(s);
                n++;
            }
            if (n == 0) SetupState.Log($"Sprint 8: floor '{objectName}' not found – no footstep surface.", true);
            return n;
        }

        static int SetupScrolls(Dictionary<string, SoundSet> sets)
        {
            int n = 0;
            var prefabPaths = new HashSet<string>(
                AssetDatabase.FindAssets("t:Prefab", new[] { k_ScrollPrefabs }).Select(AssetDatabase.GUIDToAssetPath));

            foreach (var lore in Object.FindObjectsByType<LoreScroll>(FindObjectsInactive.Include))
            {
                if (PrefabUtility.IsPartOfPrefabInstance(lore))
                    prefabPaths.Add(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(lore.gameObject));
                else { ConfigureScroll(lore.gameObject, sets, false); n++; }
            }

            foreach (var path in prefabPaths.Where(p => !string.IsNullOrEmpty(p)))
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var lore = root.GetComponentInChildren<LoreScroll>(true);
                    if (lore == null) continue;
                    ConfigureScroll(lore.gameObject, sets, false);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    n++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }

            var task = Object.FindFirstObjectByType<TaskScroll>(FindObjectsInactive.Include);
            if (task != null) { ConfigureScroll(task.gameObject, sets, true); n++; }
            return n;
        }

        static void ConfigureScroll(GameObject go, Dictionary<string, SoundSet> sets, bool taskScroll)
        {
            var src = GetOrAdd<AudioSource>(go);
            ConfigureSource(src, loop: false, spatial: 1f, min: 0.5f, max: 6f);
            var sa = GetOrAdd<ScrollAudio>(go);
            sa.source = src;
            sa.pickup = sets["Scroll/Pickup"];
            sa.unroll = sets["Scroll/Unroll"];
            sa.rollUp = sets["Scroll/RollUp"];
            sa.drop = sets["Scroll/Drop"];
            sa.rustleWhenHandFindsHolster = taskScroll;
            EditorUtility.SetDirty(sa);
        }

        static bool SetupDartPrefab(DartTrap trap, Dictionary<string, SoundSet> sets)
        {
            if (trap.dartPrefab == null) { SetupState.Log("Sprint 8: DartTrap has no dart prefab.", true); return false; }
            var path = AssetDatabase.GetAssetPath(trap.dartPrefab);
            if (string.IsNullOrEmpty(path)) { SetupState.Log("Sprint 8: the dart prefab is not an asset.", true); return false; }
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var src = GetOrAdd<AudioSource>(root);
                ConfigureSource(src, loop: false, spatial: 1f, min: 1f, max: 15f);
                src.dopplerLevel = 0.6f;
                var da = GetOrAdd<DartAudio>(root);
                da.source = src;
                da.whoosh = sets["Darts/Whoosh"];
                da.impact = sets["Darts/Impact"];
                da.hitPlayer = sets["Darts/HitPlayer"];
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static int SetupReverb(Transform parent)
        {
            int n = 0;
            n += Zone(parent, "Reverb_Corridor", AudioReverbPreset.StoneCorridor, "Floor_Corridor");
            n += Zone(parent, "Reverb_MainHall", AudioReverbPreset.Stoneroom, "Floor_Hall_0", "Floor_Hall_1", "Floor_Hall_2", "Floor_Hall_3");
            n += Zone(parent, "Reverb_Vault", AudioReverbPreset.Cave, "Floor_Vault");
            return n;
        }

        /// <summary>A spherical reverb zone over the floors: full effect inside the room, a 1.5 m fade at the doorways.</summary>
        static int Zone(Transform parent, string name, AudioReverbPreset preset, params string[] floorNames)
        {
            var b = new Bounds();
            bool any = false;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(t => floorNames.Contains(t.name)))
            {
                var r = t.GetComponent<Renderer>();
                var c = t.GetComponent<Collider>();
                Bounds tb;
                if (r != null) tb = r.bounds;
                else if (c != null) tb = c.bounds;
                else continue;
                if (!any) { b = tb; any = true; } else b.Encapsulate(tb);
            }
            if (!any) { SetupState.Log($"Sprint 8: no floor for {name}.", true); return 0; }

            var zone = Child(parent, name);
            zone.position = new Vector3(b.center.x, b.max.y + 1.6f, b.center.z);
            var z = GetOrAdd<AudioReverbZone>(zone.gameObject);
            z.reverbPreset = preset;
            z.minDistance = Mathf.Max(b.extents.x, b.extents.z);
            z.maxDistance = z.minDistance + 1.5f;
            EditorUtility.SetDirty(z);
            return 1;
        }

        static int SetupFires()
        {
            ConfigureLoopImport(k_FireSmall);
            ConfigureLoopImport(k_FireMedium);
            var small = AssetDatabase.LoadAssetAtPath<AudioClip>(k_FireSmall);
            var medium = AssetDatabase.LoadAssetAtPath<AudioClip>(k_FireMedium);
            if (small == null || medium == null) { SetupState.Log("Sprint 8: Vefects fire loops not found (Assets/Vefects/…/Audio).", true); return 0; }

            int n = 0;
            foreach (var fire in Object.FindObjectsByType<FireFlicker>(FindObjectsInactive.Include))
            {
                var light = fire.GetComponent<Light>();
                bool big = fire.name.IndexOf("Brazier", StringComparison.OrdinalIgnoreCase) >= 0 || (light != null && light.range > 4.6f);
                var src = GetOrAdd<AudioSource>(fire.gameObject);
                ConfigureSource(src, loop: true, spatial: 1f, min: big ? 0.8f : 0.5f, max: big ? 8f : 6f);
                src.clip = big ? medium : small;
                src.rolloffMode = AudioRolloffMode.Linear; // really silent beyond max → virtualised, no voice used
                src.volume = big ? 0.55f : 0.45f;
                src.priority = 200;
                GetOrAdd<FireAudio>(fire.gameObject);
                EditorUtility.SetDirty(src);
                n++;
            }
            return n;
        }

        /// <summary>Fire loops: mono (they are 3D), compressed in memory (5 s each, played all the time).</summary>
        static void ConfigureLoopImport(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is AudioImporter imp)) return;
            var s = imp.defaultSampleSettings;
            if (imp.forceToMono && s.loadType == AudioClipLoadType.CompressedInMemory && s.compressionFormat == AudioCompressionFormat.Vorbis) return;
            imp.forceToMono = true;
            s.loadType = AudioClipLoadType.CompressedInMemory;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.5f;
            imp.defaultSampleSettings = s;
            imp.SaveAndReimport();
        }

        // ------------------------------------------------------------------ validation

        public static int Validate(bool logPasses)
        {
            int fails = 0;
            var md = new StringBuilder();
            md.AppendLine($"# Legacies – Sprint 8 audio report ({DateTime.Now:yyyy-MM-dd HH:mm})").AppendLine();

            void Check(bool ok, string what)
            {
                if (!ok) fails++;
                md.AppendLine($"- {(ok ? "✔" : "✖")} {what}");
                if (!ok || logPasses) SetupState.Log($"Sprint 8 check {(ok ? "✔" : "✖")} {what}", !ok);
            }

            md.AppendLine("## Sound sets (Assets/_Project/Audio)").AppendLine();
            md.AppendLine("| Folder | Files | Needed | What |").AppendLine("|---|---|---|---|");
            foreach (var d in k_Defs)
            {
                var set = AssetDatabase.LoadAssetAtPath<SoundSet>(SetPath(d));
                int count = set != null ? set.Count : 0;
                md.AppendLine($"| {d.folder} | {count} | {(d.required ? "yes" : "optional")} | {d.what} |");
                if (d.required && count == 0) { fails++; SetupState.Log($"Sprint 8 check ✖ {d.folder} is empty – {d.what}", true); }
            }
            md.AppendLine().AppendLine("## Scene").AppendLine();

            var origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            var steps = origin != null ? origin.GetComponent<FootstepAudio>() : null;
            Check(steps != null && steps.head != null, "XR Origin: FootstepAudio (head = Main Camera)");
            var surfaces = Object.FindObjectsByType<FootstepSurface>(FindObjectsInactive.Include);
            Check(surfaces.Count(s => s.steps != null) >= 6, $"{surfaces.Length} floors with FootstepSurface (corridor = sand, hall ×4 = stone, vault = tomb)");

            var lore = Object.FindObjectsByType<LoreScroll>(FindObjectsInactive.Include);
            Check(lore.Length > 0 && lore.All(l => { var a = l.GetComponent<ScrollAudio>(); return a != null && a.source != null && a.unroll != null; }),
                  $"{lore.Length} lore scrolls: ScrollAudio + AudioSource");
            var task = Object.FindFirstObjectByType<TaskScroll>(FindObjectsInactive.Include);
            Check(task != null && task.GetComponent<ScrollAudio>() != null, "Task scroll: ScrollAudio (rustle when the hand finds it behind the shoulder)");

            var sockets = Object.FindObjectsByType<AmuletSocket>(FindObjectsInactive.Include);
            Check(sockets.Length == 4 && sockets.All(s => { var a = s.GetComponent<SocketAudio>(); return a != null && a.place != null; }), $"{sockets.Length} altar sockets: SocketAudio");

            var trap = Object.FindFirstObjectByType<DartTrap>(FindObjectsInactive.Include);
            Check(trap != null && trap.GetComponent<DartTrapAudio>() != null, "Dart trap: DartTrapAudio (mechanism in both walls)");
            Check(trap != null && trap.dartPrefab != null && trap.dartPrefab.GetComponent<DartAudio>() != null && trap.dartPrefab.GetComponent<AudioSource>() != null,
                  "Dart prefab: DartAudio + AudioSource (whoosh flies with the dart, Doppler 0.6)");

            var door = Object.FindFirstObjectByType<MonolithDoor>(FindObjectsInactive.Include);
            var doorAudio = door != null ? door.GetComponent<DoorAudio>() : null;
            Check(doorAudio != null && doorAudio.grindSource != null && door.grindAudio == null, "Monolith door: DoorAudio, grind source on the slab");

            var fires = Object.FindObjectsByType<FireFlicker>(FindObjectsInactive.Include);
            Check(fires.Length >= 8 && fires.All(f => { var s = f.GetComponent<AudioSource>(); return s != null && s.clip != null && s.loop && s.spatialBlend > 0.99f && f.GetComponent<FireAudio>() != null; }),
                  $"{fires.Length} fires crackle (3D loop, random start)");

            Check(Object.FindObjectsByType<AudioReverbZone>(FindObjectsInactive.Include).Length >= 3, "3 AudioReverbZones (StoneCorridor / Stoneroom / Cave)");
            var listeners = Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Where(l => l.enabled).ToArray();
            Check(listeners.Length == 1, $"exactly one active AudioListener ({listeners.Length})");

            var amb = Object.FindFirstObjectByType<AmbienceAudio>(FindObjectsInactive.Include);
            var sources = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include);
            var flat = sources.Where(s => s.spatialBlend < 0.5f && (amb == null || !s.transform.IsChildOf(amb.transform))).ToArray();
            Check(flat.Length == 0, "every sound in the world is 3D (only ambience / music are 2D)" +
                  (flat.Length > 0 ? ": " + string.Join(", ", flat.Select(s => s.name)) : ""));

            md.AppendLine().AppendLine($"Spatializer plugin (HRTF): {(string.IsNullOrEmpty(AudioSettings.GetSpatializerPluginName()) ? "none – Unity's stereo panning" : AudioSettings.GetSpatializerPluginName())}");
            md.AppendLine().AppendLine(fails == 0 ? "**All checks passed.**" : $"**{fails} problem(s).**");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ReportFile));
                File.WriteAllText(ReportFile, md.ToString());
            }
            catch { /* report is a convenience */ }
            SetupState.Log(fails == 0 ? "Sprint 8 audio: all checks passed." : $"Sprint 8 audio: {fails} problem(s) – {ReportFile}.", fails > 0);
            return fails;
        }

        // ------------------------------------------------------------------ helpers

        static T GetOrAdd<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            if (c != null) return c;
            // objects of a prefab opened with LoadPrefabContents live in a preview scene – no Undo there
            return EditorSceneManager.IsPreviewSceneObject(go) ? go.AddComponent<T>() : Undo.AddComponent<T>(go);
        }

        static Transform FindByName(string name) =>
            Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).FirstOrDefault(t => t.name == name);

        static Transform Child(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t != null) return t;
            t = new GameObject(name).transform;
            t.SetParent(parent, false);
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            Undo.RegisterCreatedObjectUndo(t.gameObject, "Sprint 8 audio");
            return t;
        }

        static Transform SceneRoot(string name)
        {
            foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                if (go.name == name) return go.transform;
            var root = new GameObject(name);
            GameObjectUtility.SetStaticEditorFlags(root, 0);
            Undo.RegisterCreatedObjectUndo(root, "Sprint 8 audio");
            return root.transform;
        }

        static AudioSource Source(Transform t, bool loop, float spatial, float min, float max)
        {
            var s = GetOrAdd<AudioSource>(t.gameObject);
            ConfigureSource(s, loop, spatial, min, max);
            return s;
        }

        static void ConfigureSource(AudioSource s, bool loop, float spatial, float min, float max)
        {
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = spatial;
            s.minDistance = min;
            s.maxDistance = max;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.dopplerLevel = 0f;
            s.spread = 0f;
            s.reverbZoneMix = 1f;
            s.volume = 1f;
            EditorUtility.SetDirty(s);
        }
    }
}
