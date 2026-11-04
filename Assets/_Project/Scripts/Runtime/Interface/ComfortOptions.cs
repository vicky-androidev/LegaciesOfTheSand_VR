using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace Legacies.Interface
{
    /// <summary>
    /// Sprint 5 – Settings panel of the start menu: snap turn step (30 / 45 / 90°), comfort vignette on/off and
    /// the language (English / Polish). Saved in PlayerPrefs. Lives on the always-active MainMenu root, so saved
    /// settings are applied at start even if the panel is never opened.
    /// </summary>
    public class ComfortOptions : MonoBehaviour
    {
        [Header("Rig")]
        public SnapTurnProvider snapTurn;
        [Tooltip("XR Origin → Main Camera → TunnelingVignette. Only the locomotion entries are switched – the poison vignette of the dart trap keeps working.")]
        public TunnelingVignetteController vignette;

        [Header("UI")]
        public Button turnButton;
        public TMP_Text turnLabel;
        public Button vignetteButton;
        public TMP_Text vignetteLabel;
        public Button languageButton;
        public TMP_Text languageLabel;

        public float[] turnAngles = { 30f, 45f, 90f };

        const string k_TurnKey = "legacies.turnAngleIndex";
        const string k_VignetteKey = "legacies.vignette";

        int m_TurnIndex;
        bool m_Vignette;

        public float TurnAngle => turnAngles[Mathf.Clamp(m_TurnIndex, 0, turnAngles.Length - 1)];
        public bool VignetteOn => m_Vignette;

        void Awake()
        {
            m_TurnIndex = PlayerPrefs.GetInt(k_TurnKey, 1); // 45° (Sprint 4 default)
            m_Vignette = PlayerPrefs.GetInt(k_VignetteKey, 1) == 1;
            if (turnButton != null) turnButton.onClick.AddListener(CycleTurnAngle);
            if (vignetteButton != null) vignetteButton.onClick.AddListener(ToggleVignette);
            if (languageButton != null) languageButton.onClick.AddListener(Localization.Next);
            Localization.Changed += Relabel;
            Apply();
        }

        void OnDestroy() => Localization.Changed -= Relabel;

        public void CycleTurnAngle()
        {
            m_TurnIndex = (m_TurnIndex + 1) % turnAngles.Length;
            PlayerPrefs.SetInt(k_TurnKey, m_TurnIndex);
            Apply();
        }

        public void ToggleVignette()
        {
            m_Vignette = !m_Vignette;
            PlayerPrefs.SetInt(k_VignetteKey, m_Vignette ? 1 : 0);
            Apply();
        }

        void Apply()
        {
            m_TurnIndex = Mathf.Clamp(m_TurnIndex, 0, turnAngles.Length - 1);
            if (snapTurn != null) snapTurn.turnAmount = TurnAngle;
            if (vignette != null)
                foreach (var entry in vignette.locomotionVignetteProviders)
                    if (entry != null) entry.enabled = m_Vignette;
            Relabel();
        }

        void Relabel()
        {
            if (turnLabel != null) turnLabel.text = Localization.Format("settings.turn", TurnAngle.ToString("0"));
            if (vignetteLabel != null) vignetteLabel.text = Localization.Get(m_Vignette ? "settings.vignette.on" : "settings.vignette.off");
            if (languageLabel != null) languageLabel.text = Localization.Get("settings.language");
        }
    }
}
