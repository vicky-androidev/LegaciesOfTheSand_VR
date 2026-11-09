using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Puzzle
{
    /// <summary>
    /// One slot of the Altar of the Covenant. Sits next to an XRSocketInteractor and reports every amulet
    /// placed into it to the <see cref="PuzzleController"/>.
    /// </summary>
    [RequireComponent(typeof(XRSocketInteractor))]
    [DisallowMultipleComponent]
    public class AmuletSocket : MonoBehaviour
    {
        [Tooltip("The amulet that belongs in this socket.")]
        public GodSymbol expected;

        [Tooltip("Puzzle that evaluates this socket. Found in parents if empty.")]
        public PuzzleController controller;

        [Tooltip("Invoked when the correct amulet is placed (glow, sound…).")]
        public UnityEvent onCorrectAmulet = new UnityEvent();

        XRSocketInteractor m_Socket;

        public XRSocketInteractor Socket => m_Socket;
        public Amulet Current { get; private set; }
        public bool IsSatisfied => Current != null && Current.symbol == expected;

        void Awake()
        {
            m_Socket = GetComponent<XRSocketInteractor>();
            if (controller == null) controller = GetComponentInParent<PuzzleController>();
        }

        void OnEnable()
        {
            m_Socket.selectEntered.AddListener(OnSelectEntered);
            m_Socket.selectExited.AddListener(OnSelectExited);
        }

        void OnDisable()
        {
            m_Socket.selectEntered.RemoveListener(OnSelectEntered);
            m_Socket.selectExited.RemoveListener(OnSelectExited);
        }

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            Current = args.interactableObject.transform.GetComponent<Amulet>();
            if (Current == null) return; // not an amulet – ignore
            if (IsSatisfied) onCorrectAmulet?.Invoke();
            if (controller != null) controller.OnAmuletPlaced(this, Current);
        }

        void OnSelectExited(SelectExitEventArgs args)
        {
            var amulet = Current;
            Current = null;
            // taking a god back out matters now: it can cancel the warning of a wrong god (Sprint 6 grace period)
            if (amulet != null && controller != null) controller.OnAmuletRemoved(this, amulet);
        }

        /// <summary>Releases the amulet, sends it home and keeps the socket inactive for a moment.</summary>
        public void Eject(float inactiveSeconds)
        {
            var amulet = Current;
            if (m_Socket.hasSelection && m_Socket.interactionManager != null)
                m_Socket.interactionManager.SelectExit(m_Socket, m_Socket.firstInteractableSelected);
            Current = null;
            if (amulet != null) amulet.ReturnHome();
            if (isActiveAndEnabled) StartCoroutine(DisableFor(inactiveSeconds));
        }

        IEnumerator DisableFor(float seconds)
        {
            m_Socket.socketActive = false;
            yield return new WaitForSeconds(seconds);
            m_Socket.socketActive = true;
        }
    }
}
