using System;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Reusable controller for the mobile "Add captions &gt;" subdialogue shared by Image, Audio, and Video editors.
    /// Drives instances of <c>ImageCaptionEditor_v2.prefab</c> (with <c>Btn_GenerateCaption</c> above <c>Donebtn</c>)
    /// and optional <c>ImageCaptionPreview_v2.prefab</c>.
    /// </summary>
    public sealed class MobileCaptionSubdialogue : IDisposable
    {
        private readonly Transform _parent;
        private readonly GameObject _editorPrefab;
        private readonly GameObject _previewPrefab;
        private readonly GameObject[] _mainPanelsToHide;
        private readonly Func<UniTask<string>> _onGenerateCaptionAsync;
        private readonly Action<string> _onCaptionChanged;

        private GameObject _editorInstance;
        private GameObject _previewInstance;
        private TMP_InputField _editorInputField;
        private Button _editorGenerateButton;
        private TMP_Text _previewText;
        private string _caption = string.Empty;
        private bool _isGenerating;

        public MobileCaptionSubdialogue(
            Transform parent,
            GameObject captionEditorPrefab,
            GameObject captionPreviewPrefab,
            GameObject[] mainPanelsToHide,
            Func<UniTask<string>> onGenerateCaptionAsync,
            Action<string> onCaptionChanged)
        {
            _parent = parent;
            _editorPrefab = captionEditorPrefab;
            _previewPrefab = captionPreviewPrefab;
            _mainPanelsToHide = mainPanelsToHide ?? Array.Empty<GameObject>();
            _onGenerateCaptionAsync = onGenerateCaptionAsync;
            _onCaptionChanged = onCaptionChanged;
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
            if (_editorPrefab == null || _parent == null)
            {
                Debug.LogWarning("[MobileCaptionSubdialogue] Caption editor prefab or parent is not assigned.");
                return;
            }

            EnsureInstances();
            SetCaption(initialCaption);

            SetMainPanelsVisible(false);
            if (_previewInstance != null) _previewInstance.SetActive(false);
            if (_editorInstance != null) _editorInstance.SetActive(true);
        }

        public void RestoreMainPanels()
        {
            if (_editorInstance != null) _editorInstance.SetActive(false);
            if (_previewInstance != null) _previewInstance.SetActive(false);
            SetMainPanelsVisible(true);
        }

        public void Dispose()
        {
            if (_editorInstance != null)
            {
                UnityEngine.Object.Destroy(_editorInstance);
                _editorInstance = null;
            }

            if (_previewInstance != null)
            {
                UnityEngine.Object.Destroy(_previewInstance);
                _previewInstance = null;
            }

            _editorInputField = null;
            _editorGenerateButton = null;
            _previewText = null;
        }

        private void EnsureInstances()
        {
            if (_editorInstance == null)
            {
                _editorInstance = UnityEngine.Object.Instantiate(_editorPrefab, _parent, false);
                _editorInstance.name = _editorPrefab.name;

                _editorInputField = _editorInstance.GetComponentInChildren<TMP_InputField>(true);
                if (_editorInputField != null)
                {
                    _editorInputField.onValueChanged.AddListener(val => _caption = val ?? string.Empty);
                }

                _editorGenerateButton = FindButtonByName(_editorInstance.transform, "Btn_GenerateCaption");
                if (_editorGenerateButton != null)
                {
                    _editorGenerateButton.onClick.AddListener(() => GenerateAsync().Forget());
                }

                var doneBtn = FindButtonByName(_editorInstance.transform, "Donebtn");
                if (doneBtn != null)
                {
                    doneBtn.onClick.AddListener(OnEditorDone);
                }

                var backBtn = FindButtonByName(_editorInstance.transform, "BackBtn");
                if (backBtn != null)
                {
                    backBtn.onClick.AddListener(RestoreMainPanels);
                }
            }

            if (_previewInstance == null && _previewPrefab != null)
            {
                _previewInstance = UnityEngine.Object.Instantiate(_previewPrefab, _parent, false);
                _previewInstance.name = _previewPrefab.name;

                _previewText = FindPreviewText(_previewInstance.transform);

                var previewDoneBtn = FindButtonByName(_previewInstance.transform, "Donebtn");
                if (previewDoneBtn != null)
                {
                    previewDoneBtn.onClick.AddListener(OnPreviewDone);
                }

                var previewBackBtn = FindButtonByName(_previewInstance.transform, "BackBtn");
                if (previewBackBtn != null)
                {
                    previewBackBtn.onClick.AddListener(() => OpenEditor(_caption));
                }
            }
        }

        private void OnEditorDone()
        {
            _caption = _editorInputField != null ? _editorInputField.text : _caption;
            _onCaptionChanged?.Invoke(_caption);

            if (_previewInstance != null)
            {
                if (_previewText != null)
                {
                    _previewText.text = _caption;
                }
                if (_editorInstance != null) _editorInstance.SetActive(false);
                _previewInstance.SetActive(true);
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
            if (_editorGenerateButton != null) _editorGenerateButton.interactable = false;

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
                if (_editorGenerateButton != null) _editorGenerateButton.interactable = true;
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

        private static Button FindButtonByName(Transform root, string objectName)
        {
            var transforms = root.GetComponentsInChildren<Transform>(true);
            foreach (var t in transforms)
            {
                if (t.name == objectName)
                {
                    var btn = t.GetComponent<Button>();
                    if (btn != null)
                    {
                        return btn;
                    }
                }
            }

            return null;
        }

        private static TMP_Text FindPreviewText(Transform root)
        {
            var transforms = root.GetComponentsInChildren<Transform>(true);
            foreach (var t in transforms)
            {
                if (t.name == "CaptionText")
                {
                    var txt = t.GetComponentInChildren<TMP_Text>(true);
                    if (txt != null)
                    {
                        return txt;
                    }
                }
            }

            foreach (var txt in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (txt.GetComponentInParent<Button>(true) == null)
                {
                    return txt;
                }
            }

            return null;
        }
    }
}
