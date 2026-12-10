using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Sprint 8 – import rules for every sound dropped into Assets/_Project/Audio (applied once, on the first import –
    /// later changes made by hand in the Inspector are kept):
    ///  • effects (footsteps, papyrus, darts…): Force To Mono (3D sources play mono anyway – half the memory),
    ///    Vorbis q 70, 44.1 kHz, Decompress On Load (short sounds start instantly, no CPU to decode while playing);
    ///    files over 1 MB: Compressed In Memory;
    ///  • Ambience: stereo, Compressed In Memory; Music: stereo, Streaming (read from disk, ~0 RAM), Load In Background.
    /// </summary>
    public class LegaciesAudioImport : AssetPostprocessor
    {
        const string k_Root = "Assets/_Project/Audio/";

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(k_Root, StringComparison.Ordinal)) return;
            if (!assetImporter.importSettingsMissing) return; // first import only

            var importer = (AudioImporter)assetImporter;
            bool music = assetPath.Contains("/Music/");
            bool bed = assetPath.Contains("/Ambience/");
            long size = 0;
            try { size = new FileInfo(assetPath).Length; } catch { /* ignore */ }

            importer.forceToMono = !(music || bed);
            importer.loadInBackground = music;
            var s = importer.defaultSampleSettings;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = music || bed ? 0.5f : 0.7f;
            s.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
            s.sampleRateOverride = 44100;
            s.loadType = music ? AudioClipLoadType.Streaming
                       : bed || size > 1_000_000 ? AudioClipLoadType.CompressedInMemory
                       : AudioClipLoadType.DecompressOnLoad;
            importer.defaultSampleSettings = s;
        }
    }

    /// <summary>
    /// Sprint 8 – cuts a recording with several sounds in a row (a walk with many footsteps, "13 whooshes", a series of
    /// stone knocks…) into separate files, at the silences between them. Select one or more clips in the Project window →
    /// Legacies → Audio → Split Selected Clips by Silence (or right-click → Legacies → Split Clip by Silence).
    /// The pieces (name_01.wav, name_02.wav…) are written next to the original, each normalised to −3 dBFS with a short
    /// fade-in / fade-out (no clicks); the original moves to Audio/_Originals so it doesn't end up in a Sound Set.
    /// </summary>
    public static class AudioClipSplitter
    {
        const string k_Originals = "Assets/_Project/Audio/_Originals";
        const int k_MaxPieces = 64;

        [MenuItem("Legacies/Audio/Split Selected Clips by Silence", priority = 390)]
        [MenuItem("Assets/Legacies/Split Clip by Silence", priority = 2000)]
        static void SplitSelected()
        {
            var clips = Selection.GetFiltered<AudioClip>(SelectionMode.Assets);
            if (clips.Length == 0)
            {
                EditorUtility.DisplayDialog("Legacies – Split", "Select one or more audio clips in the Project window first.", "OK");
                return;
            }
            int total = 0;
            var report = new List<string>();
            foreach (var clip in clips)
            {
                int n = Split(clip, out string msg);
                total += n;
                report.Add($"{clip.name}: {msg}");
            }
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog("Legacies – Split", string.Join("\n", report) +
                $"\n\n{total} piece(s) written. Listen to them, delete the bad ones and run Legacies → Sprint 8 → Build Audio.", "OK");
        }

        [MenuItem("Legacies/Audio/Split Selected Clips by Silence", true)]
        [MenuItem("Assets/Legacies/Split Clip by Silence", true)]
        static bool SplitValidate() => Selection.GetFiltered<AudioClip>(SelectionMode.Assets).Length > 0;

        /// <param name="thresholdDb">Silence = quieter than the loudest part minus this (dB).</param>
        /// <param name="minGap">A pause at least this long (s) separates two sounds.</param>
        public static int Split(AudioClip clip, out string message, float thresholdDb = 26f, float minGap = 0.12f)
        {
            message = "";
            var path = AssetDatabase.GetAssetPath(clip);
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) { message = "not an imported audio file"; return 0; }

            // GetData needs the samples decompressed in memory
            var settings = importer.defaultSampleSettings;
            var previousLoad = settings.loadType;
            if (previousLoad != AudioClipLoadType.DecompressOnLoad)
            {
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
                clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            }

            try
            {
                clip.LoadAudioData();
                int ch = clip.channels, frames = clip.samples, rate = clip.frequency;
                var data = new float[frames * ch];
                if (!clip.GetData(data, 0)) { message = "could not read the samples"; return 0; }

                // loudness envelope in 10 ms windows
                int win = Mathf.Max(1, rate / 100);
                int windows = frames / win;
                if (windows < 3) { message = "too short"; return 0; }
                var rms = new float[windows];
                float peakRms = 0f;
                for (int w = 0; w < windows; w++)
                {
                    double sum = 0;
                    int start = w * win * ch, end = start + win * ch;
                    for (int i = start; i < end; i++) sum += data[i] * data[i];
                    rms[w] = (float)Math.Sqrt(sum / (win * ch));
                    peakRms = Mathf.Max(peakRms, rms[w]);
                }
                float threshold = Mathf.Max(peakRms * Mathf.Pow(10f, -thresholdDb / 20f), 0.002f);
                int gapWindows = Mathf.Max(2, Mathf.RoundToInt(minGap * 100f));

                var segments = new List<Vector2Int>();
                bool inside = false;
                int segStart = 0, quiet = 0;
                for (int w = 0; w < windows; w++)
                {
                    if (rms[w] > threshold)
                    {
                        if (!inside) { inside = true; segStart = w; }
                        quiet = 0;
                    }
                    else if (inside && ++quiet >= gapWindows)
                    {
                        segments.Add(new Vector2Int(segStart, w - quiet + 1));
                        inside = false;
                    }
                }
                if (inside) segments.Add(new Vector2Int(segStart, windows));
                segments.RemoveAll(s => s.y - s.x < 5); // < 50 ms = a click, not a sound
                if (segments.Count < 2)
                {
                    message = segments.Count == 0 ? "only silence found" : "one sound only – nothing to split";
                    return 0;
                }
                if (segments.Count > k_MaxPieces) segments.RemoveRange(k_MaxPieces, segments.Count - k_MaxPieces);

                var folder = Path.GetDirectoryName(path)?.Replace('\\', '/');
                int written = 0;
                for (int i = 0; i < segments.Count; i++)
                {
                    int a = Mathf.Max(0, (segments[i].x - 2) * win);                       // 20 ms before the attack
                    int b = Mathf.Min(frames, (segments[i].y + 8) * win);                   // 80 ms of tail
                    if (i + 1 < segments.Count) b = Mathf.Min(b, (segments[i + 1].x - 1) * win);
                    if (b - a < win * 4) continue;
                    var piece = Slice(data, ch, a, b, rate);
                    var file = $"{folder}/{clip.name}_{i + 1:00}.wav";
                    WriteWav(file, piece, ch, rate);
                    written++;
                }

                XRProjectConfigurator.EnsureFolder(k_Originals);
                var target = AssetDatabase.GenerateUniqueAssetPath($"{k_Originals}/{Path.GetFileName(path)}");
                if (previousLoad != AudioClipLoadType.DecompressOnLoad)
                {
                    settings.loadType = previousLoad;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                }
                AssetDatabase.MoveAsset(path, target);
                message = $"{written} piece(s); original moved to {k_Originals}";
                return written;
            }
            catch (Exception e)
            {
                message = "error: " + e.Message;
                return 0;
            }
        }

        static float[] Slice(float[] data, int ch, int startFrame, int endFrame, int rate)
        {
            int frames = endFrame - startFrame;
            var o = new float[frames * ch];
            Array.Copy(data, startFrame * ch, o, 0, o.Length);

            float peak = 0f;
            foreach (var v in o) peak = Mathf.Max(peak, Mathf.Abs(v));
            float gain = peak > 1e-5f ? 0.708f / peak : 1f; // −3 dBFS
            int fadeIn = Mathf.Min(frames / 4, rate * 4 / 1000), fadeOut = Mathf.Min(frames / 3, rate * 25 / 1000);
            for (int f = 0; f < frames; f++)
            {
                float g = gain;
                if (f < fadeIn) g *= (float)f / fadeIn;
                if (f >= frames - fadeOut) g *= (float)(frames - 1 - f) / fadeOut;
                for (int c = 0; c < ch; c++) o[f * ch + c] *= g;
            }
            return o;
        }

        static void WriteWav(string assetPath, float[] samples, int channels, int rate)
        {
            using var fs = new FileStream(assetPath, FileMode.Create, FileAccess.Write);
            using var w = new BinaryWriter(fs);
            int byteCount = samples.Length * 2;
            w.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
            w.Write(36 + byteCount);
            w.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
            w.Write(16);
            w.Write((short)1);                 // PCM
            w.Write((short)channels);
            w.Write(rate);
            w.Write(rate * channels * 2);      // byte rate
            w.Write((short)(channels * 2));    // block align
            w.Write((short)16);                // bits
            w.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
            w.Write(byteCount);
            foreach (var v in samples) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
        }
    }
}
