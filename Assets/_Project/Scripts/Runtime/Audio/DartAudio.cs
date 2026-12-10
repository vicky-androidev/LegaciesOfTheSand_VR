using Legacies.Traps;
using UnityEngine;

namespace Legacies.Audio
{
    /// <summary>
    /// Sprint 8 – sound of one dart (on the Dart prefab, with an AudioSource).
    ///  • spawned → <see cref="whoosh"/> on the dart's own source: the sound flies with the dart, so the player hears it
    ///    come from the wall slit and pass by (a little Doppler makes the pass-by pitch drop);
    ///  • sticks in the wall / door → <see cref="impact"/> at the point of impact (the whoosh is cut);
    ///  • hits the player → <see cref="hitPlayer"/> (optional; falls back to the impact, softer).
    /// </summary>
    [RequireComponent(typeof(DartProjectile))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Audio/Dart Audio")]
    public class DartAudio : MonoBehaviour
    {
        public SoundSet whoosh;
        public SoundSet impact;
        public SoundSet hitPlayer;
        public AudioSource source;

        DartProjectile m_Dart;

        void Awake()
        {
            m_Dart = GetComponent<DartProjectile>();
            if (source == null) source = GetComponent<AudioSource>();
            m_Dart.Stuck += OnStuck;
        }

        void OnDestroy()
        {
            if (m_Dart != null) m_Dart.Stuck -= OnStuck;
        }

        void Start()
        {
            if (whoosh != null) whoosh.PlayOn(source);
        }

        void OnStuck(DartProjectile dart, RaycastHit hit, bool hitTarget)
        {
            if (source != null) source.Stop();
            if (hitTarget)
            {
                if (hitPlayer != null && !hitPlayer.IsEmpty) hitPlayer.PlayAt(hit.point);
                else if (impact != null) impact.PlayAt(hit.point, 0.6f, 0.8f);
            }
            else if (impact != null) impact.PlayAt(hit.point);
        }
    }
}
