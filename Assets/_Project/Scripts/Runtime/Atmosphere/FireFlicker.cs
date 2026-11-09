using UnityEngine;

namespace Legacies.Atmosphere
{
    /// <summary>
    /// Sprint 6 – a living fire for a torch or brazier, animated by the Animator Controller AC_Fire.
    /// The clips do not move transforms or set absolute intensities (every fire has its own size and brightness);
    /// they animate the four multipliers below, and this script applies them every frame:
    ///  • <see cref="flicker"/> × base intensity of the point light,
    ///  • <see cref="height"/> – the flame stretches up / squats (volume kept: thinner when taller),
    ///  • <see cref="lean"/>   – degrees the flame bends away from <see cref="gustDirection"/> (the air from the vault),
    ///  • <see cref="drift"/>  – the light itself sways a few cm, so the glow on the walls breathes.
    /// States: Burn (3 s loop, each fire starts at a random moment and speed, so they never pulse together) and
    /// Gust (trigger "Gust", 2.6 s: the flame ducks, bends, flares, then settles) – fired by <see cref="AirGust"/> when
    /// the monolith door starts to sink. Replaces LightPulse (Flicker) on the fire lights.
    /// Put on the fire's point light (with an Animator, Culling Mode = Always Animate: there is no renderer on it).
    /// </summary>
    [RequireComponent(typeof(Light), typeof(Animator))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Atmosphere/Fire Flicker")]
    public class FireFlicker : MonoBehaviour
    {
        [Tooltip("Flame mesh of this fire (Flame_Placeholder of the torch / brazier). Optional.")]
        public Transform flame;

        [Header("Animated by AC_Fire")]
        public float flicker = 1f;
        public float height = 1f;
        public float lean;
        public float drift;

        [Header("Look")]
        [Tooltip("How far the light sways at drift = 1 (metres).")]
        [Min(0f)] public float driftDistance = 0.06f;
        [Tooltip("World direction the air flows towards (set by AirGust). Calm air: the flame only sways in place.")]
        public Vector3 gustDirection = Vector3.forward;
        [Tooltip("Random variation of the Burn speed between fires (± fraction).")]
        [Range(0f, 0.5f)] public float speedVariation = 0.15f;

        public static readonly int GustId = Animator.StringToHash("Gust");
        static readonly int k_BurnState = Animator.StringToHash("Burn");

        Light m_Light;
        Animator m_Animator;
        float m_BaseIntensity;
        Vector3 m_BaseLocalPos;
        Vector3 m_FlameScale, m_FlameLocalPos;
        Quaternion m_FlameLocalRot;

        public int GustCount { get; private set; }

        void Awake()
        {
            m_Light = GetComponent<Light>();
            m_Animator = GetComponent<Animator>();
            m_BaseIntensity = m_Light.intensity;
            m_BaseLocalPos = transform.localPosition;
            if (flame != null)
            {
                m_FlameScale = flame.localScale;
                m_FlameLocalPos = flame.localPosition;
                m_FlameLocalRot = flame.localRotation;
            }
        }

        void Start()
        {
            if (m_Animator.runtimeAnimatorController == null) return;
            m_Animator.Play(k_BurnState, 0, Random.value);
            m_Animator.speed = 1f + Random.Range(-speedVariation, speedVariation);
        }

        void OnDisable()
        {
            if (m_Light != null) m_Light.intensity = m_BaseIntensity;
            transform.localPosition = m_BaseLocalPos;
            if (flame != null)
            {
                flame.localScale = m_FlameScale;
                flame.localPosition = m_FlameLocalPos;
                flame.localRotation = m_FlameLocalRot;
            }
        }

        /// <summary>A gust of air towards <paramref name="worldDirection"/> (horizontal).</summary>
        public void Gust(Vector3 worldDirection)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude > 1e-4f) gustDirection = worldDirection.normalized;
            GustCount++;
            if (m_Animator.runtimeAnimatorController != null) m_Animator.SetTrigger(GustId);
        }

        void LateUpdate() // after the Animator has written this frame's values
        {
            m_Light.intensity = m_BaseIntensity * Mathf.Max(0f, flicker);

            var dir = gustDirection; dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
            dir.Normalize();

            var parent = transform.parent;
            var localDir = parent != null ? parent.InverseTransformDirection(dir) : dir;
            transform.localPosition = m_BaseLocalPos + localDir * (drift * driftDistance);

            if (flame == null) return;
            float h = Mathf.Max(0.2f, height);
            float w = 1f / Mathf.Sqrt(h);
            flame.localScale = new Vector3(m_FlameScale.x * w, m_FlameScale.y * h, m_FlameScale.z * w);

            // bend away from the gust: rotate about the horizontal axis perpendicular to the wind,
            // and shift the flame a little downwind so it bends from its base, not from its middle
            var axis = Vector3.Cross(Vector3.up, dir);
            var fParent = flame.parent;
            var localAxis = fParent != null ? fParent.InverseTransformDirection(axis) : axis;
            var localWind = fParent != null ? fParent.InverseTransformDirection(dir) : dir;
            flame.localRotation = Quaternion.AngleAxis(lean, localAxis) * m_FlameLocalRot;
            float shift = Mathf.Sin(lean * Mathf.Deg2Rad) * 0.5f * m_FlameScale.y;
            flame.localPosition = m_FlameLocalPos + localWind * shift;
        }
    }
}
