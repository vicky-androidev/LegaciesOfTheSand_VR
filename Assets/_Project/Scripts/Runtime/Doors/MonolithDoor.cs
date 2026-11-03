using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace Legacies.Doors
{
    /// <summary>
    /// The monolithic basalt door between the puzzle hall and the vault. Locked until <see cref="Open"/> is called
    /// (PuzzleController.onSolved). The slab sinks slowly into the floor – no camera shake, VR-comfortable.
    /// Put on the door root; drag the moving slab into <see cref="slab"/>.
    /// </summary>
    public class MonolithDoor : MonoBehaviour
    {
        [Tooltip("The moving stone slab (child with collider + kinematic Rigidbody).")]
        public Transform slab;

        [Tooltip("Local offset of the slab when fully open (negative Y = sinks into the floor).")]
        public Vector3 openOffset = new Vector3(0f, -4.4f, 0f);

        [Min(0.1f)] public float openDuration = 7f;
        public AnimationCurve easing = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("Feedback (optional)")]
        public AudioSource grindAudio;
        public UnityEvent onOpening = new UnityEvent();
        public UnityEvent onOpened = new UnityEvent();

        Vector3 m_Closed;
        Rigidbody m_Body;

        public bool IsOpening { get; private set; }
        public bool IsOpen { get; private set; }
        /// <summary>0 = closed, 1 = fully open.</summary>
        public float Progress { get; private set; }

        void Awake()
        {
            if (slab == null) slab = transform;
            m_Closed = slab.localPosition;
            m_Body = slab.GetComponent<Rigidbody>();
        }

        [ContextMenu("Debug/Open")]
        public void Open()
        {
            if (IsOpen || IsOpening) return;
            StartCoroutine(OpenRoutine());
        }

        IEnumerator OpenRoutine()
        {
            IsOpening = true;
            onOpening?.Invoke();
            if (grindAudio != null) grindAudio.Play();

            float t = 0f;
            while (t < openDuration)
            {
                t += Time.deltaTime;
                Progress = Mathf.Clamp01(t / openDuration);
                SetSlab(m_Closed + openOffset * easing.Evaluate(Progress));
                yield return null;
            }

            SetSlab(m_Closed + openOffset);
            if (grindAudio != null) grindAudio.Stop();
            IsOpening = false;
            IsOpen = true;
            onOpened?.Invoke();
        }

        void SetSlab(Vector3 localPos)
        {
            if (m_Body != null && m_Body.isKinematic && slab.parent != null)
                m_Body.MovePosition(slab.parent.TransformPoint(localPos));
            slab.localPosition = localPos;
        }
    }
}
