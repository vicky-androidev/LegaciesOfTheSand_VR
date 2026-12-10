using UnityEngine;

namespace Legacies.Audio
{
    /// <summary>
    /// Sprint 8 – the "air" of the sanctuary (on Interface/Audio, two 2D sources). Both optional:
    ///  • <see cref="bed"/>   – a quiet loop of the tomb (wind in the cracks, distant sand, room tone), always on;
    ///  • <see cref="music"/> – a quiet music loop, from the start menu to the title.
    /// Both fade in at the start (no sudden sound when the headset goes on). Each loop starts at a random point.
    /// The room echo comes from the AudioReverbZones (Audio/ReverbZones), not from here.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Audio/Ambience Audio")]
    public class AmbienceAudio : MonoBehaviour
    {
        public SoundSet bed;
        public SoundSet music;
        public AudioSource bedSource;
        public AudioSource musicSource;
        [Min(0.01f)] public float fadeIn = 4f;

        float m_BedTarget, m_MusicTarget;

        void Start()
        {
            m_BedTarget = Begin(bed, bedSource);
            m_MusicTarget = Begin(music, musicSource);
        }

        static float Begin(SoundSet set, AudioSource source)
        {
            if (set == null || source == null || set.IsEmpty) return 0f;
            set.ApplyTo(source);
            source.clip = set.Next();
            source.loop = true;
            source.pitch = set.pitch;
            source.volume = 0f;
            if (source.clip != null) source.time = Random.Range(0f, source.clip.length * 0.9f);
            source.Play();
            return set.volume;
        }

        void Update()
        {
            Fade(bedSource, m_BedTarget);
            Fade(musicSource, m_MusicTarget);
        }

        void Fade(AudioSource s, float target)
        {
            if (s == null || !s.isPlaying) return;
            s.volume = Mathf.MoveTowards(s.volume, target, Time.unscaledDeltaTime / fadeIn * Mathf.Max(target, 0.05f));
        }

        /// <summary>Fades the music out (e.g. hook to an event); the ambience bed stays.</summary>
        public void FadeOutMusic() => m_MusicTarget = 0f;
    }
}
