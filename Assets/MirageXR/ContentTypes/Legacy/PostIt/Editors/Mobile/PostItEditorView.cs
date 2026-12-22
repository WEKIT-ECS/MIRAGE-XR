using System;
using LearningExperienceEngine.DataModel;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace MirageXR
{
    public class PostItEditorView : PopupEditorBase, IFontSettingsHost
    {
        private const int DefaultFontSize = 18;
        private const int MinFontSize = 5;
        private const int MaxFontSize = 100;
        private const bool DefaultBillboardedValue = true;
        private static readonly Color DefaultPostItColor = new Color(1f, 0.96f, 0.62f, 1f); // Classic sticky yellow

        public override ContentType editorForType => ContentType.PostIt;

        [SerializeField] private TMP_InputField _inputField;
        [SerializeField] private Toggle _toggleBillboard;
        [FormerlySerializedAs("_exampleLabel")]
        [SerializeField] private TMP_Text _previewText;
        [FormerlySerializedAs("_examplePlaceholderLabel")]
        [SerializeField] private TMP_Text _previewPlaceholder;
        [FormerlySerializedAs("_exampleLabelBackground")]
        [SerializeField] private Image _previewBackground;
        [SerializeField] private Button _btnIncreaseFontSize;
        [SerializeField] private Button _btnDecreaseFontSize;
        [SerializeField] private Button _fontSizeButton;
        [SerializeField] private Button _fontColorButton;
        [SerializeField] private Button _backgroundColorButton;
        [SerializeField] private Image _fontColourButtonImage;
        [SerializeField] private Image _backgroundColourButtonImage;
        [SerializeField] private TMP_Text _txtFontSize;
        [SerializeField] private TMP_Text _fontSizeText;
        [FormerlySerializedAs("_labelSettings")]
        [SerializeField] private FontSettings _fontSettings;
        [SerializeField] private FontSettingsPanel _settingsPanelStart = FontSettingsPanel.Background;
        [SerializeField] private Button[] _colorButtons;
        [SerializeField] private Color[] _presetColors = new Color[]
        {
            new Color(1.0f, 0.96f, 0.62f), // Yellow
            new Color(1.0f, 0.80f, 0.82f), // Pink
            new Color(0.73f, 0.87f, 0.98f), // Blue
            new Color(0.78f, 0.90f, 0.79f), // Green
            new Color(1.0f, 0.88f, 0.70f)  // Orange
        };

        public TMP_Text PreviewText => _previewText;
        public Image PreviewBackground => _previewBackground;
        public FontSettingsPanel SettingsPanelStart => _settingsPanelStart;

        private string _text = string.Empty;
        private Color _colorBackground = DefaultPostItColor;
        private Color _colorFont = Color.black;
        private int _fontSize = DefaultFontSize;
        private bool _isBillboarded = DefaultBillboardedValue;
        private Content<PostItContentData> _contentPostIt;

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            _showBackground = false;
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

            if (_fontSizeButton != null)
            {
                _fontSizeButton.onClick.AddListener(() => ShowSettingsPanel(FontSettingsPanel.Size));
            }

            if (_fontColorButton != null)
            {
                _fontColorButton.onClick.AddListener(() => ShowSettingsPanel(FontSettingsPanel.Font));
            }

            if (_backgroundColorButton != null)
            {
                _backgroundColorButton.onClick.AddListener(() => ShowSettingsPanel(FontSettingsPanel.Background));
            }

            if (_colorButtons != null && _presetColors != null)
            {
                for (int i = 0; i < _colorButtons.Length && i < _presetColors.Length; i++)
                {
                    int index = i;
                    _colorButtons[i].onClick.AddListener(() => SetBackgroundColor(_presetColors[index]));
                }
            }

            UpdatePreview();
            RootView_v2.Instance?.HideBaseView();
        }

        private void ShowSettingsPanel(FontSettingsPanel startPanel)
        {
            if (_fontSettings == null)
            {
                return;
            }

            _settingsPanelStart = startPanel;
            PopupsViewer.Instance?.Show(_fontSettings, this);
        }

        public void OnFontSettingsChanged(Color font, Color background, float size)
        {
            _colorFont = font;
            _colorBackground = background;
            _fontSize = Mathf.Clamp(Mathf.RoundToInt(size), MinFontSize, MaxFontSize);
            UpdatePreview();
        }

        private void OnDestroy()
        {
            RootView_v2.Instance?.ShowBaseView();
        }

        private void OnTextChanged(string newText)
        {
            _text = newText;
            UpdatePreview();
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
                if (_inputField == null || _previewText != _inputField.textComponent)
                {
                    _previewText.text = displayText;
                }
                _previewText.fontSize = _fontSize;
                _previewText.color = _colorFont;
            }
            if (_previewPlaceholder != null)
            {
                _previewPlaceholder.color = _colorFont;
                _previewPlaceholder.fontSize = _fontSize;
            }

            if (_previewBackground != null)
            {
                _previewBackground.color = _colorBackground;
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

            _contentPostIt = CreateContent<PostItContentData>(ContentType.PostIt);
            if (_contentPostIt == null)
            {
                return;
            }

            _contentPostIt.ContentData.Text = _text;
            _contentPostIt.ContentData.BackgroundColor = _colorBackground;
            _contentPostIt.ContentData.FontColor = _colorFont;
            _contentPostIt.ContentData.FontSize = _fontSize;
            _contentPostIt.ContentData.IsBillboarded = _isBillboarded;
            _contentPostIt.ContentData.LabelPosition = prevLabelPosition;

            if (IsContentUpdate && prevLocation != null)
            {
                _contentPostIt.Location = prevLocation;
            }
            else
            {
                _contentPostIt.Location = Location.GetDefaultStartLocation();
            }

            if (IsContentUpdate)
            {
                RootObject.Instance.LEE.ContentManager.UpdateContent(_contentPostIt);
            }
            else
            {
                RootObject.Instance.LEE.ContentManager.AddContent(_contentPostIt);
            }

            Close();
        }
    }
}
