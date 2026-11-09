using System.Collections.Generic;
using Legacies.Puzzle;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.FX
{
    /// <summary>
    /// Sprint 6 – what the player sees and feels at one socket of the Altar of the Covenant:
    ///  • a held amulet comes close (socket hover)  → <see cref="beckonFx"/>: a vortex of sand whirls up from the
    ///    socket plate ("the altar is listening") + the translucent ghost of the amulet shows where it will lie
    ///    (XRSocketInteractor › Show Interactable Hover Meshes, set by the Sprint 6 builder). The same for every
    ///    amulet, the Pharaoh's seal included – the altar gives nothing away before the amulet is laid down;
    ///  • the right god is laid down              → <see cref="acceptFx"/>: blue sparks of the Knowledge and a ring of
    ///    golden dust + a firm pulse in the hand that released it;
    ///  • a god in a foreign socket               → <see cref="rejectFx"/>: blood-red sand bursts out + a long pulse –
    ///    the warning: PuzzleController gives the player a few seconds to take it back;
    ///  • the Pharaoh's seal                       → <see cref="settleFx"/>: only ordinary sand, as if the altar accepted
    ///    it – the trap of the epigraph fires a heartbeat later (PuzzleController.onMistake).
    /// Reads the socket's own XRI events (hoverEntered / hoverExited / selectEntered) – nothing to wire by hand.
    /// Put next to <see cref="AmuletSocket"/> on every Socket object.
    /// </summary>
    [RequireComponent(typeof(AmuletSocket))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/FX/Socket Feedback")]
    public class SocketFeedback : MonoBehaviour
    {
        [Header("Effects (children of the socket)")]
        public ParticleFeedback beckonFx;
        public ParticleFeedback acceptFx;
        public ParticleFeedback rejectFx;
        [Tooltip("Ordinary sand – the Pharaoh's seal settles like any stone (no tell-tale red).")]
        public ParticleFeedback settleFx;

        [Header("Haptics (hand that laid the amulet)")]
        [Range(0f, 1f)] public float acceptAmplitude = 0.45f;
        [Min(0f)] public float acceptDuration = 0.12f;
        [Range(0f, 1f)] public float rejectAmplitude = 0.85f;
        [Min(0f)] public float rejectDuration = 0.3f;
        [Range(0f, 1f)] public float settleAmplitude = 0.3f;
        [Min(0f)] public float settleDuration = 0.08f;

        [Header("Events")]
        public UnityEvent onAccepted = new UnityEvent();
        public UnityEvent onRejected = new UnityEvent();

        AmuletSocket m_AmuletSocket;
        XRSocketInteractor m_Socket;
        XRBaseInputInteractor m_LastHand;
        readonly HashSet<Transform> m_HeldHovering = new HashSet<Transform>();

        public int AcceptCount { get; private set; }
        public int RejectCount { get; private set; }
        public int SettleCount { get; private set; }
        public bool IsBeckoning => m_HeldHovering.Count > 0;

        void Awake()
        {
            m_AmuletSocket = GetComponent<AmuletSocket>();
            m_Socket = GetComponent<XRSocketInteractor>();
        }

        void OnEnable()
        {
            m_Socket.hoverEntered.AddListener(OnHoverEntered);
            m_Socket.hoverExited.AddListener(OnHoverExited);
            m_Socket.selectEntered.AddListener(OnSelectEntered);
        }

        void OnDisable()
        {
            m_Socket.hoverEntered.RemoveListener(OnHoverEntered);
            m_Socket.hoverExited.RemoveListener(OnHoverExited);
            m_Socket.selectEntered.RemoveListener(OnSelectEntered);
            m_HeldHovering.Clear();
            if (beckonFx != null) beckonFx.Stop();
        }

        /// <summary>The hand holding the interactable, or null if nobody / only a socket holds it.</summary>
        static XRBaseInputInteractor HoldingHand(IXRSelectInteractable interactable)
        {
            if (interactable == null || !interactable.isSelected) return null;
            return interactable.firstInteractorSelecting as XRBaseInputInteractor; // XRSocketInteractor is not an input interactor
        }

        void OnHoverEntered(HoverEnterEventArgs args)
        {
            var selectable = args.interactableObject as IXRSelectInteractable;
            var hand = HoldingHand(selectable);
            if (hand == null || args.interactableObject.transform.GetComponent<Amulet>() == null) return;

            m_LastHand = hand;
            bool first = m_HeldHovering.Count == 0;
            if (m_HeldHovering.Add(args.interactableObject.transform) && first && beckonFx != null && !m_Socket.hasSelection)
                beckonFx.Play();
        }

        void OnHoverExited(HoverExitEventArgs args)
        {
            if (m_HeldHovering.Remove(args.interactableObject.transform) && m_HeldHovering.Count == 0 && beckonFx != null)
                beckonFx.Stop();
        }

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            m_HeldHovering.Clear();
            if (beckonFx != null) beckonFx.Stop();

            var amulet = args.interactableObject.transform.GetComponent<Amulet>();
            if (amulet == null) return;
            // No IsSolved / IsResetting guard here: AmuletSocket (added first) has already reported this placement,
            // so the puzzle may just have become solved (4th god) or started its reset (false seal) in this very call.

            if (amulet.symbol == GodSymbol.PharaohSeal)
            {
                SettleCount++;
                if (settleFx != null) settleFx.Play();
                Pulse(settleAmplitude, settleDuration);
            }
            else if (amulet.symbol == m_AmuletSocket.expected)
            {
                AcceptCount++;
                if (acceptFx != null) acceptFx.Play();
                Pulse(acceptAmplitude, acceptDuration);
                onAccepted?.Invoke();
            }
            else
            {
                RejectCount++;
                if (rejectFx != null) rejectFx.Play();
                Pulse(rejectAmplitude, rejectDuration);
                onRejected?.Invoke();
            }
            m_LastHand = null;
        }

        void Pulse(float amplitude, float duration)
        {
            if (m_LastHand != null && amplitude > 0f) m_LastHand.SendHapticImpulse(amplitude, duration);
        }
    }
}
