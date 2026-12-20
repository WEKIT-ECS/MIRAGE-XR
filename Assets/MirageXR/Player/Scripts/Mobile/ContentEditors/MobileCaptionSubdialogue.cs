using System;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Reusable controller for the mobile "Add captions &gt;" subdialogue shared by Audio and Video editors.
    /// Drives pre-nested instances of <c>ImageCaptionEditor_v2.prefab</c> (with <c>Btn_GenerateCaption</c> above <c>Donebtn</c>)
    /// and <c>ImageCaptionPreview_v2.prefab</c> wired directly in each editor prefab.
    /// </summary>
    public sealed class MobileCaptionSubdialogue
    {
        private readonly GameObject _editorPanel;
        private readonly GameObject _previewPanel;
        private readonly TMP_InputField _editorInputField;
        private readonly TMP_Text _previewText;
        private readonly Button _generateButton;
        private readonly GameObject[] _mainPanelsToHide;
        private readonly Func<UniTask<string>> _onGenerateCaptionAsync;
        private readonly Action<string> _onCaptionChanged;

        private string _caption = string.Empty;
        private bool _isGenerating;

        public MobileCaptionSubdialogue(
            GameObject editorPanel,
            GameObject previewPanel,
            TMP_InputField editorInputField,
            TMP_Text previewText,
            Button generateButton,
            Button editorDoneButton,
            Button editorBackButton,
            Button previewDoneButton,
            Button previewBackButton,
            GameObject[] mainPanelsToHide,
            Func<UniTask<string>> onGenerateCaptionAsync,
            Action<string> onCaptionChanged)
        {
            _editorPanel = editorPanel;
            _previewPanel = previewPanel;
            _editorInputField = editorInputField;
            _previewText = previewText;
            _generateButton = generateButton;
            _mainPanelsToHide = mainPanelsToHide ?? Array.Empty<GameObject>();
            _onGenerateCaptionAsync = onGenerateCaptionAsync;
            _onCaptionChanged = onCaptionChanged;

            if (_editorInputField != null)
            {
                _editorInputField.onValueChanged.AddListener(val => _caption = val ?? string.Empty);
            }

            if (_generateButton != null)
            {
                _generateButton.onClick.AddListener(() => GenerateAsync().Forget());
            }

            if (editorDoneButton != null)
            {
                editorDoneButton.onClick.AddListener(OnEditorDone);
            }

            if (editorBackButton != null)
            {
                editorBackButton.onClick.AddListener(RestoreMainPanels);
            }

            if (previewDoneButton != null)
            {
                previewDoneButton.onClick.AddListener(OnPreviewDone);
            }

            if (previewBackButton != null)
            {
                previewBackButton.onClick.AddListener(() => OpenEditor(_caption));
            }

            if (_editorPanel != null) _editorPanel.SetActive(false);
            if (_previewPanel != null) _previewPanel.SetActive(false);
        }

        public void SetCaption(string caption)
        {
            _caption = caption ?? string.Empty;
            if (_editorInputField != null)
            {
                _editorInputField.SetTextWithoutNotify(_caption);
            }
            if (_previewText != null)
            {
                _previewText.text = _caption;
            }
        }

        public void OpenEditor(string initialCaption)
        {
            if (_editorPanel == null)
            {
                Debug.LogWarning("[MobileCaptionSubdialogue] Caption editor panel is not assigned in the prefab.");
                return;
            }

            SetCaption(initialCaption);
            SetMainPanelsVisible(false);
            if (_previewPanel != null) _previewPanel.SetActive(false);
            _editorPanel.SetActive(true);
        }

        public void RestoreMainPanels()
        {
            if (_editorPanel != null) _editorPanel.SetActive(false);
            if (_previewPanel != null) _previewPanel.SetActive(false);
            SetMainPanelsVisible(true);
        }

        private void OnEditorDone()
        {
            _caption = _editorInputField != null ? _editorInputField.text : _caption;
            _onCaptionChanged?.Invoke(_caption);

            if (_previewPanel != null)
            {
                if (_previewText != null)
                {
                    _previewText.text = _caption;
                }
                if (_editorPanel != null) _editorPanel.SetActive(false);
                _previewPanel.SetActive(true);
            }
            else
            {
                RestoreMainPanels();
            }
        }

        private void OnPreviewDone()
        {
            _onCaptionChanged?.Invoke(_caption);
            RestoreMainPanels();
        }

        private async UniTaskVoid GenerateAsync()
        {
            if (_isGenerating || _onGenerateCaptionAsync == null)
            {
                return;
            }

            _isGenerating = true;
            if (_generateButton != null) _generateButton.interactable = false;

            try
            {
                var generated = await _onGenerateCaptionAsync();
                if (!string.IsNullOrWhiteSpace(generated))
                {
                    SetCaption(generated.Trim());
                    _onCaptionChanged?.Invoke(_caption);
                }
            }
            finally
            {
                _isGenerating = false;
                if (_generateButton != null) _generateButton.interactable = true;
            }
        }

        private void SetMainPanelsVisible(bool visible)
        {
            foreach (var panel in _mainPanelsToHide)
            {
                if (panel != null)
                {
                    panel.SetActive(visible);
                }
            }
        }
    }
}
