using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine.NewDataModel;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Represents a virtual instructor recorder in the MirageXR project. This class is responsible for recording the
    /// user if a question get ask the virtual instructor.
    /// </summary>
    public class VirtualInstructorRecorderSpatial : MonoBehaviour
    {
        /// <summary>
        /// Represents a record button
        /// </summary>
        [SerializeField] private Button _btnRecord;

        /// <summary>
        /// Send button
        /// </summary>
        [SerializeField] private Button _btnSendRecord;

        /// <summary>
        /// Game object of the buttons that can be activated and deactivate. 
        /// </summary>
        [SerializeField] private GameObject _Record;
        [SerializeField] private GameObject _SendRecord;
        [SerializeField] private GameObject _Loading;
        [SerializeField] private GameObject _Panel;

        [Header("Optional Realtime Voice UI")]
        [SerializeField] private GameObject _legacyRecorderPanel;
        [SerializeField] private GameObject _liveVoicePanel;
        [SerializeField] private GameObject _liveVoiceLoading;
        [SerializeField] private Button _btnUnmute;
        [SerializeField] private Button _btnMute;
        [SerializeField] private TMP_Text _statusLabel;

        /// <summary>
        /// Maximum record time in seconds.
        /// </summary>
        [SerializeField] private int _maxRecordTime = 60;

        /// <summary>
        /// AudioClip for storing the response from the virtual instructor.
        /// </summary>
        [SerializeField] private AudioSource responseClip;

        /// <summary>
        /// Represents a recorded audio clip of a question.
        /// </summary>
        private AudioClip _questionClip;

        private CancellationTokenSource _source;
        private CancellationToken _cancellationToken;
        private RealtimeRecorderUiCoordinator _realtimeCoordinator;

        

        /// <summary>
        /// Sets up the virtual instructor  and the recorder buttons.
        /// </summary>
        public void Awake()
        {
            var instructorOrchestrator = RootObject.Instance.VirtualInstructorOrchestrator;
            instructorOrchestrator.OnVirtualInstructorsAdded.AddListener(OnVirtualInstructorsAdded);
            instructorOrchestrator.OnVirtualInstructorsRemoved.AddListener(OnVirtualInstructorsRemoved);

            _btnSendRecord.onClick.AddListener(SendRecording);
            _btnRecord.onClick.AddListener(StartRecording);
            if (_btnUnmute != null) _btnUnmute.onClick.AddListener(StartRecording);
            if (_btnMute != null) _btnMute.onClick.AddListener(SendRecording);

            _realtimeCoordinator = new RealtimeRecorderUiCoordinator(
                _Record,
                _SendRecord,
                _Loading,
                null,
                null,
                null,
                _btnUnmute != null ? _btnUnmute.gameObject : null,
                _btnMute != null ? _btnMute.gameObject : null,
                _statusLabel,
                StartLegacyRecording,
                SendLegacyRecording,
                () => RootObject.Instance?.LEE?.MicrophoneManager?.IsRecording == true,
                _legacyRecorderPanel,
                _liveVoicePanel,
                _liveVoiceLoading);

            if (instructorOrchestrator.IsVirtualInstructorInList())
            {
                _Panel.SetActive(true);
            }
            else
            {
                _Panel.SetActive(false);
            }
            _realtimeCoordinator.ResetFallbackAndSync();
        }

        private void OnDestroy()
        {
            _realtimeCoordinator?.Dispose();
            if (RootObject.Instance is null)
            {
                return;
            }

            var instructorOrchestrator = RootObject.Instance.VirtualInstructorOrchestrator;
            instructorOrchestrator.OnVirtualInstructorsAdded.RemoveListener(OnVirtualInstructorsAdded);
            instructorOrchestrator.OnVirtualInstructorsRemoved.RemoveListener(OnVirtualInstructorsRemoved);
            ClearCancellationTokenSource();
        }

        private void OnVirtualInstructorsAdded(List<IVirtualInstructor> instructors)
        {
            if (instructors is { Count: > 0 })
            {
                _Panel.SetActive(true);
                _realtimeCoordinator?.ResetFallbackAndSync();
            }
        }

        private void OnVirtualInstructorsRemoved(List<IVirtualInstructor> instructors)
        {
            if (instructors == null || instructors.Count == 0)
            {
                _Panel.SetActive(false);
            }
            _realtimeCoordinator?.ResetFallbackAndSync();
        }

        /// <summary>
        /// Starts legacy Push-to-Talk recording or unmutes Realtime Voice session.
        /// </summary>
        public void StartRecording()
        {
            if (_realtimeCoordinator != null)
                _realtimeCoordinator.HandlePrimaryAction();
            else
                StartLegacyRecording();
        }

        private void StartLegacyRecording()
        {
            StartRecordingAsync().Forget();
        }

        private async UniTask StartRecordingAsync()
        {
            Debug.Log("StartRecording");
            var recordingDevices = RootObject.Instance.LEE.MicrophoneManager.GetRecordingDevices();
            if (recordingDevices != null && recordingDevices.Length > 0)
            {
                ClearCancellationTokenSource();
                _source = new CancellationTokenSource();
                _cancellationToken = _source.Token;
                RootObject.Instance?.VirtualInstructorOrchestrator?.StopInstructorAudio();
                if (responseClip != null && responseClip.isPlaying)
                {
                    responseClip.Stop();
                }
                RootObject.Instance.LEE.MicrophoneManager.Start();
                _Record.gameObject.SetActive(false);
                _SendRecord.gameObject.SetActive(true);

                try
                {
                    await UniTask.WaitForSeconds(_maxRecordTime, cancellationToken: _cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    // Recording was stopped manually by user via SendRecording
                    return;
                }

                if (RootObject.Instance.LEE.MicrophoneManager.IsRecording)
                {
                    _questionClip = RootObject.Instance.LEE.MicrophoneManager.Stop();
                    ClearCancellationTokenSource();
                    _SendRecord.gameObject.SetActive(false);
                    if (_questionClip != null)
                    {
                        await SendRecordingAsync(_questionClip);
                    }
                    else
                    {
                        AppLog.LogWarning("Recording produced no audio data on timeout.");
                        _Record.gameObject.SetActive(true);
                    }
                }
            }
            else
            {
                UnityEngine.Debug.LogError("No microphone detected!");
            }
        }

        /// <summary>
        /// Stops and sends legacy recording or mutes Realtime Voice mic.
        /// </summary>
        public void SendRecording()
        {
            if (_realtimeCoordinator != null)
                _realtimeCoordinator.HandleSecondaryAction();
            else
                SendLegacyRecording();
        }

        private void SendLegacyRecording()
        {
            ClearCancellationTokenSource();
            _SendRecord.gameObject.SetActive(false);
            if (RootObject.Instance.LEE.MicrophoneManager.IsRecording)
            {
                _questionClip = RootObject.Instance.LEE.MicrophoneManager.Stop();
            }

            if (_questionClip == null)
            {
                AppLog.LogWarning("Recording produced no audio data.");
                _Record.gameObject.SetActive(true);
                return;
            }

            SendRecordingAsync(_questionClip).Forget();
        }

        private async UniTask SendRecordingAsync(AudioClip audioClip)
        {
            if (audioClip == null)
            {
                _Loading.SetActive(false);
                _Record.gameObject.SetActive(true);
                return;
            }

            _Loading.SetActive(true);
            try
            {
                var clip = await RootObject.Instance.VirtualInstructorOrchestrator.AskInstructorWithAudioQuestion(audioClip);
                if (clip)
                {
                    //responseClip.PlayOneShot(clip);
                    await UniTask.WaitForSeconds(clip.length);
                }
                else
                {
                    AppLog.LogError("Could not send recording to the Virtual Instructor Orchestrator");
                }
            }
            catch (Exception e)
            {
                AppLog.LogException(e);
            }
            finally
            {
                _Loading.SetActive(false);
                if (_realtimeCoordinator == null || !_realtimeCoordinator.IsRealtimeModeActive)
                {
                    _Record.gameObject.SetActive(true);
                }
                _realtimeCoordinator?.RefreshVisualState();
            }
        }

        private void ClearCancellationTokenSource()
        {
            if (_source != null)
            {
                _source.Cancel();
                _source.Dispose();
                _source = null;
            }
        }
    }
}
