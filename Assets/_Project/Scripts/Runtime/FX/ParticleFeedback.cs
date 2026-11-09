using UnityEngine;

namespace Legacies.FX
{
    /// <summary>
    /// Sprint 6 – one player-feedback effect made of one or more Particle Systems (the root and/or its children).
    ///  • <see cref="Play"/>  – plays every system of the effect where it stands (sockets, door, dart slits, artifact).
    ///  • <see cref="Stop"/>  – stops emitting, the particles already in the air fade out naturally (no popping).
    ///  • <see cref="Spawn"/> – static helper: a short-lived copy of an effect prefab at any point in the world
    ///    (amulets recalled by the Djed); the copy destroys itself when its particles are gone.
    /// All systems are built by Legacies → Sprint 6 (SanctuaryFeedback): Play On Awake off, World simulation space,
    /// Facing billboards (they do not roll with the head – comfortable in a headset), small particle counts.
    /// Put on the root of an FX prefab.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/FX/Particle Feedback")]
    public class ParticleFeedback : MonoBehaviour
    {
        [Tooltip("Systems of this effect. All Particle Systems on this object and its children if empty.")]
        public ParticleSystem[] systems;

        /// <summary>How many times the effect was played – used by the Play Mode self-test.</summary>
        public int PlayCount { get; private set; }

        public bool IsPlaying
        {
            get
            {
                foreach (var s in Systems()) if (s != null && s.isEmitting) return true;
                return false;
            }
        }

        void Awake() => Systems();

        ParticleSystem[] Systems()
        {
            if (systems == null || systems.Length == 0) systems = GetComponentsInChildren<ParticleSystem>(true);
            return systems;
        }

        [ContextMenu("Debug/Play")]
        public void Play()
        {
            PlayCount++;
            foreach (var s in Systems())
            {
                if (s == null) continue;
                // restart one-shot bursts cleanly, but never clear a loop that is already running
                if (!s.main.loop) s.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (!s.main.loop || !s.isEmitting) s.Play(false);
            }
        }

        /// <summary>Plays the effect at <paramref name="worldPosition"/> (moves this object there first).</summary>
        public void PlayAt(Vector3 worldPosition)
        {
            transform.position = worldPosition;
            Play();
        }

        [ContextMenu("Debug/Stop")]
        public void Stop()
        {
            foreach (var s in Systems())
                if (s != null) s.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>Instantiates <paramref name="prefab"/> at a point, plays it and destroys the copy afterwards.</summary>
        public static ParticleFeedback Spawn(ParticleFeedback prefab, Vector3 position, Quaternion rotation)
        {
            if (prefab == null) return null;
            var fx = Instantiate(prefab, position, rotation);
            fx.Play();
            float life = 0f;
            foreach (var s in fx.Systems())
            {
                if (s == null) continue;
                var m = s.main;
                life = Mathf.Max(life, m.duration + m.startLifetime.constantMax);
            }
            Destroy(fx.gameObject, life + 0.5f);
            return fx;
        }
    }
}
