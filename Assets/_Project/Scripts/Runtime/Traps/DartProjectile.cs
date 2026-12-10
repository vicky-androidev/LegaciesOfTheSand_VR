using UnityEngine;

namespace Legacies.Traps
{
    /// <summary>Anything that reacts to being hit by a dart (the player rig implements it).</summary>
    public interface IDartTarget
    {
        void OnDartHit(DartProjectile dart, RaycastHit hit);
    }

    /// <summary>
    /// Lightweight dart: no Rigidbody/collider, moves itself and raycasts the segment it travelled each frame
    /// (cheap and tunnelling-proof). Sticks into whatever it hits and disappears after a while.
    /// </summary>
    public class DartProjectile : MonoBehaviour
    {
        [Min(1f)] public float speed = 16f;
        [Min(0.1f)] public float maxLifetime = 3f;
        [Min(0f)] public float stuckLifetime = 4f;
        public LayerMask hitMask = ~0;

        float m_Age;
        bool m_Stuck;

        /// <summary>Sprint 8: the dart stuck into something (hit, true = it hit an IDartTarget, i.e. the player).</summary>
        public event System.Action<DartProjectile, RaycastHit, bool> Stuck;
        public bool IsStuck => m_Stuck;

        void Update()
        {
            if (m_Stuck) return;

            m_Age += Time.deltaTime;
            if (m_Age > maxLifetime) { Destroy(gameObject); return; }

            float step = speed * Time.deltaTime;
            var origin = transform.position;
            var dir = transform.forward;
            if (Physics.Raycast(origin, dir, out var hit, step, hitMask, QueryTriggerInteraction.Ignore))
            {
                transform.position = hit.point - dir * 0.08f;
                Stick(hit);
                return;
            }
            transform.position = origin + dir * step;
        }

        void Stick(RaycastHit hit)
        {
            m_Stuck = true;
            var target = hit.collider.GetComponentInParent<IDartTarget>();
            target?.OnDartHit(this, hit);
            Stuck?.Invoke(this, hit, target != null);
            if (target == null) transform.SetParent(hit.collider.transform, true); // stay in the wall / door
            Destroy(gameObject, target != null ? 0.05f : stuckLifetime);
        }
    }
}
