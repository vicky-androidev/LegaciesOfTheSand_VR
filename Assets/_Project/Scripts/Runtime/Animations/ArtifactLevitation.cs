using System.Collections;
using Legacies.FX;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Legacies.Animations
{
    /// <summary>
    /// Sprint 6 – the Rysunek Pośrednika comes alive (Animator Controller AC_RysunekPosrednika):
    ///  Base layer "Float"  – Dormant: the stone ball hovers 3–8 cm above its bronze cradle, rising and sinking with a
    ///                        slight sway (4 s loop) – visibly levitating. Trigger "Awaken" (the monolith door starts
    ///                        to sink) → Awakening: it rises to 20 cm over 4 s while sand pours off its cradle →
    ///                        Awakened: floats there, bobbing 6 cm.
    ///  Layer "Spin"        – one 12 s turn of the engraved ball; the state speed is the float "SpinSpeed"
    ///                        (1 → <see cref="awakenedSpinSpeed"/> after the awakening, ramped smoothly).
    /// Taken by a hand → the Animator stops (the ball is in the hand now), the aura goes out and a burst of the
    /// Knowledge flashes. Hierarchy built by Legacies → Sprint 6:
    ///   Pedestal_Altar / Artifact_Levitation (Animator + this) / Float / Spin / Artifact_RysunekPosrednika
    /// Hook <see cref="Awaken"/> to MonolithDoor.onOpening. Put on Artifact_Levitation.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Animations/Artifact Levitation")]
    public class ArtifactLevitation : MonoBehaviour
    {
        public XRGrabInteractable artifact;
        [Tooltip("Looping motes of the Knowledge around the ball (played on awakening).")]
        public ParticleFeedback auraFx;
        [Tooltip("Sand pouring off the cradle while the ball rises.")]
        public ParticleFeedback awakenFx;
        [Tooltip("Burst when the player takes the ball.")]
        public ParticleFeedback takenFx;

        [Min(0f)] public float awakenedSpinSpeed = 1.8f;
        [Min(0.01f)] public float spinRampSeconds = 4f;

        public static readonly int AwakenId = Animator.StringToHash("Awaken");
        public static readonly int SpinSpeedId = Animator.StringToHash("SpinSpeed");

        Animator m_Animator;

        public bool IsAwakened { get; private set; }
        public bool IsTaken { get; private set; }
        public Animator Animator => m_Animator;

        void Awake()
        {
            m_Animator = GetComponent<Animator>();
            if (artifact == null) artifact = GetComponentInChildren<XRGrabInteractable>(true);
        }

        void OnEnable()
        {
            if (artifact != null) artifact.selectEntered.AddListener(OnTaken);
        }

        void OnDisable()
        {
            if (artifact != null) artifact.selectEntered.RemoveListener(OnTaken);
        }

        [ContextMenu("Debug/Awaken")]
        public void Awaken()
        {
            if (IsAwakened || IsTaken) return;
            IsAwakened = true;
            m_Animator.SetTrigger(AwakenId);
            if (awakenFx != null) awakenFx.Play();
            if (auraFx != null) auraFx.Play();
            StartCoroutine(RampSpin());
        }

        IEnumerator RampSpin()
        {
            float t = 0f;
            while (t < spinRampSeconds && !IsTaken)
            {
                t += Time.deltaTime;
                m_Animator.SetFloat(SpinSpeedId, Mathf.Lerp(1f, awakenedSpinSpeed, Mathf.SmoothStep(0f, 1f, t / spinRampSeconds)));
                yield return null;
            }
        }

        void OnTaken(SelectEnterEventArgs args)
        {
            if (IsTaken) return;
            IsTaken = true;
            if (takenFx != null) takenFx.PlayAt(artifact.transform.position);
            if (auraFx != null) auraFx.Stop();
            if (awakenFx != null) awakenFx.Stop();
            m_Animator.enabled = false; // the pivots keep their last pose; the ball now follows the hand
        }

        /// <summary>Name of the current state on the base layer (for the self-test and debugging).</summary>
        public bool IsInState(string stateName) =>
            m_Animator != null && m_Animator.isActiveAndEnabled && m_Animator.GetCurrentAnimatorStateInfo(0).IsName(stateName);
    }
}
