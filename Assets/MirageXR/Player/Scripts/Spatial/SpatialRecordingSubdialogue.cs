using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Reusable compact Spatial recorder subdialogue (timer + Record/Stop controls)
    /// shared across Audio ("Mic recording") and Video ("Camera recording") Spatial editors.
    /// </summary>
    public class SpatialRecordingSubdialogue : MonoBehaviour
    {
        private const string DefaultHint = "Press to record";

        [SerializeField] private TMP_Text _txtTitle;
        [SerializeField] private TMP_Text _txtTimer;
        [SerializeField] private TMP_Text _txtHint;
        [SerializeField] private Button _btnRecord;
        [SerializeField] private Button _btnStop;
        [SerializeField] private Button _btnBack;

        private Action _onStartRecord;
        private Action _onStopRecord;
        private Action _onCancel;
        private bool _listenersWired;
        private bool _isRecording;
        private float _recordStartTime;

        private void Awake()
        {
            EnsureListenersWired();
        }

        private void Update()
        {
            if (!_isRecording || _txtTimer == null)
            {
                return;
            }

            _txtTimer.text = FormatTimer(Mathf.Max(0f, Time.unscaledTime - _recordStartTime));
        }

        public void Configure(string title, Action onStartRecord, Action onStopRecord, Action onCancel = null)
        {
            _onStartRecord = onStartRecord;
            _onStopRecord = onStopRecord;
            _onCancel = onCancel;
            if (_txtTitle != null && !string.IsNullOrEmpty(title))
            {
                _txtTitle.text = title;
            }

            EnsureListenersWired();
            ResetUi();
            gameObject.SetActive(false);
        }

        public void Open()
        {
            EnsureListenersWired();
            ResetUi();
            gameObject.SetActive(true);
        }

        public void Close()
        {
            _isRecording = false;
            gameObject.SetActive(false);
        }

        public void SetRecordingState(bool isRecording, string hint = null)
        {
            _isRecording = isRecording;
            if (isRecording)
            {
                _recordStartTime = Time.unscaledTime;
                if (_txtTimer != null)
                {
                    _txtTimer.text = FormatTimer(0f);
                }
            }

            if (_btnRecord != null)
            {
                _btnRecord.interactable = true;
                _btnRecord.gameObject.SetActive(!isRecording);
            }

            if (_btnStop != null)
            {
                _btnStop.interactable = true;
                _btnStop.gameObject.SetActive(isRecording);
            }

            if (_txtHint != null)
            {
                _txtHint.text = hint ?? (isRecording ? "Press again to stop recording" : DefaultHint);
            }
        }

        public void SetBusyState(string hint)
        {
            _isRecording = false;
            if (_btnRecord != null)
            {
                _btnRecord.interactable = false;
            }

            if (_btnStop != null)
            {
                _btnStop.interactable = false;
            }

            if (_txtHint != null && !string.IsNullOrEmpty(hint))
            {
                _txtHint.text = hint;
            }
        }

        private void ResetUi()
        {
            _isRecording = false;
            _recordStartTime = 0f;

            if (_txtTimer != null)
            {
                _txtTimer.text = FormatTimer(0f);
            }

            if (_txtHint != null)
            {
                _txtHint.text = DefaultHint;
            }

            if (_btnRecord != null)
            {
                _btnRecord.interactable = true;
                _btnRecord.gameObject.SetActive(true);
            }

            if (_btnStop != null)
            {
                _btnStop.interactable = true;
                _btnStop.gameObject.SetActive(false);
            }
        }

        private void EnsureListenersWired()
        {
            if (_listenersWired)
            {
                return;
            }

            _listenersWired = true;

            if (_btnRecord != null)
            {
                _btnRecord.onClick.AddListener(OnRecordClicked);
            }

            if (_btnStop != null)
            {
                _btnStop.onClick.AddListener(OnStopClicked);
            }

            if (_btnBack != null)
            {
                _btnBack.onClick.AddListener(OnBackClicked);
            }
        }

        private void OnRecordClicked()
        {
            _onStartRecord?.Invoke();
        }

        private void OnStopClicked()
        {
            _onStopRecord?.Invoke();
        }

        private void OnBackClicked()
        {
            if (_isRecording)
            {
                _isRecording = false;
                _onCancel?.Invoke();
            }

            Close();
        }

        private static string FormatTimer(float seconds)
        {
            var total = (int)seconds;
            var hours = total / 3600;
            var minutes = (total / 60) % 60;
            var secs = total % 60;
            return $"{hours:00}:{minutes:00}:{secs:00}";
        }
    }
}
