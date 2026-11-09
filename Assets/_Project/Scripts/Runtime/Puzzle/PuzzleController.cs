using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace Legacies.Puzzle
{
    /// <summary>
    /// "Altar of the Covenant": the player must place the four god amulets into the matching sockets.
    /// Correct set → <see cref="onSolved"/> (opens the monolith door).
    ///
    /// Mistakes (09.11, Sprint 6):
    ///  • The Pharaoh's seal on the altar → <see cref="onMistake"/> at once (the dart trap). It is the "false seal" of the
    ///    epigraph – no warning, no second chance.
    ///  • A god of the Covenant in a foreign socket → <see cref="onWarning"/>: the gods grow restless and the player has
    ///    <see cref="graceSeconds"/> to take the amulet back out. Taken back in time → <see cref="onWarningCleared"/>,
    ///    nothing happens. Still there when the time runs out → <see cref="onMistake"/>.
    /// After a mistake, and <see cref="resetDelay"/> later, every socket is emptied and the amulets return to their tables.
    /// Put on the PuzzleArea root; sockets are collected from children if the array is empty.
    /// </summary>
    [DisallowMultipleComponent]
    public class PuzzleController : MonoBehaviour
    {
        public AmuletSocket[] sockets;

        [Tooltip("Seconds between a mistake and the reset of all sockets (darts fly in the meantime).")]
        [Min(0f)] public float resetDelay = 2.5f;

        [Tooltip("Sockets stay inactive this long after a reset so ejected amulets are not re-captured.")]
        [Min(0f)] public float socketCooldown = 1.0f;

        [Tooltip("Seconds to take back a god laid in a foreign socket before the darts fly. The Pharaoh's seal gets none. 0 = no grace.")]
        [Range(0f, 10f)] public float graceSeconds = 4f;

        [Header("Events")]
        public UnityEvent onSolved = new UnityEvent();
        public UnityEvent onMistake = new UnityEvent();
        public UnityEvent onReset = new UnityEvent();
        [Tooltip("Number of correctly filled sockets after every placement (and after a correct god is taken out).")]
        public UnityEvent<int> onProgress = new UnityEvent<int>();
        [Tooltip("A god lies in a foreign socket – the grace period starts.")]
        public UnityEvent onWarning = new UnityEvent();
        [Tooltip("The wrong god was taken back in time.")]
        public UnityEvent onWarningCleared = new UnityEvent();

        public bool IsSolved { get; private set; }
        public bool IsResetting { get; private set; }
        public bool IsWarning { get; private set; }
        public int MistakeCount { get; private set; }
        public int WarningCount { get; private set; }

        /// <summary>0 when the warning starts … 1 when the darts fly (0 without a warning).</summary>
        public float Warning01 => IsWarning && graceSeconds > 0f ? Mathf.Clamp01((Time.time - m_WarningStart) / graceSeconds) : 0f;
        public float WarningRemaining => IsWarning ? Mathf.Max(0f, graceSeconds - (Time.time - m_WarningStart)) : 0f;

        float m_WarningStart;
        Coroutine m_WarningRoutine;

        void Awake()
        {
            if (sockets == null || sockets.Length == 0) sockets = GetComponentsInChildren<AmuletSocket>(true);
        }

        public void OnAmuletPlaced(AmuletSocket socket, Amulet amulet)
        {
            if (IsSolved || IsResetting || amulet == null) return;

            if (amulet.symbol == GodSymbol.PharaohSeal || (amulet.symbol != socket.expected && graceSeconds <= 0f))
            {
                Mistake();
                return;
            }
            if (amulet.symbol != socket.expected)
            {
                BeginWarning();
                return;
            }

            int correct = CorrectCount();
            onProgress?.Invoke(correct);
            if (correct == sockets.Length) Solve();
        }

        /// <summary>AmuletSocket → an amulet left the socket (taken by a hand).</summary>
        public void OnAmuletRemoved(AmuletSocket socket, Amulet amulet)
        {
            if (IsSolved || IsResetting || amulet == null) return;
            if (IsWarning && !AnyWrongGod()) EndWarning();
            if (amulet.symbol == socket.expected) onProgress?.Invoke(CorrectCount());
        }

        int CorrectCount()
        {
            int correct = 0;
            foreach (var s in sockets) if (s != null && s.IsSatisfied) correct++;
            return correct;
        }

        bool AnyWrongGod()
        {
            foreach (var s in sockets) if (s != null && s.Current != null && !s.IsSatisfied) return true;
            return false;
        }

        void BeginWarning()
        {
            if (IsWarning) return; // a second wrong god does not restart the countdown
            IsWarning = true;
            WarningCount++;
            m_WarningStart = Time.time;
            Debug.Log($"[Puzzle] A god lies in a foreign place – {graceSeconds:0.#} s to take it back.");
            onWarning?.Invoke();
            m_WarningRoutine = StartCoroutine(WarningTimer());
        }

        IEnumerator WarningTimer()
        {
            yield return new WaitForSeconds(graceSeconds);
            m_WarningRoutine = null;
            if (IsWarning && AnyWrongGod()) Mistake();
        }

        void EndWarning()
        {
            StopWarning();
            Debug.Log("[Puzzle] The false offering was taken back – the gods are appeased.");
            onWarningCleared?.Invoke();
        }

        void StopWarning()
        {
            IsWarning = false;
            if (m_WarningRoutine != null) StopCoroutine(m_WarningRoutine);
            m_WarningRoutine = null;
        }

        void Solve()
        {
            StopWarning();
            IsSolved = true;
            Debug.Log("[Puzzle] Altar of the Covenant solved – the monolith door is opening.");
            onSolved?.Invoke();
        }

        void Mistake()
        {
            StopWarning();
            MistakeCount++;
            Debug.Log("[Puzzle] Wrong amulet – the ancient mechanism awakens.");
            IsResetting = true; // before the event: listeners see the altar as already resetting
            onMistake?.Invoke();
            StartCoroutine(ResetAfterDelay());
        }

        IEnumerator ResetAfterDelay()
        {
            IsResetting = true;
            yield return new WaitForSeconds(resetDelay);
            ResetPuzzle();
        }

        /// <summary>Empties every socket and sends amulets back to their tables.</summary>
        public void ResetPuzzle()
        {
            StopWarning();
            IsResetting = true;
            foreach (var s in sockets) if (s != null) s.Eject(socketCooldown);
            IsResetting = false;
            onReset?.Invoke();
        }

        /// <summary>True when the amulet of <paramref name="god"/> lies in its own socket.</summary>
        public bool IsGodPlaced(GodSymbol god)
        {
            if (sockets == null) return false;
            foreach (var s in sockets)
                if (s != null && s.expected == god && s.IsSatisfied) return true;
            return false;
        }

        [ContextMenu("Debug/Force Solve")] void DebugSolve() { if (!IsSolved) Solve(); }
        [ContextMenu("Debug/Force Mistake")] void DebugMistake() { if (!IsResetting) Mistake(); }
        [ContextMenu("Debug/Force Warning")] void DebugWarning() { if (!IsResetting && !IsSolved) BeginWarning(); }
    }
}
