using UnityEngine;
using UnityEngine.Audio;

namespace Legacies.Audio
{
    /// <summary>
    /// Sprint 8 – one sound "event" with its variations (e.g. footsteps on sand, papyrus unrolling, a dart's whoosh).
    /// Every play picks a random clip (never the same one twice in a row) with a little random volume and pitch, so a
    /// repeated sound never sounds like a machine. The 3D settings below are copied onto the AudioSource that plays it.
    ///
    /// Assets live in Assets/_Project/Audio/Sets (SS_*.asset). Legacies → Sprint 8 → Build Audio fills <see cref="clips"/>
    /// from the matching folder (e.g. Audio/Footsteps/Sand) – drop new files into the folder and run it again.
    /// Volume, pitch and distances can be tuned here by hand; the builder only sets them when it creates the asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Legacies/Audio/Sound Set", fileName = "SS_NewSound")]
    public class SoundSet : ScriptableObject
    {
        [Tooltip("Variations – one is picked at random each time (never the same twice in a row).")]
        public AudioClip[] clips = new AudioClip[0];

        [Header("Level")]
        [Range(0f, 1f)] public float volume = 0.8f;
        [Tooltip("± random part of the volume (0.1 = ±10 %).")]
        [Range(0f, 0.5f)] public float volumeJitter = 0.1f;
        [Range(0.25f, 3f)] public float pitch = 1f;
        [Tooltip("± random part of the pitch (0.05 = ±5 %, about a semitone).")]
        [Range(0f, 0.5f)] public float pitchJitter = 0.05f;

        [Header("Space (spatial audio)")]
        [Tooltip("0 = 2D (in the head: music, ambience), 1 = 3D (comes from a point in the world).")]
        [Range(0f, 1f)] public float spatialBlend = 1f;
        [Tooltip("Up to this distance the sound plays at full volume (m).")]
        [Min(0.01f)] public float minDistance = 1f;
        [Tooltip("Beyond this distance it is silent (Linear) or stops getting quieter (Logarithmic) (m).")]
        [Min(0.1f)] public float maxDistance = 20f;
        public AudioRolloffMode rolloff = AudioRolloffMode.Logarithmic;
        [Tooltip("Doppler effect – pitch rises as the source approaches. 0 for everything that doesn't fly.")]
        [Range(0f, 5f)] public float dopplerLevel = 0f;
        [Tooltip("Width of the source in degrees (0 = a point).")]
        [Range(0f, 360f)] public float spread = 0f;
        [Tooltip("How much of the room echo (AudioReverbZone) the sound gets.")]
        [Range(0f, 1.1f)] public float reverbZoneMix = 1f;
        [Tooltip("0 = most important … 256 = least. When too many sounds play at once, the least important are cut.")]
        [Range(0, 256)] public int priority = 128;
        [Tooltip("Optional Audio Mixer group (SFX / Music …).")]
        public AudioMixerGroup output;

        [System.NonSerialized] int m_Last = -1;

        /// <summary>True when there is nothing to play (no clips assigned yet).</summary>
        public bool IsEmpty
        {
            get
            {
                if (clips == null) return true;
                foreach (var c in clips) if (c != null) return false;
                return true;
            }
        }

        public int Count
        {
            get
            {
                int n = 0;
                if (clips != null) foreach (var c in clips) if (c != null) n++;
                return n;
            }
        }

        /// <summary>A random clip, never the one played last time (if there are two or more).</summary>
        public AudioClip Next()
        {
            if (clips == null || clips.Length == 0) return null;
            if (clips.Length == 1) return clips[0];
            for (int tries = 0; tries < 8; tries++)
            {
                int i = Random.Range(0, clips.Length);
                if (i == m_Last && tries < 7) continue;
                if (clips[i] == null) continue;
                m_Last = i;
                return clips[i];
            }
            foreach (var c in clips) if (c != null) return c;
            return null;
        }

        public float NextVolume(float scale = 1f) =>
            Mathf.Clamp01(volume * scale * (1f + Random.Range(-volumeJitter, volumeJitter)));

        public float NextPitch(float scale = 1f) =>
            Mathf.Clamp(pitch * scale * (1f + Random.Range(-pitchJitter, pitchJitter)), 0.1f, 3f);

        /// <summary>Copies the spatial settings of this set onto a source.</summary>
        public void ApplyTo(AudioSource source)
        {
            if (source == null) return;
            source.spatialBlend = spatialBlend;
            source.minDistance = minDistance;
            source.maxDistance = Mathf.Max(maxDistance, minDistance + 0.1f);
            source.rolloffMode = rolloff;
            source.dopplerLevel = dopplerLevel;
            source.spread = spread;
            source.reverbZoneMix = reverbZoneMix;
            source.priority = priority;
            if (output != null) source.outputAudioMixerGroup = output;
            // HRTF (sound above / below / behind) only when a spatializer plugin is selected in Project Settings → Audio
            source.spatialize = spatialBlend > 0.5f && SfxPool.SpatializerAvailable;
        }

        /// <summary>Fire-and-forget at a point in the world (pooled source, no allocations).</summary>
        public AudioSource PlayAt(Vector3 position, float volumeScale = 1f, float pitchScale = 1f) =>
            SfxPool.Play(this, position, volumeScale, pitchScale);

        /// <summary>
        /// Plays one variation on a source you own (it moves with its object – e.g. the whoosh on a flying dart).
        /// Uses PlayOneShot, so overlapping plays don't cut each other.
        /// </summary>
        public AudioClip PlayOn(AudioSource source, float volumeScale = 1f, float pitchScale = 1f)
        {
            if (source == null || !source.isActiveAndEnabled) return null;
            var clip = Next();
            if (clip == null) return null;
            ApplyTo(source);
            source.pitch = NextPitch(pitchScale);
            source.PlayOneShot(clip, NextVolume(volumeScale));
            return clip;
        }
    }
}
