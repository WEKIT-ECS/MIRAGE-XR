using System.IO;
using Cysharp.Threading.Tasks;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;

namespace MirageXR.View
{
    public class AudioContentView : ContentView
    {
        private const string ImageFileName = "audio.wav";

        [SerializeField] private AudioSource audioSource;

        private AudioClip _audioClip;
        private string _captionText = string.Empty;
        private VideoCaptionScheduler _captionScheduler;
        private int _lastCueIndex = -1;
        private bool _ownsActiveCaption;

        protected override async UniTask InitializeContentAsync(Content content)
        {
            await base.InitializeContentAsync(content);

            if (content is Content<AudioContentData> audioContent)
            {
                Initialized = await InitializeContentAsync(audioContent);
            }
            else
            {
                AppLog.LogError("content is not a Content<AudioContentData>");
            }
        }

        public override InteractionCapabilities GetInteractionCapabilities()
        {
            return new InteractionCapabilities
            {
                SupportedTriggers = new[] { TriggerType.Event, TriggerType.Proximity, TriggerType.SpeechKeyword },
                SupportedReactions = new[] { ReactionType.PlayMedia, ReactionType.StopMedia, ReactionType.SetVisibility, ReactionType.EmitEvent },
                SupportsVisibleOnStepStart = true,
                SupportsPlayOnStepStart = true,
                SupportsPlacementTarget = false
            };
        }

        public override async UniTask ExecuteReactionAsync(LearningExperienceEngine.DataModel.Trigger rule, InteractionEventEnvelope evt, System.Threading.CancellationToken ct = default)
        {
            if (rule == null) return;
            switch (rule.ReactionType)
            {
                case ReactionType.PlayMedia:
                    PlayAudioClip();
                    return;
                case ReactionType.StopMedia:
                    if (audioSource != null) audioSource.Stop();
                    HideOwnedCaption();
                    return;
            }
            await base.ExecuteReactionAsync(rule, evt, ct);
        }

        public override async UniTask PlayAsync()
        {
            await base.PlayAsync();

            if (Content != null && !Content.PlayOnStepStart)
            {
                return;
            }

            PlayAudioClip();
        }

        private void PlayAudioClip()
        {
            if (_audioClip == null || audioSource == null)
            {
                return;
            }

            audioSource.Stop();
            audioSource.clip = _audioClip;
            RebuildCaptionScheduler();
            audioSource.Play();
        }

        private void ApplyAudioSettings(Content<AudioContentData> content)
        {
            if (audioSource == null || content?.ContentData == null)
            {
                return;
            }

            audioSource.loop = content.ContentData.IsLooped;
            audioSource.spatialBlend = content.ContentData.Is3dSound ? 1f : 0f;
            audioSource.maxDistance = Mathf.Max(0.5f, content.ContentData.SoundRange);
            _captionText = content.ContentData.Caption ?? string.Empty;
            RebuildCaptionScheduler();
        }

        private void RebuildCaptionScheduler()
        {
            _lastCueIndex = -1;
            var duration = _audioClip != null ? _audioClip.length : 0.0;
            _captionScheduler = string.IsNullOrWhiteSpace(_captionText)
                ? null
                : new VideoCaptionScheduler(_captionText, duration);
        }

        private void LateUpdate()
        {
            if (audioSource == null || !audioSource.isPlaying)
            {
                if (_ownsActiveCaption)
                {
                    HideOwnedCaption();
                }
                return;
            }

            if (_captionScheduler == null || _captionScheduler.Cues.Count == 0)
            {
                return;
            }

            var cueIdx = _captionScheduler.GetCueIndexAtTime(audioSource.time);
            if (cueIdx >= 0 && cueIdx != _lastCueIndex)
            {
                _lastCueIndex = cueIdx;
                var cue = _captionScheduler.Cues[cueIdx];
                if (CaptionManager.Instance == null)
                {
                    CaptionManager.Initialize();
                }
                CaptionManager.Instance?.ShowCaption(cue.Text, cue.DurationSeconds);
                _ownsActiveCaption = true;
            }
        }

        private void HideOwnedCaption()
        {
            if (_ownsActiveCaption)
            {
                _ownsActiveCaption = false;
                _lastCueIndex = -1;
                CaptionManager.Instance?.HideCaption();
            }
        }
        
        protected override void InitializeBoxCollider() { }

        protected override void InitializeManipulator() { }

        protected override async UniTask OnContentUpdatedAsync(Content content)
        {
            if (content is not Content<AudioContentData> newContent || Content is not Content<AudioContentData> oldContent)
            {
                return;
            }

            if (newContent.ContentData.Audio.Id != oldContent.ContentData.Audio.Id)
            {
                Initialized = false;
                Initialized = await InitializeContentAsync(newContent);
            }
            else
            {
                ApplyAudioSettings(newContent);
            }

            await base.OnContentUpdatedAsync(content);
        }

        private async UniTask<bool> InitializeContentAsync(Content<AudioContentData> content)
        {
            ApplyAudioSettings(content);
            return await InitializeAudioClipAsync(content);
        }

        private async UniTask<bool> InitializeAudioClipAsync(Content<AudioContentData> content)
        {
            var activityId = RootObject.Instance.LEE.ActivityManager.ActivityId;
            var folderPath = RootObject.Instance.LEE.AssetsManager.GetContentFileFolderPath(activityId, content.Id, content.ContentData.Audio.Id);
            var filePath = Path.Combine(folderPath, ImageFileName);

            if (!File.Exists(filePath))
            {
                var cancellationToken = gameObject.GetCancellationTokenOnDestroy();
                var result = await RootObject.Instance.LEE.AssetsManager.TryDownloadAssetUntilSuccessAsync(
                    activityId, content.Id, content.ContentData.Audio.Id, cancellationToken, AssetKind.Audio);

                if (!result)
                {
                    Debug.LogError($"Audio file {filePath} does not exist");
                    return false;
                }
            }

            var memCheck = AssetMemoryGuard.Instance.CheckFileBeforeUnpack(filePath, AssetKind.Audio, content.Id.ToString());
            if (!memCheck.Allowed)
            {
                AssetMemoryGuard.NotifyBlocked(memCheck);
                return false;
            }

            _audioClip = await SaveLoadAudioUtilities.LoadAudioFileAsync(filePath);
            if (_audioClip == null)
            {
                AppLog.LogError($"Failed to load audio file: {filePath}");
                return false;
            }

            return true;
        }

        private void OnDisable()
        {
            HideOwnedCaption();
        }

        private void OnDestroy()
        {
            HideOwnedCaption();
            if (audioSource != null)
            {
                audioSource.Stop();
                audioSource.clip = null;
            }
            if (_audioClip != null)
            {
                Destroy(_audioClip);
            }
        }
    }
}