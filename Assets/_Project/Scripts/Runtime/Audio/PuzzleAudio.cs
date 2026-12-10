using Legacies.Puzzle;
using UnityEngine;

namespace Legacies.Audio
{
    /// <summary>
    /// Sprint 8 – the voice of the altar as a whole (next to <see cref="PuzzleController"/>). Everything is optional:
    ///  • the gods grow restless (grace period) → <see cref="warningLoop"/> fades in at the altar; its pitch rises with
    ///    PuzzleController.Warning01, so the player hears time running out; it fades out when the god is taken back
    ///    (→ <see cref="appeased"/>) or the darts fly;
    ///  • the altar is solved → <see cref="solved"/> (a low resonant stinger before the door starts to grind).
    /// </summary>
    [RequireComponent(typeof(PuzzleController))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Audio/Puzzle Audio")]
    public class PuzzleAudio : MonoBehaviour
    {
        public SoundSet warningLoop;
        public SoundSet appeased;
        public SoundSet solved;
        [Tooltip("Source of the warning loop, at the altar.")]
        public AudioSource loopSource;
        [Tooltip("Where one-shots play (the altar). This object if empty.")]
        public Transform altar;
        [Range(1f, 2f)] public float maxPitch = 1.35f;
        [Min(0.05f)] public float fade = 0.5f;

        PuzzleController m_Puzzle;
        float m_Volume;

        void Awake() => m_Puzzle = GetComponent<PuzzleController>();

        void OnEnable()
        {
            m_Puzzle.onWarningCleared.AddListener(OnAppeased);
            m_Puzzle.onSolved.AddListener(OnSolved);
        }

        void OnDisable()
        {
            m_Puzzle.onWarningCleared.RemoveListener(OnAppeased);
            m_Puzzle.onSolved.RemoveListener(OnSolved);
            if (loopSource != null) loopSource.Stop();
        }

        Vector3 At => (altar != null ? altar : transform).position;

        void Update()
        {
            if (loopSource == null || warningLoop == null || warningLoop.IsEmpty) return;
            float target = m_Puzzle.IsWarning ? warningLoop.volume : 0f;
            m_Volume = Mathf.MoveTowards(m_Volume, target, Time.deltaTime / fade * Mathf.Max(warningLoop.volume, 0.01f));
            if (m_Volume > 0.001f)
            {
                if (!loopSource.isPlaying)
                {
                    warningLoop.ApplyTo(loopSource);
                    loopSource.clip = warningLoop.Next();
                    loopSource.loop = true;
                    loopSource.Play();
                }
                loopSource.volume = m_Volume;
                loopSource.pitch = Mathf.Lerp(warningLoop.pitch, warningLoop.pitch * maxPitch, m_Puzzle.Warning01);
            }
            else if (loopSource.isPlaying) loopSource.Stop();
        }

        void OnAppeased()
        {
            if (appeased != null) appeased.PlayAt(At);
        }

        void OnSolved()
        {
            if (solved != null) solved.PlayAt(At);
        }
    }
}
