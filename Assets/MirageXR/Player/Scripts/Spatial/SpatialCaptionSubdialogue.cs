using System;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Reusable Spatial subdialogue controller for editing and AI-generating captions
    /// across Image, Audio, and Video Spatial editors.
    /// </summary>
    public class SpatialCaptionSubdialogue : MonoBehaviour
    {
        [SerializeField] private TMP_InputField _captionInputField;
        [SerializeField] private Button _btnGenerate;
        [SerializeField] private Button _btnDone;
        [SerializeField] private Button _btnClose;
        [SerializeField] private GameObject _loadingOverlay;

        private Func<UniTask<string>> _onGenerateCaptionAsync;
        private Action<string> _onCaptionConfirmed;
        private bool _isGenerating;
        private bool _listenersWired;

        private void Awake()
        {
            EnsureListenersWired();
        }

        public void Configure(Func<UniTask<string>> onGenerateCaptionAsync, Action<string> onCaptionConfirmed)
        {
            _onGenerateCaptionAsync = onGenerateCaptionAsync;
            _onCaptionConfirmed = onCaptionConfirmed;
            EnsureListenersWired();
            SetLoading(false);
            gameObject.SetActive(false);
        }

        public void Open(string initialCaption)
        {
            EnsureListenersWired();
            SetLoading(false);
            if (_captionInputField != null)
            {
                _captionInputField.SetTextWithoutNotify(initialCaption ?? string.Empty);
            }

            gameObject.SetActive(true);
            if (_captionInputField != null)
            {
                _captionInputField.ActivateInputField();
            }
        }

        public void Close()
        {
            SetLoading(false);
            gameObject.SetActive(false);
        }

        private void SetLoading(bool isLoading)
        {
            if (_loadingOverlay != null)
            {
                _loadingOverlay.SetActive(isLoading);
            }

            if (_captionInputField != null)
            {
                if (isLoading)
                {
                    _captionInputField.DeactivateInputField();
                }
                _captionInputField.interactable = !isLoading;
            }

            if (_btnGenerate != null)
            {
                _btnGenerate.interactable = !isLoading;
            }

            if (_btnDone != null)
            {
                _btnDone.interactable = !isLoading;
            }
        }

        private void EnsureListenersWired()
        {
            if (_listenersWired)
            {
                return;
            }

            _listenersWired = true;

            if (_btnGenerate != null)
            {
                _btnGenerate.onClick.AddListener(() => OnGenerateClickedAsync().Forget());
            }

            if (_btnDone != null)
            {
                _btnDone.onClick.AddListener(OnDoneClicked);
            }

            if (_btnClose != null)
            {
                _btnClose.onClick.AddListener(OnCloseClicked);
            }
        }

        private async UniTaskVoid OnGenerateClickedAsync()
        {
            if (_isGenerating || _onGenerateCaptionAsync == null)
            {
                return;
            }

            _isGenerating = true;
            SetLoading(true);

            try
            {
                var generated = await _onGenerateCaptionAsync();
                if (!string.IsNullOrWhiteSpace(generated) && _captionInputField != null)
                {
                    _captionInputField.text = generated.Trim();
                }
            }
            finally
            {
                SetLoading(false);
                _isGenerating = false;
            }
        }

        private void OnDoneClicked()
        {
            var value = _captionInputField != null ? _captionInputField.text : string.Empty;
            _onCaptionConfirmed?.Invoke(value);
            Close();
        }

        private void OnCloseClicked()
        {
            Close();
        }
    }
}
