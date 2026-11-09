using Legacies.Puzzle;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Interactions
{
    /// <summary>
    /// Sprint 6 – XRI interaction filter: an altar socket only reacts to ritual amulets.
    /// Lore and hint scrolls, the Djed and anything else on the Default interaction layer can no longer be "swallowed"
    /// by a socket or light up its ghost preview / beckoning sand. This is the XRI way to restrict a socket by
    /// component, without a separate interaction layer per object type.
    /// Registers itself in the socket's hover and select filter lists at run time (Awake), so nothing has to be added
    /// to "Starting Hover Filters / Starting Select Filters" by hand. Put on the Socket object (next to XRSocketInteractor).
    /// </summary>
    [RequireComponent(typeof(XRSocketInteractor))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Interactions/Amulet Only Filter")]
    public class AmuletOnlyFilter : MonoBehaviour, IXRHoverFilter, IXRSelectFilter
    {
        [Tooltip("Off = the socket accepts anything again (debug).")]
        public bool filterActive = true;

        XRSocketInteractor m_Socket;

        public bool canProcess => filterActive && isActiveAndEnabled;

        void Awake()
        {
            m_Socket = GetComponent<XRSocketInteractor>();
            m_Socket.hoverFilters.Add(this);
            m_Socket.selectFilters.Add(this);
        }

        void OnDestroy()
        {
            if (m_Socket == null) return;
            m_Socket.hoverFilters.Remove(this);
            m_Socket.selectFilters.Remove(this);
        }

        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable) => IsAmulet(interactable.transform);

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) => IsAmulet(interactable.transform);

        static bool IsAmulet(Transform t) => t != null && t.GetComponent<Amulet>() != null;
    }
}
