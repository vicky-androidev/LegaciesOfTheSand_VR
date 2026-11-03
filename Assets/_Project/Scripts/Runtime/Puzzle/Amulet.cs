using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Legacies.Puzzle
{
    /// <summary>
    /// A grabbable ritual amulet. Put on the amulet object together with XRGrabInteractable + Rigidbody.
    /// Remembers where it was placed in the level so the puzzle can return it after a mistake.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    [DisallowMultipleComponent]
    public class Amulet : MonoBehaviour
    {
        [Tooltip("Which god this amulet represents.")]
        public GodSymbol symbol;

        Vector3 m_HomePosition;
        Quaternion m_HomeRotation;
        Rigidbody m_Body;
        XRGrabInteractable m_Grab;

        public XRGrabInteractable Grab => m_Grab;

        void Awake()
        {
            m_Body = GetComponent<Rigidbody>();
            m_Grab = GetComponent<XRGrabInteractable>();
            m_HomePosition = transform.position;
            m_HomeRotation = transform.rotation;
        }

        /// <summary>Puts the amulet back on its offering table (unless the player is holding it).</summary>
        public void ReturnHome()
        {
            if (m_Grab != null && m_Grab.isSelected) return;
            if (m_Body != null)
            {
                m_Body.linearVelocity = Vector3.zero;
                m_Body.angularVelocity = Vector3.zero;
                m_Body.position = m_HomePosition;
                m_Body.rotation = m_HomeRotation;
            }
            transform.SetPositionAndRotation(m_HomePosition, m_HomeRotation);
        }
    }
}
