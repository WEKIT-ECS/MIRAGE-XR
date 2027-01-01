using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using Newtonsoft.Json;
using UnityEngine;

namespace MirageXR
{
    /// <summary>
    /// Runtime representation of a virtual instructor.
    /// Handles AI interaction (STT/LLM/TTS), audio playback, and registration in the system.
    /// </summary>
    public class VirtualInstructor : MirageXRPrefab, IVirtualInstructor
    {
        private static IArtificialIntelligenceManager ArtificialIntelligenceManager => RootObject.Instance.LEE.ArtificialIntelligenceManager;

        public event Action<AudioClip> OnInstructorResponseAvailable;
        public event Action<string, float> OnInstructorSpokenText;
        public event Action<bool, bool> OnRealtimeStateChanged;
        public event Action<RealtimeUiStatus, string> OnRealtimeStatusChanged;
        private string _lastSpokenText;
        private InstructorRealtimeVoiceController _realtimeController;

        public bool SupportsRealtimeVoice => InstructorRealtimeVoiceController.SupportsRealtimeVoice(InstructorData);
        public bool IsRealtimeSessionActive => _realtimeController != null && _realtimeController.IsSessionActive;
        public bool IsRealtimeMuted => _realtimeController == null || _realtimeController.IsMuted;
        public RealtimeUiStatus RealtimeStatus => _realtimeController?.Status ?? RealtimeUiStatus.Idle;

        public RealtimeBargeInMode BargeInMode
        {
            get => GetRealtimeController().BargeInMode;
            set => GetRealtimeController().BargeInMode = value;
        }
        
        private const float CharacterHeight = 1.8f;

        public Vector3 Position => transform.position;

        private InstructorContentData InstructorData { get; set; }
        private string _assistantId;
        private string _threadId;
        private string _realtimeAssistantId;
        private string _realtimeThreadId;
        private Animator _animator;

        [SerializeField] private LearningExperienceEngine.ToggleObject _toggleObject;

        public override bool Init(LearningExperienceEngine.ToggleObject toggleObject)
        {
            _animator = GetComponentInChildren<Animator>();
            _toggleObject = toggleObject;

            try
            {
                InstructorData = JsonConvert.DeserializeObject<InstructorContentData>(toggleObject.option);
            }
            catch (Exception e)
            {
                Debug.LogError("[VI] Failed to parse InstructorData: " + e);
                return false;
            }

            if (!SetParent(toggleObject))
            {
                Debug.LogWarning("[VI] Failed to set parent transform.");
                return false;
            }

            SetupCollider();
            SetupTransform();
            SetupNameAndAnimation();

            RootObject.Instance.VirtualInstructorOrchestrator.AddInstructor(this);
            return base.Init(toggleObject);
        }

        private void SetupCollider()
        {
            var boxCollider = GetComponentInChildren<BoxCollider>();
            if (boxCollider != null)
            {
                boxCollider.size = new Vector3(boxCollider.size.x, CharacterHeight, boxCollider.size.z);
                boxCollider.center = new Vector3(boxCollider.center.x, CharacterHeight * 0.5f, boxCollider.center.z);
            }

            if (transform.parent.TryGetComponent(out PoiEditor poiEditor))
            {
                poiEditor.canRotate = true;
            }
        }

        private void SetupTransform()
        {
            if (_toggleObject.scale > 0)
            {
                transform.localScale = Vector3.one * _toggleObject.scale;
            }
        }

        private void SetupNameAndAnimation()
        {
            gameObject.name = InstructorData.CharacterName;
            PlayAnimationClip(InstructorData.AnimationClip);
        }

        private void PlayAnimationClip(string clipName)
        {
            if (_animator == null || string.IsNullOrEmpty(clipName)) return;

            foreach (var param in _animator.parameters)
            {
                _animator.SetBool(param.name, param.name == clipName);
            }
        }

        public void PlayAudio(AudioClip clip)
        {
            var audioController = GetComponent<AvatarAudioController>();
            if (audioController != null && clip != null)
            {
                 audioController.PlayAudio(clip);
            }
            else if (clip != null)
            {
                OnInstructorResponseAvailable?.Invoke(clip);     
            }

            if (!string.IsNullOrEmpty(_lastSpokenText))
            {
                float duration = clip != null ? clip.length : 5f;
                string speaker = !string.IsNullOrEmpty(InstructorData?.CharacterName) 
                    ? InstructorData.CharacterName 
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

        public async UniTask<AudioClip> AskVirtualInstructorAudio(AudioClip inputAudio)
        {
            if (!AudioInputValidator.HasSpeechEnergy(inputAudio))
            {
                Debug.LogWarning("[VI] Recorded audio below speech energy threshold; skipping STT/LLM.");
                return await ConvertTextToSpeech(AudioInputValidator.GetUncaughtInputFallbackMessage());
            }

            var question = await ArtificialIntelligenceManager.ConvertSpeechToTextAsync(inputAudio, InstructorData.SpeechToTextModel.ApiName);
            if (!AudioInputValidator.HasMeaningfulTranscript(question))
            {
                Debug.LogWarning("[VI] Speech to text returned empty or non-meaningful transcript; skipping LLM.");
                return await ConvertTextToSpeech(AudioInputValidator.GetUncaughtInputFallbackMessage());
            }

            Debug.Log($"[Instructor][STT] User: {question}");
            var response = await ArtificialIntelligenceManager.SendMessageToAssistantAsync(InstructorData.LanguageModel.ApiName, question, InstructorData.Prompt, _assistantId, _threadId);
            _lastSpokenText = response;
            var clip = await ArtificialIntelligenceManager.ConvertTextToSpeechAsync(response, InstructorData.TextToSpeechModel.ApiName, InstructorData.VoiceInstruction);

            return clip;
        }

        public async UniTask<AudioClip> AskVirtualInstructorString(string question)
        {
            var response = await ArtificialIntelligenceManager.SendMessageToAssistantAsync(InstructorData.LanguageModel.ApiName, question, InstructorData.Prompt, _assistantId, _threadId);
            _lastSpokenText = response;
            var clip = await ArtificialIntelligenceManager.ConvertTextToSpeechAsync(response, InstructorData.TextToSpeechModel.ApiName, InstructorData.VoiceInstruction);

            return clip;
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

        public async UniTask<AudioClip> ConvertTextToSpeech(string message)
        {
            _lastSpokenText = message;
            return await ArtificialIntelligenceManager.ConvertTextToSpeechAsync(message, InstructorData.TextToSpeechModel.ApiName, InstructorData.VoiceInstruction);
        }

        private InstructorRealtimeVoiceController GetRealtimeController()
        {
            if (_realtimeController != null) return _realtimeController;

            _realtimeController = new InstructorRealtimeVoiceController(
                this,
                () => InstructorData,
                (threadId, assistantId) =>
                {
                    _realtimeThreadId = threadId;
                    _realtimeAssistantId = assistantId;
                    if (InstructorData != null && InstructorData.PersistentThread == true)
                    {
                        InstructorData.ThreadId = threadId;
                        InstructorData.AssistantId = assistantId;
                        if (_toggleObject != null)
                        {
                            _toggleObject.option = JsonConvert.SerializeObject(InstructorData);
                        }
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
            _realtimeController.OnRealtimeStatusChanged += (status, detail) => OnRealtimeStatusChanged?.Invoke(status, detail);
            return _realtimeController;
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
            _realtimeController?.Dispose();
            RootObject.Instance?.VirtualInstructorOrchestrator?.RemoveInstructor(this);
        }
    }
}
