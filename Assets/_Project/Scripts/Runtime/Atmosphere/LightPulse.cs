using UnityEngine;

namespace Legacies.Atmosphere
{
    /// <summary>
    /// Sprint 3 – living light: a gentle flame flicker for braziers/torches or a slow "breathing" glow for the
    /// Rysunek Pośrednika. Only the intensity changes, smoothly and by a small amount – no flashes and no
    /// strobing, which matters for comfort in a headset. Works on Realtime/Mixed lights (direct light).
    /// </summary>
    [RequireComponent(typeof(Light))]
    [AddComponentMenu("Legacies/Atmosphere/Light Pulse")]
    public class LightPulse : MonoBehaviour
    {
        public enum Mode { Flicker, Breathe }

        public Mode mode = Mode.Flicker;
        [Tooltip("Maximum change of intensity, as a fraction of the base intensity.")]
        [Range(0f, 0.5f)] public float amplitude = 0.1f;
        [Tooltip("Flicker: noise speed. Breathe: pulses per second.")]
        [Min(0f)] public float speed = 4f;

        Light m_Light;
        float m_BaseIntensity;
        float m_Seed;

        void Awake()
        {
            m_Light = GetComponent<Light>();
            m_BaseIntensity = m_Light.intensity;
            m_Seed = Random.value * 100f;
        }

        void OnDisable()
        {
            if (m_Light != null) m_Light.intensity = m_BaseIntensity;
        }

        void Update()
        {
            float t = Time.time * speed;
            float k = mode == Mode.Flicker
                ? Mathf.PerlinNoise(m_Seed, t) * 2f - 1f
                : Mathf.Sin(t * 2f * Mathf.PI);
            m_Light.intensity = m_BaseIntensity * (1f + amplitude * k);
        }
    }
}
