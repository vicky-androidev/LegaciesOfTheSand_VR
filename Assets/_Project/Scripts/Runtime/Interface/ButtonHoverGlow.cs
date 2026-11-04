using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Legacies.Interface
{
    /// <summary>
    /// Sprint 5 – feedback when the controller ray points at a carved menu button: the inscription brightens from
    /// gold to pale moonlight and the slab rises slightly towards the player. Works with the XR UI Input Module
    /// (ray hover = pointer enter/exit). The frame glow itself is the Button's Color Tint transition.
    /// </summary>
    public class ButtonHoverGlow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public TMP_Text label;
        public Color normalColor = new Color(0.83f, 0.69f, 0.38f, 1f);
        public Color hoverColor = new Color(0.86f, 0.93f, 1f, 1f);
        [Tooltip("How far the slab comes out of the stone on hover (canvas units, 1 = 1 mm at scale 0.001).")]
        public float raise = 8f;
        [Min(1f)] public float hoverScale = 1.03f;

        RectTransform m_Rect;
        Vector3 m_BasePos;
        bool m_Hover;

        void Awake()
        {
            m_Rect = (RectTransform)transform;
            m_BasePos = m_Rect.localPosition;
            if (label == null) label = GetComponentInChildren<TMP_Text>(true);
        }

        public void OnPointerEnter(PointerEventData eventData) => SetHover(true);
        public void OnPointerExit(PointerEventData eventData) => SetHover(false);
        void OnDisable() => SetHover(false);

        void SetHover(bool hover)
        {
            if (m_Rect == null) return;
            m_Hover = hover;
            if (label != null) label.color = hover ? hoverColor : normalColor;
            m_Rect.localScale = Vector3.one * (hover ? hoverScale : 1f);
            m_Rect.localPosition = m_BasePos + (hover ? Vector3.back * raise : Vector3.zero);
        }

        public bool IsHovered => m_Hover;
    }
}
