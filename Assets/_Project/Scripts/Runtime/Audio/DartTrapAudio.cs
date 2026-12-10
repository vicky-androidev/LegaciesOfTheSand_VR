using Legacies.Traps;
using UnityEngine;

namespace Legacies.Audio
{
    /// <summary>
    /// Sprint 8 – the mechanism of the dart trap (next to <see cref="DartTrap"/>).
    ///  • wind-up (0.6 s before the first volley) → <see cref="windUp"/> from inside BOTH side walls: stone grinding /
    ///    a clack of the mechanism – the player's last cue, and it tells them where the danger comes from;
    ///  • every dart → <see cref="launch"/> at its slit (a short puff / click, optional). The whoosh itself is on the dart.
    /// </summary>
    [RequireComponent(typeof(DartTrap))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Audio/Dart Trap Audio")]
    public class DartTrapAudio : MonoBehaviour
    {
        public SoundSet windUp;
        public SoundSet launch;

        public int WindUpCount { get; private set; }

        DartTrap m_Trap;
        Vector3[] m_Walls;

        void Awake() => m_Trap = GetComponent<DartTrap>();

        void OnEnable()
        {
            m_Trap.WindUpStarted += OnWindUp;
            m_Trap.DartLaunched += OnLaunched;
        }

        void OnDisable()
        {
            m_Trap.WindUpStarted -= OnWindUp;
            m_Trap.DartLaunched -= OnLaunched;
        }

        void OnWindUp()
        {
            WindUpCount++;
            if (windUp == null || windUp.IsEmpty) return;
            if (m_Walls == null) m_Walls = WallPoints();
            foreach (var p in m_Walls) windUp.PlayAt(p, m_Walls.Length > 1 ? 0.8f : 1f);
        }

        void OnLaunched(DartSlot slot, DartProjectile dart)
        {
            if (launch == null || slot == null) return;
            var from = slot.spawnPoint != null ? slot.spawnPoint : slot.transform;
            launch.PlayAt(from.position);
        }

        /// <summary>The middle of the slits on each side wall (the trap has slits in the west and the east wall).</summary>
        Vector3[] WallPoints()
        {
            var slots = m_Trap.slots;
            if (slots == null || slots.Length == 0) return new[] { transform.position };
            float meanX = 0f;
            int n = 0;
            foreach (var s in slots) if (s != null) { meanX += s.transform.position.x; n++; }
            if (n == 0) return new[] { transform.position };
            meanX /= n;
            Vector3 a = Vector3.zero, b = Vector3.zero;
            int na = 0, nb = 0;
            foreach (var s in slots)
            {
                if (s == null) continue;
                if (s.transform.position.x < meanX) { a += s.transform.position; na++; }
                else { b += s.transform.position; nb++; }
            }
            if (na == 0 || nb == 0) return new[] { (a + b) / Mathf.Max(1, na + nb) };
            return new[] { a / na, b / nb };
        }
    }
}
