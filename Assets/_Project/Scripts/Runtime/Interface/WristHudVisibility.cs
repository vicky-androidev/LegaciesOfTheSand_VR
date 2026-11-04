using UnityEngine;

namespace Legacies.Interface
{
    /// <summary>
    /// Sprint 5 – the wrist papyrus appears only when the player raises the left hand and looks at it, like checking
    /// a watch, so the view stays clean. In the XR Device Simulator (hard to aim the wrist at the eyes with a mouse)
    /// it is always visible. Put on WristCanvas (needs a CanvasGroup).
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class WristHudVisibility : MonoBehaviour
    {
        public Transform head;
        [Tooltip("How directly the papyrus must face the eyes (0..1).")]
        [Range(0f, 1f)] public float panelFacing = 0.45f;
        [Tooltip("How directly the player must look at the papyrus (0..1).")]
        [Range(0f, 1f)] public float gazeFacing = 0.65f;
        [Min(0.5f)] public float fadeSpeed = 6f;
        public bool alwaysVisible;
        [Tooltip("Always visible when the XR Device Simulator drives the rig.")]
        public bool alwaysVisibleInSimulator = true;

        CanvasGroup m_Group;
        bool m_Simulator;

        public float Alpha => m_Group != null ? m_Group.alpha : 0f;

        void Awake()
        {
            m_Group = GetComponent<CanvasGroup>();
            m_Group.alpha = 0f;
            m_Group.interactable = false;
            m_Group.blocksRaycasts = false; // read-only: never catches the controller ray
        }

        void Start()
        {
            if (head == null && Camera.main != null) head = Camera.main.transform;
            foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (b == null || !b.isActiveAndEnabled) continue;
                string n = b.GetType().Name;
                if (n == "XRDeviceSimulator" || n == "XRInteractionSimulator") { m_Simulator = true; break; }
            }
        }

        void LateUpdate()
        {
            if (head == null) return;
            Vector3 headToPanel = (transform.position - head.position).normalized;
            bool facing = Vector3.Dot(transform.forward, headToPanel) > panelFacing; // canvas is read from its -Z side
            bool looking = Vector3.Dot(head.forward, headToPanel) > gazeFacing;
            bool show = alwaysVisible || (alwaysVisibleInSimulator && m_Simulator) || (facing && looking);
            m_Group.alpha = Mathf.MoveTowards(m_Group.alpha, show ? 1f : 0f, fadeSpeed * Time.deltaTime);
        }
    }
}
