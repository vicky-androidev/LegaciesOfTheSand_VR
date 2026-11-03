using System;
using System.IO;
using UnityEngine;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// File-backed state of the automated Sprint 1 + 2 setup. Stored on disk so it survives
    /// domain reloads (package installs, sample imports, entering Play Mode) and editor restarts.
    /// </summary>
    public static class SetupState
    {
        public const string StateFile = "UserSettings/LegaciesSetup.state";
        public const string ProgressLog = "Logs/LegaciesSetupProgress.log";
        public const string ReportFile = "Logs/LegaciesSetupReport.md";
        public const string PlayLogFile = "Logs/LegaciesPlayModeLog.txt";
        public const string CompileLogFile = "Logs/LegaciesCompileErrors.txt";
        public const string ScenePath = "Assets/_Project/Scenes/SanctuaryScene.unity";
        public const string LogPrefix = "[Legacies Setup]";

        public const string StagePackages = "packages";
        public const string StageXRConfig = "xr_config";
        public const string StageScene = "scene";
        public const string StageVerify = "verify";
        public const string StageDone = "done";
        public const string FailedPrefix = "failed:";

        public static string Stage
        {
            get
            {
                try { return File.Exists(StateFile) ? File.ReadAllText(StateFile).Trim() : string.Empty; }
                catch { return string.Empty; }
            }
            set
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StateFile));
                File.WriteAllText(StateFile, value ?? string.Empty);
                Log($"Stage -> {value}");
            }
        }

        public static bool IsInProgress
        {
            get
            {
                var s = Stage;
                return !string.IsNullOrEmpty(s) && s != StageDone && !s.StartsWith(FailedPrefix);
            }
        }

        public static void Log(string message, bool warning = false)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ProgressLog));
                File.AppendAllText(ProgressLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {(warning ? "WARN " : "")}{message}{Environment.NewLine}");
            }
            catch { /* logging must never break the pipeline */ }

            if (warning) Debug.LogWarning($"{LogPrefix} {message}");
            else Debug.Log($"{LogPrefix} {message}");
        }

        public static void Reset()
        {
            if (File.Exists(StateFile)) File.Delete(StateFile);
        }
    }
}
