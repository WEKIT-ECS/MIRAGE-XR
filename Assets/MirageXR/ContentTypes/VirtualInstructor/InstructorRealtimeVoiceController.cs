using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;

namespace MirageXR
{
    public enum PersistentThreadSaveAction
    {
        KeepExisting = 0,
        ClearIds = 1,
        InitializeRestThread = 2
    }

    public enum AutoStartConversationMode
    {
        None = 0,
        LegacyRest = 1,
        RealtimeLiveVoice = 2
    }

    /// <summary>
    /// Coordinates a <see cref="RealtimeVoiceSession"/> and <see cref="StreamingAudioPlayer"/> for a
    /// Virtual Instructor instance, handling <c>session.init</c>/<c>PersistentThread</c> ID sync,
    /// guarded barge-in, natural end-of-turn audio drain, <c>uLipSync</c> driving, live caption preservation,
    /// RAG tool status feedback, and clean step/activity teardown.
    /// </summary>
    public sealed class InstructorRealtimeVoiceController : IDisposable
    {
        private readonly Component _owner;
        private readonly Func<InstructorContentData> _getData;
        private readonly Func<string, string, bool> _onSessionIdsReceived;
        private readonly Action<string, float> _onAssistantSpoken;

        private RealtimeVoiceSession _session;
        private StreamingAudioPlayer _streamingPlayer;
        private AudioSource _speakerAudioSource;
        private bool _isConnecting;
        private bool _isDisposed;
        private bool _tearingDownSession;
        private bool _subscribedToLifecycle;
        private int _statusVersion;

        private readonly StringBuilder _pendingUserTranscript = new();
        private readonly StringBuilder _pendingAssistantTranscript = new();
        private string _lastCommittedUserTranscript;
        private string _lastCommittedAssistantTranscript;

        public RealtimeUiStatus Status { get; private set; } = RealtimeUiStatus.Idle;
        public bool IsConnecting => _isConnecting;
        public bool IsSessionActive => _session != null && _session.IsReady;
        public bool IsMuted => _session == null || _session.IsMuted;

        public RealtimeBargeInMode BargeInMode
        {
            get
            {
                if (_session != null) return _session.BargeInPolicy.Mode;
                return UserSettings.realtimeHandsFreeFullDuplex
                    ? RealtimeBargeInMode.HandsFreeFullDuplex
                    : RealtimeBargeInMode.EchoProtectedBargeIn;
            }
            set
            {
                bool handsFree = value == RealtimeBargeInMode.HandsFreeFullDuplex;
                if (UserSettings.realtimeHandsFreeFullDuplex != handsFree)
                {
                    UserSettings.realtimeHandsFreeFullDuplex = handsFree;
                }
                _session?.SetBargeInMode(value);
            }
        }

        public event Action<bool, bool> OnRealtimeStateChanged;
        public event Action<RealtimeUiStatus, string> OnRealtimeStatusChanged;

        public InstructorRealtimeVoiceController(
            Component owner,
            Func<InstructorContentData> getData,
            Func<string, string, bool> onSessionIdsReceived = null,
            Action<string, float> onAssistantSpoken = null)
        {
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
            _getData = getData ?? throw new ArgumentNullException(nameof(getData));
            _onSessionIdsReceived = onSessionIdsReceived;
            _onAssistantSpoken = onAssistantSpoken;
        }

        public static bool ShouldSuppressLocalSessionForCollaborativeSlave(bool isConnectedToServer, bool isMasterClient)
        {
            return isConnectedToServer && !isMasterClient;
        }

        public static bool SupportsRealtimeVoice(InstructorContentData data)
        {
            if (data == null || !data.LiveVoice)
            {
                return false;
            }

            return RealtimeModelCompatibility.IsRealtimeSupported(
                data.LanguageModel?.ApiName,
                data.SpeechToTextModel?.ApiName,
                data.TextToSpeechModel?.ApiName);
        }

        public static bool IsRealtimeThreadId(string threadId) =>
            !string.IsNullOrWhiteSpace(threadId) &&
            threadId.Trim().StartsWith("rt_", StringComparison.OrdinalIgnoreCase);

