using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Player
{
    /// <summary>
    /// Keyboard &amp; mouse mode without a headset – point-and-click on top of the XR rig:
    ///   cursor over an object – it highlights;  LMB – take it / put it down where the cursor points
    ///   (over an altar socket it snaps in);  mouse wheel – hold it closer / further;
    ///   R or middle button – "trigger" on the held object (roll up / unroll a scroll);
    ///   LMB on a world-space button – press it (menus);
    ///   RMB held + mouse – look around;  Q / E – turn;  WASD / arrows – walk (<see cref="KeyboardMoveProvider"/>);
    ///   F – show the task scroll (ObjectiveHud).
    /// No ray is drawn: an invisible XRI <see cref="XRRayInteractor"/> ("Desktop Interactor", child of the camera) is
    /// aimed through the mouse cursor every frame, so sockets, the amulet filter, scrolls, highlights, UI and the puzzle
    /// react exactly as to a hand. Enabled only in the keyboard mode by <see cref="InputModeManager"/>. Put on the XR Origin.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-200)] // aim the interactor before XRI processes it this frame
    [AddComponentMenu("Legacies/Player/Desktop Player Controller (mouse + keyboard)")]
    public class DesktopPlayerController : MonoBehaviour
    {
        [Tooltip("Main Camera of the XR Origin.")]
        public Camera viewCamera;
        [Tooltip("XRRayInteractor on a child of the camera (kept inactive – enabled here). No line visual.")]
        public XRRayInteractor interactor;
        [Tooltip("Where a held object floats (child of the interactor, moved by the mouse wheel).")]
        public Transform holdPoint;

        [Header("Look (RMB held)")]
        [Range(0.01f, 1f)] public float mouseSensitivity = 0.15f;
        [Range(10f, 89f)] public float maxPitch = 80f;
        public bool invertY;
        [Tooltip("Q / E turning speed, degrees per second.")]
        [Min(0f)] public float keyTurnSpeed = 90f;

        [Header("Holding")]
        public Vector2 holdDistanceRange = new Vector2(0.35f, 1.6f);
        [Min(0f)] public float defaultHoldDistance = 0.6f;
        [Min(0f)] public float wheelStep = 0.08f;
        [Tooltip("How far the cursor reaches (metres).")]
        [Min(0.5f)] public float reach = 3.5f;
        [Tooltip("Put-down: the object is moved this far off the surface under the cursor before it is released.")]
        [Min(0f)] public float placeLift = 0.05f;

        [Header("Hint next to the cursor")]
        public bool showHint = true;
        [Tooltip("Aim at the screen centre instead of the mouse cursor (used by the Play Mode self-test).")]
        public bool aimAtCentre;

        float m_Pitch;
        Behaviour[] m_PoseDrivers = new Behaviour[0];
        bool m_GrabWanted, m_WasHolding, m_Placing, m_Configured, m_Looking;

        public bool IsHolding => interactor != null && interactor.hasSelection;
        public bool IsHovering => interactor != null && interactor.hasHover;
        public bool HoveringGrabbable
        {
            get
            {
                if (interactor == null) return false;
                foreach (var h in interactor.interactablesHovered)
                    if (h is IXRSelectInteractable) return true;
                return false;
            }
        }

        // ------------------------------------------------------------------ lifecycle

        void Awake()
        {
            if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>(true);
            Configure();
        }

        void OnEnable()
        {
            if (viewCamera == null) return;
            Configure();

            // The headset no longer drives the camera: switch off its TrackedPoseDriver(s)
            var drivers = new System.Collections.Generic.List<Behaviour>();
            foreach (var b in viewCamera.GetComponents<Behaviour>())
                if (b != null && b.enabled && b.GetType().Name == "TrackedPoseDriver") { b.enabled = false; drivers.Add(b); }
            m_PoseDrivers = drivers.ToArray();

            viewCamera.transform.localPosition = Vector3.zero; // eye height = Camera Offset (1.7 m)
            m_Pitch = 0f;
            viewCamera.transform.localRotation = Quaternion.identity;

            m_GrabWanted = m_WasHolding = m_Placing = m_Looking = false;
            ResetHoldDistance();
            if (interactor != null) interactor.gameObject.SetActive(true);
            SetCursor(false);
        }

        void OnDisable()
        {
            if (interactor != null)
            {
                Release();
                interactor.gameObject.SetActive(false);
            }
            foreach (var b in m_PoseDrivers) if (b != null) b.enabled = true;
            m_PoseDrivers = new Behaviour[0];
            SetCursor(false);
        }

        /// <summary>Gives the interactor its mouse inputs in code, so nothing has to be bound in the Inspector.</summary>
        void Configure()
        {
            if (m_Configured || interactor == null) return;
            m_Configured = true;

            interactor.selectInput = new XRInputButtonReader("Desktop Select", null, false, XRInputButtonReader.InputSourceMode.ManualValue);
            interactor.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.State;

            var activate = new XRInputButtonReader("Desktop Activate", null, false, XRInputButtonReader.InputSourceMode.InputAction);
            activate.inputActionPerformed.AddBinding("<Keyboard>/r");
            activate.inputActionPerformed.AddBinding("<Mouse>/middleButton");
            activate.inputActionValue.AddBinding("<Keyboard>/r");
            activate.inputActionValue.AddBinding("<Mouse>/middleButton");
            interactor.activateInput = activate;

            var press = new XRInputButtonReader("Desktop UI Press", null, false, XRInputButtonReader.InputSourceMode.InputAction);
            press.inputActionPerformed.AddBinding("<Mouse>/leftButton");
            press.inputActionValue.AddBinding("<Mouse>/leftButton");
            interactor.uiPressInput = press;

            interactor.translateManipulationInput = new XRInputValueReader<Vector2>("Unused", XRInputValueReader.InputSourceMode.Unused);
            interactor.manipulateAttachTransform = false;
            interactor.useForceGrab = true; // the object comes to the hold point under the cursor
            interactor.enableUIInteraction = true;
            interactor.maxRaycastDistance = reach;
            interactor.raycastTriggerInteraction = QueryTriggerInteraction.Ignore;
            interactor.rayOriginTransform = interactor.transform;
            if (holdPoint != null) interactor.attachTransform = holdPoint;
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (viewCamera == null) return;
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;

            // Look: RMB held + mouse (cursor hidden while turning), Q / E
            bool look = mouse != null && mouse.rightButton.isPressed;
            if (look != m_Looking) { m_Looking = look; SetCursor(look); }
            if (look)
            {
                var d = mouse.delta.ReadValue() * mouseSensitivity;
                Look(d.x, invertY ? d.y : -d.y);
            }
            if (keyboard != null)
            {
                float turn = (keyboard.eKey.isPressed ? 1f : 0f) - (keyboard.qKey.isPressed ? 1f : 0f);
                if (turn != 0f) Look(turn * keyTurnSpeed * Time.deltaTime, 0f);
            }

            AimThroughCursor(mouse);

            // Take / put down – LMB
            if (!look && mouse != null && mouse.leftButton.wasPressedThisFrame) ToggleGrab();

            // the object was taken away (puzzle reset, socket) → do not grab the next thing automatically
            if (m_WasHolding && !IsHolding && !m_Placing) m_GrabWanted = false;
            if (m_GrabWanted && !IsHolding && !IsHovering && !m_Placing) m_GrabWanted = false;
            m_WasHolding = IsHolding;
            if (interactor != null) interactor.selectInput.manualPerformed = m_GrabWanted;

            // Hold distance – mouse wheel
            if (holdPoint != null && mouse != null && IsHolding && !m_Placing)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f)
                {
                    var p = holdPoint.localPosition;
                    p.z = Mathf.Clamp(p.z + Mathf.Sign(wheel) * wheelStep, holdDistanceRange.x, holdDistanceRange.y);
                    holdPoint.localPosition = p;
                }
            }
        }

        /// <summary>The invisible interactor looks through the mouse cursor (centre of the screen while turning).</summary>
        void AimThroughCursor(Mouse mouse)
        {
            if (interactor == null) return;
            bool centre = aimAtCentre || m_Looking || mouse == null;
            Vector2 screen = centre ? new Vector2(Screen.width / 2f, Screen.height / 2f) : mouse.position.ReadValue();
            var ray = viewCamera.ScreenPointToRay(screen);
            interactor.transform.SetPositionAndRotation(ray.origin, Quaternion.LookRotation(ray.direction, viewCamera.transform.up));
        }

        // ------------------------------------------------------------------ public (also used by the self-test)

        /// <summary>Take what is under the cursor, or put down what is held (onto the surface under the cursor).</summary>
        public void ToggleGrab()
        {
            if (interactor == null || m_Placing) return;
            if (IsHolding) StartCoroutine(PlaceAndRelease());
            else if (HoveringGrabbable) { ResetHoldDistance(); m_GrabWanted = true; }
            interactor.selectInput.manualPerformed = m_GrabWanted;
        }

        public void Release()
        {
            StopAllCoroutines();
            m_Placing = false;
            m_GrabWanted = false;
            if (interactor != null && interactor.selectInput != null) interactor.selectInput.manualPerformed = false;
            ResetHoldDistance();
        }

        /// <summary>Turns the view so the screen centre points at a world position.</summary>
        public void LookAt(Vector3 worldPoint)
        {
            var dir = worldPoint - viewCamera.transform.position;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(dir.y, new Vector2(dir.x, dir.z).magnitude) * Mathf.Rad2Deg;
            Look(Mathf.DeltaAngle(viewCamera.transform.eulerAngles.y, yaw), 0f);
            m_Pitch = Mathf.Clamp(pitch, -maxPitch, maxPitch);
            viewCamera.transform.localRotation = Quaternion.Euler(m_Pitch, 0f, 0f);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>
        /// Put-down: the held object is first carried to the surface under the cursor (so an altar socket can catch it),
        /// then released. Nothing under the cursor → it is simply let go.
        /// </summary>
        IEnumerator PlaceAndRelease()
        {
            m_Placing = true;
            var held = interactor.firstInteractableSelected;
            if (holdPoint != null && TrySurfaceUnderCursor(held, out var point))
            {
                holdPoint.position = point;
                float t = 0f;
                while (t < 0.2f && IsHolding) { t += Time.deltaTime; yield return null; }
            }
            m_GrabWanted = false;
            interactor.selectInput.manualPerformed = false;
            yield return null;
            m_Placing = false;
            ResetHoldDistance();
        }

        bool TrySurfaceUnderCursor(IXRSelectInteractable held, out Vector3 point)
        {
            point = default;
            var origin = interactor.transform.position;
            var dir = interactor.transform.forward;
            var hits = Physics.RaycastAll(origin, dir, reach, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            foreach (var h in hits)
            {
                if (held != null && h.collider.transform.IsChildOf(held.transform)) continue; // skip the held object
                if (h.collider.GetComponentInParent<CharacterController>() != null) continue; // skip the player body
                if (h.distance >= best) continue;
                best = h.distance;
                point = h.point + h.normal * placeLift;
                found = true;
            }
            return found;
        }

        void ResetHoldDistance()
        {
            if (holdPoint != null) holdPoint.localPosition = new Vector3(0f, 0f, defaultHoldDistance);
        }

        void Look(float yawDelta, float pitchDelta)
        {
            // Yaw turns the whole rig around the eyes (body + camera), pitch only tilts the camera
            if (Mathf.Abs(yawDelta) > 0f)
                transform.RotateAround(viewCamera.transform.position, Vector3.up, yawDelta);
            m_Pitch = Mathf.Clamp(m_Pitch + pitchDelta, -maxPitch, maxPitch);
            viewCamera.transform.localRotation = Quaternion.Euler(m_Pitch, 0f, 0f);
        }

        static void SetCursor(bool turning)
        {
            Cursor.lockState = turning ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !turning;
        }

        void OnGUI()
        {
            if (!showHint || m_Looking || Mouse.current == null) return;
            string label = IsHolding ? "LMB – put down  ·  wheel – distance  ·  R – use"
                         : HoveringGrabbable ? "LMB – take" : null;
            if (label == null) return;
            var m = Mouse.current.position.ReadValue();
            var r = new Rect(m.x + 18f, Screen.height - m.y + 6f, 460f, 24f); // GUI y goes down
            var old = GUI.color;
            GUI.color = Color.black;
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), label);
            GUI.color = new Color(1f, 0.88f, 0.55f);
            GUI.Label(r, label);
            GUI.color = old;
        }
    }
}
