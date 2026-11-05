using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Legacies.Lore
{
    /// <summary>Which way the sheet opens: sideways (rolls stand upright in the hand) or downwards (rolls lie across, the sheet hangs).</summary>
    public enum ScrollOrientation { Horizontal, Vertical }

    /// <summary>Lore = atmosphere only. Hint = carries a clue to the puzzle (reinforced edges, wooden rods, blue cord).</summary>
    public enum ScrollKind { Lore, Hint }

    /// <summary>
    /// A papyrus scroll lying in the world that the player can pick up and read.
    ///  • Grip takes it by the "held" roll; the sheet unrolls by itself (horizontal: towards the body – left hand → right,
    ///    right hand → left; vertical: downwards from the hand, like a decree).
    ///  • The other hand can take the free roll: the distance between the hands opens / closes the sheet.
    ///  • Trigger (Activate) while held: roll up / unroll again – to look around without letting go.
    ///  • Let go → it rolls up and falls (a normal physics object, can be put on a table or thrown).
    /// The sheet is a world-space canvas inside a RectMask2D whose size follows <see cref="Openness"/>; text goes into
    /// <see cref="titleText"/> / <see cref="bodyText"/> (empty placeholders for now).
    /// Same gesture as the task scroll (<c>Legacies.Interface.TaskScroll</c>), so the player learns it once.
    /// Put on the scroll root (XRGrabInteractable – select mode Multiple, Instantaneous – + Rigidbody). Built by
    /// Legacies → Lore → Build Lore Scrolls.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    [DisallowMultipleComponent]
    public class LoreScroll : MonoBehaviour
    {
        [Header("Identity")]
        [Tooltip("Unique id, e.g. lore_03 / hint_01 – used later for the text (Localization keys) and save data.")]
        public string scrollId;
        public ScrollKind kind = ScrollKind.Lore;
        public ScrollOrientation orientation = ScrollOrientation.Horizontal;

        [Header("Parts")]
        [Tooltip("Roll the hand holds (stays in place).")]
        public Transform heldRoll;
        [Tooltip("Roll that moves away as the sheet opens.")]
        public Transform freeRoll;
        [Tooltip("Papyrus wound on the free roll – gets thinner as the sheet opens.")]
        public Transform freeWound;
        [Tooltip("Optional cord around the closed scroll (hint scrolls). Hidden while open.")]
        public GameObject tie;
        public Canvas sheetCanvas;
        [Tooltip("RectMask2D window – its size (canvas units) reveals the sheet.")]
        public RectTransform sheetWindow;
        [Tooltip("Fixed-size content inside the window, anchored to the held side.")]
        public RectTransform sheetContent;
        public TMP_Text titleText;
        public TMP_Text bodyText;
        public AudioSource rustle;

        [Header("Dimensions (m)")]
        [Tooltip("Length of the sheet along the opening direction when fully open.")]
        [Min(0.05f)] public float sheetLength = 0.36f;
        [Tooltip("Size of the sheet along the rolls.")]
        [Min(0.05f)] public float sheetBreadth = 0.20f;
        [Tooltip("Distance between the roll centres when closed.")]
        [Min(0f)] public float closedGap = 0.03f;
        [Min(0.002f)] public float woundClosedDiameter = 0.032f;
        [Min(0.002f)] public float woundOpenDiameter = 0.013f;
        [Min(0.05f)] public float unrollTime = 0.6f;
        [Min(0.05f)] public float rollUpTime = 0.35f;

        [Header("Feel")]
        [Range(0f, 1f)] public float hapticAmplitude = 0.25f;
        [Min(0f)] public float hapticDuration = 0.05f;

        [Header("Highlight")]
        [Tooltip("Renderers that light up warmly when a hand points at the closed scroll.")]
        public Renderer[] hoverRenderers;
        public Color hoverColor = new Color(1.00f, 0.78f, 0.45f, 1f);
        [Min(0f)] public float hoverIntensity = 0.9f;
        [Range(0f, 1f)] public float hoverHapticAmplitude = 0.15f;
        [Min(0f)] public float hoverHapticDuration = 0.03f;
        [Tooltip("Renderers that breathe faintly while the scroll lies untouched (the blue cord of hint scrolls).")]
        public Renderer[] idleGlowRenderers;
        public Color idleGlowColor = new Color(0.30f, 0.55f, 1.00f, 1f);
        [Min(0f)] public float idleGlowIntensity = 0.45f;
        [Min(0f)] public float breatheSpeed = 0.5f;

        [Header("Events")]
        [Tooltip("The first time the sheet is fully open (e.g. update the objective after reading a hint).")]
        public UnityEvent onFirstRead;
        public UnityEvent onOpened;
        public UnityEvent onClosed;

        /// <summary>Raised for any scroll the first time it is read (HUD / journal can listen without scene links).</summary>
        public static event Action<LoreScroll> AnyScrollRead;

        public float Openness { get; private set; }
        public bool IsHeld => HandCount() > 0;
        public bool HasBeenRead { get; private set; }

        static readonly int k_Emission = Shader.PropertyToID("_EmissionColor");

        XRGrabInteractable m_Grab;
        MaterialPropertyBlock m_Block;
        float m_Dir = 1f;           // horizontal: +1 opens to local +X, -1 to -X
        bool m_RolledByTrigger;
        bool m_WasOpen;
        float m_Hover, m_Idle, m_Phase;
        float m_UnitsPerMetre = 2000f;

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            m_Block = new MaterialPropertyBlock();
            m_Phase = UnityEngine.Random.value * 10f;
            if (sheetCanvas != null && sheetCanvas.transform.localScale.x > 1e-6f)
                m_UnitsPerMetre = 1f / sheetCanvas.transform.localScale.x;

            m_Grab.selectEntered.AddListener(OnSelectEntered);
            m_Grab.activated.AddListener(OnActivated);
            m_Grab.hoverEntered.AddListener(OnHoverEntered);
            ApplyOpenness(0f);
        }

        void Start()
        {
            // The player's body must not bump into (or be blocked by) a scroll in their own hand
            foreach (var cc in FindObjectsByType<CharacterController>(FindObjectsInactive.Exclude))
                foreach (var c in GetComponentsInChildren<Collider>(true))
                    Physics.IgnoreCollision(cc, c, true);
        }

        void OnDestroy()
        {
            if (m_Grab == null) return;
            m_Grab.selectEntered.RemoveListener(OnSelectEntered);
            m_Grab.activated.RemoveListener(OnActivated);
            m_Grab.hoverEntered.RemoveListener(OnHoverEntered);
        }

        void Update()
        {
            int hands = HandCount();
            float target = 0f;
            if (hands >= 2)
                target = Mathf.Clamp01((Vector3.Distance(HandAttach(0), HandAttach(1)) - closedGap) / sheetLength);
            else if (hands == 1 && !m_RolledByTrigger)
                target = 1f;

            if (hands >= 2)
                Openness = Mathf.Lerp(Openness, target, 1f - Mathf.Exp(-14f * Time.deltaTime));
            else
                Openness = Mathf.MoveTowards(Openness, target, Time.deltaTime / (target > Openness ? unrollTime : rollUpTime));
            ApplyOpenness(Openness);

            bool open = Openness > 0.97f;
            if (open && !m_WasOpen)
            {
                onOpened?.Invoke();
                if (!HasBeenRead)
                {
                    HasBeenRead = true;
                    onFirstRead?.Invoke();
                    AnyScrollRead?.Invoke(this);
                }
            }
            else if (!open && m_WasOpen && Openness < 0.03f) { m_WasOpen = false; onClosed?.Invoke(); }
            if (open) m_WasOpen = true;

            UpdateHighlight();
        }

        // ------------------------------------------------------------------ public

        /// <summary>Puts text on the sheet (empty strings leave a blank papyrus).</summary>
        public void SetText(string title, string body)
        {
            if (titleText != null) titleText.text = title ?? string.Empty;
            if (bodyText != null) bodyText.text = body ?? string.Empty;
        }

        // ------------------------------------------------------------------ interaction events

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            if (args.interactorObject is XRSocketInteractor) return;
            if (HandCount() == 1)
            {
                m_RolledByTrigger = false;
                // Horizontal: always open towards the body
                if (args.interactorObject is XRBaseInteractor hand)
                    m_Dir = hand.handedness == InteractorHandedness.Right ? -1f : 1f;
                if (rustle != null) rustle.Play();
            }
            if (args.interactorObject is XRBaseInputInteractor input) input.SendHapticImpulse(hapticAmplitude, hapticDuration);
        }

        void OnHoverEntered(HoverEnterEventArgs args)
        {
            // A short tick when the ray / hand finds a scroll lying in the world
            if (IsHeld || !(args.interactorObject is XRBaseInputInteractor hand)) return;
            hand.SendHapticImpulse(hoverHapticAmplitude, hoverHapticDuration);
        }

        void OnActivated(ActivateEventArgs args)
        {
            if (HandCount() != 1) return; // with two hands the distance decides
            m_RolledByTrigger = !m_RolledByTrigger;
            if (rustle != null) rustle.Play();
        }

        // ------------------------------------------------------------------ internals

        void ApplyOpenness(float open)
        {
            float e = Mathf.SmoothStep(0f, 1f, open);
            float reach = closedGap + sheetLength * e;               // distance between the roll centres (m)
            bool vertical = orientation == ScrollOrientation.Vertical;
            Vector3 axis = vertical ? Vector3.down : Vector3.right * m_Dir;

            Vector3 origin = heldRoll != null ? heldRoll.localPosition : Vector3.zero;
            if (freeRoll != null) freeRoll.localPosition = origin + axis * reach;
            if (freeWound != null)
            {
                float d = Mathf.Lerp(woundClosedDiameter, woundOpenDiameter, e);
                var s = freeWound.localScale;
                freeWound.localScale = new Vector3(d, s.y, d);
            }
            if (tie != null) tie.SetActive(e < 0.04f);

            if (sheetCanvas == null) return;
            sheetCanvas.enabled = e > 0.004f;                       // closed scrolls cost nothing to render
            var rt = (RectTransform)sheetCanvas.transform;
            Vector2 side = vertical ? new Vector2(0.5f, 1f) : new Vector2(m_Dir > 0f ? 0f : 1f, 0.5f);
            rt.pivot = side;
            rt.localPosition = new Vector3(origin.x, origin.y, rt.localPosition.z);

            float along = reach * m_UnitsPerMetre;
            float breadth = sheetBreadth * m_UnitsPerMetre;
            float full = (closedGap + sheetLength) * m_UnitsPerMetre;
            rt.sizeDelta = vertical ? new Vector2(breadth, full) : new Vector2(full, breadth);
            if (sheetWindow != null)
            {
                sheetWindow.anchorMin = sheetWindow.anchorMax = sheetWindow.pivot = side;
                sheetWindow.anchoredPosition = Vector2.zero;
                sheetWindow.sizeDelta = vertical ? new Vector2(breadth, along) : new Vector2(along, breadth);
            }
            if (sheetContent != null)
            {
                sheetContent.anchorMin = sheetContent.anchorMax = sheetContent.pivot = side;
                sheetContent.anchoredPosition = Vector2.zero;
                sheetContent.sizeDelta = rt.sizeDelta;
            }
        }

        void UpdateHighlight()
        {
            bool held = IsHeld;
            float hoverGoal = !held && IsHoveredByHand() ? hoverIntensity : 0f;
            float idleGoal = !held && Openness < 0.05f
                ? idleGlowIntensity * (0.7f + 0.3f * Mathf.Sin(Time.time * breatheSpeed * Mathf.PI * 2f + m_Phase))
                : 0f;
            float k = Time.deltaTime * 8f;
            float hover = Mathf.MoveTowards(m_Hover, hoverGoal, k);
            float idle = Mathf.MoveTowards(m_Idle, idleGoal, k);
            if (Mathf.Approximately(hover, m_Hover) && Mathf.Approximately(idle, m_Idle) && hover == 0f && idle == 0f) return;
            m_Hover = hover; m_Idle = idle;

            if (hoverRenderers != null)
                foreach (var r in hoverRenderers) SetEmission(r, hoverColor * m_Hover);
            if (idleGlowRenderers != null)
                foreach (var r in idleGlowRenderers) SetEmission(r, idleGlowColor * m_Idle + hoverColor * m_Hover);
        }

        void SetEmission(Renderer r, Color c)
        {
            if (r == null) return;
            r.GetPropertyBlock(m_Block);
            m_Block.SetColor(k_Emission, c);
            r.SetPropertyBlock(m_Block);
        }

        bool IsHoveredByHand()
        {
            if (!m_Grab.isHovered) return false;
            foreach (var i in m_Grab.interactorsHovering)
                if (!(i is XRSocketInteractor)) return true;
            return false;
        }

        int HandCount()
        {
            if (m_Grab == null) return 0;
            int n = 0;
            foreach (var i in m_Grab.interactorsSelecting)
                if (!(i is XRSocketInteractor)) n++;
            return n;
        }

        Vector3 HandAttach(int index)
        {
            int n = 0;
            foreach (var i in m_Grab.interactorsSelecting)
            {
                if (i is XRSocketInteractor) continue;
                if (n++ == index) return i.GetAttachTransform(m_Grab).position;
            }
            return transform.position;
        }
    }
}
