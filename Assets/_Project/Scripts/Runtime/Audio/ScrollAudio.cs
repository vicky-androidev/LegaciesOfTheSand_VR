using Legacies.Interface;
using Legacies.Lore;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Audio
{
    /// <summary>
    /// Sprint 8 – papyrus sounds of a scroll. Works with both kinds of scroll: <see cref="LoreScroll"/> (lying in the
    /// world) and <see cref="TaskScroll"/> (behind the right shoulder). Put next to the scroll component, with an
    /// AudioSource on the same object (the sound moves with the scroll in the hand).
    ///  • taken by a hand           → <see cref="pickup"/> (dry papyrus handled);
    ///  • the sheet opens            → <see cref="unroll"/> (long rustle) – also when the second hand pulls it open
    ///                                  or Y / F shows the task scroll;
    ///  • the sheet closes           → <see cref="rollUp"/> (shorter, brighter; falls back to the unroll sounds);
    ///  • a released lore scroll lands on the floor / a table → <see cref="drop"/> (falls back to pickup, lower);
    ///  • a hand reaches behind the shoulder to the task scroll → a soft rustle (<see cref="rustleWhenHandFindsHolster"/>).
    /// Opening / closing is read from the scroll's Openness with hysteresis (<see cref="swing"/>), so stretching the
    /// sheet a little between two hands doesn't rattle out sounds.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Audio/Scroll Audio")]
    public class ScrollAudio : MonoBehaviour
    {
        public SoundSet pickup;
        public SoundSet unroll;
        public SoundSet rollUp;
        public SoundSet drop;
        [Tooltip("Source on the scroll. Without one the sounds play from the pool at the scroll's position.")]
        public AudioSource source;

        [Tooltip("Task scroll only: rustle when a hand finds it behind the shoulder.")]
        public bool rustleWhenHandFindsHolster;
        [Tooltip("How far (0…1) the sheet must open / close before it counts as unrolling / rolling up.")]
        [Range(0.05f, 0.6f)] public float swing = 0.22f;
        [Tooltip("A free-falling scroll must hit something at least this fast (m/s) to make a sound.")]
        [Min(0.1f)] public float dropMinSpeed = 0.8f;

        public int PlayCount { get; private set; }

        LoreScroll m_Lore;
        TaskScroll m_Task;
        XRGrabInteractable m_Grab;
        float m_Min, m_Max, m_NextHover, m_NextDrop;
        int m_State; // +1 = last sound was unroll, -1 = roll up, 0 = none yet
        bool m_WasHeld;

        float Openness => m_Lore != null ? m_Lore.Openness : m_Task != null ? m_Task.Openness : 0f;
        bool IsHeld => m_Lore != null ? m_Lore.IsHeld : m_Task != null && m_Task.IsHeld;

        void Awake()
        {
            m_Lore = GetComponent<LoreScroll>();
            m_Task = GetComponent<TaskScroll>();
            m_Grab = GetComponent<XRGrabInteractable>();
            if (source == null) source = GetComponent<AudioSource>();
            m_Min = m_Max = Openness;
        }

        void OnEnable()
        {
            if (m_Grab != null) m_Grab.hoverEntered.AddListener(OnHoverEntered);
        }

        void OnDisable()
        {
            if (m_Grab != null) m_Grab.hoverEntered.RemoveListener(OnHoverEntered);
        }

        void Update()
        {
            bool held = IsHeld;
            if (held && !m_WasHeld) Play(pickup, 0.85f, 1f);
            m_WasHeld = held;

            float o = Openness;
            m_Min = Mathf.Min(m_Min, o);
            m_Max = Mathf.Max(m_Max, o);
            if (m_State != 1 && o - m_Min >= swing)
            {
                m_State = 1;
                m_Max = o;
                Play(unroll, 1f, 1f);
            }
            else if (m_State != -1 && m_Max - o >= swing)
            {
                m_State = -1;
                m_Min = o;
                if (rollUp != null && !rollUp.IsEmpty) Play(rollUp, 1f, 1f);
                else Play(unroll, 0.8f, 1.15f); // no roll-up sounds yet: the unroll ones, shorter and brighter
            }
        }

        void OnHoverEntered(HoverEnterEventArgs args)
        {
            if (!rustleWhenHandFindsHolster || m_Task == null || !m_Task.InHolster) return;
            if (!(args.interactorObject is XRBaseInputInteractor)) return;
            if (Time.time < m_NextHover) return;
            m_NextHover = Time.time + 1.2f;
            Play(pickup, 0.5f, 1.08f);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (IsHeld || Time.time < m_NextDrop) return;
            float speed = collision.relativeVelocity.magnitude;
            if (speed < dropMinSpeed) return;
            m_NextDrop = Time.time + 0.3f;
            float loud = Mathf.Clamp(speed / 3f, 0.35f, 1f);
            if (drop != null && !drop.IsEmpty) Play(drop, loud, 1f);
            else Play(pickup, loud * 0.8f, 0.85f);
        }

        void Play(SoundSet set, float volumeScale, float pitchScale)
        {
            if (set == null || set.IsEmpty) return;
            PlayCount++;
            if (source != null && source.isActiveAndEnabled) set.PlayOn(source, volumeScale, pitchScale);
            else set.PlayAt(transform.position, volumeScale, pitchScale);
        }
    }
}
