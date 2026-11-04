using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Puzzle
{
    /// <summary>
    /// Sprint 5 – makes the amulets readable as interactive objects in the dim hall:
    ///  • the four gods of the Covenant breathe a faint blue light of the Knowledge (same colour as the
    ///    Rysunek Pośrednika); the Pharaoh's seal does not – it only gleams in its sunbeam (the decoy),
    ///  • any amulet lights up when a hand points at it (hover) and stays lit while held,
    ///  • a god amulet laid on the altar glows steadily.
    /// Uses a MaterialPropertyBlock (no material copies). Needs the _EMISSION keyword on the material.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    [DisallowMultipleComponent]
    public class AmuletGlow : MonoBehaviour
    {
        public Renderer target;
        [Tooltip("Faint idle glow (off for the Pharaoh's seal).")]
        public bool idleGlow = true;
        public Color glowColor = new Color(0.30f, 0.55f, 1.00f, 1f);
        [Min(0f)] public float idleIntensity = 0.35f;
        [Min(0f)] public float hoverIntensity = 1.6f;
        [Min(0f)] public float heldIntensity = 1.0f;
        [Min(0f)] public float socketedIntensity = 1.3f;
        [Min(0f)] public float breatheSpeed = 0.6f;

        static readonly int k_Emission = Shader.PropertyToID("_EmissionColor");

        XRGrabInteractable m_Grab;
        MaterialPropertyBlock m_Block;
        Color m_BaseEmission;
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
        }

        void Update()
        {
            if (target == null) return;

            float goal;
            if (m_Grab.isSelected)
                goal = m_Grab.firstInteractorSelecting is XRSocketInteractor ? (idleGlow ? socketedIntensity : 0f) : heldIntensity;
            else if (m_Grab.isHovered)
                goal = hoverIntensity;
            else
                goal = idleGlow ? idleIntensity * (0.75f + 0.25f * Mathf.Sin(Time.time * breatheSpeed * Mathf.PI * 2f + m_Phase)) : 0f;

            m_Current = Mathf.MoveTowards(m_Current, goal, Time.deltaTime * 4f);
            target.GetPropertyBlock(m_Block);
            m_Block.SetColor(k_Emission, m_BaseEmission + glowColor * m_Current);
            target.SetPropertyBlock(m_Block);
        }

        public float Intensity => m_Current;
    }
}
