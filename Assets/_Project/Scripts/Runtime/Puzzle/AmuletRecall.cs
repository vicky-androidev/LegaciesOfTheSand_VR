using System.Collections;
using Legacies.FX;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Puzzle
{
    /// <summary>
    /// Sprint 6 – "the Djed restores order": every amulet that is not in a hand goes back to its offering table.
    /// Solves a real VR problem (an amulet dropped behind a column, thrown, knocked off the dais) and lets the player
    /// clear the altar without touching each socket. Gold sand swirls where an amulet vanishes and where it reappears.
    ///  • Amulets held by a hand are left alone (never pulled out of the player's grip).
    ///  • Amulets lying in sockets are released through <see cref="PuzzleController.ResetPuzzle"/> (HUD glyphs go out).
    ///  • Does nothing once the puzzle is solved or while the dart trap is resetting the altar.
    /// Hook <see cref="Recall"/> to RitualLever.onRaised (the Djed of Return). Put on the PuzzleArea root.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Puzzle/Amulet Recall")]
    public class AmuletRecall : MonoBehaviour
    {
        public PuzzleController puzzle;
        [Tooltip("Amulets to recall. All amulets under the puzzle if empty.")]
        public Amulet[] amulets;

        [Header("Feedback")]
        public ParticleFeedback vanishFxPrefab;
        public ParticleFeedback appearFxPrefab;
        [Tooltip("Pause between the vanishing swirl and the amulet reappearing on its table.")]
        [Min(0f)] public float delay = 0.4f;
        [Tooltip("An amulet closer than this to its table counts as already home (no effect).")]
        [Min(0f)] public float homeTolerance = 0.04f;

        public UnityEvent onRecalled = new UnityEvent();

        Vector3[] m_Home;
        bool m_Busy;

        public int RecallCount { get; private set; }
        /// <summary>Amulets moved by the last recall / by all recalls so far.</summary>
        public int LastMoved { get; private set; }
        public int TotalMoved { get; private set; }

        void Awake()
        {
            if (puzzle == null) puzzle = GetComponent<PuzzleController>();
            if (amulets == null || amulets.Length == 0)
                amulets = (puzzle != null ? puzzle.transform : transform).GetComponentsInChildren<Amulet>(true);
            m_Home = new Vector3[amulets.Length];
            for (int i = 0; i < amulets.Length; i++)
                if (amulets[i] != null) m_Home[i] = amulets[i].transform.position; // same moment Amulet stores its home pose
        }

        [ContextMenu("Debug/Recall")]
        public void Recall()
        {
            if (m_Busy || !isActiveAndEnabled) return;
            if (puzzle != null && (puzzle.IsSolved || puzzle.IsResetting)) return;
            StartCoroutine(RecallRoutine());
        }

        IEnumerator RecallRoutine()
        {
            m_Busy = true;
            RecallCount++;
            int moved = 0;
            var away = new bool[amulets.Length];
            for (int i = 0; i < amulets.Length; i++)
            {
                var a = amulets[i];
                if (a == null || InHand(a)) continue;
                if (Vector3.Distance(a.transform.position, m_Home[i]) <= homeTolerance) continue;
                away[i] = true;
                moved++;
                ParticleFeedback.Spawn(vanishFxPrefab, a.transform.position, Quaternion.identity);
            }

            if (moved > 0) yield return new WaitForSeconds(delay);

            bool socketsUsed = false;
            if (puzzle != null && puzzle.sockets != null)
                foreach (var s in puzzle.sockets)
                    if (s != null && s.Socket != null && s.Socket.hasSelection) socketsUsed = true;
            if (socketsUsed && !puzzle.IsSolved && !puzzle.IsResetting) puzzle.ResetPuzzle(); // ejects + sends home

            for (int i = 0; i < amulets.Length; i++)
            {
                if (!away[i] || amulets[i] == null || InHand(amulets[i])) continue;
                amulets[i].ReturnHome();
                ParticleFeedback.Spawn(appearFxPrefab, m_Home[i], Quaternion.identity);
            }

            LastMoved = moved;
            TotalMoved += moved;
            m_Busy = false;
            onRecalled?.Invoke();
        }

        /// <summary>Held by a hand (selected by something that is not an altar socket)?</summary>
        static bool InHand(Amulet a) =>
            a.Grab != null && a.Grab.isSelected && !(a.Grab.firstInteractorSelecting is XRSocketInteractor);
    }
}
