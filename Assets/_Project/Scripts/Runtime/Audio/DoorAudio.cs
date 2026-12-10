using Legacies.Doors;
using UnityEngine;

namespace Legacies.Audio
{
    /// <summary>
    /// Sprint 8 – the monolith door (next to <see cref="MonolithDoor"/>).
    ///  • MonolithDoor.onOpening → <see cref="start"/> (a heavy clack of the lock, optional) + <see cref="grind"/>:
    ///    the slab grinding down into the floor. The grind plays on <see cref="grindSource"/> on the slab, so it sinks
    ///    with the stone. A recording about as long as the door (7 s) is played once, its pitch nudged so it ends with
    ///    the door; a short one is looped with a fade-in / fade-out.
    ///  • MonolithDoor.onOpened → <see cref="end"/> (a deep thud as the slab settles, optional).
    /// Replaces MonolithDoor.grindAudio (the builder clears that field so the stone doesn't grind twice).
    /// </summary>
    [RequireComponent(typeof(MonolithDoor))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Audio/Door Audio")]
    public class DoorAudio : MonoBehaviour
    {
        public SoundSet start;
        public SoundSet grind;
        public SoundSet end;
        [Tooltip("Source on the moving slab.")]
        public AudioSource grindSource;
        [Min(0.01f)] public float fadeIn = 0.4f;
        [Min(0.01f)] public float fadeOut = 0.9f;

        public bool IsGrinding => grindSource != null && grindSource.isPlaying;

        MonolithDoor m_Door;
        bool m_Looping;
        float m_Volume;

        void Awake() => m_Door = GetComponent<MonolithDoor>();

        void OnEnable()
        {
            m_Door.onOpening.AddListener(OnOpening);
            m_Door.onOpened.AddListener(OnOpened);
        }

        void OnDisable()
        {
            m_Door.onOpening.RemoveListener(OnOpening);
            m_Door.onOpened.RemoveListener(OnOpened);
        }

        Vector3 SlabPosition => m_Door.slab != null ? m_Door.slab.position : transform.position;

        void OnOpening()
        {
            if (start != null) start.PlayAt(SlabPosition);
            if (grind == null || grindSource == null) return;
            var clip = grind.Next();
            if (clip == null) return;

            grind.ApplyTo(grindSource);
            grindSource.clip = clip;
            m_Volume = grind.NextVolume();
            m_Looping = clip.length < m_Door.openDuration * 0.8f;
            grindSource.loop = m_Looping;
            if (m_Looping)
            {
                grindSource.pitch = grind.NextPitch();
                grindSource.volume = 0f;
            }
            else
            {
                // stretch / squeeze the recording a little so it ends together with the door
                grindSource.pitch = Mathf.Clamp(clip.length / m_Door.openDuration, 0.8f, 1.25f);
                grindSource.volume = m_Volume;
            }
            grindSource.Play();
        }

        void Update()
        {
            if (!m_Looping || grindSource == null || !grindSource.isPlaying || !m_Door.IsOpening) return;
            float elapsed = m_Door.Progress * m_Door.openDuration;
            float remaining = m_Door.openDuration - elapsed;
            float envelope = Mathf.Clamp01(elapsed / fadeIn) * Mathf.Clamp01(remaining / fadeOut);
            grindSource.volume = m_Volume * envelope;
        }

        void OnOpened()
        {
            if (m_Looping && grindSource != null) grindSource.Stop();
            if (end != null) end.PlayAt(SlabPosition);
        }
    }
}
