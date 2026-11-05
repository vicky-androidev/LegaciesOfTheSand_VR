using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Puzzle
{
    /// <summary>
    /// Sprint 5 – makes the amulets readable as interactive objects in the dim hall:
    ///  • the four gods of the Covenant breathe a faint blue light of the Knowledge (same colour as the
    ///    Rysunek Pośrednika); the Pharaoh's seal does not – it only gleams in its sunbeam (the decoy),
    ///  • any amulet lights up warm gold when a hand points at it (hover) + a short controller pulse,
    ///    and stays lit while held,
    ///  • a god amulet laid on the altar glows steadily.
    /// Uses a MaterialPropertyBlock (no material copies). The material must keep the _EMISSION keyword
    /// (SanctuaryInteraction.PrepareEmission gives it a near-black, non-zero emission so URP does not strip it).
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    [DisallowMultipleComponent]
    public class AmuletGlow : MonoBehaviour
    {
        public Renderer target;
        [Tooltip("Faint idle glow (off for the Pharaoh's seal).")]
        public bool idleGlow = true;
        [Tooltip("Idle / held / on the altar.")]
        public Color glowColor = new Color(0.30f, 0.55f, 1.00f, 1f);
        [Tooltip("Pointed at by a hand – warm, so it reads differently from the idle blue.")]
        public Color hoverColor = new Color(1.00f, 0.78f, 0.42f, 1f);
        [Min(0f)] public float idleIntensity = 0.35f;
        [Min(0f)] public float hoverIntensity = 2.4f;
        [Min(0f)] public float heldIntensity = 1.0f;
        [Min(0f)] public float socketedIntensity = 1.3f;
        [Min(0f)] public float breatheSpeed = 0.6f;

        [Header("Hover pulse")]
        [Range(0f, 1f)] public float hoverHapticAmplitude = 0.15f;
        [Min(0f)] public float hoverHapticDuration = 0.03f;

        static readonly int k_Emission = Shader.PropertyToID("_EmissionColor");

        XRGrabInteractable m_Grab;
        MaterialPropertyBlock m_Block;
        Color m_BaseEmission;
        Color m_Color;
        float m_Current;
        float m_Phase;

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            if (target == null) target = GetComponent<Renderer>();
            m_Block = new MaterialPropertyBlock();
            var mat = target != null ? target.sharedMaterial : null;
            m_BaseEmission = mat != null && mat.HasProperty(k_Emission) ? mat.GetColor(k_Emission) : Color.black;
            m_Phase = Random.value * 10f;
            m_Color = glowColor;
            m_Grab.hoverEntered.AddListener(OnHoverEntered);
        }

        void OnDestroy()
        {
            if (m_Grab != null) m_Grab.hoverEntered.RemoveListener(OnHoverEntered);
        }

        void OnHoverEntered(HoverEnterEventArgs args)
        {
            if (m_Grab.isSelected || args.interactorObject is XRSocketInteractor) return;
            if (args.interactorObject is XRBaseInputInteractor hand)
                hand.SendHapticImpulse(hoverHapticAmplitude, hoverHapticDuration);
        }

        void Update()
        {
            if (target == null) return;

            float goal;
            Color color = glowColor;
            if (m_Grab.isSelected)
                goal = m_Grab.firstInteractorSelecting is XRSocketInteractor ? (idleGlow ? socketedIntensity : 0f) : heldIntensity;
            else if (IsHoveredByHand())
            {
                goal = hoverIntensity;
                color = hoverColor;
            }
            else
                goal = idleGlow ? idleIntensity * (0.75f + 0.25f * Mathf.Sin(Time.time * breatheSpeed * Mathf.PI * 2f + m_Phase)) : 0f;

            m_Current = Mathf.MoveTowards(m_Current, goal, Time.deltaTime * 8f);
            m_Color = Color.Lerp(m_Color, color, 1f - Mathf.Exp(-12f * Time.deltaTime));
            target.GetPropertyBlock(m_Block);
            m_Block.SetColor(k_Emission, m_BaseEmission + m_Color * m_Current);
            target.SetPropertyBlock(m_Block);
        }

        /// <summary>Hovered by a hand (not just by an altar socket the amulet passes near).</summary>
        bool IsHoveredByHand()
        {
            if (!m_Grab.isHovered) return false;
            foreach (var i in m_Grab.interactorsHovering)
                if (!(i is XRSocketInteractor)) return true;
            return false;
        }

        public float Intensity => m_Current;
    }
}
