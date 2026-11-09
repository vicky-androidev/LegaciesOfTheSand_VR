using System.Collections;
using UnityEngine;

namespace Legacies.Atmosphere
{
    /// <summary>
    /// Sprint 6 – the breath of the opened vault. When the monolith door starts to sink, the air that stood sealed for
    /// centuries moves: a wave travels out from the door at <see cref="waveSpeed"/>, and every fire it reaches ducks,
    /// bends away from the door and flares (FireFlicker.Gust → AC_Fire state "Gust"). The fires by the altar react at
    /// once, the corridor torches seconds later.
    /// Hook <see cref="Blow"/> to MonolithDoor.onOpening. Put on Doors/MonolithDoor.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Atmosphere/Air Gust")]
    public class AirGust : MonoBehaviour
    {
        [Tooltip("Where the air comes from (the door slab). This object if empty.")]
        public Transform origin;
        [Tooltip("Fires reached by the gust. Every FireFlicker in the scene if empty.")]
        public FireFlicker[] fires;
        [Tooltip("Speed of the wave of air (m/s).")]
        [Min(0.5f)] public float waveSpeed = 7f;
        [Tooltip("Fires farther than this are not disturbed (m).")]
        [Min(1f)] public float reach = 40f;

        public int BlowCount { get; private set; }

        [ContextMenu("Debug/Blow")]
        public void Blow()
        {
            if (fires == null || fires.Length == 0) fires = FindObjectsByType<FireFlicker>(FindObjectsInactive.Exclude);
            var from = (origin != null ? origin : transform).position;
            BlowCount++;
            foreach (var f in fires)
            {
                if (f == null) continue;
                var away = f.transform.position - from;
                away.y = 0f;
                float dist = away.magnitude;
                if (dist > reach) continue;
                StartCoroutine(GustLater(f, dist / waveSpeed, away));
            }
        }

        static IEnumerator GustLater(FireFlicker fire, float delay, Vector3 direction)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            if (fire != null) fire.Gust(direction);
        }
    }
}
