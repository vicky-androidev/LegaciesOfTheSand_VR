using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

namespace Legacies.Player
{
    /// <summary>
    /// Sprint 4 – keyboard locomotion (WASD or arrow keys) for testing without a headset.
    /// It is a regular XRI <see cref="ContinuousMoveProvider"/>, so it moves the XR Origin through the Locomotion
    /// Mediator / XR Body Transformer exactly like the left thumbstick: it collides with walls and columns
    /// (CharacterController), respects gravity and triggers the tunneling vignette.
    /// Movement is head-relative: look around with the mouse (XR Device Simulator), walk with WASD.
    ///
    /// The XR Device Simulator uses WASD itself ("Keyboard X/Z Translate"), but that only slides the simulated
    /// head, not the player body (no collisions, no vignette). While this provider is enabled those two
    /// simulator actions are switched off, so WASD always means "walk".
    /// Put it on its own GameObject under XR Origin → Locomotion.
    /// </summary>
    [AddComponentMenu("Legacies/Player/Keyboard Move Provider (WASD)")]
    public class KeyboardMoveProvider : ContinuousMoveProvider
    {
        [Header("Keyboard")]
        [SerializeField]
        [Tooltip("Switch off the XR Device Simulator's own WASD actions while this provider is enabled, so WASD moves the player body.")]
        bool m_TakeOverSimulatorWasd = true;

        /// <summary>Switch off the XR Device Simulator's own WASD actions while this provider is enabled.</summary>
        public bool takeOverSimulatorWasd
        {
            get => m_TakeOverSimulatorWasd;
            set
            {
                m_TakeOverSimulatorWasd = value;
                if (!value) RestoreSimulatorActions();
            }
        }

        static readonly string[] k_SimulatorWasdActions = { "Keyboard X Translate", "Keyboard Z Translate" };
        static bool s_Quitting;

        readonly List<InputAction> m_SuspendedActions = new List<InputAction>();
        float m_NextScanTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Quitting = false;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
        }

        static void OnQuitting() => s_Quitting = true;

        protected override void Awake()
        {
            EnsureDefaultBindings();
            base.Awake();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            m_NextScanTime = 0f;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            RestoreSimulatorActions();
        }

        // Note: ContinuousMoveProvider already defines Update(); this class must not declare its own Update.
        void LateUpdate()
        {
            if (!m_TakeOverSimulatorWasd) return;

            if (Time.unscaledTime >= m_NextScanTime)
            {
                m_NextScanTime = Time.unscaledTime + 1f;
                foreach (var action in InputSystem.ListEnabledActions())
                {
                    if (System.Array.IndexOf(k_SimulatorWasdActions, action.name) >= 0 && !m_SuspendedActions.Contains(action))
                        m_SuspendedActions.Add(action);
                }
            }

            // The simulator may re-enable its actions (e.g. when it is toggled), so keep them off every frame.
            foreach (var action in m_SuspendedActions)
                if (action != null && action.enabled) action.Disable();
        }

        void RestoreSimulatorActions()
        {
            if (!s_Quitting)
            {
                foreach (var action in m_SuspendedActions)
                    if (action != null && !action.enabled) action.Enable();
            }
            m_SuspendedActions.Clear();
        }

        /// <summary>
        /// Gives the provider its WASD + arrow-key bindings unless it already has a usable input source.
        /// Called by the editor setup (so the bindings are visible and editable in the Inspector) and again in Awake.
        /// </summary>
        public void EnsureDefaultBindings()
        {
            if (!HasUsableInput(leftHandMoveInput))
                leftHandMoveInput = CreateKeyboardReader();

            var right = rightHandMoveInput;
            if (right == null || (right.inputSourceMode == XRInputValueReader.InputSourceMode.InputActionReference && right.inputActionReference == null))
                rightHandMoveInput = new XRInputValueReader<Vector2>("Unused", XRInputValueReader.InputSourceMode.Unused);
        }

        static bool HasUsableInput(XRInputValueReader<Vector2> reader)
        {
            if (reader == null) return false;
            switch (reader.inputSourceMode)
            {
                case XRInputValueReader.InputSourceMode.InputAction:
                    return reader.inputAction != null && reader.inputAction.bindings.Count > 0;
                case XRInputValueReader.InputSourceMode.InputActionReference:
                    return reader.inputActionReference != null;
                default:
                    return true; // Unused / ObjectReference / ManualValue were chosen on purpose
            }
        }

        public static XRInputValueReader<Vector2> CreateKeyboardReader()
        {
            var reader = new XRInputValueReader<Vector2>("Keyboard Move", XRInputValueReader.InputSourceMode.InputAction);
            var action = reader.inputAction;
            action.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            action.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            return reader;
        }
    }
}
