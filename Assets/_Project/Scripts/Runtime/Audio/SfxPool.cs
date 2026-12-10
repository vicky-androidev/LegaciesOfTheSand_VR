using UnityEngine;

namespace Legacies.Audio
{
    /// <summary>
    /// Sprint 8 – a fixed pool of 3D AudioSources for short one-shot sounds at a point in the world (footsteps, amulet
    /// on the altar, dart hitting the wall…). AudioSource.PlayClipAtPoint would create and destroy a GameObject for every
    /// sound (garbage → GC spikes → dropped frames in the headset); the pool reuses the same 24 sources.
    /// When all are busy, the one that started the longest time ago is reused.
    /// Created on first use – nothing to put in the scene.
    /// </summary>
    public static class SfxPool
    {
        const int k_Size = 24;

        static Transform s_Root;
        static AudioSource[] s_Sources;
        static float[] s_Started;
        static int s_SpatializerState; // 0 = unknown, 1 = yes, 2 = no

        /// <summary>How many sounds were started through the pool (used by the Sprint 8 checks).</summary>
        public static int PlayCount { get; private set; }

        /// <summary>True when a spatializer plugin (HRTF) is selected in Project Settings → Audio.</summary>
        public static bool SpatializerAvailable
        {
            get
            {
                if (s_SpatializerState == 0)
                    s_SpatializerState = string.IsNullOrEmpty(AudioSettings.GetSpatializerPluginName()) ? 2 : 1;
                return s_SpatializerState == 1;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Root = null;
            s_Sources = null;
            s_Started = null;
            s_SpatializerState = 0;
            PlayCount = 0;
        }

        static void Ensure()
        {
            if (s_Root != null && s_Sources != null) return;
            var root = new GameObject("[SfxPool]");
            s_Root = root.transform;
            s_Sources = new AudioSource[k_Size];
            s_Started = new float[k_Size];
            for (int i = 0; i < k_Size; i++)
            {
                var go = new GameObject("Sfx_" + i.ToString("00"));
                go.transform.SetParent(s_Root, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.loop = false;
                s_Sources[i] = s;
            }
        }

        public static AudioSource Play(SoundSet set, Vector3 position, float volumeScale = 1f, float pitchScale = 1f)
        {
            if (set == null) return null;
            var clip = set.Next();
            if (clip == null) return null;
            Ensure();

            int index = -1, oldest = 0;
            for (int i = 0; i < k_Size; i++)
            {
                if (!s_Sources[i].isPlaying) { index = i; break; }
                if (s_Started[i] < s_Started[oldest]) oldest = i;
            }
            if (index < 0) index = oldest;

            var s = s_Sources[index];
            s.Stop();
            s.transform.position = position;
            set.ApplyTo(s);
            s.clip = clip;
            s.volume = set.NextVolume(volumeScale);
            s.pitch = set.NextPitch(pitchScale);
            s.Play();
            s_Started[index] = Time.unscaledTime;
            PlayCount++;
            return s;
        }
    }
}
