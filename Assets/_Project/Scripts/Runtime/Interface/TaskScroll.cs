using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Interface
{
    /// <summary>
    /// Sprint 5 – the task scroll: a diegetic HUD the player takes from behind the right shoulder.
    ///  • In the holster (<see cref="ShoulderHolster"/> + XRSocketInteractor) it is rolled up. While a hand (its ray or
    ///    its near reach) points at it over the shoulder, the controller keeps vibrating softly and the papyrus rustles
    ///    once – grip (the side button under the middle finger) takes it.
    ///  • In the hand it unrolls by itself: the hand holds one roller, the other slides away and the sheet is revealed
    ///    from the held side (left hand → to the right, right hand → to the left, always towards the body).
    ///  • Taking the free roller with the other hand: the distance between the hands opens / closes the sheet.
    ///  • Let go → it rolls up and returns to the shoulder (it can't be lost on the floor).
    ///  • Y on the left controller / F on the keyboard (<see cref="TogglePresent"/>): the unrolled scroll floats in front
    ///    of the player for a few seconds – the same information without the gesture (and for the XR Device Simulator).
    /// The sheet is a world-space canvas inside a RectMask2D whose width follows <see cref="Openness"/>.
    /// Put on the TaskScroll root (XRGrabInteractable, kinematic Rigidbody, select mode Multiple).
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class TaskScroll : MonoBehaviour
    {
        [Header("Parts")]
        public XRSocketInteractor holster;
        [Tooltip("Roller the hand holds (stays at x = 0).")]
        public Transform heldRoller;
        [Tooltip("Roller that slides out as the sheet unrolls.")]
        public Transform freeRoller;
        [Tooltip("Canvas of the sheet; its pivot is moved to the held side.")]
        public RectTransform sheetCanvas;
        [Tooltip("RectMask2D window – its width (canvas units) reveals the sheet.")]
        public RectTransform sheetWindow;
        [Tooltip("Fixed-size content inside the window, anchored to the held side.")]
        public RectTransform sheetContent;
        public CanvasGroup sheetGroup;
        public BoxCollider grabCollider;
        public AudioSource rustle;
        public Transform head;

        [Header("Dimensions")]
        [Tooltip("Width of the sheet in metres when fully open.")]
        [Min(0.05f)] public float sheetWidth = 0.36f;
        [Tooltip("Gap between the rollers when rolled up (m).")]
        [Min(0f)] public float closedGap = 0.032f;
        [Min(0.05f)] public float unrollTime = 0.55f;

        [Header("Present (Y / F)")]
        [Min(0.2f)] public float presentDistance = 0.5f;
        public float presentHeight = -0.16f;
        [Min(1f)] public float presentTime = 8f;

        [Header("Holster feel")]
        [Tooltip("Vibration strength while a hand points at the scroll in the holster (repeated for as long as it does).")]
        [Range(0f, 1f)] public float hoverHapticAmplitude = 0.3f;
        [Tooltip("How often the vibration pulse is renewed (s); each pulse overlaps the next, so it feels continuous.")]
        [Min(0.02f)] public float hoverHapticInterval = 0.1f;
        [Tooltip("Grab volume while in the holster – generous, the hand reaches blindly behind the shoulder (playtest 18.11: 22 cm was too small).")]
        public Vector3 holsterReachSize = new Vector3(0.40f, 0.45f, 0.40f);
        public Vector3 heldGrabSize = new Vector3(0.06f, 0.30f, 0.06f);

        public float Openness { get; private set; }
        public bool IsPresenting { get; private set; }
        public bool InHolster => holster != null && m_Grab.isSelected && IsSelectedBy(holster);
        public bool IsHeld => HandCount() > 0;

        XRGrabInteractable m_Grab;
        float m_Dir = 1f;
        float m_PresentT;
        float m_NextHaptic;
        Coroutine m_Return;

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            if (head == null && Camera.main != null) head = Camera.main.transform;
            m_Grab.selectEntered.AddListener(OnSelectEntered);
            m_Grab.selectExited.AddListener(OnSelectExited);
            m_Grab.hoverEntered.AddListener(OnHoverEntered);
            ApplyOpenness(0f);
        }

        void Start()
        {
            // The player's body (CharacterController) must never collide with the scroll on their own shoulder
            foreach (var cc in FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
                foreach (var c in GetComponentsInChildren<Collider>(true))
                    Physics.IgnoreCollision(cc, c, true);
            StartCoroutine(EnsureHolstered());
        }

        IEnumerator EnsureHolstered()
        {
            // The holster's starting selection normally does this; make sure the scroll never starts loose
            yield return null;
            if (!InHolster && !IsHeld && !IsPresenting) ReturnToHolster();
        }

        void OnDestroy()
        {
            if (m_Grab == null) return;
            m_Grab.selectEntered.RemoveListener(OnSelectEntered);
            m_Grab.selectExited.RemoveListener(OnSelectExited);
            m_Grab.hoverEntered.RemoveListener(OnHoverEntered);
        }

        void Update()
        {
            float target = 0f;
            int hands = HandCount();
            if (hands >= 2)
            {
                // Two hands: the distance between them is the width of the sheet
                Vector3 a = HandAttach(0), b = HandAttach(1);
                target = Mathf.Clamp01((Vector3.Distance(a, b) - closedGap) / sheetWidth);
            }
            else if (hands == 1 || IsPresenting) target = 1f;

            Openness = hands >= 2 ? Mathf.Lerp(Openness, target, 1f - Mathf.Exp(-14f * Time.deltaTime))
                                  : Mathf.MoveTowards(Openness, target, Time.deltaTime / unrollTime);
            ApplyOpenness(Openness);

            if (IsPresenting)
            {
                if (hands > 0) IsPresenting = false;
                else
                {
                    FollowGaze();
                    m_PresentT += Time.deltaTime;
                    if (m_PresentT > presentTime) EndPresent();
                }
            }

            if (grabCollider != null) grabCollider.size = InHolster ? holsterReachSize : heldGrabSize;
            if (InHolster) HoverHaptics();
        }

        /// <summary>Keeps every hand that points at the scroll in the holster vibrating softly until it looks away or grabs.</summary>
        void HoverHaptics()
        {
            if (hoverHapticAmplitude <= 0f || Time.time < m_NextHaptic) return;
            bool any = false;
            foreach (var h in m_Grab.interactorsHovering)
            {
                if (h is XRSocketInteractor || !(h is XRBaseInputInteractor input)) continue;
                // A slight wave so it reads as "something alive behind the shoulder", not a buzz
                float amp = hoverHapticAmplitude * (0.8f + 0.2f * Mathf.Sin(Time.time * 9f));
                input.SendHapticImpulse(amp, hoverHapticInterval + 0.05f);
                any = true;
            }
            if (any) m_NextHaptic = Time.time + hoverHapticInterval;
        }

        // ------------------------------------------------------------------ public

        /// <summary>Y / F: show the unrolled scroll in front of the player, or put it back.</summary>
        public void TogglePresent()
        {
            if (IsHeld) return;
            if (IsPresenting) { EndPresent(); return; }

            if (InHolster) m_Grab.interactionManager.SelectExit((IXRSelectInteractor)holster, (IXRSelectInteractable)m_Grab);
            if (holster != null) holster.socketActive = false;
            m_Dir = 1f;
            IsPresenting = true;
            m_PresentT = 0f;
            FollowGaze(true);
            if (rustle != null) rustle.Play();
        }

        public void EndPresent()
        {
            if (!IsPresenting) return;
            IsPresenting = false;
            ReturnToHolster();
        }

        // ------------------------------------------------------------------ interaction events

        void OnHoverEntered(HoverEnterEventArgs args)
        {
            // A hand found the scroll behind the shoulder: one rustle (the vibration runs in HoverHaptics)
            if (!InHolster || !(args.interactorObject is XRBaseInputInteractor)) return;
            m_NextHaptic = 0f;
            if (rustle != null && !rustle.isPlaying) rustle.Play();
        }

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            if (args.interactorObject is XRSocketInteractor) return;

            // Taken by a hand: leave the holster (select mode Multiple keeps it selected otherwise)
            if (IsSelectedBy(holster))
                m_Grab.interactionManager.SelectExit((IXRSelectInteractor)holster, (IXRSelectInteractable)m_Grab);
            if (holster != null) holster.socketActive = false;
            if (m_Return != null) { StopCoroutine(m_Return); m_Return = null; }
            IsPresenting = false;

            if (HandCount() == 1 && args.interactorObject is XRBaseInteractor hand)
                m_Dir = hand.handedness == InteractorHandedness.Right ? -1f : 1f; // always unroll towards the body
            if (rustle != null && HandCount() == 1) rustle.Play();
        }

        void OnSelectExited(SelectExitEventArgs args)
        {
            if (args.interactorObject is XRSocketInteractor) return;
            if (HandCount() == 0 && !IsPresenting) ReturnToHolster();
        }

        // ------------------------------------------------------------------ internals

        void ReturnToHolster()
        {
            if (m_Return != null) StopCoroutine(m_Return);
            m_Return = StartCoroutine(ReturnRoutine());
        }

        IEnumerator ReturnRoutine()
        {
            // Roll up where it was let go, then back over the shoulder
            for (float t = 0f; t < 1.2f && Openness > 0.02f; t += Time.deltaTime) yield return null;
            m_Return = null;
            if (IsHeld || IsPresenting || holster == null) yield break;
            holster.socketActive = true;
            if (!IsSelectedBy(holster))
                m_Grab.interactionManager.SelectEnter((IXRSelectInteractor)holster, (IXRSelectInteractable)m_Grab);
        }

        void FollowGaze(bool snap = false)
        {
            if (head == null) return;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            // The held roller sits on the left, so the open sheet is centred in front of the eyes
            Vector3 targetPos = head.position + fwd * presentDistance + Vector3.up * presentHeight - right * (sheetWidth * 0.5f);
            Quaternion targetRot = Quaternion.LookRotation(fwd, Vector3.up);
            float k = snap ? 1f : 1f - Mathf.Exp(-6f * Time.deltaTime);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, targetPos, k), Quaternion.Slerp(transform.rotation, targetRot, k));
        }

        void ApplyOpenness(float open)
        {
            float e = Mathf.SmoothStep(0f, 1f, open);
            float x = m_Dir * (closedGap + sheetWidth * e);
            if (heldRoller != null) heldRoller.localPosition = new Vector3(0f, heldRoller.localPosition.y, heldRoller.localPosition.z);
            if (freeRoller != null) freeRoller.localPosition = new Vector3(x, freeRoller.localPosition.y, freeRoller.localPosition.z);

            if (sheetCanvas != null)
            {
                // Sheet grows from the held roller towards the free one
                var side = new Vector2(m_Dir > 0f ? 0f : 1f, 0.5f);
                sheetCanvas.pivot = side;
                sheetCanvas.localPosition = new Vector3(m_Dir * closedGap * 0.5f, sheetCanvas.localPosition.y, sheetCanvas.localPosition.z);
                if (sheetWindow != null)
                {
                    sheetWindow.anchorMin = sheetWindow.anchorMax = sheetWindow.pivot = side;
                    sheetWindow.anchoredPosition = Vector2.zero;
                    sheetWindow.sizeDelta = new Vector2(sheetCanvas.sizeDelta.x * e, sheetCanvas.sizeDelta.y);
                }
                if (sheetContent != null)
                {
                    sheetContent.anchorMin = sheetContent.anchorMax = sheetContent.pivot = side;
                    sheetContent.anchoredPosition = Vector2.zero;
                    sheetContent.sizeDelta = sheetCanvas.sizeDelta;
                }
            }
            if (sheetGroup != null) sheetGroup.alpha = e > 0.01f ? 1f : 0f;
        }

        int HandCount()
        {
            if (m_Grab == null) return 0;
            int n = 0;
            foreach (var i in m_Grab.interactorsSelecting)
                if (!(i is XRSocketInteractor)) n++;
            return n;
        }

        Vector3 HandAttach(int index)
        {
            int n = 0;
            foreach (var i in m_Grab.interactorsSelecting)
            {
                if (i is XRSocketInteractor) continue;
                if (n++ == index) return i.GetAttachTransform(m_Grab).position;
            }
            return transform.position;
        }

        bool IsSelectedBy(XRSocketInteractor socket)
        {
            if (socket == null || m_Grab == null) return false;
            foreach (var i in m_Grab.interactorsSelecting)
                if (ReferenceEquals(i, socket)) return true;
            return false;
        }
    }
}
