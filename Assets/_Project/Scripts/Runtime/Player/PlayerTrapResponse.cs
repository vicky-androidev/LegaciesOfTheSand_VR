using System.Collections;
using Legacies.Traps;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Legacies.Player
{
    /// <summary>
    /// Put on the XR Origin root (the object with the CharacterController). When a poisoned dart hits the player:
    /// the view closes to dark red via the tunneling vignette (comfortable – no flashes, no camera motion),
    /// the player is teleported back to <see cref="respawnPoint"/> and the view opens again.
    /// </summary>
    public class PlayerTrapResponse : MonoBehaviour, IDartTarget
    {
        public Transform respawnPoint;
        public TeleportationProvider teleportation;
        public TunnelingVignetteController vignette;

        [Min(0f)] public float fadeInTime = 0.3f;
        [Min(0f)] public float holdTime = 0.6f;
        [Min(0f)] public float fadeOutTime = 0.8f;
        public Color poisonColor = new Color(0.18f, 0f, 0f, 1f);

        public UnityEvent onHit = new UnityEvent();

        sealed class FadeProvider : ITunnelingVignetteProvider
        {
            public VignetteParameters vignetteParameters { get; } = new VignetteParameters();
        }

        readonly FadeProvider m_Fade = new FadeProvider();
        bool m_Busy;

        public int HitCount { get; private set; }

        void Awake()
        {
            if (teleportation == null) teleportation = GetComponentInChildren<TeleportationProvider>(true);
            if (vignette == null) vignette = GetComponentInChildren<TunnelingVignetteController>(true);

            var p = m_Fade.vignetteParameters;
            p.apertureSize = 0f;
            p.featheringEffect = 0.1f;
            p.easeInTime = fadeInTime;
            p.easeOutTime = fadeOutTime;
            p.easeOutDelayTime = 0f;
            p.easeInTimeLock = true;
            p.vignetteColor = poisonColor;
            p.vignetteColorBlend = poisonColor;
        }

        public void OnDartHit(DartProjectile dart, RaycastHit hit)
        {
            if (m_Busy) return;
            HitCount++;
            onHit?.Invoke();
            StartCoroutine(HitRoutine());
        }

        IEnumerator HitRoutine()
        {
            m_Busy = true;
            if (vignette != null) vignette.BeginTunnelingVignette(m_Fade);
            yield return new WaitForSeconds(fadeInTime + holdTime);

            if (respawnPoint != null && teleportation != null)
            {
                teleportation.QueueTeleportRequest(new TeleportRequest
                {
                    destinationPosition = respawnPoint.position,
                    destinationRotation = respawnPoint.rotation,
                    matchOrientation = MatchOrientation.TargetUpAndForward,
                    requestTime = Time.time,
                });
            }
            yield return new WaitForSeconds(0.2f);

            if (vignette != null) vignette.EndTunnelingVignette(m_Fade);
            yield return new WaitForSeconds(fadeOutTime);
            m_Busy = false;
        }
    }
}