        public static bool IsRealtimeAssistantId(string assistantId) =>
            !string.IsNullOrWhiteSpace(assistantId) &&
            assistantId.Trim().StartsWith("asst_rt_", StringComparison.OrdinalIgnoreCase);

        public static PersistentThreadSaveAction DeterminePersistentThreadSaveAction(
            bool isPersistent,
            bool isLiveVoice,
            bool needsReinitialization,
            bool liveVoiceChanged,
            string threadId,
            string assistantId)
        {
            if (!isPersistent)
            {
                return PersistentThreadSaveAction.ClearIds;
            }

            if (isLiveVoice)
            {
                return (needsReinitialization || liveVoiceChanged)
                    ? PersistentThreadSaveAction.ClearIds
                    : PersistentThreadSaveAction.KeepExisting;
            }

            bool hasRealtimeIds = IsRealtimeThreadId(threadId) || IsRealtimeAssistantId(assistantId);
            if (needsReinitialization || liveVoiceChanged || hasRealtimeIds ||
                string.IsNullOrEmpty(threadId) || string.IsNullOrEmpty(assistantId))
            {
                return PersistentThreadSaveAction.InitializeRestThread;
            }

            return PersistentThreadSaveAction.KeepExisting;
        }

        public static AutoStartConversationMode DetermineAutoStartConversationMode(
            InstructorContentData data,
            bool isUpdate,
            bool prevStartConversation,
            bool prevLiveVoice,
            bool isRealtimeActiveOrConnecting)
        {
            if (data == null || data.StartConversation != true)
            {
                return AutoStartConversationMode.None;
            }

            bool supportsRealtime = SupportsRealtimeVoice(data);

            if (isUpdate)
            {
                bool startToggledOn = !prevStartConversation;
                bool liveVoiceToggledOn = !prevLiveVoice && supportsRealtime;
                bool liveVoiceToggledOff = prevLiveVoice && !supportsRealtime;

                if (supportsRealtime)
                {
                    if (isRealtimeActiveOrConnecting || (!startToggledOn && !liveVoiceToggledOn))
                    {
                        return AutoStartConversationMode.None;
                    }
                    return AutoStartConversationMode.RealtimeLiveVoice;
                }

                if (!startToggledOn && !liveVoiceToggledOff)
                {
                    return AutoStartConversationMode.None;
                }
                return AutoStartConversationMode.LegacyRest;
            }

            if (supportsRealtime)
            {
                return isRealtimeActiveOrConnecting
                    ? AutoStartConversationMode.None
                    : AutoStartConversationMode.RealtimeLiveVoice;
            }

            return AutoStartConversationMode.LegacyRest;
        }

