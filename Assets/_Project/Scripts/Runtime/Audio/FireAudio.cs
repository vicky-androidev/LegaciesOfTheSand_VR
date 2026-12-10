using UnityEngine;

namespace Legacies.Audio
{
    /// <summary>
    /// Sprint 8 – the crackle of one torch / brazier. Put on the fire's light (the object with FireFlicker) together with
    /// a looping 3D AudioSource (Vefects SFX_Fire*_L).
    /// Ten fires play the same few recordings: started together they would phase into one hollow "comb" sound, so each
    /// one starts at a random point of the loop with a slightly different pitch. Linear roll-off: a fire is silent
    /// beyond a few metres, so the far ones are virtualised by Unity and cost no voice.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Audio/Fire Audio")]
    public class FireAudio : MonoBehaviour
    {
        [Range(0f, 0.2f)] public float pitchJitter = 0.06f;

        void Start()
        {
            var s = GetComponent<AudioSource>();
            if (s.clip == null) return;
            s.pitch *= 1f + Random.Range(-pitchJitter, pitchJitter);
            s.time = Random.Range(0f, s.clip.length * 0.95f);
            if (!s.isPlaying) s.Play();
        }
    }
}
