using UnityEngine;

namespace Legacies.Interface
{
    /// <summary>
    /// Sprint 5 – the invisible "quiver" behind the player's right shoulder that holds the task scroll.
    /// There is no body tracking, so the body's facing is estimated from the head: it follows the head's yaw lazily
    /// (only when the head turns more than <see cref="bodyTurnThreshold"/> away), so glancing over the shoulder does
    /// not swing the holster away from the hand. Put on the ScrollHolster object (with an XRSocketInteractor) under
    /// the XR Origin.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class ShoulderHolster : MonoBehaviour
    {
        public Transform head;
        [Tooltip("Offset from the head in body space: +X right, -Y down, -Z behind.")]
        public Vector3 offset = new Vector3(0.17f, -0.20f, -0.14f);
        [Range(0f, 90f)] public float bodyTurnThreshold = 40f;
        [Min(0.1f)] public float bodyTurnSpeed = 2.5f;

        float m_BodyYaw;
        bool m_Initialised;

        public float BodyYaw => m_BodyYaw;

        void OnEnable()
        {
            if (head == null && Camera.main != null) head = Camera.main.transform;
            m_Initialised = false;
        }

        void LateUpdate()
        {
            if (head == null) return;
            float headYaw = head.eulerAngles.y;
            if (!m_Initialised) { m_BodyYaw = headYaw; m_Initialised = true; }

            float delta = Mathf.DeltaAngle(m_BodyYaw, headYaw);
            if (Mathf.Abs(delta) > bodyTurnThreshold)
                m_BodyYaw += (Mathf.Abs(delta) - bodyTurnThreshold) * Mathf.Sign(delta); // keep within the threshold
            m_BodyYaw = Mathf.LerpAngle(m_BodyYaw, headYaw, 1f - Mathf.Exp(-bodyTurnSpeed * 0.15f * Time.deltaTime));

            var body = Quaternion.Euler(0f, m_BodyYaw, 0f);
            transform.SetPositionAndRotation(head.position + body * offset, body);
        }

        /// <summary>Snap the body to the head (after a teleport or respawn).</summary>
        public void Recenter() => m_Initialised = false;
    }
}
