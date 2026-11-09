using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Interactions
{
    /// <summary>
    /// Sprint 6 – a hinged ritual lever driven by the hand (custom XRI interactable). Used for the Djed of Return on the
    /// Altar of the Covenant: the pillar of Osiris lies tilted towards the player; grip it and lift it upright to
    /// "restore order" (<see cref="onRaised"/> → AmuletRecall: every amulet goes back to its offering table).
    ///
    /// How it moves
    ///  • <see cref="handle"/> turns about its local X axis between <see cref="restAngle"/> (lowered) and
    ///    <see cref="raisedAngle"/> (upright, 0° = along the parent's +Y).
    ///  • While selected, the hand's attach point is projected onto the lever's plane; the handle follows the change
    ///    of that angle since the grab (no jump at the moment of grabbing). Works for a near grab and for the far ray.
    ///  • Reaching the top: the lever locks upright, a strong pulse, <see cref="onRaised"/>. After
    ///    <see cref="holdSeconds"/> it sinks back by itself (<see cref="onLowered"/>) – a momentary rite, ready again.
    ///  • Let go half-way: it falls back to rest.
    ///  • Accessibility / XR Device Simulator: a short click on the lever (grip pressed and released without moving) or the
    ///    trigger (Activate) while holding it raises it automatically.
    ///  • Haptic ticks every <see cref="tickDegrees"/> while it is moved – the stone "clicks" over the hinge.
    /// Put on the lever root (with a kinematic Rigidbody); the colliders sit on the handle (children).
    /// </summary>
    [AddComponentMenu("Legacies/Interactions/Ritual Lever")]
    public class RitualLever : XRBaseInteractable
    {
        [Header("Lever")]
        [Tooltip("Rotating part (pivot on the hinge). Turns about its local X axis.")]
        public Transform handle;
        [Tooltip("Angle when lowered (negative = leaning towards local −Z).")]
        [Range(-170f, 170f)] public float restAngle = -55f;
        [Tooltip("Angle when raised (0 = upright).")]
        [Range(-170f, 170f)] public float raisedAngle = 0f;
        [Tooltip("The rite counts once the lever is this close to the top.")]
        [Range(1f, 30f)] public float activationMargin = 7f;
        [Tooltip("Fastest the handle follows the hand (degrees per second) – filters out tracking jitter.")]
        [Min(10f)] public float followSpeed = 540f;

        [Header("Return")]
        public bool autoReturn = true;
        [Min(0f)] public float holdSeconds = 2.5f;
        [Tooltip("Lowering / falling back speed (degrees per second).")]
        [Min(1f)] public float returnSpeed = 45f;
        [Tooltip("Auto-raise speed after a click / trigger (degrees per second).")]
        [Min(1f)] public float autoRaiseSpeed = 70f;

        [Header("Click to raise")]
        [Min(0f)] public float clickMaxSeconds = 0.35f;
        [Min(0f)] public float clickMaxDegrees = 4f;

        [Header("Haptics")]
        [Min(1f)] public float tickDegrees = 11f;
        [Range(0f, 1f)] public float tickAmplitude = 0.12f;
        [Range(0f, 1f)] public float raisedAmplitude = 0.7f;
        [Min(0f)] public float raisedDuration = 0.18f;

        [Header("Feedback (optional)")]
        public AudioSource grindAudio;

        [Header("Events")]
        public UnityEvent onRaised = new UnityEvent();
        public UnityEvent onLowered = new UnityEvent();

        enum Mode { Rest, Held, AutoRaise, Raised, Returning, Locked }

        Mode m_Mode = Mode.Rest;
        IXRSelectInteractor m_Interactor;
        float m_Angle;
        float m_GrabHandAngle;
        float m_GrabLeverAngle;
        float m_SelectTime;
        float m_LastTickAngle;
        float m_RaisedTime;

        /// <summary>Current angle of the handle in degrees.</summary>
        public float Angle => m_Angle;
        /// <summary>0 = at rest, 1 = upright.</summary>
        public float Raised01 => Mathf.InverseLerp(restAngle, raisedAngle, m_Angle);
        public bool IsRaised => m_Mode == Mode.Raised || m_Mode == Mode.Locked;
        public bool IsLocked => m_Mode == Mode.Locked;
        public int RaiseCount { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            if (handle == null && transform.childCount > 0) handle = transform.GetChild(0);
            m_Angle = restAngle;
            ApplyAngle();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            activated.AddListener(OnActivated);
        }

        protected override void OnDisable()
        {
            activated.RemoveListener(OnActivated);
            base.OnDisable();
        }

        public override bool IsHoverableBy(IXRHoverInteractor interactor) => m_Mode != Mode.Locked && base.IsHoverableBy(interactor);

        public override bool IsSelectableBy(IXRSelectInteractor interactor) => m_Mode != Mode.Locked && base.IsSelectableBy(interactor);

        // ------------------------------------------------------------------ XRI callbacks

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            m_Interactor = args.interactorObject;
            m_SelectTime = Time.time;
            m_GrabLeverAngle = m_Angle;
            m_GrabHandAngle = HandAngle(out _);
            m_LastTickAngle = m_Angle;
            if (m_Mode == Mode.Rest || m_Mode == Mode.Returning) m_Mode = Mode.Held;
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            bool click = Time.time - m_SelectTime <= clickMaxSeconds && Mathf.Abs(m_Angle - m_GrabLeverAngle) <= clickMaxDegrees;
            m_Interactor = null;
            if (m_Mode != Mode.Held) return;
            m_Mode = click ? Mode.AutoRaise : Mode.Returning;
        }

        void OnActivated(ActivateEventArgs args)
        {
            if (m_Mode == Mode.Held || m_Mode == Mode.Rest || m_Mode == Mode.Returning) m_Mode = Mode.AutoRaise;
        }

        public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
        {
            base.ProcessInteractable(updatePhase);
            if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic || handle == null) return;

            float dt = Time.deltaTime;
            switch (m_Mode)
            {
                case Mode.Held:
                {
                    float hand = HandAngle(out bool valid);
                    if (!valid) break;
                    float target = Clamp(m_GrabLeverAngle + Mathf.DeltaAngle(m_GrabHandAngle, hand));
                    MoveTo(target, followSpeed * dt);
                    if (ReachedTop()) Raise();
                    break;
                }
                case Mode.AutoRaise:
                    MoveTo(raisedAngle, autoRaiseSpeed * dt);
                    if (ReachedTop()) Raise();
                    break;
                case Mode.Raised:
                    if (autoReturn && !isSelected && Time.time - m_RaisedTime >= holdSeconds)
                    {
                        m_Mode = Mode.Returning;
                        onLowered?.Invoke();
                    }
                    break;
                case Mode.Returning:
                    MoveTo(restAngle, returnSpeed * dt);
                    if (Mathf.Approximately(m_Angle, restAngle)) { m_Mode = Mode.Rest; StopGrind(); }
                    break;
                case Mode.Locked:
                    MoveTo(raisedAngle, autoRaiseSpeed * dt);
                    break;
            }
        }

        // ------------------------------------------------------------------ public API

        /// <summary>Raises the lever by itself (same as a click). Context menu: Debug/Raise.</summary>
        [ContextMenu("Debug/Raise")]
        public void RaiseAutomatically()
        {
            if (m_Mode == Mode.Rest || m_Mode == Mode.Returning || m_Mode == Mode.Held) m_Mode = Mode.AutoRaise;
        }

        /// <summary>
        /// Stands the lever upright for good without firing <see cref="onRaised"/> (PuzzleController.onSolved: the
        /// Covenant is complete, the Djed stands by itself and can no longer be used).
        /// </summary>
        public void RaiseAndLock()
        {
            if (isSelected && interactionManager != null)
                interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);
            m_Mode = Mode.Locked;
        }

        // ------------------------------------------------------------------ internals

        void Raise()
        {
            m_Angle = raisedAngle;
            ApplyAngle();
            m_Mode = Mode.Raised;
            m_RaisedTime = Time.time;
            RaiseCount++;
            StopGrind();
            Haptic(raisedAmplitude, raisedDuration);
            onRaised?.Invoke();
        }

        bool ReachedTop() => Mathf.Abs(Mathf.DeltaAngle(m_Angle, raisedAngle)) <= activationMargin;

        float Clamp(float a) => Mathf.Clamp(a, Mathf.Min(restAngle, raisedAngle), Mathf.Max(restAngle, raisedAngle));

        void MoveTo(float target, float maxStep)
        {
            float before = m_Angle;
            m_Angle = Mathf.MoveTowards(m_Angle, target, maxStep);
            if (Mathf.Approximately(before, m_Angle)) return;
            ApplyAngle();
            if (grindAudio != null && !grindAudio.isPlaying) grindAudio.Play();
            if (m_Mode == Mode.Held && Mathf.Abs(m_Angle - m_LastTickAngle) >= tickDegrees)
            {
                m_LastTickAngle = m_Angle;
                Haptic(tickAmplitude, 0.02f);
            }
        }

        void ApplyAngle()
        {
            if (handle != null) handle.localRotation = Quaternion.AngleAxis(m_Angle, Vector3.right);
        }

        /// <summary>Angle of the hand's attach point around the hinge, in the same convention as the handle.</summary>
        float HandAngle(out bool valid)
        {
            valid = false;
            if (m_Interactor == null || handle == null) return 0f;
            var attach = m_Interactor.GetAttachTransform(this);
            if (attach == null) return 0f;
            var space = handle.parent != null ? handle.parent : transform;
            var p = space.InverseTransformPoint(attach.position) - handle.localPosition;
            var inPlane = new Vector2(p.y, p.z);
            if (inPlane.sqrMagnitude < 0.03f * 0.03f) return 0f; // hand on the hinge axis – angle undefined
            valid = true;
            return Mathf.Atan2(p.z, p.y) * Mathf.Rad2Deg;
        }

        void Haptic(float amplitude, float duration)
        {
            if (amplitude <= 0f) return;
            if (m_Interactor is XRBaseInputInteractor input) input.SendHapticImpulse(amplitude, duration);
        }

        void StopGrind()
        {
            if (grindAudio != null && grindAudio.isPlaying) grindAudio.Stop();
        }
    }
}
