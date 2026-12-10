using UnityEngine;

namespace Legacies.Audio
{
    /// <summary>
    /// Sprint 8 – footsteps of the player. Put on the XR Origin root.
    ///
    /// Only artificial movement makes steps (left stick, WASD, teleport): when the player really walks in the room they
    /// already hear their own feet. The script compares where the head is with where the rig alone would have carried
    /// it, so physical walking, leaning and snap turns (the rig turns around the head) make no sound.
    /// Every <see cref="strideLength"/> metres a ray goes down under the head; the <see cref="FootstepSurface"/> it hits
    /// decides the sound (sand in the corridor, stone in the hall, a hollow echo in the tomb). Objects without a surface
    /// (rubble, the altar platform, the sunk door slab) keep the last surface. A teleport makes a single, softer step.
    /// The step is played at the floor, slightly left / right of the head, through the shared <see cref="SfxPool"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Audio/Footstep Audio")]
    public class FootstepAudio : MonoBehaviour
    {
        [Tooltip("The HMD camera (Main Camera).")]
        public Transform head;
        [Tooltip("Steps used when no FootstepSurface has been found yet.")]
        public SoundSet fallbackSteps;

        [Header("Rhythm")]
        [Tooltip("Metres between two steps (1.8 m/s → ~2.4 steps per second).")]
        [Min(0.2f)] public float strideLength = 0.75f;
        [Tooltip("Below this speed (m/s) the player counts as standing.")]
        [Min(0f)] public float minSpeed = 0.25f;
        [Tooltip("Speed (m/s) at which steps reach full volume; slower = quieter.")]
        [Min(0.1f)] public float fullVolumeSpeed = 1.8f;
        [Tooltip("A jump longer than this in one frame is a teleport (m).")]
        [Min(0.3f)] public float teleportThreshold = 0.9f;
        public bool stepOnTeleport = true;

        [Header("Ground")]
        public LayerMask groundMask = ~0;
        [Range(0f, 1.5f)] public float volume = 1f;

        public FootstepSurface CurrentSurface { get; private set; }
        public int StepCount { get; private set; }
        public float Speed => m_Speed;

        readonly RaycastHit[] m_Hits = new RaycastHit[8];
        Vector3 m_HeadLocalPrev, m_HeadWorldPrev;
        float m_Travel, m_Speed;
        bool m_LeftFoot, m_Ready;

        void Awake()
        {
            if (head == null && Camera.main != null) head = Camera.main.transform;
        }

        void OnEnable() => m_Ready = false;

        void LateUpdate()
        {
            if (head == null) return;

            // Where would the head be now if only the rig had moved (stick / teleport / turn)?
            var carried = transform.TransformPoint(m_HeadLocalPrev);
            var delta = carried - m_HeadWorldPrev;
            m_HeadLocalPrev = transform.InverseTransformPoint(head.position);
            m_HeadWorldPrev = head.position;
            if (!m_Ready) { m_Ready = true; m_Travel = strideLength * 0.7f; return; }

            delta.y = 0f;
            float dist = delta.magnitude;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);

            if (dist > teleportThreshold)
            {
                m_Speed = 0f;
                m_Travel = strideLength * 0.7f;
                if (stepOnTeleport) Step(0.6f);
                return;
            }

            m_Speed = Mathf.Lerp(m_Speed, dist / dt, 1f - Mathf.Exp(-12f * dt));
            if (m_Speed < minSpeed)
            {
                // standing: the first step comes soon after moving again
                m_Travel = Mathf.Max(m_Travel, strideLength * 0.7f);
                return;
            }

            m_Travel += dist;
            if (m_Travel >= strideLength)
            {
                m_Travel -= strideLength;
                Step(Mathf.Clamp(m_Speed / fullVolumeSpeed, 0.45f, 1f));
            }
        }

        /// <summary>Plays one step under the head now (also used by the self-check).</summary>
        public void Step(float intensity = 1f)
        {
            if (head == null) return;
            var origin = new Vector3(head.position.x, head.position.y, head.position.z);
            if (!FindGround(origin, out var hit)) return; // in the air / above nothing

            var surface = hit.collider.GetComponentInParent<FootstepSurface>();
            if (surface != null) CurrentSurface = surface;

            var set = CurrentSurface != null && CurrentSurface.steps != null && !CurrentSurface.steps.IsEmpty
                ? CurrentSurface.steps
                : fallbackSteps;
            if (set == null || set.IsEmpty) return;

            m_LeftFoot = !m_LeftFoot;
            var right = head.right;
            right.y = 0f;
            right = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right;
            var point = hit.point + right * (m_LeftFoot ? -0.1f : 0.1f) + Vector3.up * 0.02f;

            float pitch = (CurrentSurface != null ? CurrentSurface.pitchScale : 1f) * (m_LeftFoot ? 0.985f : 1.015f);
            float vol = volume * intensity * (CurrentSurface != null ? CurrentSurface.volumeScale : 1f);
            set.PlayAt(point, vol, pitch);
            StepCount++;
        }

        bool FindGround(Vector3 origin, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(origin, Vector3.down, m_Hits, 3.2f, groundMask, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                var h = m_Hits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue; // the player's own body / hands
                var body = h.collider.attachedRigidbody;
                if (body != null && !body.isKinematic) continue;                                // loose objects (a dropped scroll…)
                if (h.distance < bestDist) { bestDist = h.distance; best = h; found = true; }
            }
            return found;
        }
    }
}
