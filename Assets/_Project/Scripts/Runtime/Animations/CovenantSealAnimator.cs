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
    ///  • trigger "Mistake" (PuzzleController.onMistake) – the whole seal flares blood-red and goes dark.
    ///  • bool   "Solved" – golden flare, then the seal keeps glowing gold while the door sinks.
    /// Counting the sockets every frame (4 of them) also catches a god taken back out of its socket, which
    /// PuzzleController.onProgress does not report. Put on the Slab next to its Animator.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Animations/Covenant Seal Animator")]
    public class CovenantSealAnimator : MonoBehaviour
    {
        public PuzzleController puzzle;
        [Tooltip("Seconds the Progress parameter needs to follow a change (Animator.SetFloat damping).")]
        [Min(0f)] public float progressDamp = 0.35f;

        public static readonly int ProgressId = Animator.StringToHash("Progress");
        public static readonly int MistakeId = Animator.StringToHash("Mistake");
        public static readonly int SolvedId = Animator.StringToHash("Solved");

        Animator m_Animator;

        public int TargetProgress { get; private set; }
        public int MistakesShown { get; private set; }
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
        }

        public void OnMistake()
        {
            MistakesShown++;
            if (m_Animator.runtimeAnimatorController != null) m_Animator.SetTrigger(MistakeId);
        }
    }
}
