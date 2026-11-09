using System.Collections;
using Legacies.Core;
using UnityEngine;
using UnityEngine.Events;

namespace Legacies.Interface
{
    /// <summary>
    /// The end of the sanctuary (taking the Rysunek Pośrednika → GameStateManager.onGameCompleted → <see cref="Play"/>):
    ///  1. <see cref="delay"/> s to see the burst of the Knowledge and read "The Drawing is yours…",
    ///  2. the player is locked (no walking / teleport, HUD hidden) and the view fades to black (<see cref="fadeOut"/> s)
    ///     through a small sphere around the head drawn over everything (shader Legacies/ScreenFade, ZTest Always),
    ///  3. in the black the camera renders only the UI layer on a black background, and the title appears in the void:
    ///     LEGACIES OF THE SAND, the hieroglyph ornament, "The Covenant remembers your name." The title is placed in the
    ///     world (in front of where the player looks at that moment), not glued to the head – the player can look
    ///     around it, which is comfortable in a headset. Everything fades smoothly, no flashes.
    /// A later sprint will continue from here into an end menu (replay / leave the tomb).
    /// Put on Interface/Ending; fadeSphere is a child of the Main Camera, titleCanvas a world-space canvas on layer UI.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Interface/Ending Sequence")]
    public class EndingSequence : MonoBehaviour
    {
        [Header("Scene")]
        public Camera viewCamera;
        [Tooltip("Inside-out sphere around the head with the ScreenFade material (disabled until the ending).")]
        public Renderer fadeSphere;
        public Canvas titleCanvas;
        public CanvasGroup titleGroup;

        [Header("Timing (s)")]
        [Min(0f)] public float delay = 3f;
        [Min(0.1f)] public float fadeOut = 2.5f;
        [Min(0f)] public float holdBlack = 0.8f;
        [Min(0.1f)] public float titleFade = 2.5f;

        [Header("Title")]
        [Tooltip("Distance of the title from the eyes (m).")]
        [Min(0.5f)] public float titleDistance = 2.4f;
        [Tooltip("Physics layer rendered in the black (the title canvas is on it).")]
        public int titleLayer = 5; // UI

        public UnityEvent onFadedToBlack = new UnityEvent();
        public UnityEvent onTitleShown = new UnityEvent();

        static readonly int k_Color = Shader.PropertyToID("_Color");

        public bool IsPlaying { get; private set; }
        public bool IsBlack { get; private set; }
        public bool TitleShown { get; private set; }

        Material m_FadeMaterial;

        void Awake()
        {
            if (fadeSphere != null) fadeSphere.enabled = false;
            if (titleCanvas != null) titleCanvas.gameObject.SetActive(false);
            if (titleGroup != null) titleGroup.alpha = 0f;
        }

        [ContextMenu("Debug/Play Ending")]
        public void Play()
        {
            if (IsPlaying) return;
            IsPlaying = true;
            StartCoroutine(Routine());
        }

        IEnumerator Routine()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            yield return new WaitForSeconds(delay);

            var gsm = GameStateManager.Instance;
            if (gsm != null) gsm.SetPlayerLocked(true);

            // 1) fade to black
            if (fadeSphere != null)
            {
                m_FadeMaterial = fadeSphere.material; // own instance – the asset stays transparent
                fadeSphere.enabled = true;
                for (float t = 0f; t < fadeOut; t += Time.deltaTime)
                {
                    SetFade(Mathf.SmoothStep(0f, 1f, t / fadeOut));
                    yield return null;
                }
                SetFade(1f);
            }

            // 2) only the void remains
            if (viewCamera != null)
            {
                viewCamera.clearFlags = CameraClearFlags.SolidColor;
                viewCamera.backgroundColor = Color.black;
                viewCamera.cullingMask = 1 << titleLayer;
            }
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                if (c != titleCanvas && c.isRootCanvas) c.enabled = false; // HUD, notifications, menu remnants
            if (fadeSphere != null) fadeSphere.enabled = false;
            IsBlack = true;
            onFadedToBlack?.Invoke();
            yield return new WaitForSeconds(holdBlack);

            // 3) the title, in front of where the player looks now
            if (titleCanvas != null && viewCamera != null)
            {
                var head = viewCamera.transform;
                var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
                fwd.Normalize();
                var t = titleCanvas.transform;
                t.position = head.position + fwd * titleDistance + Vector3.up * 0.1f;
                t.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                titleCanvas.worldCamera = viewCamera;
                titleCanvas.gameObject.SetActive(true);
            }
            if (titleGroup != null)
                for (float t = 0f; t < titleFade; t += Time.deltaTime)
                {
                    titleGroup.alpha = Mathf.SmoothStep(0f, 1f, t / titleFade);
                    yield return null;
                }
            if (titleGroup != null) titleGroup.alpha = 1f;
            TitleShown = true;
            Debug.Log("[Ending] LEGACIES OF THE SAND – the end of the sanctuary.");
            onTitleShown?.Invoke();
        }

        void SetFade(float alpha)
        {
            if (m_FadeMaterial != null) m_FadeMaterial.SetColor(k_Color, new Color(0f, 0f, 0f, alpha));
        }

        void OnDestroy()
        {
            if (m_FadeMaterial != null) Destroy(m_FadeMaterial);
        }
    }
}
