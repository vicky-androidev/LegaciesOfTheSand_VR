using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Stage 0 of the setup. Has NO dependency on XR packages, so it always compiles.
    /// Installs OpenXR + XR Interaction Toolkit through the Package Manager, then hands over to
    /// <c>Legacies.EditorSetup.LegaciesXRPipeline</c> (assembly Legacies.Setup.XR), which only
    /// compiles once those packages exist (asmdef define constraints).
    /// Runs automatically once on the first editor load if SanctuaryScene does not exist yet.
    /// </summary>
    [InitializeOnLoad]
    public static class LegaciesBootstrap
    {
        static readonly string[] k_Packages =
        {
            "com.unity.xr.openxr",              // pulls in com.unity.xr.management (XR Plug-in Management)
            "com.unity.xr.interaction.toolkit", // pulls in Input System + XR Core Utils
        };

        const string k_PipelineType = "Legacies.EditorSetup.LegaciesXRPipeline";
        static AddAndRemoveRequest s_Request;
        static double s_NextCheck;

        static LegaciesBootstrap()
        {
            CompilationPipeline.assemblyCompilationFinished -= OnAssemblyCompiled;
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompiled;

            if (Application.isBatchMode) return;
            EditorApplication.delayCall += AutoContinue;
        }

        // ------------------------------------------------------------------ menu

        [MenuItem("Legacies/Setup/Run Full Setup (Sprint 1 + 2)", priority = 0)]
        public static void RunFullSetupMenu()
        {
            if (File.Exists(SetupState.ScenePath) &&
                !EditorUtility.DisplayDialog("Legacies of the Sand – setup",
                    "SanctuaryScene already exists. Running the full setup again will REBUILD it from scratch " +
                    "(manual changes in that scene will be lost). Continue?", "Rebuild", "Cancel"))
                return;

            StartSetup();
        }

        [MenuItem("Legacies/Setup/Continue Interrupted Setup", priority = 1)]
        public static void ContinueMenu()
        {
            var stage = SetupState.Stage;
            if (stage.StartsWith(SetupState.FailedPrefix))
            {
                stage = stage.Substring(SetupState.FailedPrefix.Length);
                SetupState.Stage = stage;
            }

            if (string.IsNullOrEmpty(stage) || stage == SetupState.StagePackages) StartSetup();
            else if (!TryInvokePipeline()) SetupState.Log("XR packages are not compiled yet – wait for compilation and try again.", true);
        }

        [MenuItem("Legacies/Setup/Open Setup Report", priority = 20)]
        public static void OpenReport()
        {
            var full = Path.GetFullPath(SetupState.ReportFile);
            if (File.Exists(full)) EditorUtility.OpenWithDefaultApp(full);
            else EditorUtility.DisplayDialog("Legacies setup", "No report yet: " + full, "OK");
        }

        [MenuItem("Legacies/Setup/Reset Setup State", priority = 40)]
        public static void ResetState()
        {
            SetupState.Reset();
            Debug.Log($"{SetupState.LogPrefix} Setup state cleared.");
        }

        // ------------------------------------------------------------------ flow

        static void AutoContinue()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            var stage = SetupState.Stage;
            if (string.IsNullOrEmpty(stage))
            {
                if (!File.Exists(SetupState.ScenePath))
                {
                    SetupState.Log("First load of the project without SanctuaryScene – starting automatic setup.");
                    StartSetup();
                }
                return;
            }

            // A domain reload during package installation drops our request object: pick up from here.
            if (stage == SetupState.StagePackages && s_Request == null)
            {
                if (IsPipelineCompiled())
                {
                    SetupState.Stage = SetupState.StageXRConfig;
                    TryInvokePipeline();
                }
                else
                {
                    EditorApplication.update -= WaitForCompileThenRestart;
                    EditorApplication.update += WaitForCompileThenRestart;
                }
            }
            // Later stages are resumed by LegaciesXRPipeline's own [InitializeOnLoad].
        }

        static void WaitForCompileThenRestart()
        {
            if (EditorApplication.timeSinceStartup < s_NextCheck) return;
            s_NextCheck = EditorApplication.timeSinceStartup + 1.0;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= WaitForCompileThenRestart;

            if (IsPipelineCompiled())
            {
                SetupState.Stage = SetupState.StageXRConfig;
                TryInvokePipeline();
            }
            else StartSetup();
        }

        public static void StartSetup()
        {
            if (s_Request != null && !s_Request.IsCompleted) return;

            if (File.Exists(SetupState.CompileLogFile)) File.Delete(SetupState.CompileLogFile);
            SetupState.Stage = SetupState.StagePackages;
            SetupState.Log($"Unity {Application.unityVersion}. Installing packages: {string.Join(", ", k_Packages)}");
            s_Request = Client.AddAndRemove(k_Packages, null);
            EditorApplication.update -= PollRequest;
            EditorApplication.update += PollRequest;
        }

        static void PollRequest()
        {
            if (s_Request == null) { EditorApplication.update -= PollRequest; return; }
            if (!s_Request.IsCompleted) return;
            EditorApplication.update -= PollRequest;

            if (s_Request.Status == StatusCode.Success)
            {
                foreach (var p in s_Request.Result.Where(p => p.name.StartsWith("com.unity.xr") || p.name == "com.unity.inputsystem"))
                    SetupState.Log($"Package OK: {p.name} {p.version}");

                s_Request = null;
                SetupState.Stage = SetupState.StageXRConfig;
                EditorApplication.delayCall += () =>
                {
                    if (!TryInvokePipeline())
                        SetupState.Log("Packages installed – waiting for script compilation / domain reload…");
                };
            }
            else
            {
                SetupState.Log("Package installation FAILED: " + s_Request.Error?.message, true);
                SetupState.Stage = SetupState.FailedPrefix + SetupState.StagePackages;
                s_Request = null;
            }
        }

        static Type FindPipelineType() =>
            AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType(k_PipelineType, false))
                .FirstOrDefault(t => t != null);

        static bool IsPipelineCompiled() => FindPipelineType() != null;

        static bool TryInvokePipeline()
        {
            var t = FindPipelineType();
            var m = t?.GetMethod("Resume", BindingFlags.Public | BindingFlags.Static);
            if (m == null) return false;
            m.Invoke(null, null);
            return true;
        }

        static void OnAssemblyCompiled(string assemblyPath, CompilerMessage[] messages)
        {
            if (!SetupState.IsInProgress) return;
            var errors = messages.Where(m => m.type == CompilerMessageType.Error).ToArray();
            if (errors.Length == 0) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SetupState.CompileLogFile));
                File.AppendAllLines(SetupState.CompileLogFile,
                    errors.Select(e => $"{Path.GetFileName(assemblyPath)} | {e.file}({e.line}): {e.message}"));
            }
            catch { /* ignore */ }
        }
    }
}
