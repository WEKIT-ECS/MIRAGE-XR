using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.NewDataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Shared coordinator for Virtual Instructor mic recorders (Mobile and Spatial).
    /// Handles mode switching between Legacy Push-to-Talk REST and Realtime Voice Mute/Unmute,
    /// renders the procedural Muted-Mic slash indicator in Realtime Standby, and routes
    /// fallback seamlessly to REST if the Realtime WebSocket fails to connect.
    /// </summary>
    public sealed class RealtimeRecorderUiCoordinator : IDisposable
    {
        private readonly GameObject _recordObj;
        private readonly GameObject _sendRecordObj;
        private readonly GameObject _loadingObj;
        private readonly GameObject _stateIdle;
        private readonly GameObject _stateRecording;
        private readonly GameObject _stateBusy;
        private readonly GameObject _unmuteButtonObj;
        private readonly GameObject _muteButtonObj;
        private readonly TMP_Text _statusLabel;
        private readonly Toggle _handsFreeToggle;
        private readonly GameObject _legacyRecorderPanel;
        private readonly GameObject _liveVoicePanel;
        private readonly GameObject _liveVoiceLoadingObj;
        private readonly Action _startLegacyRecording;
        private readonly Action _sendLegacyRecording;
        private readonly Func<bool> _isLegacyRecording;

        private GameObject _mutedBadgeObj;
        private Texture2D _mutedBadgeTexture;
        private Sprite _mutedBadgeSprite;
        private bool _realtimeConnectFailed;
        private bool _isConnecting;
        private bool _isDisposed;
        private CancellationTokenSource _connectCts;

        public RealtimeRecorderUiCoordinator(
            GameObject recordObj,
            GameObject sendRecordObj,
            GameObject loadingObj,
            GameObject stateIdle,
            GameObject stateRecording,
            GameObject stateBusy,
            GameObject unmuteButtonObj,
            GameObject muteButtonObj,
            TMP_Text statusLabel,
            Toggle handsFreeToggle,
            Action startLegacyRecording,
            Action sendLegacyRecording,
            Func<bool> isLegacyRecording,
            GameObject legacyRecorderPanel = null,
            GameObject liveVoicePanel = null,
            GameObject liveVoiceLoadingObj = null)
        {
            _recordObj = recordObj;
            _sendRecordObj = sendRecordObj;
            _loadingObj = loadingObj;
            _stateIdle = stateIdle;
            _stateRecording = stateRecording;
            _stateBusy = stateBusy;
            _unmuteButtonObj = unmuteButtonObj;
            _muteButtonObj = muteButtonObj;
            _statusLabel = statusLabel;
            _handsFreeToggle = handsFreeToggle;
            _startLegacyRecording = startLegacyRecording;
            _sendLegacyRecording = sendLegacyRecording;
            _isLegacyRecording = isLegacyRecording;
            _legacyRecorderPanel = legacyRecorderPanel;
            _liveVoicePanel = liveVoicePanel;
            _liveVoiceLoadingObj = liveVoiceLoadingObj;

            var orchestrator = RootObject.Instance?.VirtualInstructorOrchestrator;
            if (orchestrator != null)
            {
                orchestrator.OnRealtimeVoiceStateChanged += HandleRealtimeStateChanged;
                orchestrator.OnRealtimeVoiceStatusChanged += HandleRealtimeStatusChanged;
            }

            if (_handsFreeToggle != null)
            {
                _handsFreeToggle.onValueChanged.AddListener(HandleHandsFreeToggleChanged);
            }
        }

        public bool IsRealtimeModeActive
        {
            get
            {
                if (_realtimeConnectFailed) return false;
                var orchestrator = RootObject.Instance?.VirtualInstructorOrchestrator;
                return orchestrator != null && orchestrator.IsRealtimeVoiceAvailable();
            }
        }

        public void ResetFallbackAndSync()
        {
            _realtimeConnectFailed = false;
            RefreshVisualState();
        }

        public void HandlePrimaryAction()
        {
            if (IsRealtimeModeActive)
            {
                var orchestrator = RootObject.Instance?.VirtualInstructorOrchestrator;
                if (_isConnecting || orchestrator?.GetRealtimeStatus() == RealtimeUiStatus.Connecting) return;
                StartOrUnmuteRealtimeAsync().Forget();
            }
            else
            {
                _startLegacyRecording?.Invoke();
            }
        }

        public void HandleSecondaryAction()
        {
            var orchestrator = RootObject.Instance?.VirtualInstructorOrchestrator;
            if (orchestrator != null && orchestrator.IsRealtimeSessionActive())
            {
                orchestrator.MuteRealtime();
                RefreshVisualState();
            }
            else
            {
                _sendLegacyRecording?.Invoke();
            }
        }

        public void HandleCancelOrStop()
        {
            CancelConnect();
            var orchestrator = RootObject.Instance?.VirtualInstructorOrchestrator;
            if (orchestrator != null && orchestrator.IsRealtimeSessionActive())
            {
                orchestrator.StopRealtimeAsync(true).Forget();
            }
            RefreshVisualState();
        }

        public void RefreshVisualState()
        {
            if (_isDisposed) return;

            var orchestrator = RootObject.Instance?.VirtualInstructorOrchestrator;
            bool realtimeMode = IsRealtimeModeActive;

            if (_handsFreeToggle != null && orchestrator != null)
            {
                _handsFreeToggle.gameObject.SetActive(realtimeMode);
                bool desiredHandsFree = orchestrator.GetBargeInMode() == RealtimeBargeInMode.HandsFreeFullDuplex;
                if (_handsFreeToggle.isOn != desiredHandsFree)
                {
                    _handsFreeToggle.SetIsOnWithoutNotify(desiredHandsFree);
                }
            }

            if (!realtimeMode)
            {
                SetMutedBadgeActive(false);
                if (_liveVoicePanel != null) _liveVoicePanel.SetActive(false);
                if (_legacyRecorderPanel != null) _legacyRecorderPanel.SetActive(true);
                if (_liveVoiceLoadingObj != null && _liveVoiceLoadingObj != _loadingObj) _liveVoiceLoadingObj.SetActive(false);
                if (_unmuteButtonObj != null) _unmuteButtonObj.SetActive(false);
                if (_muteButtonObj != null) _muteButtonObj.SetActive(false);
                if (_statusLabel != null) _statusLabel.text = string.Empty;

                bool legacyRecording = _isLegacyRecording != null && _isLegacyRecording();
                if (_stateIdle != null) _stateIdle.SetActive(!legacyRecording);
                if (_stateRecording != null) _stateRecording.SetActive(legacyRecording);
                if (_recordObj != null && _recordObj != _unmuteButtonObj) _recordObj.SetActive(!legacyRecording);
                if (_sendRecordObj != null && _sendRecordObj != _muteButtonObj) _sendRecordObj.SetActive(legacyRecording);
                return;
            }

            if (_legacyRecorderPanel != null) _legacyRecorderPanel.SetActive(false);
            if (_liveVoicePanel != null) _liveVoicePanel.SetActive(true);

            bool sessionActive = orchestrator.IsRealtimeSessionActive();
            bool isMuted = orchestrator.IsRealtimeMuted();
            RealtimeUiStatus status = orchestrator.GetRealtimeStatus();
            bool connecting = _isConnecting || status == RealtimeUiStatus.Connecting;
            bool liveUnmuted = sessionActive && !isMuted && !connecting;
            bool standbyMuted = !connecting && !liveUnmuted;

            if (_liveVoiceLoadingObj != null)
            {
                _liveVoiceLoadingObj.SetActive(connecting);
                if (_loadingObj != null && _loadingObj != _liveVoiceLoadingObj) _loadingObj.SetActive(false);
            }
            else if (_loadingObj != null)
            {
                _loadingObj.SetActive(connecting);
            }

            if (_legacyRecorderPanel == null)
            {
                if (_stateBusy != null) _stateBusy.SetActive(connecting || status == RealtimeUiStatus.Thinking || status == RealtimeUiStatus.Searching);
                if (_stateIdle != null) _stateIdle.SetActive(standbyMuted);
                if (_stateRecording != null) _stateRecording.SetActive(liveUnmuted);
            }

            if (_unmuteButtonObj != null && _muteButtonObj != null)
            {
                // Dedicated prefab Live Voice buttons already supply mic / crossed-out mic art; never add procedural overlay.
                SetMutedBadgeActive(false);
                _unmuteButtonObj.SetActive(standbyMuted);
                _muteButtonObj.SetActive(liveUnmuted);
            }
            else
            {
                if (_recordObj != null) _recordObj.SetActive(standbyMuted);
                if (_sendRecordObj != null) _sendRecordObj.SetActive(liveUnmuted);
                SetMutedBadgeActive(standbyMuted);
            }

            if (_statusLabel != null)
            {
                _statusLabel.text = FormatStatusText(status, isMuted, connecting, sessionActive);
            }
        }

        public static string FormatStatusText(RealtimeUiStatus status, bool isMuted, bool isConnecting, bool isSessionActive)
        {
            if (isConnecting || status == RealtimeUiStatus.Connecting)
            {
                return "Connecting...";
            }

            return status switch
            {
                RealtimeUiStatus.Listening => isMuted ? "Muted" : "Listening",
                RealtimeUiStatus.Thinking => "Thinking...",
                RealtimeUiStatus.Searching => "Searching KB...",
                RealtimeUiStatus.Speaking => "Speaking",
                RealtimeUiStatus.Interrupted => "Interrupted",
                RealtimeUiStatus.Muted => "Muted",
                RealtimeUiStatus.Disconnected => "Disconnected",
                RealtimeUiStatus.ErrorFallback => "Fallback to REST",
                RealtimeUiStatus.Idle => isSessionActive ? (isMuted ? "Muted" : "Listening") : "Idle",
                _ => "Idle"
            };
        }

        private async UniTaskVoid StartOrUnmuteRealtimeAsync()
        {
            var orchestrator = RootObject.Instance?.VirtualInstructorOrchestrator;
            if (orchestrator == null)
            {
                _startLegacyRecording?.Invoke();
                return;
            }

            CancelConnect();
            _connectCts = new CancellationTokenSource();
            _isConnecting = true;
            RefreshVisualState();

            bool started = false;
            try
            {
                started = await orchestrator.StartOrUnmuteRealtimeAsync(_connectCts.Token);
            }
            catch (OperationCanceledException)
            {
                _isConnecting = false;
                RefreshVisualState();
                return;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Recorder] Realtime start failed: {ex.Message}");
                started = false;
            }
            finally
            {
                _isConnecting = false;
            }

            if (_isDisposed) return;

            if (!started)
            {
                Debug.LogWarning("[Recorder] Realtime WebSocket unavailable; falling back to REST Push-to-Talk.");
                _realtimeConnectFailed = true;
                RefreshVisualState();
                _startLegacyRecording?.Invoke();
                return;
            }

            RefreshVisualState();
        }

        private void HandleRealtimeStateChanged(bool isSessionActive, bool isMuted)
        {
            var orchestrator = RootObject.Instance?.VirtualInstructorOrchestrator;
            if (orchestrator != null && !orchestrator.IsRealtimeVoiceAvailable())
            {
                _realtimeConnectFailed = false;
            }
            RefreshVisualState();
        }

        private void HandleRealtimeStatusChanged(RealtimeUiStatus status, string detail)
        {
            if (status == RealtimeUiStatus.ErrorFallback)
            {
                _realtimeConnectFailed = true;
            }
            RefreshVisualState();
        }

        private void HandleHandsFreeToggleChanged(bool isOn)
        {
            var orchestrator = RootObject.Instance?.VirtualInstructorOrchestrator;
            orchestrator?.SetBargeInMode(isOn
                ? RealtimeBargeInMode.HandsFreeFullDuplex
                : RealtimeBargeInMode.EchoProtectedBargeIn);
        }

        private void SetMutedBadgeActive(bool active)
        {
            if (!active)
            {
                if (_mutedBadgeObj != null) _mutedBadgeObj.SetActive(false);
                return;
            }

            if (_recordObj == null) return;
            EnsureMutedBadge();
            if (_mutedBadgeObj != null)
            {
                _mutedBadgeObj.SetActive(true);
            }
        }

        private void EnsureMutedBadge()
        {
            if (_mutedBadgeObj != null || _recordObj == null) return;

            const int size = 48;
            _mutedBadgeTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "RealtimeMutedBadgeTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            var clear = new Color32(0, 0, 0, 0);
            var slashColor = new Color32(220, 53, 69, 255);
            var outlineColor = new Color32(255, 255, 255, 230);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int idx = y * size + x;
                    // Diagonal slash across the icon with a subtle white border for contrast.
                    float dist = Mathf.Abs(x - y) * 0.7071f;
                    bool inBounds = x >= 6 && x < size - 6 && y >= 6 && y < size - 6;
                    if (inBounds && dist <= 2.4f)
                        pixels[idx] = slashColor;
                    else if (inBounds && dist <= 4.0f)
                        pixels[idx] = outlineColor;
                    else
                        pixels[idx] = clear;
                }
            }

            _mutedBadgeTexture.SetPixels32(pixels);
            _mutedBadgeTexture.Apply(false, true);
            _mutedBadgeSprite = Sprite.Create(_mutedBadgeTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));

            _mutedBadgeObj = new GameObject("RealtimeMutedSlash", typeof(RectTransform), typeof(Image));
            _mutedBadgeObj.transform.SetParent(_recordObj.transform, false);

            var rect = _mutedBadgeObj.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var img = _mutedBadgeObj.GetComponent<Image>();
            img.sprite = _mutedBadgeSprite;
            img.raycastTarget = false;
            img.preserveAspect = true;
        }

        private void CancelConnect()
        {
            if (_connectCts != null)
            {
                _connectCts.Cancel();
                _connectCts.Dispose();
                _connectCts = null;
            }
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            CancelConnect();

            var orchestrator = RootObject.Instance?.VirtualInstructorOrchestrator;
            if (orchestrator != null)
            {
                orchestrator.OnRealtimeVoiceStateChanged -= HandleRealtimeStateChanged;
                orchestrator.OnRealtimeVoiceStatusChanged -= HandleRealtimeStatusChanged;
            }

            if (_handsFreeToggle != null)
            {
                _handsFreeToggle.onValueChanged.RemoveListener(HandleHandsFreeToggleChanged);
            }

            if (_mutedBadgeObj != null) UnityEngine.Object.Destroy(_mutedBadgeObj);
            if (_mutedBadgeSprite != null) UnityEngine.Object.Destroy(_mutedBadgeSprite);
            if (_mutedBadgeTexture != null) UnityEngine.Object.Destroy(_mutedBadgeTexture);
        }
    }
}
