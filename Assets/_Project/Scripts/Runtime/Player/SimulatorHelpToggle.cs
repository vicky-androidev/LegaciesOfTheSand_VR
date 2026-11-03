using UnityEngine;
using UnityEngine.InputSystem;

namespace Legacies.Player
{
    /// <summary>
    /// Shows / hides the XR Device Simulator key-binding panel with one key (F1 by default) instead of having it
    /// cover the view when the game starts. Lives on the XR Device Simulator object (tagged EditorOnly, so it is
    /// not part of builds). The Game view must have focus for the key to work.
    /// </summary>
    [AddComponentMenu("Legacies/Player/Simulator Help Toggle (F1)")]
    public class SimulatorHelpToggle : MonoBehaviour
    {
        [Tooltip("The 'XR Device Simulator UI' prefab from the XR Interaction Toolkit samples.")]
        public GameObject panelPrefab;
        public Key toggleKey = Key.F1;
        public bool showOnStart;

        GameObject m_Panel;

        public bool IsShown => m_Panel != null;

        void Start()
        {
            if (showOnStart) Toggle();
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || panelPrefab == null) return;
            if (keyboard[toggleKey].wasPressedThisFrame) Toggle();
        }

        public void Toggle()
        {
            if (m_Panel != null)
            {
                Destroy(m_Panel);
                m_Panel = null;
            }
            else if (panelPrefab != null)
            {
                m_Panel = Instantiate(panelPrefab, transform); // the panel finds the simulator in its parents
            }
        }
    }
}
