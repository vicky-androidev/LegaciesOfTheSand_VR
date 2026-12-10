using System.Collections;
using System.Collections.Generic;
using Legacies.Puzzle;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Audio
{
    /// <summary>
    /// Sprint 8 – sounds of one socket of the Altar of the Covenant (next to <see cref="AmuletSocket"/> and SocketFeedback).
    ///  • a held amulet comes close      → <see cref="beckon"/> loop fades in (sand hissing in the vortex) – optional;
    ///  • any amulet is laid down        → <see cref="place"/> (faience / stone on stone) – the same for every amulet,
    ///                                      the Pharaoh's seal included: the altar gives nothing away;
    ///  • the right god                  → + <see cref="accept"/> a moment later (a clear tone of the Knowledge) – optional;
    ///  • a god in a foreign socket      → + <see cref="reject"/> (a low warning) – optional;
    ///  • an amulet taken back out       → <see cref="lift"/> (falls back to <see cref="place"/>, quieter and higher).
    /// Nothing is played while the puzzle resets (amulets fly home after the darts).
    /// Reads the socket's own XRI events – nothing to wire by hand.
    /// </summary>
    [RequireComponent(typeof(AmuletSocket))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Audio/Socket Audio")]
    public class SocketAudio : MonoBehaviour
    {
        public SoundSet place;
        public SoundSet lift;
        public SoundSet accept;
        public SoundSet reject;
        [Tooltip("Loop while a held amulet hovers over the socket (optional).")]
        public SoundSet beckon;
        [Tooltip("Source for the beckon loop (child of the socket).")]
        public AudioSource loopSource;

        [Min(0f)] public float acceptDelay = 0.12f;
        [Min(0.05f)] public float beckonFade = 0.35f;

        public int PlaceCount { get; private set; }

        AmuletSocket m_Amulet;
        XRSocketInteractor m_Socket;
        readonly HashSet<Transform> m_HeldHovering = new HashSet<Transform>();
        float m_LoopVolume;

        void Awake()
        {
            m_Amulet = GetComponent<AmuletSocket>();
            m_Socket = GetComponent<XRSocketInteractor>();
        }

        void OnEnable()
        {
            m_Socket.hoverEntered.AddListener(OnHoverEntered);
            m_Socket.hoverExited.AddListener(OnHoverExited);
            m_Socket.selectEntered.AddListener(OnSelectEntered);
            m_Socket.selectExited.AddListener(OnSelectExited);
        }

        void OnDisable()
        {
            m_Socket.hoverEntered.RemoveListener(OnHoverEntered);
            m_Socket.hoverExited.RemoveListener(OnHoverExited);
            m_Socket.selectEntered.RemoveListener(OnSelectEntered);
            m_Socket.selectExited.RemoveListener(OnSelectExited);
            m_HeldHovering.Clear();
            if (loopSource != null) loopSource.Stop();
        }

        void Update()
        {
            if (loopSource == null || beckon == null || beckon.IsEmpty) return;
            float target = m_HeldHovering.Count > 0 && !m_Socket.hasSelection ? beckon.volume : 0f;
            m_LoopVolume = Mathf.MoveTowards(m_LoopVolume, target, Time.deltaTime / beckonFade * Mathf.Max(beckon.volume, 0.01f));
            if (m_LoopVolume > 0.001f)
            {
                if (!loopSource.isPlaying)
                {
                    beckon.ApplyTo(loopSource);
                    loopSource.clip = beckon.Next();
                    loopSource.loop = true;
                    loopSource.pitch = beckon.NextPitch();
                    if (loopSource.clip != null) loopSource.time = Random.Range(0f, loopSource.clip.length * 0.8f);
                    loopSource.Play();
                }
                loopSource.volume = m_LoopVolume;
            }
            else if (loopSource.isPlaying) loopSource.Stop();
        }

        static bool HeldByHand(IXRSelectInteractable interactable) =>
            interactable != null && interactable.isSelected && interactable.firstInteractorSelecting is XRBaseInputInteractor;

        bool Resetting => m_Amulet.controller != null && m_Amulet.controller.IsResetting;

        void OnHoverEntered(HoverEnterEventArgs args)
        {
            if (!HeldByHand(args.interactableObject as IXRSelectInteractable)) return;
            if (args.interactableObject.transform.GetComponent<Amulet>() == null) return;
            m_HeldHovering.Add(args.interactableObject.transform);
        }

        void OnHoverExited(HoverExitEventArgs args) => m_HeldHovering.Remove(args.interactableObject.transform);

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            m_HeldHovering.Clear();
            var amulet = args.interactableObject.transform.GetComponent<Amulet>();
            if (amulet == null) return;

            PlaceCount++;
            var at = args.interactableObject.transform.position;
            if (place != null) place.PlayAt(at);

            if (amulet.symbol == GodSymbol.PharaohSeal) return; // sounds like any stone – the trap gives itself away by the darts
            if (amulet.symbol == m_Amulet.expected) { if (accept != null && !accept.IsEmpty) StartCoroutine(Later(accept, at, acceptDelay)); }
            else if (reject != null) reject.PlayAt(at);
        }

        void OnSelectExited(SelectExitEventArgs args)
        {
            if (Resetting || args.isCanceled) return;
            if (args.interactableObject.transform.GetComponent<Amulet>() == null) return;
            var at = args.interactableObject.transform.position;
            if (lift != null && !lift.IsEmpty) lift.PlayAt(at);
            else if (place != null) place.PlayAt(at, 0.5f, 1.15f);
        }

        static IEnumerator Later(SoundSet set, Vector3 at, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            set.PlayAt(at);
        }
    }
}
