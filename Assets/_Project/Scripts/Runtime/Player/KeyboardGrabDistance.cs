using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Player
{
    /// <summary>
    /// Keyboard push / pull of an object held from a distance (Near-Far far grab):
    ///   = or + (also numpad +, Page Up)   → push away
    ///   - (also numpad -, Page Down)      → pull closer (all the way → it lands in the hand)
    /// Same effect as the thumbstick forward / back in the headset – the keys are added on top of the stick through the
    /// "bypass" of each hand's InteractionAttachController.manipulationInput, so the stick keeps working.
    /// Works in the XR Device Simulator and with a headset + keyboard. Put on the XR Origin.
    /// </summary>
    [DisallowMultipleComponent]
    public class KeyboardGrabDistance : MonoBehaviour
    {
        [Tooltip("Strength of a key press, like the stick pushed this far (0…1).")]
        [Range(0.1f, 1f)] public float keyStrength = 1f;

        /// <summary>Stick + keyboard, read through the reader's bypass (calling the reader inside reads the stick).</summary>
        public sealed class Reader : IXRInputValueReader<Vector2>
        {
            readonly XRInputValueReader<Vector2> m_Stick;
            readonly KeyboardGrabDistance m_Owner;

            public Reader(XRInputValueReader<Vector2> stick, KeyboardGrabDistance owner) { m_Stick = stick; m_Owner = owner; }

            public Vector2 ReadValue()
            {
                TryReadValue(out var v);
                return v;
            }

            public bool TryReadValue(out Vector2 value)
            {
                bool stick = m_Stick.TryReadValue(out value);   // inside the bypass scope → the real stick
                float key = m_Owner != null && m_Owner.isActiveAndEnabled ? m_Owner.KeyAxis() : 0f;
                if (key != 0f) value.y = Mathf.Clamp(value.y + key, -1f, 1f);
                return stick || key != 0f;
            }
        }

        InteractionAttachController[] m_Controllers;

        void Start()
        {
            var hands = GetComponentsInChildren<NearFarInteractor>(true);
            m_Controllers = new InteractionAttachController[hands.Length];
            for (int i = 0; i < hands.Length; i++)
            {
                if (!(hands[i].interactionAttachController is InteractionAttachController c)) continue;
                c.useManipulationInput = true;
                c.manipulationInput.bypass = new Reader(c.manipulationInput, this);
                m_Controllers[i] = c;
            }
        }

        void OnDestroy()
        {
            if (m_Controllers == null) return;
            foreach (var c in m_Controllers)
                if (c != null && c.manipulationInput.bypass is Reader) c.manipulationInput.bypass = null;
        }

        /// <summary>+1 push, −1 pull, 0 nothing.</summary>
        public float KeyAxis()
        {
            var k = Keyboard.current;
            if (k == null) return 0f;
            float v = 0f;
            if (k.equalsKey.isPressed || k.numpadPlusKey.isPressed || k.pageUpKey.isPressed) v += keyStrength;
            if (k.minusKey.isPressed || k.numpadMinusKey.isPressed || k.pageDownKey.isPressed) v -= keyStrength;
            return v;
        }

        /// <summary>True when every Near-Far hand reads the keyboard (used by the Play Mode self-test).</summary>
        public bool Installed
        {
            get
            {
                if (m_Controllers == null || m_Controllers.Length == 0) return false;
                foreach (var c in m_Controllers)
                    if (c == null || !(c.manipulationInput.bypass is Reader)) return false;
                return true;
            }
        }
    }
}
