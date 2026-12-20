using System;
using LearningExperienceEngine.DataModel;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MirageXR
{
    public class PostItEditorSpatialView : EditorSpatialView
    {
        public class IntHolder : ObjectHolder<int> { }

        private const int DefaultFontSize = 18;
        private const int MinFontSize = 5;
        private const int MaxFontSize = 50;
        private const bool DefaultBillboardedValue = true;
        private static readonly Color DefaultPostItColor = new Color(1f, 0.96f, 0.62f, 1f);

        [SerializeField] private TMP_InputField _inputField;
        [SerializeField] private Toggle _toggleBillboard;
        [SerializeField] private TMP_Text _previewText;
        [SerializeField] private Image _previewBackground;
        [SerializeField] private TMP_Text _exampleLabel;
        [SerializeField] private TMP_Text _examplePlaceholderLabel;
        [SerializeField] private Image _exampleLabelBackground;
        [SerializeField] private Button _btnIncreaseFontSize;
        [SerializeField] private Button _btnDecreaseFontSize;
        [SerializeField] private Button _fontSizeButton;
        [SerializeField] private Button _fontColorButton;
        [SerializeField] private Button _backgroundColorButton;
        [SerializeField] private Image _fontColourButtonImage;
        [SerializeField] private Image _backgroundColourButtonImage;
        [SerializeField] private TMP_Text _txtFontSize;
        [SerializeField] private TMP_Text _fontSizeText;
        [Space]
        [Header("Font Settings")]
        [SerializeField] private GameObject settingsPanel;
        [SerializeField] private Button buttonCloseSettings;
        [SerializeField] private Toggle toggleSettingsFontSize;
        [SerializeField] private Toggle toggleSettingsFontColor;
        [SerializeField] private Toggle toggleSettingsBackgroundColor;
        [SerializeField] private GameObject panelSettingsFontSize;
        [SerializeField] private GameObject panelSettingsFontColor;
        [SerializeField] private GameObject panelSettingsBackgroundColor;
        [SerializeField] private Transform containerSettingsFontColor;
        [SerializeField] private Transform containerSettingsBackgroundColor;
        [SerializeField] private GameObject itemSettingsFontColorPrefab;
        [SerializeField] private GameObject itemSettingsBackgroundColorPrefab;
        [SerializeField] private ClampedScrollRect clampedScrollRectFontSize;
        [SerializeField] private Transform clampedScrollRectTemplateFontSize;
        [SerializeField] private Color[] _colors;
        [Space]
        [SerializeField] private Button[] _colorButtons;
        [SerializeField] private Color[] _presetColors = new Color[]
        {
            new Color(1.0f, 0.96f, 0.62f), // Yellow
            new Color(1.0f, 0.80f, 0.82f), // Pink
            new Color(0.73f, 0.87f, 0.98f), // Blue
            new Color(0.78f, 0.90f, 0.79f), // Green
            new Color(1.0f, 0.88f, 0.70f)  // Orange
        };

        private string _text = string.Empty;
        private Color _colorBackground = DefaultPostItColor;
        private Color _colorFont = Color.black;
        private int _fontSize = DefaultFontSize;
        private bool _isBillboarded = DefaultBillboardedValue;
        private Content<PostItContentData> _contentPostIt;

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);

            _contentPostIt = Content as Content<PostItContentData>;
            if (_contentPostIt?.ContentData != null)
            {
                _text = _contentPostIt.ContentData.Text ?? string.Empty;
                _colorBackground = _contentPostIt.ContentData.BackgroundColor;
                _colorFont = _contentPostIt.ContentData.FontColor;
                _fontSize = _contentPostIt.ContentData.FontSize > 0 ? _contentPostIt.ContentData.FontSize : DefaultFontSize;
                _isBillboarded = _contentPostIt.ContentData.IsBillboarded;
            }
            else
            {
                _text = string.Empty;
                _colorBackground = DefaultPostItColor;
                _colorFont = Color.black;
                _fontSize = DefaultFontSize;
                _isBillboarded = DefaultBillboardedValue;
            }

            if (_inputField != null)
            {
                _inputField.SetTextWithoutNotify(_text);
                _inputField.onValueChanged.AddListener(OnTextChanged);
            }

            if (_toggleBillboard != null)
            {
                _toggleBillboard.SetIsOnWithoutNotify(_isBillboarded);
                _toggleBillboard.onValueChanged.AddListener(val => _isBillboarded = val);
            }

            if (_btnIncreaseFontSize != null)
            {
                _btnIncreaseFontSize.onClick.AddListener(() => ChangeFontSize(2));
            }

            if (_btnDecreaseFontSize != null)
            {
                _btnDecreaseFontSize.onClick.AddListener(() => ChangeFontSize(-2));
            }

            if (settingsPanel != null)
            {
                settingsPanel.SetActive(false);
            }

            if (buttonCloseSettings != null)
            {
                buttonCloseSettings.onClick.AddListener(() =>
                {
                    if (settingsPanel != null) settingsPanel.SetActive(false);
                });
            }

            if (_fontSizeButton != null)
            {
                _fontSizeButton.onClick.AddListener(() => OpenSettingsPanel(toggleSettingsFontSize));
            }

            if (_fontColorButton != null)
            {
                _fontColorButton.onClick.AddListener(() => OpenSettingsPanel(toggleSettingsFontColor));
            }

            if (_backgroundColorButton != null)
            {
                _backgroundColorButton.onClick.AddListener(() => OpenSettingsPanel(toggleSettingsBackgroundColor));
            }

            if (panelSettingsFontSize != null) panelSettingsFontSize.SetActive(true);
            if (panelSettingsFontColor != null) panelSettingsFontColor.SetActive(false);
            if (panelSettingsBackgroundColor != null) panelSettingsBackgroundColor.SetActive(false);

            if (toggleSettingsFontSize != null && panelSettingsFontSize != null)
            {
                toggleSettingsFontSize.onValueChanged.AddListener(panelSettingsFontSize.SetActive);
            }

            if (toggleSettingsFontColor != null)
            {
                toggleSettingsFontColor.onValueChanged.AddListener(OnToggleSettingsFontColorValueChanged);
            }

            if (toggleSettingsBackgroundColor != null)
            {
                toggleSettingsBackgroundColor.onValueChanged.AddListener(OnToggleSettingsBackgroundColorValueChanged);
            }

            if (_colors != null && _colors.Length > 0)
            {
                if (itemSettingsFontColorPrefab != null && containerSettingsFontColor != null)
                {
                    InitColorsPicker(_colors, itemSettingsFontColorPrefab, containerSettingsFontColor, OnFontColorValueChanged);
                }

                if (itemSettingsBackgroundColorPrefab != null && containerSettingsBackgroundColor != null)
                {
                    InitColorsPicker(_colors, itemSettingsBackgroundColorPrefab, containerSettingsBackgroundColor, OnBackgroundColorValueChanged);
                }
            }

            InitSettingsClampedScrollRect();

            if (_colorButtons != null && _presetColors != null)
            {
                for (int i = 0; i < _colorButtons.Length && i < _presetColors.Length; i++)
                {
                    int index = i;
                    _colorButtons[i].onClick.AddListener(() => SetBackgroundColor(_presetColors[index]));
                }
            }

            UpdatePreview();
            if (clampedScrollRectFontSize != null)
            {
                clampedScrollRectFontSize.SetCurrentItem(Mathf.Clamp(_fontSize - MinFontSize, 0, MaxFontSize - MinFontSize));
            }
        }

        private void OpenSettingsPanel(Toggle targetToggle)
        {
            if (settingsPanel != null)
            {
                settingsPanel.SetActive(true);
            }

            if (targetToggle != null)
            {
                targetToggle.isOn = true;
            }
        }

        private void OnToggleSettingsFontColorValueChanged(bool value)
        {
            if (panelSettingsFontColor != null)
            {
                panelSettingsFontColor.SetActive(value);
            }

            if (value && containerSettingsFontColor != null)
            {
                foreach (Transform item in containerSettingsFontColor)
                {
                    var toggle = item.GetComponent<Toggle>();
                    if (toggle != null && toggle.targetGraphic != null && toggle.targetGraphic.color == _colorFont)
                    {
                        toggle.isOn = true;
                        break;
                    }
                }
            }
        }

        private void OnToggleSettingsBackgroundColorValueChanged(bool value)
        {
            if (panelSettingsBackgroundColor != null)
            {
                panelSettingsBackgroundColor.SetActive(value);
            }

            if (value && containerSettingsBackgroundColor != null)
            {
                foreach (Transform item in containerSettingsBackgroundColor)
                {
                    var toggle = item.GetComponent<Toggle>();
                    if (toggle != null && toggle.targetGraphic != null && toggle.targetGraphic.color == _colorBackground)
                    {
                        toggle.isOn = true;
                        break;
                    }
                }
            }
        }

        private void OnFontColorValueChanged(bool value, Toggle toggle)
        {
            if (value && toggle.targetGraphic != null)
            {
                _colorFont = toggle.targetGraphic.color;
            }

            if (toggle.targetGraphic is Image targetImage) targetImage.maskable = !value;
            if (toggle.graphic is Image graphicImage) graphicImage.maskable = !value;

            UpdatePreview();
        }

        private void OnBackgroundColorValueChanged(bool value, Toggle toggle)
        {
            if (value && toggle.targetGraphic != null)
            {
                _colorBackground = toggle.targetGraphic.color;
            }

            if (toggle.targetGraphic is Image targetImage) targetImage.maskable = !value;
            if (toggle.graphic is Image graphicImage) graphicImage.maskable = !value;

            UpdatePreview();
        }

        private static void InitColorsPicker(Color[] colors, GameObject prefab, Transform contentHolder, UnityAction<bool, Toggle> onValueChanged)
        {
            foreach (var color in colors)
            {
                var item = Instantiate(prefab, contentHolder);
                item.SetActive(true);
                var toggle = item.GetComponent<Toggle>();
                if (toggle == null)
                {
                    continue;
                }

                toggle.onValueChanged.AddListener(value => onValueChanged(value, toggle));
                if (toggle.targetGraphic != null)
                {
                    toggle.targetGraphic.color = color;
                    if (toggle.targetGraphic is Image targetImage) targetImage.maskable = true;
                }
                if (toggle.graphic is Image graphicImage) graphicImage.maskable = true;
            }
        }

        private void InitSettingsClampedScrollRect()
        {
            if (clampedScrollRectFontSize == null || clampedScrollRectTemplateFontSize == null)
            {
                return;
            }

            for (int i = 0; i <= MaxFontSize - MinFontSize; i++)
            {
                var obj = Instantiate(clampedScrollRectTemplateFontSize, clampedScrollRectFontSize.content, false);
                obj.gameObject.name = (i + MinFontSize).ToString();
                obj.gameObject.SetActive(true);
                obj.gameObject.AddComponent<IntHolder>().item = i + MinFontSize;
                var text = obj.GetComponentInChildren<TMP_Text>();
                if (text != null)
                {
                    text.text = (i + MinFontSize).ToString();
                }

                if (i + MinFontSize == _fontSize)
                {
                    clampedScrollRectFontSize.currentItemIndex = i;
                }
            }

            clampedScrollRectFontSize.onItemChanged.AddListener(rectTransform =>
            {
                var holder = rectTransform.GetComponent<IntHolder>();
                if (holder == null)
                {
                    return;
                }

                _fontSize = holder.item;
                UpdatePreview();
                if (_inputField != null)
                {
                    LayoutRebuilder.MarkLayoutForRebuild((RectTransform)_inputField.transform);
                }
            });
        }

        private void OnTextChanged(string newText)
        {
            _text = newText;
            UpdatePreview();
            if (_inputField != null)
            {
                LayoutRebuilder.MarkLayoutForRebuild((RectTransform)_inputField.transform);
            }
        }

        private void ChangeFontSize(int delta)
        {
            _fontSize = Mathf.Clamp(_fontSize + delta, MinFontSize, MaxFontSize);
            UpdatePreview();
        }

        private void SetBackgroundColor(Color color)
        {
            _colorBackground = color;
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            var displayText = string.IsNullOrEmpty(_text) ? "Write a note..." : _text;
            if (_previewText != null)
            {
                _previewText.text = displayText;
                _previewText.fontSize = _fontSize;
                _previewText.color = _colorFont;
            }
            if (_exampleLabel != null)
            {
                if (_inputField == null || _exampleLabel != _inputField.textComponent)
                {
                    _exampleLabel.text = displayText;
                }
                _exampleLabel.fontSize = _fontSize;
                _exampleLabel.color = _colorFont;
            }
            if (_examplePlaceholderLabel != null)
            {
                _examplePlaceholderLabel.color = _colorFont;
                _examplePlaceholderLabel.fontSize = _fontSize;
            }

            if (_previewBackground != null)
            {
                _previewBackground.color = _colorBackground;
            }
            if (_exampleLabelBackground != null)
            {
                _exampleLabelBackground.color = _colorBackground;
            }
            if (_fontColourButtonImage != null)
            {
                _fontColourButtonImage.color = _colorFont;
            }
            if (_backgroundColourButtonImage != null)
            {
                _backgroundColourButtonImage.color = _colorBackground;
            }

            if (_txtFontSize != null)
            {
                _txtFontSize.text = _fontSize.ToString();
            }
            if (_fontSizeText != null)
            {
                _fontSizeText.text = _fontSize.ToString();
            }
        }

        protected override void OnAccept()
        {
            if (string.IsNullOrWhiteSpace(_text))
            {
                Toast.Instance?.Show("Please enter text for the note.");
                return;
            }

            var prevLabelPosition = _contentPostIt?.ContentData?.LabelPosition ?? Vector3.zero;
            var prevLocation = _contentPostIt?.Location;

            var content = CreateContent<PostItContentData>(ContentType.PostIt);
            if (content == null)
            {
                return;
            }

            content.ContentData.Text = _text;
            content.ContentData.BackgroundColor = _colorBackground;
            content.ContentData.FontColor = _colorFont;
            content.ContentData.FontSize = _fontSize;
            content.ContentData.IsBillboarded = _isBillboarded;
            content.ContentData.LabelPosition = prevLabelPosition;

            if (IsContentUpdate && prevLocation != null)
            {
                content.Location = prevLocation;
            }
            else
            {
                content.Location = Location.GetDefaultStartLocation();
            }

            if (IsContentUpdate)
            {
                RootObject.Instance.LEE.ContentManager.UpdateContent(content);
            }
            else
            {
                RootObject.Instance.LEE.ContentManager.AddContent(content);
            }

            Close();
        }
    }
}
