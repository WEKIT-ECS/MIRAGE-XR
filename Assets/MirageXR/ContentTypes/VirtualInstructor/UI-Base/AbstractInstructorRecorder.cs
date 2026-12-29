using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.NewDataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Base class for instructor voice recording, playback, and UI control.
    /// Handles platform-independent audio recording using the MirageXR MicrophoneManager.
    /// Supports automatic state-driven UI updates (Idle, Recording, Paused).
    /// Extend this class for platform-specific implementations (e.g. Mobile, Spatial).
    /// </summary>
    public abstract class AbstractInstructorRecorder : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] protected Button _btnRecord;
        [SerializeField] protected Button _btnSendRecord;
        [SerializeField] protected GameObject _Record;
        [SerializeField] protected GameObject _SendRecord;
        [SerializeField] protected GameObject _Loading;
        [SerializeField] protected GameObject _ButtonContaner;
        [SerializeField] protected AudioSource responseClip;

        [Header("Optional State Indicators")]
        [SerializeField] private GameObject _stateIdle;
        [SerializeField] private GameObject _stateRecording;
        [SerializeField] private GameObject _stateisBuzy;

        [Header("Optional Realtime Voice UI")]
        [SerializeField] private GameObject _legacyRecorderPanel;
        [SerializeField] private GameObject _liveVoicePanel;
        [SerializeField] private GameObject _liveVoiceLoading;
        [SerializeField] private Button _btnUnmute;
        [SerializeField] private Button _btnMute;
        [SerializeField] private TMP_Text _statusLabel;

        [Header("Recording Settings")]
        [SerializeField] protected int _maxRecordTime = 60;

        protected AudioClip _questionClip;
        protected RealtimeRecorderUiCoordinator RealtimeCoordinator;
        private CancellationTokenSource _source;
        private CancellationToken _cancellationToken;
        
        public static event Action OnRecordingCancelled;

        /// <summary>
        /// Initializes event listeners, button bindings, and UI state.
        /// </summary>
        protected virtual void Awake()
        {
            var orchestrator = RootObject.Instance.VirtualInstructorOrchestrator;

            orchestrator.OnVirtualInstructorsAdded.AddListener(OnInstructorsChanged);
            orchestrator.OnVirtualInstructorsRemoved.AddListener(OnInstructorsChanged);

            _btnSendRecord.onClick.AddListener(SendRecording);
            _btnRecord.onClick.AddListener(StartRecording);
            if (_btnUnmute != null) _btnUnmute.onClick.AddListener(StartRecording);
            if (_btnMute != null) _btnMute.onClick.AddListener(SendRecording);

            RealtimeCoordinator = new RealtimeRecorderUiCoordinator(
                _Record,
                _SendRecord,
                _Loading,
                _stateIdle,
                _stateRecording,
                _stateisBuzy,
                _btnUnmute != null ? _btnUnmute.gameObject : null,
                _btnMute != null ? _btnMute.gameObject : null,
                _statusLabel,
                StartLegacyRecording,
                SendLegacyRecording,
                () => RootObject.Instance?.LEE?.MicrophoneManager?.State == IMicrophoneManager.RecordingState.Recording,
                _legacyRecorderPanel,
                _liveVoicePanel,
                _liveVoiceLoading);

            _ButtonContaner.SetActive(orchestrator.IsVirtualInstructorInList());
            RealtimeCoordinator.ResetFallbackAndSync();

            Debug.Log($"[Recorder] Using audio device: {RootObject.Instance.LEE.MicrophoneManager.AudioDevice}");
        }

        /// <summary>
        /// Cleans up event listeners and async token source.
        /// </summary>
        protected virtual void OnDestroy()
        {
            RealtimeCoordinator?.Dispose();
            if (RootObject.Instance is null) return;

            var orchestrator = RootObject.Instance.VirtualInstructorOrchestrator;
            orchestrator.OnVirtualInstructorsAdded.RemoveListener(OnInstructorsChanged);
            orchestrator.OnVirtualInstructorsRemoved.RemoveListener(OnInstructorsChanged);

            ClearCancellationTokenSource();
        }

        private void OnInstructorsChanged(List<IVirtualInstructor> instructors)
        {
            _ButtonContaner.SetActive(instructors is { Count: > 0 });
            RealtimeCoordinator?.ResetFallbackAndSync();
        }

        /// <summary>
        /// Starts legacy Push-to-Talk recording or unmutes Realtime Voice session.
        /// </summary>
        public void StartRecording()
        {
            if (RealtimeCoordinator != null)
                RealtimeCoordinator.HandlePrimaryAction();
            else
                StartLegacyRecording();
        }

        private void StartLegacyRecording()
        {
            StartRecordingAsync().Forget();
        }

        private async UniTask StartRecordingAsync()
        {
            var devices = RootObject.Instance.LEE.MicrophoneManager.GetRecordingDevices();
            if (devices.Length == 0)
            {
                Debug.LogError("[Recorder] No microphone detected.");
                return;
            }

            ClearCancellationTokenSource();
            _source = new CancellationTokenSource();
            _cancellationToken = _source.Token;

            RootObject.Instance?.VirtualInstructorOrchestrator?.StopInstructorAudio();
            if (responseClip != null && responseClip.isPlaying)
            {
                responseClip.Stop();
            }

            RootObject.Instance.LEE.MicrophoneManager.Start();
            UpdateStateUI();

            _Record.SetActive(false);
            _SendRecord.SetActive(true);

            try
            {
                await UniTask.WaitForSeconds(_maxRecordTime, cancellationToken: _cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (RootObject.Instance.LEE.MicrophoneManager.IsRecording)
            {
                _questionClip = RootObject.Instance.LEE.MicrophoneManager.Stop();
                ClearCancellationTokenSource();
                UpdateStateUI();
                await SendRecordingAsync(_questionClip);
            }
        }

        /// <summary>
        /// Stops recording manually and sends audio in legacy mode, or mutes mic in Realtime Voice mode.
        /// </summary>
        public void SendRecording()
        {
            if (RealtimeCoordinator != null)
                RealtimeCoordinator.HandleSecondaryAction();
            else
                SendLegacyRecording();
        }

        private void SendLegacyRecording()
        {
            if (RealtimeCoordinator != null && RealtimeCoordinator.IsRealtimeModeActive)
            {
                RealtimeCoordinator.RefreshVisualState();
                return;
            }

            _SendRecord.SetActive(false);
            _Loading.SetActive(true);

            _questionClip = RootObject.Instance.LEE.MicrophoneManager.Stop();
            ClearCancellationTokenSource();

            UpdateStateUI();
            SendRecordingAsync(_questionClip).Forget();
        }

        /// <summary>
        /// Sends the audio clip to the Virtual Instructor orchestrator and handles response playback.
        /// Can be overridden by subclasses to add fallback or custom behavior.
        /// </summary>
        /// <param name="clip">The recorded user question as an AudioClip.</param>
        protected virtual async UniTask SendRecordingAsync(AudioClip clip)
        {
            try
            {
                var response = await RootObject.Instance.VirtualInstructorOrchestrator.AskInstructorWithAudioQuestion(clip);
                if (response != null)
                {
                    responseClip.PlayOneShot(response);
                    await UniTask.WaitForSeconds(response.length);
                }
                else
                {
                    Debug.LogWarning("[Recorder] No instructor response received.");
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[Recorder] Exception during response: {e.Message}");
            }

            _Loading.SetActive(false);
            _Record.SetActive(true);
            UpdateStateUI();
        }

        /// <summary>
        /// Updates optional UI indicators based on current MicrophoneManager state.
        /// </summary>
        protected void UpdateStateUI()
        {
            if (RealtimeCoordinator != null)
            {
                RealtimeCoordinator.RefreshVisualState();
                return;
            }

            var state = RootObject.Instance.LEE.MicrophoneManager.State;

            bool isIdle = state == IMicrophoneManager.RecordingState.Idle;
            bool isRecording = state == IMicrophoneManager.RecordingState.Recording;

            _stateIdle?.SetActive(isIdle);
            _stateRecording?.SetActive(isRecording);

            _Record?.SetActive(isIdle);
            _SendRecord?.SetActive(isRecording);
        }
        
        protected virtual void CancelRecordingTask()
        {
            RealtimeCoordinator?.HandleCancelOrStop();
            _source?.Cancel();
            _source?.Dispose();
            _source = null;
            OnRecordingCancelled?.Invoke();
            RootObject.Instance.LEE.MicrophoneManager.Stop();
        }

        private void ClearCancellationTokenSource()
        {
            _source?.Cancel();
            _source?.Dispose();
            _source = null;
        }
    }
}
