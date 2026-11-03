using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.PackageManager.UI;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Sprint 1: XR Plug-in Management + OpenXR (Standalone & Android/Meta Quest), player settings,
    /// XRI Teleport interaction layer and import of the XRI samples (Starter Assets, XR Device Simulator).
    /// Every step is idempotent – safe to run again.
    /// </summary>
    public static class XRProjectConfigurator
    {
        const string k_XRSettingsKey = "com.unity.xr.management.loader_settings";
        const string k_OpenXRLoader = "UnityEngine.XR.OpenXR.OpenXRLoader";
        const string k_XRSettingsAsset = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
        const string k_XRIPackage = "com.unity.xr.interaction.toolkit";

        public static readonly BuildTargetGroup[] Groups = { BuildTargetGroup.Standalone, BuildTargetGroup.Android };

        static readonly Dictionary<BuildTargetGroup, string[]> k_Features = new Dictionary<BuildTargetGroup, string[]>
        {
            // PC VR (Quest Link / Air Link / SteamVR) – also what runs in the Editor's Play Mode.
            [BuildTargetGroup.Standalone] = new[]
            {
                "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile",
                "ValveIndexControllerProfile", "HTCViveControllerProfile",
            },
            // Standalone Meta Quest build.
            [BuildTargetGroup.Android] = new[]
            {
                "MetaQuestFeature", "OculusTouchControllerProfile",
                "MetaQuestTouchPlusControllerProfile", "MetaQuestTouchProControllerProfile",
            },
        };

        public static readonly string[] SampleNames = { "Starter Assets", "XR Device Simulator" };

        // ------------------------------------------------------------------ XR Plug-in Management

#pragma warning disable 618 // AssignedSettings is deprecated in XR Management 4.7 but exists in every 4.x
        public static void ConfigureLoaders()
        {
            EditorBuildSettings.TryGetConfigObject(k_XRSettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
            if (perTarget == null)
            {
                var guid = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget").FirstOrDefault();
                if (guid != null) perTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(guid));
            }
            if (perTarget == null)
            {
                EnsureFolder("Assets/XR");
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, k_XRSettingsAsset);
                SetupState.Log("Created " + k_XRSettingsAsset);
            }
            EditorBuildSettings.AddConfigObject(k_XRSettingsKey, perTarget, true);

            foreach (var group in Groups)
            {
                var general = perTarget.SettingsForBuildTarget(group);
                if (general == null)
                {
                    general = ScriptableObject.CreateInstance<XRGeneralSettings>();
                    general.name = $"{group} Settings";
                    AssetDatabase.AddObjectToAsset(general, perTarget);
                    perTarget.SetSettingsForBuildTarget(group, general);
                }
                if (general.AssignedSettings == null)
                {
                    var manager = ScriptableObject.CreateInstance<XRManagerSettings>();
                    manager.name = $"{group} Providers";
                    AssetDatabase.AddObjectToAsset(manager, perTarget);
                    general.AssignedSettings = manager;
                }
                general.InitManagerOnStart = true;
                EditorUtility.SetDirty(general);

                var mgr = general.AssignedSettings;
                if (!HasOpenXR(mgr))
                {
                    XRPackageMetadataStore.AssignLoader(mgr, k_OpenXRLoader, group);
                    if (!HasOpenXR(mgr))
                    {
                        // Fallback if the metadata store is not ready yet: add the loader asset directly.
                        var loader = FindOrCreateOpenXRLoader();
                        mgr.TryAddLoader(loader);
                        EditorUtility.SetDirty(mgr);
                    }
                }
                SetupState.Log($"XR Plug-in Management [{group}]: loaders = {LoaderNames(mgr)}, Initialize XR on Startup = {general.InitManagerOnStart}");
            }

            EditorUtility.SetDirty(perTarget);
            AssetDatabase.SaveAssets();
        }

        public static XRManagerSettings GetManager(BuildTargetGroup group)
        {
            EditorBuildSettings.TryGetConfigObject(k_XRSettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
            return perTarget != null ? perTarget.SettingsForBuildTarget(group)?.AssignedSettings : null;
        }
#pragma warning restore 618

        public static string LoaderNames(XRManagerSettings mgr) =>
            mgr == null ? "(none)" : string.Join(", ", mgr.activeLoaders.Where(l => l != null).Select(l => l.GetType().Name).DefaultIfEmpty("(none)"));

        static bool HasOpenXR(XRManagerSettings mgr) =>
            mgr != null && mgr.activeLoaders.Any(l => l != null && l.GetType().FullName == k_OpenXRLoader);

        static OpenXRLoader FindOrCreateOpenXRLoader()
        {
            var guid = AssetDatabase.FindAssets("t:OpenXRLoader").FirstOrDefault();
            if (guid != null) return AssetDatabase.LoadAssetAtPath<OpenXRLoader>(AssetDatabase.GUIDToAssetPath(guid));
            EnsureFolder("Assets/XR/Loaders");
            var loader = ScriptableObject.CreateInstance<OpenXRLoader>();
            AssetDatabase.CreateAsset(loader, "Assets/XR/Loaders/OpenXRLoader.asset");
            return loader;
        }

        // ------------------------------------------------------------------ OpenXR features

        public static void ConfigureOpenXRFeatures()
        {
            foreach (var group in Groups)
            {
                try { FeatureHelpers.RefreshFeatures(group); }
                catch (Exception e) { SetupState.Log($"OpenXR RefreshFeatures({group}) failed: {e.Message}", true); }

                var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
                if (settings == null)
                {
                    SetupState.Log($"OpenXR settings for {group} not available (platform module missing?) – skipped.", true);
                    continue;
                }

                var wanted = k_Features[group];
                foreach (var feature in settings.GetFeatures())
                {
                    if (feature == null || !wanted.Contains(feature.GetType().Name) || feature.enabled) continue;
                    feature.enabled = true;
                    EditorUtility.SetDirty(feature);
                }
                EditorUtility.SetDirty(settings);
                SetupState.Log($"OpenXR [{group}] enabled features: {EnabledFeatureNames(group)}");
            }
            AssetDatabase.SaveAssets();
        }

        public static string EnabledFeatureNames(BuildTargetGroup group)
        {
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (settings == null) return "(no settings)";
            return string.Join(", ", settings.GetFeatures().Where(f => f != null && f.enabled).Select(f => f.GetType().Name).DefaultIfEmpty("(none)"));
        }

        // ------------------------------------------------------------------ Player settings

        public static void ConfigurePlayerSettings()
        {
            PlayerSettings.productName = "Legacies of the Sand VR";
            PlayerSettings.colorSpace = ColorSpace.Linear;

            // Meta Quest (Android): IL2CPP + ARM64 are mandatory, API 32+ required by the Meta Horizon Store.
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            if ((int)PlayerSettings.Android.minSdkVersion < 32)
                PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)32;

            SetupState.Log($"Player settings: Linear color space, Android IL2CPP/ARM64, minSdk {(int)PlayerSettings.Android.minSdkVersion}. Active input handling: {ActiveInputHandling()}");
            if (ActiveInputHandling().StartsWith("Input Manager (Old)"))
                SetupState.Log("XR Interaction Toolkit 3 needs the Input System: Project Settings > Player > Active Input Handling = 'Input System Package (New)' or 'Both', then restart the editor.", true);
        }

        public static string ActiveInputHandling()
        {
            try
            {
                var line = File.ReadAllLines("ProjectSettings/ProjectSettings.asset").FirstOrDefault(l => l.Trim().StartsWith("activeInputHandler:"));
                var v = line?.Split(':')[1].Trim();
                switch (v)
                {
                    case "0": return "Input Manager (Old)";
                    case "1": return "Input System Package (New)";
                    case "2": return "Both";
                    default: return "unknown";
                }
            }
            catch { return "unknown"; }
        }

        // ------------------------------------------------------------------ XRI interaction layer 31 = Teleport

        public static void EnsureTeleportInteractionLayer()
        {
            try
            {
                var type = FindType("UnityEngine.XR.Interaction.Toolkit.InteractionLayerSettings");
                var instance = type?.GetProperty("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy)?.GetValue(null);
                if (instance == null) { SetupState.Log("InteractionLayerSettings not found – set Interaction Layer 31 = 'Teleport' via Project Validation.", true); return; }

                const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var current = type.GetMethod("GetLayerNameAt", f)?.Invoke(instance, new object[] { 31 }) as string;
                if (string.Equals(current, "Teleport", StringComparison.OrdinalIgnoreCase)) { SetupState.Log("Interaction Layer 31 already 'Teleport'."); return; }

                type.GetMethod("SetLayerNameAt", f)?.Invoke(instance, new object[] { 31, "Teleport" });
                if (instance is UnityEngine.Object o) EditorUtility.SetDirty(o);
                AssetDatabase.SaveAssets();
                SetupState.Log($"Interaction Layer 31 set to 'Teleport' (was '{current}').");
            }
            catch (Exception e)
            {
                SetupState.Log("Could not set Teleport interaction layer automatically: " + e.Message, true);
            }
        }

        public static string InteractionLayerName(int index)
        {
            try
            {
                var type = FindType("UnityEngine.XR.Interaction.Toolkit.InteractionLayerSettings");
                var instance = type?.GetProperty("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy)?.GetValue(null);
                return type?.GetMethod("GetLayerNameAt", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(instance, new object[] { index }) as string ?? "?";
            }
            catch { return "?"; }
        }

        // ------------------------------------------------------------------ XRI samples

        /// <returns>true when something new was imported (scripts will recompile → domain reload).</returns>
        public static bool ImportXRISamples()
        {
            var pkg = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p => p.name == k_XRIPackage);
            if (pkg == null) throw new Exception("XR Interaction Toolkit package is not registered – is it installed?");

            List<Sample> samples;
            try { samples = Sample.FindByPackage(k_XRIPackage, null)?.ToList() ?? new List<Sample>(); }
            catch (Exception e) { SetupState.Log("Sample API failed: " + e.Message, true); samples = new List<Sample>(); }

            bool imported = false;
            foreach (var name in SampleNames)
            {
                // Same location the Package Manager window would use.
                var target = $"Assets/Samples/XR Interaction Toolkit/{pkg.version}/{name}";
                if (Directory.Exists(target)) { SetupState.Log($"Sample '{name}' already imported: {target}"); continue; }

                var sample = samples.FirstOrDefault(s => s.displayName == name);
                if (!string.IsNullOrEmpty(sample.displayName))
                {
                    if (sample.isImported) { SetupState.Log($"Sample '{name}' already imported: {sample.importPath}"); continue; }
                    if (sample.Import(Sample.ImportOptions.HideImportWindow | Sample.ImportOptions.OverridePreviousImports))
                    {
                        SetupState.Log($"Import sample '{name}' via Package Manager API → {sample.importPath}");
                        imported = true;
                        continue;
                    }
                }

                // Fallback (Sample API returned nothing in Unity 6.6): copy Samples~/<name> from the package cache,
                // including its .meta files, so GUIDs are identical to a regular import.
                var source = Path.Combine(pkg.resolvedPath, "Samples~", name);
                if (!Directory.Exists(source)) { SetupState.Log($"Sample '{name}' not found at {source}", true); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                FileUtil.CopyFileOrDirectory(source, target);
                SetupState.Log($"Import sample '{name}' by copying from package cache → {target}");
                imported = true;
            }
            return imported;
        }

        // ------------------------------------------------------------------ helpers

        public static Type FindType(string fullName) =>
            AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName, false)).FirstOrDefault(t => t != null);

        public static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
