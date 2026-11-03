using UnityEngine;

namespace Legacies.Traps
{
    /// <summary>
    /// Marks a narrow wall slit that a dart trap will fire from (Sprint 2 graybox marker).
    /// The actual firing logic arrives in a later sprint; for now this component only
    /// stores the spawn point / trap group and draws the line of fire in the Scene view.
    /// </summary>
    [DisallowMultipleComponent]
    public class DartSlot : MonoBehaviour
    {
        [Tooltip("Where darts spawn. Its forward (blue) axis is the flight direction.")]
        public Transform spawnPoint;

        [Tooltip("Slots with the same group fire together when their trap is triggered.")]
        public string trapGroup = "PedestalTrial";

        [Tooltip("Length of the gizmo line of fire, in metres.")]
        [Min(0.1f)] public float gizmoRange = 7.5f;

        void OnDrawGizmos()
        {
            var t = spawnPoint != null ? spawnPoint : transform;
            Gizmos.color = new Color(1f, 0.25f, 0.1f, 0.9f);
            Gizmos.DrawWireSphere(t.position, 0.03f);
            Gizmos.color = new Color(1f, 0.25f, 0.1f, 0.35f);
            Gizmos.DrawRay(t.position, t.forward * gizmoRange);
        }
    }
}
