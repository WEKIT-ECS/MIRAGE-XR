using System;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Reusable controller for the mobile "Add captions &gt;" subdialogue shared by Audio and Video editors.
    /// Drives a pre-nested instance of <c>CaptionEditor_v2.prefab</c> (with <c>Btn_GenerateCaption</c> above <c>Donebtn</c>)
    /// wired directly in each editor prefab.
    /// </summary>
    public sealed class MobileCaptionSubdialogue
    {
        private readonly GameObject _editorPanel;
        private readonly TMP_InputField _editorInputField;
        private readonly Button _generateButton;
        private readonly GameObject[] _mainPanelsToHide;
        private readonly Func<UniTask<string>> _onGenerateCaptionAsync;
        private readonly Action<string> _onCaptionChanged;

        private string _caption = string.Empty;
        private bool _isGenerating;

        public MobileCaptionSubdialogue(
            GameObject editorPanel,
            TMP_InputField editorInputField,
            Button generateButton,
            Button editorDoneButton,
            Button editorBackButton,
            GameObject[] mainPanelsToHide,
            Func<UniTask<string>> onGenerateCaptionAsync,
            Action<string> onCaptionChanged)
        {
            _editorPanel = editorPanel;
            _editorInputField = editorInputField;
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

            if (_editorPanel != null) _editorPanel.SetActive(false);
        }

        public void SetCaption(string caption)
        {
            _caption = caption ?? string.Empty;
            if (_editorInputField != null)
            {
                _editorInputField.SetTextWithoutNotify(_caption);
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
            _editorPanel.SetActive(true);
            RebuildLayout(_editorPanel);
        }

        public void RestoreMainPanels()
        {
            if (_editorPanel != null) _editorPanel.SetActive(false);
            SetMainPanelsVisible(true);
            RebuildLayout(_mainPanelsToHide);
        }

        private void RebuildLayout(params GameObject[] activePanels)
        {
            RectTransform rootRt = _editorPanel != null ? _editorPanel.transform.parent as RectTransform : null;

            foreach (var panel in activePanels)
            {
                if (panel == null)
                {
                    continue;
                }

                if (rootRt == null)
                {
                    rootRt = panel.transform.parent as RectTransform;
                }

                if (panel.activeInHierarchy && panel.transform is RectTransform rt)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
                }
            }

            if (rootRt != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(rootRt);
                rootRt.anchoredPosition = new Vector2(rootRt.anchoredPosition.x, 0f);
            }
        }

        private void OnEditorDone()
        {
            _caption = _editorInputField != null ? _editorInputField.text : _caption;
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

    public static class CaptionGenerationUiHelper
    {
        public static void ShowError(
            string title,
            string fallbackMessage,
            LearningExperienceEngine.NewDataModel.IArtificialIntelligenceManager aiManager,
            Exception ex = null)
        {
            LoadView.Instance?.Hide();

            var message = ex != null && !string.IsNullOrWhiteSpace(ex.Message)
                ? ex.Message
                : (!string.IsNullOrWhiteSpace(aiManager?.LastErrorMessage)
                    ? aiManager.LastErrorMessage
                    : fallbackMessage);

            if (RootView_v2.Instance?.dialog != null)
            {
                RootView_v2.Instance.dialog.ShowMiddle(title, message, "OK", null);
            }
            else if (MenuManager.Instance?.Dialog != null)
            {
                MenuManager.Instance.Dialog.ShowMiddle(title, message, "OK", null);
            }
            else
            {
                Toast.Instance?.Show(message);
            }
        }
    }
}
