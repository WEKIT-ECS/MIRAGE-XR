using System;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace MirageXR.View
{
    /// <summary>
    /// Represents a virtual instructor entity within the scene that can process user input,
    /// generate AI-driven responses, and return spoken output via audio clips.
    /// 
    /// Instructors are dynamically added and removed at runtime and are managed by the
    /// <see cref="VirtualInstructorOrchestrator"/>. This class serves as a bridge between user input,
    /// AI interaction, and audio output.
    /// </summary>

    public class Instructor : MonoBehaviour, IVirtualInstructor
    {
        private static IArtificialIntelligenceManager ArtificialIntelligenceManager => RootObject.Instance.LEE.ArtificialIntelligenceManager;

        public event Action<AudioClip> OnInstructorResponseAvailable;
        public event Action<string, float> OnInstructorSpokenText;
        public event Action<bool, bool> OnRealtimeStateChanged;
        public event Action<RealtimeUiStatus, string> OnRealtimeStatusChanged;
        
        private const float CharacterHeight = 1.8f;

        private Animator _animator;
        private Content<InstructorContentData> _instructorContent;
        private string _assistantId;
        private string _threadId;
        private string _realtimeAssistantId;
        private string _realtimeThreadId;
        private string _history;
        private string _lastSpokenText;
        private InstructorRealtimeVoiceController _realtimeController;
        private bool _prevStartConversation;
        private bool _prevLiveVoice;
        private CancellationTokenSource _startConversationCts;
        private CancellationTokenSource _destroyCts;
        private bool _isInitializingRest;
        private UniTaskCompletionSource<bool> _initRestTcs;

        private CancellationToken GetDestroyToken()
        {
            if (_destroyCts == null)
            {
                _destroyCts = new CancellationTokenSource();
            }
            return _destroyCts.Token;
        }

        public bool SupportsRealtimeVoice => InstructorRealtimeVoiceController.SupportsRealtimeVoice(_instructorContent?.ContentData);
        public bool IsRealtimeSessionActive => _realtimeController != null && _realtimeController.IsSessionActive;
        public bool IsRealtimeMuted => _realtimeController == null || _realtimeController.IsMuted;
        public RealtimeUiStatus RealtimeStatus => _realtimeController?.Status ?? RealtimeUiStatus.Idle;

        public RealtimeBargeInMode BargeInMode
        {
            get => GetRealtimeController().BargeInMode;
            set => GetRealtimeController().BargeInMode = value;
        }

        [SerializeField] private GameObject _loadingIndicatorPrefab;
        private GameObject _currentLoadingIndicator;

        [SerializeField] private GameObject _controlPanelPrefab;
        private GameObject _controlPanelInstance;

        public Vector3 Position => transform.position;
        
        public async UniTask InitializeAsync(Content<InstructorContentData> content)
        {
            _animator = GetComponentInChildren<Animator>();
            _instructorContent = content;

            var boxCollider = GetComponentInChildren<BoxCollider>();
            if (boxCollider != null)
            {
                var size = boxCollider.size;
                boxCollider.size = new Vector3(size.x, CharacterHeight, size.z);
                var center = boxCollider.center;
                boxCollider.center = new Vector3(center.x, CharacterHeight * 0.5f, center.z);
            }

            gameObject.name = content.ContentData.CharacterName;
            PlayAnimationClip(content.ContentData.AnimationClip);

            RootObject.Instance.VirtualInstructorOrchestrator.AddInstructor(this);

            var data = _instructorContent.ContentData;

            if (RootObject.Instance?.LEE?.ActivityEventManager != null)
            {
                RootObject.Instance.LEE.ActivityEventManager.OnRemoteConversationMessage += OnRemoteConversationMessage;
            }

            if (data != null && HasValidRestIds(data.ThreadId, data.AssistantId))
            {
                _threadId = data.ThreadId;
                _assistantId = data.AssistantId;
            }
            else if (data != null && HasRealtimeIds(data.ThreadId, data.AssistantId))
            {
                _realtimeThreadId = data.ThreadId;
                _realtimeAssistantId = data.AssistantId;
            }

            if (!IsObservingCollaborativeSlave() && (data == null || !data.LiveVoice || !InstructorRealtimeVoiceController.SupportsRealtimeVoice(data)))
            {
                if (!HasValidRestIds(_threadId, _assistantId))
                {
                    await EnsureRestInitializedAsync();
                }
            }

            if (data != null)
            {
                if (data.StandOnFloorPlane && RootObject.Instance?.FloorManagerWithRaycastFallback != null)
                {
                    var floorY = RootObject.Instance.FloorManagerWithRaycastFallback.GetFloorHeight(transform.position);
                    transform.position = new Vector3(transform.position.x, floorY, transform.position.z);
                }

                var turnToUser = GetComponentInChildren<TurnToUser>() ?? GetComponent<TurnToUser>();
                if (turnToUser != null)
                {
                    turnToUser.enabled = data.EyesFollowUser;
                }
                else if (data.EyesFollowUser)
                {
                    turnToUser = gameObject.AddComponent<TurnToUser>();
                    turnToUser.RotationOffset = Quaternion.Euler(0, 180, 0);
                }
            }

            try 
            {
                var handle = Addressables.LoadAssetAsync<GameObject>("LoadingIndicator");
                await handle.Task;
                if (handle.Status == AsyncOperationStatus.Succeeded)
                {
                    _loadingIndicatorPrefab = handle.Result;
                    _currentLoadingIndicator = Instantiate(_loadingIndicatorPrefab, transform);
                    _currentLoadingIndicator.transform.localPosition = Vector3.zero + Vector3.up * 1.9f;
                    _currentLoadingIndicator.transform.localRotation = Quaternion.identity;
                    _currentLoadingIndicator.SetActive(false);
                }
                else
                {
                    Debug.LogWarning("Failed to load LoadingIndicator prefab via Addressables. Check if 'LoadingIndicator' address is correct.");
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"Error loading LoadingIndicator: {e.Message}");
            }

            try
            {
                SetupSpatialControlPanel();
            }
            catch (Exception e)
            {
                Debug.LogError($"Error setting up spatial VI Control Panel: {e.Message}");
            }

            if (data != null)
            {
                _prevStartConversation = data.StartConversation == true;
                _prevLiveVoice = InstructorRealtimeVoiceController.SupportsRealtimeVoice(data);
                TriggerAutoStartConversationIfNeeded(data, isUpdate: false, prevStartConversation: false, prevLiveVoice: false);
            }
        }

        /// <summary>
        /// Updates the instructor content configuration dynamically without re-instantiating the GameObject.
        /// Useful when editing options (e.g., persistent thread, follow user) in Edit Mode.
        /// </summary>
        public void UpdateContent(Content<InstructorContentData> content)
        {
            _instructorContent = content;
            var data = content?.ContentData;
            if (data == null) return;

            if (HasValidRestIds(data.ThreadId, data.AssistantId))
            {
                _threadId = data.ThreadId;
                _assistantId = data.AssistantId;
            }
            else if (HasRealtimeIds(data.ThreadId, data.AssistantId))
            {
                _realtimeThreadId = data.ThreadId;
                _realtimeAssistantId = data.AssistantId;
                _threadId = null;
                _assistantId = null;
            }
            else
            {
                _threadId = null;
                _assistantId = null;
                _realtimeThreadId = null;
                _realtimeAssistantId = null;
            }

            gameObject.name = data.CharacterName;
            PlayAnimationClip(data.AnimationClip);

            if (!data.LiveVoice || !InstructorRealtimeVoiceController.SupportsRealtimeVoice(data))
            {
                CancelPendingAutoStart();
                if (_realtimeController != null)
                {
                    _realtimeController.StopAsync(true).Forget();
                }
            }

            if (data.StartConversation != true)
            {
                CancelPendingAutoStart();
            }

            RootObject.Instance?.VirtualInstructorOrchestrator?.NotifyInstructorUpdated(this);

            if (data.StandOnFloorPlane && RootObject.Instance?.FloorManagerWithRaycastFallback != null)
            {
                var floorY = RootObject.Instance.FloorManagerWithRaycastFallback.GetFloorHeight(transform.position);
                transform.position = new Vector3(transform.position.x, floorY, transform.position.z);
            }

            var turnToUser = GetComponentInChildren<TurnToUser>() ?? GetComponent<TurnToUser>();
            if (turnToUser != null)
            {
                turnToUser.enabled = data.EyesFollowUser;
            }
            else if (data.EyesFollowUser)
            {
                turnToUser = gameObject.AddComponent<TurnToUser>();
                turnToUser.RotationOffset = Quaternion.Euler(0, 180, 0);
            }

            bool prevStart = _prevStartConversation;
            bool prevLive = _prevLiveVoice;
            _prevStartConversation = data.StartConversation == true;
            _prevLiveVoice = InstructorRealtimeVoiceController.SupportsRealtimeVoice(data);

            TriggerAutoStartConversationIfNeeded(data, isUpdate: true, prevStart, prevLive);
        }

        private void CancelPendingAutoStart()
        {
            if (_startConversationCts != null)
            {
                _startConversationCts.Cancel();
                _startConversationCts.Dispose();
                _startConversationCts = null;
            }
        }

        private static bool IsObservingCollaborativeSlave()
        {
#if FUSION2
            var collab = RootObject.Instance?.CollaborationManager;
            if (collab != null)
            {
                return InstructorRealtimeVoiceController.ShouldSuppressLocalSessionForCollaborativeSlave(
                    collab.IsConnectedToServer,
                    collab.IsSharedModeMasterClient);
            }
#endif
            return false;
        }

        private void OnRemoteConversationMessage(ActivityConversationMessageDto msg)
        {
            if (msg == null || !IsObservingCollaborativeSlave())
            {
                return;
            }

            if (msg.Interrupted)
            {
                CaptionManager.Instance?.Clear();
                EventManager.HideCaption();
                return;
            }

            if (!string.IsNullOrWhiteSpace(msg.Content))
            {
                string speaker = string.Equals(msg.Role, "user", StringComparison.OrdinalIgnoreCase)
                    ? (!string.IsNullOrWhiteSpace(msg.Username) ? msg.Username : "Host")
                    : (_instructorContent?.ContentData?.CharacterName ?? "Virtual Instructor");
                EventManager.ShowCaption(msg.Content, 6f, speaker);
                if (!string.Equals(msg.Role, "user", StringComparison.OrdinalIgnoreCase))
                {
                    OnInstructorSpokenText?.Invoke(msg.Content, 6f);
                }
            }
        }

        private void TriggerAutoStartConversationIfNeeded(
            InstructorContentData data,
            bool isUpdate,
            bool prevStartConversation,
            bool prevLiveVoice)
        {
            if (IsObservingCollaborativeSlave())
            {
                return;
            }

            bool realtimeBusy = IsRealtimeSessionActive || (_realtimeController?.IsConnecting ?? false);
            var mode = InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(
                data,
                isUpdate,
                prevStartConversation,
                prevLiveVoice,
                realtimeBusy);

            if (mode == AutoStartConversationMode.None)
            {
                return;
            }

            CancelPendingAutoStart();
            _startConversationCts = new CancellationTokenSource();
            var token = _startConversationCts.Token;

            if (mode == AutoStartConversationMode.RealtimeLiveVoice)
            {
                StartLiveVoiceConversationAsync(token).Forget();
            }
            else
            {
                StartConversationAsync(token).Forget();
            }
        }

        private async UniTaskVoid StartLiveVoiceConversationAsync(CancellationToken token)
        {
            try
            {
                await UniTask.Delay(500, cancellationToken: token);
                if (this == null || token.IsCancellationRequested) return;

                var data = _instructorContent?.ContentData;
                if (data == null || data.StartConversation != true || !InstructorRealtimeVoiceController.SupportsRealtimeVoice(data))
                {
                    return;
                }

                var controller = GetRealtimeController();
                if (controller.IsSessionActive || controller.IsConnecting)
                {
                    return;
                }

                // Connect muted, send "get started" so the silence guard is armed, then unmute immediately.
                // Retry once on failure rather than falling back to legacy REST mode.
                bool started = false;
                for (int attempt = 1; attempt <= RealtimeRecorderUiCoordinator.MaxConnectAttempts; attempt++)
                {
                    if (this == null || token.IsCancellationRequested) return;
                    if (attempt > 1)
                    {
                        await UniTask.Delay(RealtimeRecorderUiCoordinator.ReconnectDelayMs, cancellationToken: token);
                        if (this == null || token.IsCancellationRequested) return;
                    }

                    started = await controller.StartAsync(startUnmuted: false, cancellationToken: token);
                    if (started)
                    {
                        break;
                    }
                }

                if (this == null || token.IsCancellationRequested) return;

                if (started)
                {
                    controller.SendText("get started");
                    controller.SetMuted(false);
                }
                else
                {
                    Debug.LogWarning("[Instructor] Live Voice auto-start unavailable after retries; staying in Live Voice standby.");
                    Toast.Instance?.Show("Live Voice unavailable — tap Mic to retry");
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Instructor] StartLiveVoiceConversation failed: {ex.Message}");
            }
        }

        private async UniTaskVoid StartConversationAsync(CancellationToken token = default)
        {
            try
            {
                await StartConversationInternalAsync(token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Instructor] StartConversation failed: {ex.Message}");
            }
        }

        private async UniTask StartConversationInternalAsync(CancellationToken token)
        {
            await UniTask.Delay(500, cancellationToken: token);
            if (this == null || token.IsCancellationRequested) return;

            var clip = await AskInstructorWithStringQuestion("get started");
            if (this == null || token.IsCancellationRequested) return;

            if (clip != null)
            {
                PlayAudio(clip);
            }
        }

        private void Update()
        {
            var data = _instructorContent?.ContentData;
            if (data == null) return;

            if (data.FollowUser)
            {
                var cam = RootObject.Instance?.BaseCamera?.transform ?? Camera.main?.transform;
                if (cam != null)
                {
                    var targetPos = new Vector3(cam.position.x, transform.position.y, cam.position.z);
                    var distance = Vector3.Distance(transform.position, targetPos);
                    if (distance > 2.0f)
                    {
                        var dir = (targetPos - transform.position).normalized;
                        transform.position += dir * (1.2f * Time.deltaTime);
                        PlayAnimationClip("Walk");
                    }
                    else
                    {
                        PlayAnimationClip(data.AnimationClip ?? "Idle");
                    }
                }
            }

            if (data.StandOnFloorPlane && RootObject.Instance?.FloorManagerWithRaycastFallback != null)
            {
                var floorY = RootObject.Instance.FloorManagerWithRaycastFallback.GetFloorHeight(transform.position);
                if (Mathf.Abs(transform.position.y - floorY) > 0.05f)
                {
                    transform.position = new Vector3(transform.position.x, Mathf.Lerp(transform.position.y, floorY, Time.deltaTime * 5f), transform.position.z);
                }
            }
        }

        private void PlayAnimationClip(string clipName)     //temp
        {
            if (_animator != null)
            {
                foreach (var param in _animator.parameters)
                {
                    _animator.SetBool(param.name, param.name == clipName);
                }
            }
        }

        /// <summary>
        /// Triggers playback of the instructor's response audio.
        /// If an <see cref="AvatarAudioController"/> component is attached to the GameObject,
        /// the audio clip is played directly.  Otherwise, the <see cref="OnInstructorResponseAvailable"/>
        /// event is invoked, allowing external systems (e.g. UI components) to handle playback.
        /// </summary>
        /// <param name="clip">The <see cref="AudioClip"/> containing the instructor's spoken response.</param>
        public void PlayAudio(AudioClip clip)
        {
            var audioController = GetComponent<AvatarAudioController>();
            if (audioController != null)
            {
                audioController.PlayAudio(clip);
            }
            else
            {
                OnInstructorResponseAvailable?.Invoke(clip);
            }

            if (!string.IsNullOrEmpty(_lastSpokenText))
            {
                float duration = clip != null ? clip.length : 5f;
                string speaker = !string.IsNullOrEmpty(_instructorContent?.ContentData?.CharacterName) 
                    ? _instructorContent.ContentData.CharacterName 
                    : "Virtual Instructor";
                CaptionManager.Instance?.ShowCaption(_lastSpokenText, duration, speaker);
                EventManager.ShowCaption(_lastSpokenText, duration, speaker);
                OnInstructorSpokenText?.Invoke(_lastSpokenText, duration);
            }
        }

        public void StopAudio()
        {
            var audioController = GetComponent<AvatarAudioController>();
            if (audioController != null)
            {
                audioController.StopAudio();
            }
        }

        private void SetWaitingState(bool isWaiting)
        {
            if (_currentLoadingIndicator != null)
            {
                _currentLoadingIndicator.SetActive(isWaiting);
            }
        }

		/// <summary>
		/// Retrieves the AI model for text-to-speech functionality.
		/// </summary>
		/// <returns>The AI model for text-to-speech functionality.</returns>
		public AIModel GetTextToSpeechModel()
        {
            return _instructorContent.ContentData.TextToSpeechModel;
        }

        /// <summary>
        /// Asks the virtual instructor a question.
        /// </summary>
        /// <param name="inputAudio">The input audio clip representing the question of the user.</param>
        /// <returns>A clip containing the response from the virtual instructor.</returns>
        public async UniTask<AudioClip> AskVirtualInstructorAudio(AudioClip inputAudio)
        {
            if (inputAudio == null)
            {
                AppLog.LogWarning("[Instructor] AskVirtualInstructorAudio received null audio clip.");
                return null;
            }

            SetWaitingState(true);
            try
            {
                if (!AudioInputValidator.HasSpeechEnergy(inputAudio))
                {
                    AppLog.LogWarning("[Instructor] Recorded audio below speech energy threshold; skipping STT/LLM.");
                    return await ConvertTextToSpeech(AudioInputValidator.GetUncaughtInputFallbackMessage());
                }

                var message = await ArtificialIntelligenceManager.ConvertSpeechToTextAsync(inputAudio, _instructorContent.ContentData.SpeechToTextModel.ApiName);
                if (!AudioInputValidator.HasMeaningfulTranscript(message))
                {
                    AppLog.LogWarning("[Instructor] Speech to text returned empty or non-meaningful transcript; skipping LLM.");
                    return await ConvertTextToSpeech(AudioInputValidator.GetUncaughtInputFallbackMessage());
                }
                Debug.Log($"[Instructor][STT] User: {message}");
                AppLog.LogDebug($"AI question: '{message}'");
                if (!await EnsureRestInitializedAsync(notifyUserOnFailure: true))
                {
                    return null;
                }
                var response = await ArtificialIntelligenceManager.SendMessageToAssistantAsync(_instructorContent.ContentData.LanguageModel.ApiName, message, _instructorContent.ContentData.Prompt, _assistantId, _threadId);
                if (string.IsNullOrEmpty(response))
                {
                    AppLog.LogWarning("[Instructor] Received null or empty response from assistant.");
                    return null;
                }
                AppLog.LogDebug($"AI response: '{response}'");
                _lastSpokenText = response;
                var clip = await ArtificialIntelligenceManager.ConvertTextToSpeechAsync(response, _instructorContent.ContentData.TextToSpeechModel.ApiName, GetVoiceInstruction());
                return clip;
            }
            finally
            {
                SetWaitingState(false);
            }
        }

        /// <summary>
        /// Sends a message to the virtual instructor and returns the corresponding speech audio clip.
        /// </summary>
        /// <param name="message">Message to be sent along with the message queue.</param>
        /// <param name="messageQueue">the message queue is a set of event that should be included in the answer</param>
        /// <returns>The speech audio clip generated by the virtual instructor in response to the message.</returns>
        public async UniTask<AudioClip> AskInstructorWithStringQuestion(string message)
        {
            SetWaitingState(true);
            try
            {
                if (!await EnsureRestInitializedAsync(notifyUserOnFailure: true))
                {
                    return null;
                }
                var response = await ArtificialIntelligenceManager.SendMessageToAssistantAsync(_instructorContent.ContentData.LanguageModel.ApiName, message, _instructorContent.ContentData.Prompt, _assistantId, _threadId);
                if (string.IsNullOrEmpty(response))
                {
                    AppLog.LogWarning("[Instructor] Received null or empty response from assistant.");
                    return null;
                }
                _lastSpokenText = response;
                var clip = await ArtificialIntelligenceManager.ConvertTextToSpeechAsync(response, _instructorContent.ContentData.TextToSpeechModel.ApiName, GetVoiceInstruction());

                return clip;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.Log("An error occurred: " + ex.Message);
                return null; 
            }
            finally
            {
                SetWaitingState(false);
            }
        }

        /// <summary>
        /// Converts a text message to speech using the specified model.
        /// </summary>
        /// <param name="message">The text message to be converted to speech.</param>
        /// <returns>An async task that represents the asynchronous operation. The task result contains the audio clip representing the converted speech.</returns>
        public async UniTask<AudioClip> ConvertTextToSpeech(string message)
        {
            _lastSpokenText = message;
            var clip = await ArtificialIntelligenceManager.ConvertTextToSpeechAsync(message, _instructorContent.ContentData.TextToSpeechModel.ApiName, GetVoiceInstruction());
            return clip;
        }

        private string GetVoiceInstruction()
        {
            return !string.IsNullOrEmpty(_instructorContent.ContentData.VoiceInstruction) ? _instructorContent.ContentData.VoiceInstruction : "neutral";
        }

        /// <summary>
        /// CreateContext method is responsible for concatenation the history  and the prompt to a String.
        /// </summary>
        private string CreateContext(string messageQueue = "")
        {
            return !string.IsNullOrEmpty(_history)
                ? _instructorContent.ContentData.Prompt + _history + messageQueue
                : _instructorContent.ContentData.Prompt;
        }

        private void SetupSpatialControlPanel()
        {
            var platformManager = RootObject.Instance?.PlatformManager;
            bool isSpatial = platformManager != null && 
                (platformManager.WorldSpaceUi || platformManager.GetUiType() == UiType.Spatial);

            if (!isSpatial)
            {
                return;
            }

            if (_controlPanelPrefab == null)
            {
                _controlPanelPrefab = Resources.Load<GameObject>("VI_Control_Panel");
#if UNITY_EDITOR
                if (_controlPanelPrefab == null)
                {
                    _controlPanelPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                        "Assets/MirageXR/ContentTypes/VirtualInstructor/Resources/VI_Control_Panel.prefab");
                }
#endif
            }

            if (_controlPanelPrefab == null)
            {
                Debug.LogWarning("[Instructor] VI_Control_Panel prefab could not be loaded.");
                return;
            }

            var avatarRoot = _animator != null ? _animator.transform : transform;
            _controlPanelInstance = Instantiate(_controlPanelPrefab, avatarRoot);
            _controlPanelInstance.name = "VI_Control_Panel";
            _controlPanelInstance.transform.localScale = Vector3.one * 0.001f;

            UpdateControlPanelTransform();
        }

        private void LateUpdate()
        {
            UpdateControlPanelTransform();
        }

        private void UpdateControlPanelTransform()
        {
            if (_controlPanelInstance == null) return;

            var avatarRoot = _animator != null ? _animator.transform : transform;
            Transform chestBone = null;
            if (_animator != null && _animator.isHuman)
            {
                chestBone = _animator.GetBoneTransform(HumanBodyBones.Chest) 
                         ?? _animator.GetBoneTransform(HumanBodyBones.UpperChest)
                         ?? _animator.GetBoneTransform(HumanBodyBones.Spine);
            }

            Vector3 chestWorldPos = chestBone != null 
                ? chestBone.position 
                : avatarRoot.position + avatarRoot.up * 1.3f;

            Vector3 avatarForward = avatarRoot.forward;
            Vector3 targetPos = chestWorldPos + avatarForward * 0.22f;

            _controlPanelInstance.transform.position = targetPos;

            if (Camera.main != null)
            {
                Vector3 dirToCam = Camera.main.transform.position - targetPos;
                dirToCam.y = 0;
                if (dirToCam.sqrMagnitude > 0.001f)
                {
                    _controlPanelInstance.transform.rotation = Quaternion.LookRotation(-dirToCam.normalized, Vector3.up);
                }
                else
                {
                    _controlPanelInstance.transform.rotation = Quaternion.LookRotation(-avatarForward, Vector3.up);
                }
            }
            else
            {
                _controlPanelInstance.transform.rotation = Quaternion.LookRotation(-avatarForward, Vector3.up);
            }
        }

        private InstructorRealtimeVoiceController GetRealtimeController()
        {
            if (_realtimeController != null) return _realtimeController;

            _realtimeController = new InstructorRealtimeVoiceController(
                this,
                () => _instructorContent?.ContentData,
                (threadId, assistantId) =>
                {
                    _realtimeThreadId = threadId;
                    _realtimeAssistantId = assistantId;
                    var data = _instructorContent?.ContentData;
                    if (data != null && data.PersistentThread == true && (RootObject.Instance?.LEE?.ActivityManager?.IsEditorMode ?? false))
                    {
                        data.ThreadId = threadId;
                        data.AssistantId = assistantId;
                        RootObject.Instance?.LEE?.ContentManager?.UpdateContent(_instructorContent);
                        return true;
                    }
                    return false;
                },
                (text, duration) =>
                {
                    _lastSpokenText = text;
                    OnInstructorSpokenText?.Invoke(text, duration);
                });

            _realtimeController.OnRealtimeStateChanged += (active, muted) => OnRealtimeStateChanged?.Invoke(active, muted);
            _realtimeController.OnRealtimeStatusChanged += (status, detail) =>
            {
                SetWaitingState(status == RealtimeUiStatus.Connecting || status == RealtimeUiStatus.Thinking);
                OnRealtimeStatusChanged?.Invoke(status, detail);
            };

            return _realtimeController;
        }

        private static bool HasValidRestIds(string threadId, string assistantId) =>
            !string.IsNullOrEmpty(threadId) &&
            !string.IsNullOrEmpty(assistantId) &&
            !InstructorRealtimeVoiceController.IsRealtimeThreadId(threadId) &&
            !InstructorRealtimeVoiceController.IsRealtimeAssistantId(assistantId);

        private static bool HasRealtimeIds(string threadId, string assistantId) =>
            InstructorRealtimeVoiceController.IsRealtimeThreadId(threadId) ||
            InstructorRealtimeVoiceController.IsRealtimeAssistantId(assistantId);

        private async UniTask<bool> EnsureRestInitializedAsync(bool notifyUserOnFailure = true)
        {
            if (HasValidRestIds(_threadId, _assistantId)) return true;

            if (_isInitializingRest && _initRestTcs != null)
            {
                return await _initRestTcs.Task;
            }

            if (HasRealtimeIds(_threadId, _assistantId))
            {
                _threadId = null;
                _assistantId = null;
            }

            var data = _instructorContent?.ContentData;
            if (data == null || data.LanguageModel == null) return false;

            _isInitializingRest = true;
            _initRestTcs = new UniTaskCompletionSource<bool>();
            var tcs = _initRestTcs;

            try
            {
                var destroyToken = GetDestroyToken();
                var lee = RootObject.Instance?.LEE;
                string activityId = lee?.ActivityManager?.Activity?.Id.ToString();
                string stepId = lee?.StepManager?.CurrentStep?.Id.ToString();
                string sessionId = null;
#if FUSION2
                var collab = RootObject.Instance?.CollaborationManager;
                if (collab != null && collab.IsConnectedToServer)
                {
                    sessionId = !string.IsNullOrWhiteSpace(collab.InvitationCode) ? collab.InvitationCode : collab.SessionName;
                }
#endif
                string mode = (lee?.ActivityManager?.IsEditorMode ?? false) ? "editmode" : "viewmode";
                var response = await ArtificialIntelligenceManager.InitializeInstructorAsync(
                    data.CharacterName,
                    data.Prompt,
                    data.LanguageModel.ApiName,
                    activityId,
                    stepId,
                    sessionId,
                    mode,
                    destroyToken);

                if (destroyToken.IsCancellationRequested)
                {
                    tcs.TrySetResult(false);
                    return false;
                }

                if (response == null)
                {
                    var err = !string.IsNullOrWhiteSpace(ArtificialIntelligenceManager.LastErrorMessage)
                        ? ArtificialIntelligenceManager.LastErrorMessage
                        : "The server did not respond in time.";
                    AppLog.LogError($"[Instructor] Failed to initialize instructor: {err}");
                    if (notifyUserOnFailure)
                    {
                        ShowInitializationError(err);
                    }
                    tcs.TrySetResult(false);
                    return false;
                }

                _threadId = response.ThreadId;
                _assistantId = response.AssistantId;

                if (data.PersistentThread == true && (RootObject.Instance?.LEE?.ActivityManager?.IsEditorMode ?? false))
                {
                    data.ThreadId = _threadId;
                    data.AssistantId = _assistantId;
                    RootObject.Instance?.LEE?.ContentManager?.UpdateContent(_instructorContent);
                }

                tcs.TrySetResult(true);
                return true;
            }
            catch (OperationCanceledException)
            {
                tcs.TrySetResult(false);
                return false;
            }
            catch (Exception ex)
            {
                AppLog.LogError($"[Instructor] Unexpected error initializing instructor: {ex}");
                if (notifyUserOnFailure)
                {
                    ShowInitializationError(ex.Message);
                }
                tcs.TrySetResult(false);
                return false;
            }
            finally
            {
                _isInitializingRest = false;
                if (ReferenceEquals(_initRestTcs, tcs))
                {
                    _initRestTcs = null;
                }
            }
        }

        private static void ShowInitializationError(string errorMessage)
        {
            var title = "Virtual Instructor Error";
            var message = $"Could not initialize the Virtual Instructor. {errorMessage}";

            if (DialogWindow.Instance != null)
            {
                DialogWindow.Instance.Show(title, message, new DialogButtonContent("OK"));
            }
            else if (MenuManager.Instance?.Dialog != null)
            {
                MenuManager.Instance.Dialog.ShowMiddle(title, message, "OK", () => { });
            }
            else if (Toast.Instance != null)
            {
                Toast.Instance.Show(message);
            }
        }

        public UniTask<bool> StartRealtimeVoiceAsync(bool startUnmuted = true, CancellationToken cancellationToken = default)
            => GetRealtimeController().StartAsync(startUnmuted, cancellationToken);

        public void SetRealtimeMuted(bool muted)
            => GetRealtimeController().SetMuted(muted);

        public UniTask StopRealtimeVoiceAsync(bool immediateFlush = true)
            => _realtimeController != null ? _realtimeController.StopAsync(immediateFlush) : UniTask.CompletedTask;

        public UniTask InterruptRealtimeAssistantAsync()
            => _realtimeController != null ? _realtimeController.InterruptAssistantAsync() : UniTask.CompletedTask;

        private void OnDestroy()
        {
            if (RootObject.Instance?.LEE?.ActivityEventManager != null)
            {
                RootObject.Instance.LEE.ActivityEventManager.OnRemoteConversationMessage -= OnRemoteConversationMessage;
            }
            if (_destroyCts != null)
            {
                _destroyCts.Cancel();
                _destroyCts.Dispose();
                _destroyCts = null;
            }
            CancelPendingAutoStart();
            _realtimeController?.Dispose();
            if (_controlPanelInstance != null)
            {
                Destroy(_controlPanelInstance);
            }
            RootObject.Instance?.VirtualInstructorOrchestrator?.RemoveInstructor(this);
        }

        /// <summary>
        /// Asynchronously sends a question to the virtual instructor and retrieves the response as an
        /// <see cref="AudioClip"/>. The question is processed through an AI model, and converted to speech.
        /// </summary>
        /// <param name="message">The question to be asked, provided as a string.</param>
        /// <returns>
        /// A <see cref="Task{AudioClip}"/> that represents an <see cref="AudioClip"/> containing the spoken response
        /// from the virtual instructor.
        /// </returns>
        public async UniTask<AudioClip> AskVirtualInstructorString(string message)
        {
            SetWaitingState(true);
            try
            {
                if (!await EnsureRestInitializedAsync(notifyUserOnFailure: true))
                {
                    return null;
                }
                var response = await ArtificialIntelligenceManager.SendMessageToAssistantAsync(_instructorContent.ContentData.LanguageModel.ApiName, message, _instructorContent.ContentData.Prompt, _assistantId, _threadId);
                if (string.IsNullOrEmpty(response))
                {
                    AppLog.LogWarning("[Instructor] Received null or empty response from assistant.");
                    return null;
                }
                _lastSpokenText = response;
                var clip = await ArtificialIntelligenceManager.ConvertTextToSpeechAsync(response, _instructorContent.ContentData.TextToSpeechModel.ApiName, GetVoiceInstruction());

                return clip;
            }
            finally
            {
                SetWaitingState(false);
            }
        }

        public async UniTask InjectPromptAsync(string prompt, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(prompt))
            {
                return;
            }

            if (IsRealtimeSessionActive && _realtimeController != null)
            {
                _realtimeController.SendText(prompt);
                return;
            }

            var clip = await AskVirtualInstructorString(prompt);
            if (clip != null)
            {
                PlayAudio(clip);
            }
        }
    }
}