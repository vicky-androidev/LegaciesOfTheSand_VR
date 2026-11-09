using Legacies.Puzzle;
using UnityEngine;

namespace Legacies.Animations
{
    /// <summary>
    /// Sprint 6 – drives the Animator Controller of the bronze Seal of the Covenant on the monolith door
    /// (AC_CovenantSeal, Animator on Doors/MonolithDoor/Slab) from the state of the altar:
    ///  • float  "Progress" (0…4) = gods lying in their own sockets. Damped, so a ray of the seal fades in over
    ///    ~0.4 s instead of switching on. A 1D Blend Tree (Seal_0 … Seal_4) turns it into light: each god lights one ray
    ///    and its plate in the blue of the Knowledge.
    ///  • bool   "Warning" + float "Urgency" – a god lies in a foreign socket: the whole seal throbs red, faster and
    ///    faster while the grace period runs out (Urgency = state speed 1 → 2.2, i.e. at most ~2.7 pulses a second –
    ///    below the 3 Hz flash limit for comfort).
    ///  • trigger "Mistake" (PuzzleController.onMistake) – one blood-red flare, then the seal goes dark.
    ///  • bool   "Solved" – golden flare, then the seal keeps glowing gold while the door sinks.
    /// Counting the sockets every frame (4 of them) also catches a god taken back out of its socket.
    /// Put on the Slab next to its Animator.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Animations/Covenant Seal Animator")]
    public class CovenantSealAnimator : MonoBehaviour
    {
        public PuzzleController puzzle;
        [Tooltip("Seconds the Progress parameter needs to follow a change (Animator.SetFloat damping).")]
        [Min(0f)] public float progressDamp = 0.35f;
        [Tooltip("Speed of the red throb at the end of the grace period (1 = 1.25 pulses a second).")]
        [Range(1f, 2.4f)] public float maxUrgency = 2.2f;

        public static readonly int ProgressId = Animator.StringToHash("Progress");
        public static readonly int MistakeId = Animator.StringToHash("Mistake");
        public static readonly int SolvedId = Animator.StringToHash("Solved");
        public static readonly int WarningId = Animator.StringToHash("Warning");
        public static readonly int UrgencyId = Animator.StringToHash("Urgency");

        Animator m_Animator;
        bool m_WasWarning;

        public int TargetProgress { get; private set; }
        public int MistakesShown { get; private set; }
        public int WarningsShown { get; private set; }
        public Animator Animator => m_Animator;

        void Awake()
        {
            m_Animator = GetComponent<Animator>();
            if (puzzle == null) puzzle = FindFirstObjectByType<PuzzleController>();
        }

        void OnEnable()
        {
            if (puzzle != null) puzzle.onMistake.AddListener(OnMistake);
        }

        void OnDisable()
        {
            if (puzzle != null) puzzle.onMistake.RemoveListener(OnMistake);
        }

        void Update()
        {
            if (puzzle == null || m_Animator.runtimeAnimatorController == null) return;
            int n = 0;
            if (puzzle.sockets != null)
                foreach (var s in puzzle.sockets)
                    if (s != null && s.IsSatisfied) n++;
            TargetProgress = n;
            m_Animator.SetFloat(ProgressId, n, progressDamp, Time.deltaTime);
            m_Animator.SetBool(SolvedId, puzzle.IsSolved);

            bool warning = puzzle.IsWarning;
            if (warning && !m_WasWarning) WarningsShown++;
            m_WasWarning = warning;
            m_Animator.SetBool(WarningId, warning);
            m_Animator.SetFloat(UrgencyId, Mathf.Lerp(1f, maxUrgency, puzzle.Warning01));
        }

        public void OnMistake()
        {
            MistakesShown++;
            if (m_Animator.runtimeAnimatorController != null) m_Animator.SetTrigger(MistakeId);
        }
    }
}
