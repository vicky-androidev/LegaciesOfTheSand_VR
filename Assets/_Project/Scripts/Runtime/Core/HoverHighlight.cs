using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Core
{
    /// <summary>
    /// Generic "you can take this" feedback for a grabbable without its own glow script (the Rysunek Pośrednika):
    /// while a hand points at it, the emission of its renderers flares (an emission map – the engraved lines –
    /// gets brighter, the rest stays dark) and the controller ticks once. Fades out when held.
    /// Uses a MaterialPropertyBlock (no material copies); the material must have the _EMISSION keyword.
    /// Put on the object with the XRBaseInteractable. Added by Legacies → Interaction → Apply Grab Comfort.
    /// </summary>
    [DisallowMultipleComponent]
    public class HoverHighlight : MonoBehaviour
    {
        [Tooltip("Renderers that light up. Children of this object if empty.")]
        public Renderer[] renderers;
        [Tooltip("Multiplies the material's own emission while hovered (1 = unchanged).")]
        [Min(1f)] public float emissionBoost = 2.2f;
        [Tooltip("Added on top while hovered (multiplied by the emission map, if any).")]
        public Color addColor = new Color(0.35f, 0.60f, 1.00f, 1f);
        [Min(0f)] public float addIntensity = 1.2f;
        [Min(0.1f)] public float fadeSpeed = 6f;
        [Range(0f, 1f)] public float hapticAmplitude = 0.15f;
        [Min(0f)] public float hapticDuration = 0.03f;

        static readonly int k_Emission = Shader.PropertyToID("_EmissionColor");

        XRBaseInteractable m_Interactable;
        MaterialPropertyBlock m_Block;
        Color[] m_Base;
        float m_Level;

        /// <summary>0 = idle, 1 = fully highlighted.</summary>
        public float Level => m_Level;

        void Awake()
        {
            m_Interactable = GetComponent<XRBaseInteractable>();
            if (renderers == null || renderers.Length == 0) renderers = GetComponentsInChildren<Renderer>();
            m_Block = new MaterialPropertyBlock();
            m_Base = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                var m = renderers[i] != null ? renderers[i].sharedMaterial : null;
                m_Base[i] = m != null && m.HasProperty(k_Emission) ? m.GetColor(k_Emission) : Color.black;
            }
            if (m_Interactable != null) m_Interactable.hoverEntered.AddListener(OnHoverEntered);
        }

        void OnDestroy()
        {
            if (m_Interactable != null) m_Interactable.hoverEntered.RemoveListener(OnHoverEntered);
        }

        void OnHoverEntered(HoverEnterEventArgs args)
        {
            if (m_Interactable.isSelected || !(args.interactorObject is XRBaseInputInteractor hand)) return;
            hand.SendHapticImpulse(hapticAmplitude, hapticDuration);
        }

        void Update()
        {
            float goal = m_Interactable != null && !m_Interactable.isSelected && HoveredByHand() ? 1f : 0f;
            if (Mathf.Approximately(goal, m_Level) && goal == 0f) return;
            m_Level = Mathf.MoveTowards(m_Level, goal, Time.deltaTime * fadeSpeed);

            float boost = Mathf.Lerp(1f, emissionBoost, m_Level);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(m_Block);
                m_Block.SetColor(k_Emission, m_Base[i] * boost + addColor * (addIntensity * m_Level));
                r.SetPropertyBlock(m_Block);
            }
        }

        bool HoveredByHand()
        {
            if (!m_Interactable.isHovered) return false;
            foreach (var i in m_Interactable.interactorsHovering)
                if (!(i is XRSocketInteractor)) return true;
            return false;
        }
    }
}
