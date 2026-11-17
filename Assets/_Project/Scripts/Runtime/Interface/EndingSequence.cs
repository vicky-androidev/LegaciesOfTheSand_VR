using System.Collections;
using Legacies.Animations;
using Legacies.Core;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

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
    ///  4. The controllers stay usable in the void (17.11): their models, rays and reticles (everything under the XR rig)
    ///     are moved to the title layer, so the camera still draws them. The Rysunek leaves the hand (a Near-Far
    ///     interactor shows no ray while holding something) and goes back to its pedestal in the vault.
    ///     While the view is black the player is carried to an empty place high above the sanctuary
    ///     (<see cref="voidPosition"/>, an invisible floor under the feet): the walls and the statue are not drawn in the
    ///     void, but their colliders would still stop the rays in front of the title's buttons (Btn_Exit → QuitGame).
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

        [Header("Void")]
        [Tooltip("Where the player stands during the title – far from every collider of the level.")]
        public Vector3 voidPosition = new Vector3(0f, 80f, 0f);

        public UnityEvent onFadedToBlack = new UnityEvent();
        public UnityEvent onTitleShown = new UnityEvent();

        static readonly int k_Color = Shader.PropertyToID("_Color");

        public bool IsPlaying { get; private set; }
        public bool IsBlack { get; private set; }
        public bool TitleShown { get; private set; }

        Material m_FadeMaterial;
        XRGrabInteractable m_Artifact;
        Transform m_ArtifactParent;
        Vector3 m_ArtifactLocalPos, m_ArtifactLocalScale;
        Quaternion m_ArtifactLocalRot;

        void Start()
        {
            var lev = FindFirstObjectByType<ArtifactLevitation>();
            m_Artifact = lev != null ? lev.artifact : null;
            if (m_Artifact == null) return;
            var t = m_Artifact.transform; // its resting pose on the pedestal (Artifact_Levitation/Float/Spin)
            m_ArtifactParent = t.parent;
            m_ArtifactLocalPos = t.localPosition;
            m_ArtifactLocalRot = t.localRotation;
            m_ArtifactLocalScale = t.localScale;
        }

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
            ReturnArtifact();
            KeepHandsVisible();
            MoveToVoid();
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

        /// <summary>
        /// Lets go of the Rysunek (frees the hand's ray) and moves every renderer of the XR rig (controller models, ray
        /// lines, reticles) – and of the Rysunek itself – to <see cref="titleLayer"/>, the only layer drawn in the void.
        /// Layers only decide what the camera draws here; XRI interactions use interaction layers, so nothing else changes.
        /// </summary>
        void KeepHandsVisible()
        {
            if (viewCamera != null) MoveToTitleLayer(viewCamera.transform.root);
        }

        /// <summary>The Drawing leaves the hand and rests on its pedestal in the vault again.</summary>
        void ReturnArtifact()
        {
            if (m_Artifact == null) return;
            if (m_Artifact.isSelected && m_Artifact.interactionManager != null)
                m_Artifact.interactionManager.CancelInteractableSelection((IXRSelectInteractable)m_Artifact);
            var t = m_Artifact.transform;
            if (m_ArtifactParent != null) t.SetParent(m_ArtifactParent, false);
            t.localPosition = m_ArtifactLocalPos;
            t.localRotation = m_ArtifactLocalRot;
            t.localScale = m_ArtifactLocalScale;
            var body = m_Artifact.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
        }

        /// <summary>Carries the rig (unseen, the view is black) to <see cref="voidPosition"/> onto an invisible floor.</summary>
        void MoveToVoid()
        {
            var origin = viewCamera != null ? viewCamera.GetComponentInParent<XROrigin>() : FindFirstObjectByType<XROrigin>();
            if (origin == null) return;

            var floor = new GameObject("EndingVoidFloor").AddComponent<BoxCollider>();
            floor.transform.position = voidPosition + Vector3.down * 0.5f;
            floor.size = new Vector3(30f, 1f, 30f); // under the feet only: the rays towards the title pass above it

            var cc = origin.GetComponent<CharacterController>();
            bool ccWasOn = cc != null && cc.enabled;
            if (cc != null) cc.enabled = false; // a CharacterController would undo a direct move
            origin.transform.position = voidPosition;
            if (cc != null) cc.enabled = ccWasOn;
            Physics.SyncTransforms();
        }

        void MoveToTitleLayer(Transform root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (r != fadeSphere) r.gameObject.layer = titleLayer;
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
