using TMPro;
using UnityEngine;

namespace Legacies.Interface
{
    /// <summary>
    /// Sprint 5 – keeps a TextMeshPro label in the current language (<see cref="Localization"/>).
    /// Put next to the TMP text and set <see cref="key"/> (e.g. "menu.begin").
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    [DisallowMultipleComponent]
    public class LocalizedText : MonoBehaviour
    {
        public string key;

        TMP_Text m_Text;

        void Awake() => m_Text = GetComponent<TMP_Text>();

        void OnEnable()
        {
            Localization.Changed += Refresh;
            Refresh();
        }

        void OnDisable() => Localization.Changed -= Refresh;

        public void Refresh()
        {
            if (m_Text == null) m_Text = GetComponent<TMP_Text>();
            if (!string.IsNullOrEmpty(key)) m_Text.text = Localization.Get(key);
        }
    }
}
