using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Reusable options panel — works identically from Main Menu and Pause.
    ///
    /// Inspector slots:
    ///   volumeSlider     : Slider  (min 0, max 1)
    ///   volumeValueLabel : TMP_Text showing e.g. "80%"
    ///   sensitivitySlider: Slider  (min 0.1, max 10)
    ///   sensitivityLabel : TMP_Text showing e.g. "1.0"
    ///   backButton       : Button
    ///
    /// The MUSIC VOLUME row is not in the Inspector: it is a copy of the volume row, made in Awake.
    ///
    /// Usage:
    ///   Call Open(onBackCallback) to show the panel.
    ///   The back callback fires when Back is pressed, letting the caller
    ///   decide whether to return to Main Menu or to Pause.
    ///   Panel starts inactive; callers show/hide the parent GameObject.
    /// </summary>
    public class OptionsPanel : MonoBehaviour
    {
        [Header("Volume")]
        [SerializeField] private Slider    volumeSlider;
        [SerializeField] private TMP_Text  volumeValueLabel;

        [Header("Mouse Sensitivity")]
        [SerializeField] private Slider    sensitivitySlider;
        [SerializeField] private TMP_Text  sensitivityLabel;

        [Header("Navigation")]
        [SerializeField] private Button    backButton;

        private Slider        musicSlider;
        private TMP_Text      musicValueLabel;

        private System.Action _onBack;
        private bool          _initialising;  // guard against listener re-entry during init

        // ───────────────────────────────────────────────────────────────────────
        private void Awake()
        {
            AddMusicRow();

            // Configure slider ranges.
            volumeSlider.minValue = UISettings.MinVolume;
            volumeSlider.maxValue = UISettings.MaxVolume;

            musicSlider.minValue = UISettings.MinVolume;
            musicSlider.maxValue = UISettings.MaxVolume;

            sensitivitySlider.minValue = UISettings.MinSensitivity;
            sensitivitySlider.maxValue = UISettings.MaxSensitivity;

            // Wire listeners.
            volumeSlider.onValueChanged.AddListener(OnVolumeSliderChanged);
            musicSlider.onValueChanged.AddListener(OnMusicSliderChanged);
            sensitivitySlider.onValueChanged.AddListener(OnSensitivitySliderChanged);
            backButton.onClick.AddListener(OnBackClicked);
        }

        /// <summary>
        /// Makes room between the volume and the sensitivity rows and puts a copy of the volume row there.
        /// Main Menu and Pause have the same layout, so this works in both without editing the scene or the prefab.
        /// </summary>
        private void AddMusicRow()
        {
            float volumeY = ((RectTransform)volumeSlider.transform).anchoredPosition.y;
            float sensitivityY = ((RectTransform)sensitivitySlider.transform).anchoredPosition.y;
            Vector2 halfRow = new Vector2(0f, (volumeY - sensitivityY) / 2f);

            var toCopy = new List<RectTransform>();
            foreach (Transform child in transform)
            {
                var item = (RectTransform)child;
                float y = item.anchoredPosition.y;
                if (y <= volumeY && y > sensitivityY) toCopy.Add(item);   // label, slider, value and the line under them
                item.anchoredPosition += y >= volumeY ? halfRow : -halfRow;
            }

            foreach (RectTransform item in toCopy)
            {
                RectTransform copy = Instantiate(item, transform);
                copy.name = "Music_" + item.name;

                bool isLine = item.anchoredPosition.y < volumeY;   // it has moved down: its copy goes one row above
                copy.anchoredPosition = item.anchoredPosition + (isLine ? 2f : -2f) * halfRow;

                TMP_Text text = copy.GetComponent<TMP_Text>();
                if (item == volumeSlider.transform) musicSlider = copy.GetComponent<Slider>();
                else if (volumeValueLabel != null && item == volumeValueLabel.transform) musicValueLabel = text;
                else if (text != null) text.text = "MUSIC VOLUME";
            }
        }

        private void OnDestroy()
        {
            volumeSlider.onValueChanged.RemoveListener(OnVolumeSliderChanged);
            musicSlider.onValueChanged.RemoveListener(OnMusicSliderChanged);
            sensitivitySlider.onValueChanged.RemoveListener(OnSensitivitySliderChanged);
            backButton.onClick.RemoveListener(OnBackClicked);
        }

        // ───────────────────────────────────────────────────────────────────────
        /// <summary>Show the panel and register the back callback.</summary>
        public void Open(System.Action onBack)
        {
            _onBack = onBack;
            gameObject.SetActive(true);
            RefreshFromSettings();
            backButton.Select();
        }

        /// <summary>Hide the panel (does NOT call the back callback).</summary>
        public void Close()
        {
            gameObject.SetActive(false);
            UISettings.Save();
        }

        // ───────────────────────────────────────────────────────────────────────
        private void RefreshFromSettings()
        {
            _initialising = true;

            volumeSlider.value      = UISettings.MasterVolume;
            musicSlider.value       = UISettings.MusicVolume;
            sensitivitySlider.value = UISettings.MouseSensitivity;
            UpdateVolumeLabel(volumeValueLabel, UISettings.MasterVolume);
            UpdateVolumeLabel(musicValueLabel, UISettings.MusicVolume);
            UpdateSensitivityLabel(UISettings.MouseSensitivity);

            _initialising = false;
        }

        private void OnVolumeSliderChanged(float value)
        {
            if (_initialising) return;
            UISettings.MasterVolume = value;    // applies immediately via AudioListener.volume
            UpdateVolumeLabel(volumeValueLabel, value);
        }

        private void OnMusicSliderChanged(float value)
        {
            if (_initialising) return;
            UISettings.MusicVolume = value;     // the AudioManager listens to the change
            UpdateVolumeLabel(musicValueLabel, value);
        }

        private void OnSensitivitySliderChanged(float value)
        {
            if (_initialising) return;
            UISettings.MouseSensitivity = value; // fires OnSensitivityChanged for PlayerController adapter
            UpdateSensitivityLabel(value);
        }

        private void OnBackClicked()
        {
            Close();
            _onBack?.Invoke();
        }

        // ───────────────────────────────────────────────────────────────────────
        private static void UpdateVolumeLabel(TMP_Text label, float value)
        {
            if (label != null)
                label.text = Mathf.RoundToInt(value * 100) + "%";
        }

        private void UpdateSensitivityLabel(float value)
        {
            if (sensitivityLabel != null)
                sensitivityLabel.text = value.ToString("0.0");
        }
    }
}
