using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Legacies.Traps
{
    /// <summary>
    /// Skyrim-style dart trap: after a short wind-up (grinding sound = the player's cue) it fires several
    /// volleys of darts from random <see cref="DartSlot"/>s in the walls. Hook <see cref="Fire"/> to
    /// PuzzleController.onMistake.
    /// </summary>
    public class DartTrap : MonoBehaviour
    {
        public DartSlot[] slots;
        public DartProjectile dartPrefab;

        [Header("Timing")]
        [Min(0f)] public float windUp = 0.6f;
        [Min(1)] public int volleys = 3;
        [Min(1)] public int dartsPerVolley = 4;
        [Min(0f)] public float volleyInterval = 0.3f;

        [Header("Aiming")]
        [Tooltip("Aim at the player's chest instead of straight out of the slot.")]
        public bool aimAtPlayer = true;
        [Range(0f, 15f)] public float spreadDegrees = 3f;
        [Tooltip("Aim point offset below the HMD (chest height).")]
        public float aimBelowHead = 0.35f;

        [Header("Feedback (optional)")]
        public AudioSource windUpAudio;
        public AudioSource fireAudio;
        public UnityEvent onFire = new UnityEvent();

        /// <summary>Sprint 8: the mechanism starts (windUp seconds before the first volley) – DartTrapAudio listens.</summary>
        public event Action WindUpStarted;
        /// <summary>Sprint 8: a dart has left its slit.</summary>
        public event Action<DartSlot, DartProjectile> DartLaunched;

        bool m_Firing;
        public int DartsFired { get; private set; }
        public bool IsFiring => m_Firing;

        void Awake()
        {
            if (slots == null || slots.Length == 0) slots = GetComponentsInChildren<DartSlot>(true);
        }

        [ContextMenu("Debug/Fire")]
        public void Fire()
        {
            if (m_Firing || dartPrefab == null || slots == null || slots.Length == 0) return;
            StartCoroutine(FireRoutine());
        }

        IEnumerator FireRoutine()
        {
            m_Firing = true;
            if (windUpAudio != null) windUpAudio.Play();
            WindUpStarted?.Invoke();
            yield return new WaitForSeconds(windUp);
            onFire?.Invoke();

            var pool = new List<DartSlot>(slots);
            for (int v = 0; v < volleys; v++)
            {
                if (fireAudio != null) fireAudio.Play();
                Shuffle(pool);
                for (int i = 0; i < Mathf.Min(dartsPerVolley, pool.Count); i++) Launch(pool[i]);
                yield return new WaitForSeconds(volleyInterval);
            }
            m_Firing = false;
        }

        void Launch(DartSlot slot)
        {
            if (slot == null) return;
            var from = slot.spawnPoint != null ? slot.spawnPoint : slot.transform;
            var dir = from.forward;

            var cam = Camera.main;
            if (aimAtPlayer && cam != null)
            {
                var target = cam.transform.position - Vector3.up * aimBelowHead;
                var toTarget = target - from.position;
                // only aim if the player is in front of the slot (never shoot backwards through the wall)
                if (Vector3.Dot(toTarget, from.forward) > 0f) dir = toTarget.normalized;
            }
            dir = Quaternion.Euler(UnityEngine.Random.Range(-spreadDegrees, spreadDegrees), UnityEngine.Random.Range(-spreadDegrees, spreadDegrees), 0f) * dir;

            var dart = Instantiate(dartPrefab, from.position, Quaternion.LookRotation(dir));
            DartsFired++;
            DartLaunched?.Invoke(slot, dart);
        }

        static void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
