using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public enum FontSettingsPanel { Size, Font, Background }

public interface IFontSettingsHost
{
    TMP_Text PreviewText { get; }
    Image PreviewBackground { get; }
    FontSettingsPanel SettingsPanelStart { get; }
    void OnFontSettingsChanged(Color font, Color background, float size);
}

public class FontSettings : PopupBase
{
    public class IntHolder : ObjectHolder<int> { }

    [SerializeField] ColourSelector _colorSelector;
    [SerializeField] GameObject _colorSelectorObject;
    [SerializeField] ClampedScrollRect _clampedScrollRect;
    [SerializeField] GameObject _fontScrollRectObject;
    [SerializeField] private GameObject _templatePrefab;
    [Space]
    [SerializeField] private Toggle _fontSizeToggle;
    [SerializeField] private Toggle _textColorToggle;
    [SerializeField] private Toggle _backgroundToggle;
    [SerializeField] private Button _closeButton;
    [Space]
    [FormerlySerializedAs("_labelPreviewInputField")]
    [SerializeField] private TMP_InputField _previewInputField;
    [FormerlySerializedAs("_labelPreviewText")]
    [SerializeField] private TMP_Text _previewText;
    [FormerlySerializedAs("_labelPreviewImage")]
    [SerializeField] private Image _previewBackground;

    private IFontSettingsHost _host;
    private Color _fontColor;
    private Color _backgroundColor;
    private float _fontSize;
    private string _text;

    private enum ColourPickerOption { NA, Font, Background };
    private ColourPickerOption _colourPickerOption = ColourPickerOption.NA;

    protected override bool TryToGetArguments(params object[] args)
    {
        if (args is { Length: 1 } && args[0] is IFontSettingsHost obj)
        {
            _host = obj;
            return true;
        }

        return false;
    }

    public override void Initialization(Action<PopupBase> onClose, params object[] args)
    {
        base.Initialization(onClose, args);

        _colorSelector.onColourSelected.AddListener(OnColourPickerChange);
        _fontSizeToggle.onValueChanged.AddListener(ShowFontSizePanel);
        _textColorToggle.onValueChanged.AddListener(ShowFontColorPanel);
        _backgroundToggle.onValueChanged.AddListener(ShowBackgroundColorPanel);
        _closeButton.onClick.AddListener(Close);
        _clampedScrollRect.onItemChanged.AddListener(OnFontSizeChanged);

        if (_host?.PreviewText != null)
        {
            _fontSize = _host.PreviewText.fontSize;
            _fontColor = _host.PreviewText.color;
            _text = _host.PreviewText.text;
        }

        if (_host?.PreviewBackground != null)
        {
            _backgroundColor = _host.PreviewBackground.color;
        }

        UpdatePreview();
        InitClampedScrollRect(_clampedScrollRect, _templatePrefab, 100);

        switch (_host?.SettingsPanelStart)
        {
            case FontSettingsPanel.Size:
                _fontSizeToggle.isOn = true;
                break;
            case FontSettingsPanel.Font:
                _textColorToggle.isOn = true;
                break;
            case FontSettingsPanel.Background:
                _backgroundToggle.isOn = true;
                break;
            default:
                break;
        }
    }

    public override void Close()
    {
        _host?.OnFontSettingsChanged(_fontColor, _backgroundColor, _fontSize);
        base.Close();
    }

    private void ShowFontSizePanel(bool isOn)
    {
        if (isOn)
        {
            _colorSelectorObject.SetActive(false);
            _fontScrollRectObject.SetActive(true);

            _colourPickerOption = ColourPickerOption.NA;
        }
    }

    private void ShowFontColorPanel(bool isOn)
    {
        if (isOn)
        {
            _fontScrollRectObject.SetActive(false);
            _colorSelectorObject.SetActive(true);

            _colourPickerOption = ColourPickerOption.Font;
        }
    }

    private void ShowBackgroundColorPanel(bool isOn)
    {
        if (isOn)
        {
            _fontScrollRectObject.SetActive(false);
            _colorSelectorObject.SetActive(true);

            _colourPickerOption = ColourPickerOption.Background;
        }
    }

    private void OnColourPickerChange()
    {
        switch (_colourPickerOption)
        {
            case ColourPickerOption.Font:
                _fontColor = _colorSelector._selectedColour;
                break;
            case ColourPickerOption.Background:
                _backgroundColor = _colorSelector._selectedColour;
                break;
            default:
                break;
        }
        UpdatePreview();
    }

    private void OnFontSizeChanged(Component item)
    {
        _fontSize = item.GetComponent<ObjectHolder<int>>().item;
        UpdatePreview();
    }

    private void InitClampedScrollRect(ClampedScrollRect clampedScrollRect, GameObject templatePrefab, int maxCount)
    {
        for (int i = 1; i <= maxCount; i++)
        {
            var obj = Instantiate(templatePrefab, clampedScrollRect.content, false);
            obj.name = i.ToString();
            obj.SetActive(true);
            obj.AddComponent<IntHolder>().item = i;
            obj.GetComponentInChildren<TMP_Text>().text = $"{i}";

            if (Mathf.Approximately(i, _fontSize))
            {
                _clampedScrollRect.currentItemIndex = i - 1;
            }
        }
    }

    private void UpdatePreview()
    {
        if (_previewInputField != null) _previewInputField.text = _text;
        if (_previewText != null)
        {
            _previewText.color = _fontColor;
            _previewText.fontSize = _fontSize;
        }
        if (_previewBackground != null) _previewBackground.color = _backgroundColor;
    }
}
