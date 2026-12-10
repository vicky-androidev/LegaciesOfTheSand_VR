using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Legacies.Audio;
using Legacies.Doors;
using Legacies.Performance;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.OpenXR;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Sprint 8 – performance of SanctuaryScene in VR (the headset must render 2 × the image at 72–90 Hz: 11–14 ms
    /// for everything, and a missed frame is felt as judder – a comfort problem, not just a number).
    ///  • Performance Report – counts what the scene costs (draw sources, triangles, lights, particles, audio voices…)
    ///    and checks the project settings that matter for VR (Single Pass Instanced, URP, MSAA, foveation, audio
    ///    latency…). → Logs/LegaciesPerformanceReport.md (+ one line per run in Logs/LegaciesPerformanceHistory.md,
    ///    so "before / after" can be compared in the sprint report).
    ///  • Apply VR Optimizations – the fixes that are safe for this scene (each one is listed in the dialog / log).
    ///  • Bake Occlusion Culling – the rooms hide each other (corridor → hall → vault behind the door): objects behind
    ///    walls are not drawn at all.
    /// Measuring in Play Mode: the PerformanceHud (F4 panel, F5 = 10 s measurement) added to the XR Origin.
    /// </summary>
    public static class SanctuaryPerformance
    {
        const string k_Report = "Logs/LegaciesPerformanceReport.md";
        const string k_History = "Logs/LegaciesPerformanceHistory.md";
        const string k_VefectsParticles = "Assets/Vefects/Free Fire VFX URP/Particles";
        const string k_ProjectFx = "Assets/_Project/Prefabs/FX";

        // ------------------------------------------------------------------ menu

        [MenuItem("Legacies/Sprint 8/Performance Report (scene + settings)", priority = 370)]
        static void ReportMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            var summary = Report("report");
            EditorUtility.DisplayDialog("Legacies – Sprint 8 (performance)", summary + $"\n\nFull report: {k_Report}", "OK");
        }

        [MenuItem("Legacies/Sprint 8/Apply VR Optimizations", priority = 371)]
        static void ApplyMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            if (!EditorUtility.DisplayDialog("Legacies – Sprint 8 (performance)",
                    "Changes:\n" +
                    "• fire VFX (Vefects): heat-haze 'Distortion' off (needs Opaque Texture – a full-screen copy per eye), the particle 'Lights' " +
                    "off (each fire already has its FireFlicker light: 10 realtime lights less), no shadows from particles;\n" +
                    "• static flags: moving / transparent objects are no Occluders;\n" +
                    "• OpenXR Foveated Rendering (Android / Quest) + XRFoveation, PerformanceHud (F4 / F5) on the XR Origin;\n" +
                    "• audio DSP buffer 512 (lower latency of hand sounds), 32 real voices;\n" +
                    "• camera: occlusion culling on.\n\nA report is written before and after.", "Apply", "Cancel"))
                return;

            Report("before");
            var changes = Apply();
            SanctuaryLighting.SaveActiveScene();
            var summary = Report("after optimizations");
            foreach (var c in changes) SetupState.Log("Sprint 8 optimization: " + c);
            EditorUtility.DisplayDialog("Legacies – Sprint 8 (performance)",
                $"{changes.Count} change(s):\n• " + string.Join("\n• ", changes.Take(14)) + (changes.Count > 14 ? "\n…" : "") +
                "\n\nNext: Legacies → Sprint 8 → Bake Occlusion Culling.\n\n" + summary, "OK");
        }

        [MenuItem("Legacies/Sprint 8/Bake Occlusion Culling", priority = 372)]
        static void BakeOcclusionMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            var fixes = new List<string>();
            CleanStaticFlags(fixes);
            StaticOcclusionCulling.smallestOccluder = 1.0f;   // walls, columns, the door frame – not props
            StaticOcclusionCulling.smallestHole = 0.15f;      // light through the ceiling cracks / the curtain of bandages
            StaticOcclusionCulling.backfaceThreshold = 100f;
            SanctuaryLighting.SaveActiveScene();
            double t = EditorApplication.timeSinceStartup;
            bool ok = StaticOcclusionCulling.Compute();
            SanctuaryLighting.SaveActiveScene();
            var msg = ok
                ? $"Occlusion culling baked in {EditorApplication.timeSinceStartup - t:0.0} s ({StaticOcclusionCulling.umbraDataSize / 1024} KB)."
                : "Occlusion bake failed – see the Console.";
            SetupState.Log("Sprint 8: " + msg + (fixes.Count > 0 ? " Static flags fixed first: " + string.Join("; ", fixes) : ""), !ok);
            EditorUtility.DisplayDialog("Legacies – Sprint 8 (performance)", msg +
                "\n\nCheck: Window → Rendering → Occlusion Culling → Visualization, select the Main Camera and walk the corridor – " +
                "the hall and the vault disappear when hidden by walls. Re-bake after moving walls / rebuilding the level.", "OK");
        }

        // ------------------------------------------------------------------ apply

        public static List<string> Apply()
        {
            var changes = new List<string>();

            // 1. fire VFX prefabs (Vefects + our own FX)
            var prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { k_VefectsParticles, k_ProjectFx }).Select(AssetDatabase.GUIDToAssetPath).ToList();
            foreach (var path in prefabs) OptimizeParticlePrefab(path, changes);

            // 2. static flags
            CleanStaticFlags(changes);

            // 3. XR: foveation + the HUD
            var origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (origin != null)
            {
                if (origin.GetComponent<XRFoveation>() == null) { Undo.AddComponent<XRFoveation>(origin.gameObject); changes.Add("XR Origin: XRFoveation (level 0.6)"); }
                var hud = origin.GetComponent<PerformanceHud>();
                if (hud == null) { hud = Undo.AddComponent<PerformanceHud>(origin.gameObject); changes.Add("XR Origin: PerformanceHud (F4 panel, F5 = measure 10 s)"); }
                if (origin.Camera != null)
                {
                    hud.viewCamera = origin.Camera;
                    EditorUtility.SetDirty(hud);
                    if (!origin.Camera.useOcclusionCulling) { origin.Camera.useOcclusionCulling = true; EditorUtility.SetDirty(origin.Camera); changes.Add("Main Camera: occlusion culling on"); }
                }
            }
            EnableFoveationFeature(changes);

            // 4. audio settings
            var audioManager = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset").FirstOrDefault();
            if (audioManager != null)
            {
                var so = new SerializedObject(audioManager);
                SetInt(so, "m_DSPBufferSize", 512, "Audio: DSP buffer 512 (Good latency – ~11 ms instead of ~21 ms)", changes);
                SetInt(so, "m_RealVoiceCount", 32, "Audio: 32 real voices", changes);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            return changes;
        }

        static void OptimizeParticlePrefab(string path, List<string> changes)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            var local = new List<string>();
            try
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Distortion" && t.gameObject.activeSelf && UsesSceneColor(t))
                    {
                        t.gameObject.SetActive(false);
                        local.Add("heat haze off");
                    }
                }
                foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var lights = ps.lights;
                    if (lights.enabled && path.StartsWith(k_VefectsParticles, StringComparison.Ordinal))
                    {
                        lights.enabled = false;
                        local.Add("particle lights off");
                    }
                    var r = ps.GetComponent<ParticleSystemRenderer>();
                    if (r != null && (r.shadowCastingMode != ShadowCastingMode.Off || r.receiveShadows))
                    {
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        r.receiveShadows = false;
                        local.Add("no particle shadows");
                    }
                }
                if (local.Count > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    changes.Add($"{Path.GetFileNameWithoutExtension(path)}: {string.Join(", ", local.Distinct())}");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>The Vefects heat haze samples the camera's colour (SHADERGRAPH_SAMPLE_SCENE_COLOR / Opaque Texture).</summary>
        static bool UsesSceneColor(Transform t)
        {
            var r = t.GetComponent<Renderer>();
            if (r == null) return false;
            return r.sharedMaterials.Any(m => m != null && m.shader != null &&
                (m.shader.name.IndexOf("Heat_Haze", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 m.shader.name.IndexOf("Distortion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 m.name.IndexOf("Heat_Haze", StringComparison.OrdinalIgnoreCase) >= 0));
        }

        /// <summary>
        /// Occlusion culling and static batching need honest static flags:
        ///  • a moving object (the door slab, the menu stele that sinks, anything with a Rigidbody / Animator / grab
        ///    interactable / particles) must be neither Occluder nor Batching Static – the baked data would still "see"
        ///    the closed door after it opened, and a batched mesh can't move;
        ///  • a transparent / cut-out object (light shafts, the bandage curtain) must not be an Occluder – you see through it.
        /// </summary>
        static void CleanStaticFlags(List<string> changes)
        {
            var moving = new HashSet<GameObject>();
            void MarkTree(Component c) { if (c != null) foreach (var t in c.GetComponentsInChildren<Transform>(true)) moving.Add(t.gameObject); }
            foreach (var d in Object.FindObjectsByType<MonolithDoor>(FindObjectsInactive.Include)) MarkTree(d.slab != null ? d.slab : d.transform);
            foreach (var rb in Object.FindObjectsByType<Rigidbody>(FindObjectsInactive.Include)) MarkTree(rb);
            foreach (var an in Object.FindObjectsByType<Animator>(FindObjectsInactive.Include)) MarkTree(an);
            foreach (var gi in Object.FindObjectsByType<XRBaseInteractable>(FindObjectsInactive.Include)) MarkTree(gi);
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include)) moving.Add(ps.gameObject);
            var stele = FindByName("MainMenu_SteleOfTheCovenant");
            if (stele != null) MarkTree(stele);

            int movingFixed = 0, seeThroughFixed = 0;
            foreach (var go in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Select(t => t.gameObject))
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(go);
                if (flags == 0) continue;
                var before = flags;
                if (moving.Contains(go))
                    flags &= ~(StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic);
                else if ((flags & StaticEditorFlags.OccluderStatic) != 0 && SeeThrough(go))
                    flags &= ~StaticEditorFlags.OccluderStatic;
                if (flags == before) continue;
                GameObjectUtility.SetStaticEditorFlags(go, flags);
                if (moving.Contains(go)) movingFixed++; else seeThroughFixed++;
            }
            if (movingFixed > 0) changes.Add($"{movingFixed} moving object(s): no Occluder / Batching static");
            if (seeThroughFixed > 0) changes.Add($"{seeThroughFixed} transparent object(s): no Occluder static");
        }

        static bool SeeThrough(GameObject go)
        {
            // the curtain of bandages has gaps, light shafts are glow – the vault must stay visible through them
            for (var t = go.transform; t != null; t = t.parent)
                if (t.name.IndexOf("Curtain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t.name.IndexOf("Bandage", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t.name.IndexOf("LightShaft", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            var r = go.GetComponent<Renderer>();
            if (r == null) return false;
            return r.sharedMaterials.Any(m => m != null && (m.renderQueue >= (int)RenderQueue.AlphaTest || m.IsKeywordEnabled("_ALPHATEST_ON")));
        }

        static void EnableFoveationFeature(List<string> changes)
        {
            try
            {
                var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
                if (settings == null) return;
                foreach (var f in settings.GetFeatures())
                {
                    if (f == null || f.GetType().Name != "FoveatedRenderingFeature" || f.enabled) continue;
                    f.enabled = true;
                    EditorUtility.SetDirty(f);
                    EditorUtility.SetDirty(settings);
                    changes.Add("OpenXR (Android / Quest): Foveated Rendering feature on");
                }
            }
            catch (Exception e) { SetupState.Log("Sprint 8: could not enable OpenXR foveation: " + e.Message, true); }
        }

        static void SetInt(SerializedObject so, string prop, int value, string what, List<string> changes)
        {
            var p = so.FindProperty(prop);
            if (p == null || p.intValue == value) return;
            p.intValue = value;
            changes.Add(what);
        }

        // ------------------------------------------------------------------ report

        /// <returns>A short summary for the dialog.</returns>
        public static string Report(string label)
        {
            var md = new StringBuilder();
            var warn = new List<string>();
            md.AppendLine($"# Legacies – performance report ({label}, {DateTime.Now:yyyy-MM-dd HH:mm})").AppendLine();
            md.AppendLine("Target: Quest (Android) 72 Hz → 13.9 ms per frame; PC VR 90 Hz → 11.1 ms. Both eyes are rendered every frame.").AppendLine();

            // ---- geometry
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Where(r => r.enabled && r.gameObject.activeInHierarchy).ToList();
            var meshRenderers = renderers.OfType<MeshRenderer>().ToList();
            long tris = 0;
            int drawSources = 0, staticBatched = 0;
            foreach (var mr in meshRenderers)
            {
                var mf = mr.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;
                for (int s = 0; s < mesh.subMeshCount; s++) tris += mesh.GetIndexCount(s) / 3;
                drawSources += Mathf.Max(1, Mathf.Min(mesh.subMeshCount, mr.sharedMaterials.Length));
                if ((GameObjectUtility.GetStaticEditorFlags(mr.gameObject) & StaticEditorFlags.BatchingStatic) != 0) staticBatched++;
            }
            var materials = renderers.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().ToList();
            var shaders = materials.Select(m => m.shader).Where(s => s != null).Distinct().Count();

            md.AppendLine("## Scene (active objects)").AppendLine();
            md.AppendLine("| What | Count | Note |").AppendLine("|---|---|---|");
            md.AppendLine($"| Mesh renderers | {meshRenderers.Count} | {staticBatched} static-batched |");
            md.AppendLine($"| Mesh draw sources (renderer × material) | {drawSources} | upper bound of draw calls per eye before batching / culling |");
            md.AppendLine($"| Triangles (all meshes) | {tris / 1000f:0.0}k | Quest: keep the visible part under ~300–500k |");
            md.AppendLine($"| Materials / shaders | {materials.Count} / {shaders} | fewer shaders = fewer SetPass calls (SRP Batcher groups by shader) |");

            // ---- lights
            var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => l.enabled && l.gameObject.activeInHierarchy).ToList();
            int realtime = lights.Count(l => l.lightmapBakeType != LightmapBakeType.Baked);
            int shadowed = lights.Count(l => l.shadows != LightShadows.None && l.lightmapBakeType != LightmapBakeType.Baked);
            md.AppendLine($"| Lights realtime / mixed | {realtime} | {shadowed} with realtime shadows (each shadowed light = extra render of the scene) |");
            if (shadowed > 1) warn.Add($"{shadowed} lights cast realtime shadows – keep it to the sun");

            // ---- particles
            var systems = Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude).Where(p => p.gameObject.activeInHierarchy).ToList();
            int particleLights = systems.Count(p => p.lights.enabled);
            int distortion = systems.Count(p => p.name == "Distortion" && UsesSceneColor(p.transform));
            long maxParticles = systems.Sum(p => (long)p.main.maxParticles);
            md.AppendLine($"| Particle systems | {systems.Count} | max particles total {maxParticles}; with Lights module {particleLights}; heat haze {distortion} |");
            if (particleLights > 0) warn.Add($"{particleLights} particle systems spawn realtime lights (Apply VR Optimizations turns them off)");
            if (distortion > 0) warn.Add($"{distortion} heat-haze systems need Opaque Texture (Apply VR Optimizations turns them off)");

            // ---- audio
            var sources = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude).Where(s => s.enabled && s.gameObject.activeInHierarchy).ToList();
            int loops = sources.Count(s => s.loop && s.clip != null);
            int flat = sources.Count(s => s.spatialBlend < 0.5f && s.GetComponentInParent<AmbienceAudio>() == null);
            md.AppendLine($"| Audio sources | {sources.Count} | {loops} loops; {flat} 2D outside ambience/music; + {24} pooled one-shot voices |");
            if (flat > 0) warn.Add($"{flat} 2D audio source(s) in the world – should be 3D");

            // ---- misc
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude).Count(c => c.renderMode == RenderMode.WorldSpace);
            var concave = Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Exclude).Count(c => !c.convex);
            var animators = Object.FindObjectsByType<Animator>(FindObjectsInactive.Exclude).Length;
            md.AppendLine($"| World-space canvases | {canvases} | hidden canvases cost nothing (scrolls disable theirs when rolled up) |");
            md.AppendLine($"| Animators / concave mesh colliders | {animators} / {concave} | |");
            bool occlusion = StaticOcclusionCulling.umbraDataSize > 0;
            md.AppendLine($"| Occlusion culling data | {(occlusion ? $"baked, {StaticOcclusionCulling.umbraDataSize / 1024} KB" : "not baked")} | |");
            if (!occlusion) warn.Add("occlusion culling not baked (Legacies → Sprint 8 → Bake Occlusion Culling)");
            var cam = Camera.main;
            if (cam != null) md.AppendLine($"| Camera near / far | {cam.nearClipPlane} / {cam.farClipPlane} m | occlusion culling {(cam.useOcclusionCulling ? "on" : "off")} |");

            // ---- settings
            md.AppendLine().AppendLine("## Project settings").AppendLine();
            md.AppendLine("| Setting | Value | VR recommendation |").AppendLine("|---|---|---|");
            foreach (var group in new[] { BuildTargetGroup.Standalone, BuildTargetGroup.Android })
            {
                var xr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
                if (xr == null) continue;
                var mode = xr.renderMode.ToString();
                md.AppendLine($"| OpenXR render mode ({group}) | {mode} | SinglePassInstanced – both eyes in one pass |");
                if (!mode.Contains("Instanced")) warn.Add($"{group}: render mode {mode} – use Single Pass Instanced");
                var fov = xr.GetFeatures().FirstOrDefault(f => f != null && f.GetType().Name == "FoveatedRenderingFeature");
                if (fov != null) md.AppendLine($"| Foveated rendering ({group}) | {(fov.enabled ? "on" : "off")} | on for Quest |");
            }
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                var asset = QualitySettings.GetRenderPipelineAssetAt(i);
                if (asset == null) continue;
                var so = new SerializedObject(asset);
                int Int(string p) => so.FindProperty(p)?.intValue ?? -1;
                bool Bool(string p) => so.FindProperty(p)?.boolValue ?? false;
                float Float(string p) => so.FindProperty(p)?.floatValue ?? -1f;
                md.AppendLine($"| URP '{QualitySettings.names[i]}' ({asset.name}) | MSAA {Int("m_MSAA")}×, render scale {Float("m_RenderScale"):0.##}, HDR {Bool("m_SupportsHDR")}, " +
                              $"depth tex {Bool("m_RequireDepthTexture")}, opaque tex {Bool("m_RequireOpaqueTexture")}, SRP Batcher {Bool("m_UseSRPBatcher")}, " +
                              $"shadow {Int("m_MainLightShadowmapResolution")} px / {Float("m_ShadowDistance"):0} m, soft {Bool("m_SoftShadowsSupported")} | " +
                              "MSAA 4×, no depth/opaque textures, SRP Batcher on; Quest: HDR off, render scale ≤ 1 |");
                if (Bool("m_RequireOpaqueTexture")) warn.Add($"URP {asset.name}: Opaque Texture on – an extra full-screen copy per eye");
                if (!Bool("m_UseSRPBatcher")) warn.Add($"URP {asset.name}: SRP Batcher off");
            }
            md.AppendLine($"| Color space | {PlayerSettings.colorSpace} | Linear |");
            try
            {
                md.AppendLine($"| Android graphics API | {string.Join(", ", PlayerSettings.GetGraphicsAPIs(BuildTarget.Android))} | Vulkan (needed for foveation in URP) |");
                md.AppendLine($"| Android scripting / CPU | {PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android)} / {PlayerSettings.Android.targetArchitectures} | IL2CPP / ARM64 |");
            }
            catch { /* Android module not installed */ }
            md.AppendLine($"| Physics fixed timestep | {Time.fixedDeltaTime * 1000f:0.0} ms | 20 ms is fine – held objects use XRI's instantaneous / kinematic movement |");
            var am = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset").FirstOrDefault();
            if (am != null)
            {
                var so = new SerializedObject(am);
                int dsp = so.FindProperty("m_DSPBufferSize")?.intValue ?? 0;
                md.AppendLine($"| Audio DSP buffer / real voices | {(dsp == 0 ? "default" : dsp.ToString())} / {so.FindProperty("m_RealVoiceCount")?.intValue} | 512 (Good latency) / 32 |");
                md.AppendLine($"| Spatializer plugin | {(string.IsNullOrEmpty(AudioSettings.GetSpatializerPluginName()) ? "none (stereo panning)" : AudioSettings.GetSpatializerPluginName())} | optional HRTF: Meta XR Audio (Quest) / Steam Audio (PC) |");
            }

            md.AppendLine().AppendLine("## To look at").AppendLine();
            if (warn.Count == 0) md.AppendLine("- nothing – the scene is set up for VR.");
            foreach (var w in warn) md.AppendLine("- " + w);
            md.AppendLine().AppendLine("## Measure in Play Mode").AppendLine();
            md.AppendLine("PerformanceHud on the XR Origin: **F4** panel (FPS / ms against the headset's Hz, CPU main thread, draw calls, batches, triangles, GC), " +
                          "**F5** measures 10 s → Logs/LegaciesPerformance.log. Deeper: Window → Analysis → Profiler (CPU / Rendering), Frame Debugger.");

            try
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllText(k_Report, md.ToString());
                if (!File.Exists(k_History)) File.WriteAllText(k_History, "| When | Run | Draw sources | Triangles | Realtime lights | Particle lights | Heat haze | Occlusion |\n|---|---|---|---|---|---|---|---|\n");
                File.AppendAllText(k_History, $"| {DateTime.Now:yyyy-MM-dd HH:mm} | {label} | {drawSources} | {tris / 1000f:0.0}k | {realtime} | {particleLights} | {distortion} | {(occlusion ? "baked" : "–")} |\n");
            }
            catch { /* report is a convenience */ }

            return $"Draw sources {drawSources}, triangles {tris / 1000f:0.0}k, realtime lights {realtime} (+{particleLights} from particles), " +
                   $"particle systems {systems.Count}, audio sources {sources.Count}, occlusion {(occlusion ? "baked" : "not baked")}.\n" +
                   (warn.Count == 0 ? "Nothing to fix ✔" : "To look at:\n• " + string.Join("\n• ", warn));
        }

        static Transform FindByName(string name) =>
            Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).FirstOrDefault(t => t.name == name);
    }
}
