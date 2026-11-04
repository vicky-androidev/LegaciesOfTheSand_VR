using UnityEngine;

namespace Legacies.Interface
{
    /// <summary>
    /// Sprint 5 – "lazy" world-space follow for the objective scroll. The panel floats in front of the player at a
    /// comfortable reading distance and only drifts back (smoothly) when the player looks more than
    /// <see cref="recenterAngle"/> away. It is never glued to the head: head-locked UI causes discomfort in VR.
    /// </summary>
    public class GazeFollower : MonoBehaviour
    {
        public Transform head;
        [Min(0.3f)] public float distance = 1.25f;
        [Tooltip("Below eye level: easier to read, does not cover the view.")]
        public float heightOffset = -0.22f;
        [Range(5f, 90f)] public float recenterAngle = 28f;
        [Min(0.1f)] public float followSpeed = 3f;
        [Tooltip("Farther than this from where it should be (e.g. after a teleport) → jump instead of gliding.")]
        [Min(0.5f)] public float snapDistance = 3f;

        bool m_Recentering;

        void OnEnable()
        {
            ResolveHead();
            SnapToGaze();
        }

        void ResolveHead()
        {
            if (head == null && Camera.main != null) head = Camera.main.transform;
        }

        public void SnapToGaze()
        {
            ResolveHead();
            if (head == null) return;
            transform.position = Desired();
            Face();
            m_Recentering = false;
        }

        void LateUpdate()
        {
            if (head == null) { ResolveHead(); return; }

            Vector3 desired = Desired();
            Vector3 toPanel = transform.position - head.position;
            Vector3 flatPanel = Vector3.ProjectOnPlane(toPanel, Vector3.up);
            float angle = Vector3.Angle(flatPanel, Forward());
            float dist = flatPanel.magnitude;

            if ((transform.position - desired).magnitude > snapDistance) { SnapToGaze(); return; }
            if (angle > recenterAngle || Mathf.Abs(dist - distance) > 0.4f) m_Recentering = true;

            if (m_Recentering)
            {
                transform.position = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-followSpeed * Time.deltaTime));
                if ((transform.position - desired).sqrMagnitude < 0.0009f) m_Recentering = false;
            }
            Face();
        }

        Vector3 Forward()
        {
            Vector3 f = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(head.up, Vector3.up); // looking straight up/down
            return f.normalized;
        }

        Vector3 Desired() => head.position + Forward() * distance + Vector3.up * heightOffset;

        void Face()
        {
            // A UI canvas is read from its -Z side → +Z must point away from the eyes.
            Vector3 dir = transform.position - head.position;
            if (dir.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }
    }
}