        public static bool IsRagModel(AIModel llmModel)
        {
            if (llmModel == null || string.IsNullOrWhiteSpace(llmModel.ApiName))
            {
                return false;
            }

            string api = llmModel.ApiName.Trim();
            if (api.IndexOf("rag", StringComparison.OrdinalIgnoreCase) >= 0 ||
                api.IndexOf("chroma", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            // Standard base chat models do not enable RAG unless explicitly tagged as a Chroma/RAG slug.
            if (api.StartsWith("gpt-", StringComparison.OrdinalIgnoreCase) ||
                api.StartsWith("o1", StringComparison.OrdinalIgnoreCase) ||
                api.StartsWith("o3", StringComparison.OrdinalIgnoreCase) ||
                api.StartsWith("o4", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }

        public async UniTask<bool> StartAsync(bool startUnmuted = true, CancellationToken cancellationToken = default)
        {
            if (_isDisposed)
            {
                return false;
            }

            if (IsSessionActive)
            {
                SetMuted(!startUnmuted);
                return true;
            }

            if (_isConnecting)
            {
                return false;
            }

            var data = _getData();
            if (!SupportsRealtimeVoice(data))
            {
                return false;
            }

            var lee = RootObject.Instance?.LEE;
            if (lee?.ArtificialIntelligenceManager == null)
            {
                Debug.LogWarning("[InstructorRealtimeVoice] ArtificialIntelligenceManager unavailable.");
                return false;
            }

            bool isCollab = false;
            bool isMaster = true;
            string collabSessionId = null;
#if FUSION2
            var collab = RootObject.Instance?.CollaborationManager;
            if (collab != null && collab.IsConnectedToServer)
            {
                isCollab = true;
                isMaster = collab.IsSharedModeMasterClient;
                collabSessionId = !string.IsNullOrWhiteSpace(collab.InvitationCode) ? collab.InvitationCode : collab.SessionName;
            }
#endif
            if (ShouldSuppressLocalSessionForCollaborativeSlave(isCollab, isMaster))
            {
                Debug.Log("[InstructorRealtimeVoice] Observing collaborative slave — suppressing local OpenAI session; subtitles synced via LXR.");
                SetStatus(RealtimeUiStatus.Idle, "Synced via host");
                return false;
            }

            _isConnecting = true;
            SetStatus(RealtimeUiStatus.Connecting, "Connecting Live Voice...");

            try
            {
                EnsureAudioPlayer();
                EnsureLifecycleSubscriptions();

                string sttName = data.SpeechToTextModel?.ApiName ?? data.SpeechToTextModel?.Name;
                if (!string.IsNullOrWhiteSpace(sttName) &&
                    (sttName.IndexOf("whisper", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     sttName.IndexOf("openai", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    sttName = null;
                }

                bool isRag = IsRagModel(data.LanguageModel);
                var config = new RealtimeSessionConfig
                {
                    Name = data.CharacterName,
                    Voice = RealtimeModelCompatibility.ResolveRealtimeVoice(data.TextToSpeechModel?.ApiName, "alloy"),
                    Instructions = data.Prompt,
                    VoiceInstructions = data.VoiceInstruction,
                    Language = sttName,
                    Model = data.LanguageModel?.ApiName,
                    RagModel = isRag ? data.LanguageModel?.ApiName : null,
                    ActivityId = lee.ActivityManager?.Activity?.Id.ToString(),
                    StepId = lee.StepManager?.CurrentStep?.Id.ToString(),
                    SessionId = isCollab ? collabSessionId : null,
                    Mode = (lee.ActivityManager?.IsEditorMode ?? false) ? "editmode" : "viewmode",
                    ThreadId = data.PersistentThread == true ? data.ThreadId : null,
                    AssistantId = data.PersistentThread == true ? data.AssistantId : null,
                    BargeIn = true,
                    StartMuted = !startUnmuted,
                    ConnectTimeoutMs = 6000,
                    BargeInMode = UserSettings.realtimeHandsFreeFullDuplex
                        ? RealtimeBargeInMode.HandsFreeFullDuplex
                        : RealtimeBargeInMode.EchoProtectedBargeIn
                };

                var session = await lee.ArtificialIntelligenceManager.StartRealtimeVoiceSessionAsync(
                    config,
                    lee.MicrophoneManager,
                    _streamingPlayer,
                    cancellationToken);

                if (session == null || _isDisposed)
                {
                    session?.Dispose();
                    SetStatus(RealtimeUiStatus.Idle, "Live Voice unavailable — using standard mode.");
                    NotifyStateChanged();
                    return false;
                }

                AttachSessionEvents(session);
                _session = session;

                if (session.ReadyInfo != null)
                {
                    HandleSessionReady(session.ReadyInfo);
                }

                if (_speakerAudioSource != null && _streamingPlayer != null)
                {
                    _streamingPlayer.EnsureStreamingStarted();
                    LipSyncBinder.AttachStreamingAudio(_speakerAudioSource, _streamingPlayer);
                    // Re-apply after AudioSource.Play() starts so iOS FMOD cannot revert the route to the earpiece.
                    // Skip when native VPIO hardware AEC is active so AVAudioSessionModeVideoChat is not overwritten.
                    if (!session.IsHardwareAecActive)
                    {
                        RealtimeBargeInPolicy.TryConfigurePlatformVoiceAudioMode(
                            session.BargeInPolicy.Mode == RealtimeBargeInMode.HandsFreeFullDuplex,
                            sessionActive: true);
                    }
                }

                SetStatus(session.IsMuted ? RealtimeUiStatus.Muted : RealtimeUiStatus.Listening,
                    session.IsMuted ? "Muted" : "Listening...");
                NotifyStateChanged();
                return true;
            }
            catch (OperationCanceledException)
            {
                SetStatus(RealtimeUiStatus.Idle);
                NotifyStateChanged();
                return false;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[InstructorRealtimeVoice] Failed to start session: {e.Message}");
                SetStatus(RealtimeUiStatus.Idle);
                NotifyStateChanged();
                return false;
            }
            finally
            {
                _isConnecting = false;
            }
        }

        public void SetMuted(bool muted)
        {
            if (_session == null || !IsSessionActive)
            {
                return;
            }

            _session.SetMuted(muted);
            var lee = RootObject.Instance?.LEE;
            var activityId = lee?.ActivityManager?.ActivityId ?? Guid.Empty;
            if (activityId != Guid.Empty && lee?.ActivityEventManager != null)
            {
                var stepId = lee.StepManager?.CurrentStep?.Id;
                var convId = _session.ReadyInfo?.ThreadId ?? _session.ReadyInfo?.SessionId;
                var mode = (lee.ActivityManager?.IsEditorMode ?? false) ? "editmode" : "viewmode";
                if (muted)
                {
                    lee.ActivityEventManager.EmitConversationPausedAsync(activityId, stepId, convId, mode).Forget();
                }
                else
                {
                    lee.ActivityEventManager.EmitConversationResumedAsync(activityId, stepId, convId, mode).Forget();
                }
            }
            if (_streamingPlayer != null && IsSessionActive)
            {
                _streamingPlayer.EnsureStreamingStarted();
            }
            if (muted)
            {
                SetStatus(RealtimeUiStatus.Muted, "Muted");
            }
            else if (Status != RealtimeUiStatus.Thinking &&
                     Status != RealtimeUiStatus.Speaking &&
                     Status != RealtimeUiStatus.Searching)
            {
                SetStatus(RealtimeUiStatus.Listening, "Listening...");
            }
            NotifyStateChanged();
        }

        public bool SendText(string text)
        {
            if (_session == null || !IsSessionActive || string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            bool sent = _session.SendText(text);
            if (sent)
            {
                SetStatus(RealtimeUiStatus.Thinking, "Starting conversation...");
            }
            return sent;
        }

        public async UniTask InterruptAssistantAsync()
        {
            if (_session == null || !IsSessionActive)
            {
                return;
            }

            string itemId = _session.ActiveAssistantItemId;
            if (_session.InterruptAssistant())
            {
                ClearLiveCaption();
                LipSyncBinder.ResetLipSync(_speakerAudioSource);
                Debug.Log($"[LiveVoice][Interrupt] Cleared playback & captions (itemId='{itemId}')");
                SetStatus(RealtimeUiStatus.Interrupted, "Interrupted");
                ResetInterruptedStatusAfterDelayAsync(_statusVersion).Forget();
            }
            await UniTask.CompletedTask;
        }

        public async UniTask StopAsync(bool immediateFlush = true)
        {
            if (_tearingDownSession)
            {
                return;
            }

            _tearingDownSession = true;
            try
            {
                var session = _session;
                _session = null;
                CommitPendingUserTranscript();
                if (immediateFlush)
                {
                    ClearLiveCaption();
                }
                else
                {
                    CommitPendingAssistantTranscript();
                }

                if (session != null)
                {
                    DetachSessionEvents(session);
                    if (immediateFlush)
                    {
                        _streamingPlayer?.StopStreaming();
                        LipSyncBinder.ResetLipSync(_speakerAudioSource);
                        LipSyncBinder.DetachStreamingAudio(_speakerAudioSource, _streamingPlayer);
                        await session.CloseAsync(flushPlayback: true);
                        session.Dispose(flushPlayback: true);
                    }
                    else
                    {
                        await session.CloseAsync(flushPlayback: false);
                        _streamingPlayer?.DrainAndStop();
                        session.Dispose(flushPlayback: false);
                    }
                }
                else if (immediateFlush)
                {
                    _streamingPlayer?.StopStreaming();
                    LipSyncBinder.ResetLipSync(_speakerAudioSource);
                    LipSyncBinder.DetachStreamingAudio(_speakerAudioSource, _streamingPlayer);
                }

                SetStatus(RealtimeUiStatus.Idle);
                NotifyStateChanged();
            }
            finally
            {
                _tearingDownSession = false;
            }
        }

        private void EnsureAudioPlayer()
        {
            if (_speakerAudioSource == null)
            {
                var avatarController = _owner.GetComponent<AvatarAudioController>()
                    ?? _owner.GetComponentInChildren<AvatarAudioController>(true);
                if (avatarController != null && avatarController.AudioSource != null)
                {
                    _speakerAudioSource = avatarController.AudioSource;
                }
                else
                {
                    _speakerAudioSource = _owner.GetComponentInChildren<AudioSource>(true);
                }

                if (_speakerAudioSource == null)
                {
                    _speakerAudioSource = _owner.gameObject.AddComponent<AudioSource>();
                    _speakerAudioSource.playOnAwake = false;
                }
            }

            if (_speakerAudioSource != null)
            {
                _speakerAudioSource.dopplerLevel = 0f;
                _speakerAudioSource.pitch = 1f;

                if (_streamingPlayer == null)
                {
                    _streamingPlayer = _speakerAudioSource.GetComponent<StreamingAudioPlayer>();
                    if (_streamingPlayer == null)
                    {
                        _streamingPlayer = _speakerAudioSource.gameObject.AddComponent<StreamingAudioPlayer>();
                    }
                    _streamingPlayer.OnPlaybackDrained -= HandlePlaybackDrained;
                    _streamingPlayer.OnPlaybackDrained += HandlePlaybackDrained;
                }
            }
        }

        private void EnsureLifecycleSubscriptions()
        {
            if (_subscribedToLifecycle)
            {
                return;
            }

            _subscribedToLifecycle = true;
            UserSettings.RealtimeBargeInModeChanged += OnBargeInSettingChanged;

            var lee = RootObject.Instance?.LEE;
            if (lee?.StepManager != null)
            {
                lee.StepManager.OnStepChanged += OnStepChanged;
            }
            if (lee?.ActivityManager != null)
            {
                lee.ActivityManager.OnActivityClosed += OnActivityClosed;
            }
        }

        private void RemoveLifecycleSubscriptions()
        {
            if (!_subscribedToLifecycle)
            {
                return;
            }

            _subscribedToLifecycle = false;
            UserSettings.RealtimeBargeInModeChanged -= OnBargeInSettingChanged;

            var lee = RootObject.Instance?.LEE;
            if (lee?.StepManager != null)
            {
                lee.StepManager.OnStepChanged -= OnStepChanged;
            }
            if (lee?.ActivityManager != null)
            {
                lee.ActivityManager.OnActivityClosed -= OnActivityClosed;
            }
        }

        private void OnBargeInSettingChanged(bool handsFree)
        {
            var mode = handsFree ? RealtimeBargeInMode.HandsFreeFullDuplex : RealtimeBargeInMode.EchoProtectedBargeIn;
            _session?.SetBargeInMode(mode);
        }

        private void OnStepChanged(ActivityStep _)
        {
            StopAsync(immediateFlush: true).Forget();
        }

        private void OnActivityClosed()
        {
            StopAsync(immediateFlush: true).Forget();
        }

        private void AttachSessionEvents(RealtimeVoiceSession session)
        {
            session.OnSessionReady += HandleSessionReady;
            session.OnUserSpeechStarted += HandleUserSpeechStarted;
            session.OnUserSpeechStopped += HandleUserSpeechStopped;
            session.OnUserTranscriptDelta += HandleUserTranscriptDelta;
            session.OnUserTranscriptCompleted += HandleUserTranscriptCompleted;
            session.OnAssistantAudioStart += HandleAssistantAudioStart;
            session.OnAssistantTranscriptDelta += HandleAssistantTranscriptDelta;
            session.OnAssistantTranscriptCompleted += HandleAssistantTranscriptCompleted;
            session.OnAssistantInterrupted += HandleAssistantInterrupted;
            session.OnAssistantTurnDone += HandleAssistantTurnDone;
            session.OnToolStatus += HandleToolStatus;
            session.OnError += HandleError;
            session.OnDisconnected += HandleDisconnected;
        }

        private void DetachSessionEvents(RealtimeVoiceSession session)
        {
            session.OnSessionReady -= HandleSessionReady;
            session.OnUserSpeechStarted -= HandleUserSpeechStarted;
            session.OnUserSpeechStopped -= HandleUserSpeechStopped;
            session.OnUserTranscriptDelta -= HandleUserTranscriptDelta;
            session.OnUserTranscriptCompleted -= HandleUserTranscriptCompleted;
            session.OnAssistantAudioStart -= HandleAssistantAudioStart;
            session.OnAssistantTranscriptDelta -= HandleAssistantTranscriptDelta;
            session.OnAssistantTranscriptCompleted -= HandleAssistantTranscriptCompleted;
            session.OnAssistantInterrupted -= HandleAssistantInterrupted;
            session.OnAssistantTurnDone -= HandleAssistantTurnDone;
            session.OnToolStatus -= HandleToolStatus;
            session.OnError -= HandleError;
            session.OnDisconnected -= HandleDisconnected;
        }

        private void HandleSessionReady(RealtimeSessionReadyInfo info)
        {
            if (info == null) return;

            var data = _getData();
            if (data != null)
            {
                if (IsRagModel(data.LanguageModel) && !info.RagEnabled)
                {
                    Debug.LogWarning($"[InstructorRealtimeVoice] Instructor '{data.CharacterName}' uses RAG model '{data.LanguageModel?.ApiName}', but LXR session.ready reported rag_enabled=false.");
                }

                if (data.PersistentThread == true)
                {
                    _onSessionIdsReceived?.Invoke(info.ThreadId, info.AssistantId);
                }
            }
        }

        private void HandleUserSpeechStarted()
        {
            LipSyncBinder.ResetLipSync(_speakerAudioSource);
            ClearLiveCaption();
            _pendingUserTranscript.Clear();
            SetStatus(IsMuted ? RealtimeUiStatus.Muted : RealtimeUiStatus.Listening, "Listening...");
        }

        private void HandleUserSpeechStopped()
        {
            SetStatus(IsMuted ? RealtimeUiStatus.Muted : RealtimeUiStatus.Listening);
        }

        private void HandleUserTranscriptDelta(string delta)
        {
            if (string.IsNullOrEmpty(delta)) return;
            _pendingUserTranscript.Append(delta);
            ShowLiveCaption(_pendingUserTranscript.ToString(), 6f, "You");
        }

        private void HandleUserTranscriptCompleted(string transcript)
        {
            string finalText = !string.IsNullOrWhiteSpace(transcript) ? transcript : _pendingUserTranscript.ToString();
            _pendingUserTranscript.Clear();
            if (!string.IsNullOrWhiteSpace(finalText))
            {
                _lastCommittedUserTranscript = finalText;
                Debug.Log($"[LiveVoice][STT] User: {finalText}");
                ShowLiveCaption(finalText, 5f, "You");
            }
        }

        private void HandleAssistantAudioStart(string _)
        {
            CommitPendingAssistantTranscript();
            _pendingAssistantTranscript.Clear();
            SetStatus(RealtimeUiStatus.Speaking, "Speaking...");
        }

        private void HandleAssistantTranscriptDelta(string delta)
        {
            if (string.IsNullOrEmpty(delta)) return;
            _pendingAssistantTranscript.Append(delta);
            ShowLiveCaption(_pendingAssistantTranscript.ToString(), 8f, GetSpeakerName());
        }

        private void HandleAssistantTranscriptCompleted(string transcript)
        {
            string finalText = !string.IsNullOrWhiteSpace(transcript) ? transcript : _pendingAssistantTranscript.ToString();
            _pendingAssistantTranscript.Clear();
            CommitAssistantTranscriptText(finalText);
        }

        private void HandleAssistantInterrupted(string itemId)
        {
            ClearLiveCaption();
            LipSyncBinder.ResetLipSync(_speakerAudioSource);
            Debug.Log($"[LiveVoice][Interrupt] Cleared playback & captions (itemId='{itemId}')");
            SetStatus(RealtimeUiStatus.Interrupted, "Interrupted");
            ResetInterruptedStatusAfterDelayAsync(_statusVersion).Forget();
        }

        private async UniTaskVoid ResetInterruptedStatusAfterDelayAsync(int expectedVersion)
        {
            await UniTask.Delay(1500);
            if (!_isDisposed && _statusVersion == expectedVersion && Status == RealtimeUiStatus.Interrupted && IsSessionActive)
            {
                SetStatus(IsMuted ? RealtimeUiStatus.Muted : RealtimeUiStatus.Listening);
            }
        }

        private void HandleAssistantTurnDone(string _)
        {
            CommitPendingAssistantTranscript();
            // Do NOT reset uLipSync here: StreamingAudioPlayer.MarkTurnDone() drains buffered tail audio cleanly,
            // and HandlePlaybackDrained will reset uLipSync once the speaker finishes!
            SetStatus(IsMuted ? RealtimeUiStatus.Muted : RealtimeUiStatus.Listening);
        }

        private void HandlePlaybackDrained()
        {
            LipSyncBinder.ResetLipSync(_speakerAudioSource);
            if (!IsSessionActive)
            {
                LipSyncBinder.DetachStreamingAudio(_speakerAudioSource, _streamingPlayer);
            }
        }

        private void HandleToolStatus(string toolName, string status)
        {
            if (string.Equals(status, "running", StringComparison.OrdinalIgnoreCase))
            {
                SetStatus(RealtimeUiStatus.Searching, "Searching knowledge base...");
            }
            else if (Status == RealtimeUiStatus.Searching)
            {
                SetStatus(IsMuted ? RealtimeUiStatus.Muted : RealtimeUiStatus.Listening);
            }
        }

        private void HandleError(string code, string message, bool recoverable)
        {
            Debug.LogWarning($"[InstructorRealtimeVoice] Error ({code}, recoverable={recoverable}): {message}");
            if (recoverable)
            {
                if (!string.IsNullOrWhiteSpace(message))
                {
                    Toast.Instance?.Show(message);
                }
                return;
            }

            CommitPendingUserTranscript();
            CommitPendingAssistantTranscript();
            _streamingPlayer?.DrainAndStop();

            if (!string.IsNullOrWhiteSpace(message))
            {
                Toast.Instance?.Show($"Live Voice error ({code}): {message}");
            }
        }

        private void HandleDisconnected(int closeCode, string reason, bool wasClean, RealtimeCloseDiagnostics diag)
        {
            CommitPendingUserTranscript();
            CommitPendingAssistantTranscript();

            var oldSession = _session;
            _session = null;
            if (oldSession != null)
            {
                DetachSessionEvents(oldSession);
                oldSession.Dispose(flushPlayback: false);
            }

            // Always drain/stop the streaming player on disconnect (including clean close) so the AudioSource is released.
            _streamingPlayer?.DrainAndStop();
            if (_streamingPlayer != null && !_streamingPlayer.IsStreamingActive)
            {
                LipSyncBinder.ResetLipSync(_speakerAudioSource);
                LipSyncBinder.DetachStreamingAudio(_speakerAudioSource, _streamingPlayer);
            }

            string disconnectMessage = "Disconnected";
            if (closeCode == RealtimeCloseCodes.IdleTimeout)
            {
                disconnectMessage = "Paused (idle)";
                Toast.Instance?.Show("Live Voice paused after inactivity — tap Mic to resume");
            }
            else if (!wasClean && closeCode != RealtimeCloseCodes.Normal)
            {
                string detail = string.IsNullOrWhiteSpace(reason) ? $"code {closeCode}" : $"{closeCode}: {reason}";
                disconnectMessage = $"Disconnected ({detail})";
                Toast.Instance?.Show($"Live Voice disconnected ({detail}) — tap Mic to reconnect");
            }

            Debug.Log(
                $"[InstructorRealtimeVoice] Disconnected code={closeCode} clean={wasClean} reason='{reason}' " +
                $"elapsedMs={diag?.ElapsedMs ?? 0} rxMs={diag?.ReceivedAudioMs ?? 0} txFrames={diag?.SentAudioFrames ?? 0}");

            SetStatus(RealtimeUiStatus.Disconnected, disconnectMessage);
            NotifyStateChanged();
        }

        private void CommitPendingUserTranscript()
        {
            if (_pendingUserTranscript.Length == 0) return;
            string text = _pendingUserTranscript.ToString();
            _pendingUserTranscript.Clear();
            if (!string.IsNullOrWhiteSpace(text) && text != _lastCommittedUserTranscript)
            {
                _lastCommittedUserTranscript = text;
                Debug.Log($"[LiveVoice][STT] User: {text}");
                ShowLiveCaption(text, 5f, "You");
            }
        }

        private void CommitPendingAssistantTranscript()
        {
            if (_pendingAssistantTranscript.Length == 0) return;
            string text = _pendingAssistantTranscript.ToString();
            _pendingAssistantTranscript.Clear();
            CommitAssistantTranscriptText(text);
        }

        private void CommitAssistantTranscriptText(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text == _lastCommittedAssistantTranscript)
            {
                return;
            }

            _lastCommittedAssistantTranscript = text;
            Debug.Log($"[LiveVoice][Assistant] {GetSpeakerName()}: {text}");
            ShowLiveCaption(text, 6f, GetSpeakerName());
            _onAssistantSpoken?.Invoke(text, 6f);
        }

        private void ClearLiveCaption()
        {
            _pendingAssistantTranscript.Clear();
            _lastCommittedAssistantTranscript = null;
            CaptionManager.Instance?.Clear();
            EventManager.HideCaption();
        }

        private void ShowLiveCaption(string text, float duration, string speaker)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            EventManager.ShowCaption(text, duration, speaker);
        }

        private string GetSpeakerName()
        {
            var data = _getData();
            return !string.IsNullOrEmpty(data?.CharacterName) ? data.CharacterName : "Virtual Instructor";
        }

        private void SetStatus(RealtimeUiStatus status, string message = null)
        {
            _statusVersion++;
            Status = status;
            OnRealtimeStatusChanged?.Invoke(status, message ?? string.Empty);
        }

        private void NotifyStateChanged()
        {
            OnRealtimeStateChanged?.Invoke(IsSessionActive, IsMuted);
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            RemoveLifecycleSubscriptions();
            if (_streamingPlayer != null)
            {
                _streamingPlayer.OnPlaybackDrained -= HandlePlaybackDrained;
            }

            StopAsync(immediateFlush: true).Forget();
        }

        public static AIModel SelectPreferredTtsModel(IList<AIModel> models, string configName = null)
        {
            if (models == null || models.Count == 0) return null;

            if (!string.IsNullOrEmpty(configName))
            {
                for (int i = 0; i < models.Count; i++)
                {
                    if (models[i] != null && string.Equals(models[i].ApiName, configName, StringComparison.OrdinalIgnoreCase))
                        return models[i];
                }

                string canonical = RealtimeModelCompatibility.ResolveRealtimeVoice(configName);
                for (int i = 0; i < models.Count; i++)
                {
                    if (models[i] != null && string.Equals(models[i].ApiName, canonical, StringComparison.OrdinalIgnoreCase))
                        return models[i];
                }
            }

            // Prefer canonical "alloy" or any canonical Realtime voice over legacy/non-realtime defaults.
            for (int i = 0; i < models.Count; i++)
            {
                if (models[i] != null && string.Equals(models[i].ApiName, "alloy", StringComparison.OrdinalIgnoreCase))
                    return models[i];
            }

            for (int i = 0; i < models.Count; i++)
            {
                if (models[i] != null &&
                    RealtimeModelCompatibility.TryResolveRealtimeVoice(models[i].ApiName, out string resolved) &&
                    string.Equals(resolved, models[i].ApiName, StringComparison.OrdinalIgnoreCase))
                    return models[i];
            }

            return models[0];
        }
    }
}
