using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace Legacies.Puzzle
{
    /// <summary>
    /// "Altar of the Covenant": the player must place the four god amulets into the matching sockets.
    /// Correct set → <see cref="onSolved"/> (opens the monolith door).
    /// Any wrong amulet → <see cref="onMistake"/> (dart trap) and, after <see cref="resetDelay"/>, every socket
    /// is emptied and the amulets return to their tables – the player has to try again.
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

        [Header("Events")]
        public UnityEvent onSolved = new UnityEvent();
        public UnityEvent onMistake = new UnityEvent();
        public UnityEvent onReset = new UnityEvent();
        [Tooltip("Number of correctly filled sockets after every placement.")]
        public UnityEvent<int> onProgress = new UnityEvent<int>();

        public bool IsSolved { get; private set; }
        public bool IsResetting { get; private set; }
        public int MistakeCount { get; private set; }

        void Awake()
        {
            if (sockets == null || sockets.Length == 0) sockets = GetComponentsInChildren<AmuletSocket>(true);
        }

        public void OnAmuletPlaced(AmuletSocket socket, Amulet amulet)
        {
            if (IsSolved || IsResetting || amulet == null) return;

            if (amulet.symbol != socket.expected)
            {
                Mistake();
                return;
            }

            int correct = 0;
            foreach (var s in sockets) if (s != null && s.IsSatisfied) correct++;
            onProgress?.Invoke(correct);
            if (correct == sockets.Length) Solve();
        }

        void Solve()
        {
            IsSolved = true;
            Debug.Log("[Puzzle] Altar of the Covenant solved – the monolith door is opening.");
            onSolved?.Invoke();
        }

        void Mistake()
        {
            MistakeCount++;
            Debug.Log("[Puzzle] Wrong amulet – the ancient mechanism awakens.");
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
    }
}
