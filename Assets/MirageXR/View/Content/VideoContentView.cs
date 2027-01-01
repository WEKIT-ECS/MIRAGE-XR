using System;
using System.IO;
using Cysharp.Threading.Tasks;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using UnityEngine.XR.Interaction.Toolkit.UI;
#if UNITY_VISIONOS
using Unity.PolySpatial;
#endif

namespace MirageXR.View
{
    /// <summary>
    /// v2 runtime view for Video augmentations across Mobile and Spatial (visionOS).
    /// Supports dynamic natural aspect ratio with horizontal controls always docked below the frame (#2308),
    /// autoplay toggle (#1505), mute control (#403), billboarding toggle (#2245), perspective lock (#849),
    /// plain-text caption replay via CaptionManager (#1388), and Mobile fullscreen overlay (#1698).
    /// </summary>
    public class VideoContentView : ContentView
    {
        private const string VideoFileName = "video.mp4";
        private const int MaxRenderTextureDimension = 1920;
        private const int MinRenderTextureDimension = 64;
        private const float DefaultDisplayHeight = 0.5f;
        private const float ControlsVerticalMargin = 0.06f;
        private const float SpatialFullscreenDistance = 1.3f;
        private const float SpatialFullscreenScale = 0.00075f;
        private const float SpatialFullscreenWidth = 1440f;
        private const float SpatialFullscreenHeight = 900f;
        private const float SpatialFullscreenVerticalOffset = -0.05f;
        private const float SpatialFullscreenControlsHeight = 110f;
        private const float SpatialFullscreenCaptionHeight = 76f;
        private static readonly Color BorderPurple = new Color(126f / 255f, 74f / 255f, 192f / 255f, 1f);

        [SerializeField] private VideoPlayer videoPlayer;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private Transform videoDisplayTransform;
        [SerializeField] private MeshRenderer videoMeshRenderer;
        [SerializeField] private RectTransform controlsCanvas;
        [SerializeField] private Button buttonPlayPause;
        [SerializeField] private Image iconPlayPause;
        [SerializeField] private Button buttonMute;
        [SerializeField] private Image iconMute;
        [SerializeField] private Button buttonFullscreen;
        [SerializeField] private Image iconFullscreen;
        [SerializeField] private Slider progressSlider;
        [Header("Control Icons")]
        [SerializeField] private Sprite spritePlay;
        [SerializeField] private Sprite spritePause;
        [SerializeField] private Sprite spriteUnmute;
        [SerializeField] private Sprite spriteMute;
        [SerializeField] private Sprite spriteFullscreen;
        [SerializeField] private Sprite spriteExitFullscreen;
        [SerializeField] private Sprite spriteCircleBackground;

        private Camera _camera;
        private RenderTexture _renderTexture;
        private Material _runtimeMaterial;
        private bool _isBillboarded;
        private bool _isPerspectivePlaced;
        private bool _autoPlay = true;
        private bool _isMuted;
        private bool _isFullscreenDefault;
        private bool _isPrepared;
        private bool _hasPlayedOnce;
        private long _lastMarkedVideoFrame = -1;
        private float _naturalAspect = 16f / 9f;
        private string _currentVideoFilePath;
        private int _videoRotationDegrees;
        private LineRenderer _videoBorderLine;
        private Material _videoBorderMaterial;
        private string _captionText = string.Empty;
        private VideoCaptionScheduler _captionScheduler;
        private int _lastCueIndex = -1;
        private bool _ownsActiveCaption;
        private bool _subscribedEditMode;

        // Runtime Mobile / Spatial fullscreen overlay
        private GameObject _fullscreenOverlay;
        private RectTransform _fullscreenVideoContainer;
        private Vector2 _lastFullscreenContainerSize;
        private RawImage _fullscreenRawImage;
        private AspectRatioFitter _fullscreenAspectFitter;
        private Slider _fullscreenSlider;
        private Image _fullscreenPlayPauseIcon;
        private Image _fullscreenMuteIcon;
        private GameObject _fullscreenCaptionBar;
        private TextMeshProUGUI _fullscreenCaptionText;
        private string _activeCaptionText = string.Empty;
        private float _activeCaptionHideTime;

        protected override async UniTask InitializeContentAsync(Content content)
        {
            await base.InitializeContentAsync(content);

            _camera = RootObject.Instance?.BaseCamera ?? Camera.main;
            EnsureComponents();
            WireControls();

            if (content is Content<VideoContentData> videoContent)
            {
                Initialized = await InitializeVideoContentAsync(videoContent);
            }
            else
            {
                AppLog.LogError("[VideoContentView] content is not a Content<VideoContentData>");
            }
        }

        private void EnsureComponents()
        {
            if (videoPlayer == null)
            {
                videoPlayer = GetComponent<VideoPlayer>() ?? gameObject.AddComponent<VideoPlayer>();
            }

            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();
            }

            videoPlayer.playOnAwake = false;
            videoPlayer.source = VideoSource.Url;
            videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            videoPlayer.waitForFirstFrame = true;
            videoPlayer.sendFrameReadyEvents = true;
            videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            videoPlayer.EnableAudioTrack(0, true);
            videoPlayer.SetTargetAudioSource(0, audioSource);

            videoPlayer.prepareCompleted -= OnVideoPrepared;
            videoPlayer.prepareCompleted += OnVideoPrepared;
            videoPlayer.frameReady -= OnVideoFrameReady;
            videoPlayer.frameReady += OnVideoFrameReady;
            videoPlayer.loopPointReached -= OnLoopPointReached;
            videoPlayer.loopPointReached += OnLoopPointReached;
            videoPlayer.errorReceived -= OnVideoError;
            videoPlayer.errorReceived += OnVideoError;

            if (!_subscribedEditMode)
            {
                _subscribedEditMode = true;
                LearningExperienceEngine.EventManager.OnEditModeChanged += OnEditorModeChanged;
                if (RootObject.Instance?.LEE?.ActivityManager != null)
                {
                    RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged += OnEditorModeChanged;
                }
            }

            if (buttonFullscreen != null)
            {
                buttonFullscreen.gameObject.SetActive(!IsEditModeActive());
            }
        }

        private void WireControls()
        {
            if (buttonPlayPause != null)
            {
                buttonPlayPause.onClick.RemoveListener(TogglePlayPause);
                buttonPlayPause.onClick.AddListener(TogglePlayPause);
            }

            if (buttonMute != null)
            {
                buttonMute.onClick.RemoveListener(ToggleMute);
                buttonMute.onClick.AddListener(ToggleMute);
            }

            if (buttonFullscreen != null)
            {
                buttonFullscreen.onClick.RemoveListener(OpenFullscreen);
                buttonFullscreen.onClick.AddListener(OpenFullscreen);
            }

            if (progressSlider != null)
            {
                progressSlider.onValueChanged.RemoveListener(OnSliderChanged);
                progressSlider.onValueChanged.AddListener(OnSliderChanged);
            }
        }

        protected override void InitializeBoxCollider()
        {
            base.InitializeBoxCollider();
            UpdateColliderAndControlsLayout();
        }

        protected override async UniTask OnContentUpdatedAsync(Content content)
        {
            if (content is not Content<VideoContentData> newContent || Content is not Content<VideoContentData> oldContent)
            {
                return;
            }

            var newVideoId = newContent.ContentData?.Video?.Id ?? Guid.Empty;
            var oldVideoId = oldContent.ContentData?.Video?.Id ?? Guid.Empty;

            if (newVideoId != oldVideoId)
            {
                Initialized = false;
                _isPrepared = false;
                _hasPlayedOnce = false;
                await base.OnContentUpdatedAsync(content);
                Initialized = await InitializeVideoContentAsync(newContent);
                UpdateColliderAndControlsLayout();
            }
            else
            {
                await base.OnContentUpdatedAsync(content);
                ApplySettings(newContent.ContentData);
                UpdateColliderAndControlsLayout();
            }
        }

        private async UniTask<bool> InitializeVideoContentAsync(Content<VideoContentData> content)
        {
            ApplySettings(content.ContentData);

            var fileId = content.ContentData?.Video?.Id ?? Guid.Empty;
            if (fileId == Guid.Empty)
            {
                AppLog.LogError($"[VideoContentView] Missing video file ID for content {content.Id}");
                return false;
            }

            var activityId = RootObject.Instance?.ViewManager?.ActivityView?.ActivityId
                             ?? RootObject.Instance.LEE.ActivityManager.ActivityId;
            var folderPath = RootObject.Instance.LEE.AssetsManager.GetContentFileFolderPath(activityId, content.Id, fileId);
            var filePath = Path.Combine(folderPath, VideoFileName);

            if (!File.Exists(filePath))
            {
                var token = gameObject.GetCancellationTokenOnDestroy();
                var ok = await RootObject.Instance.LEE.AssetsManager.TryDownloadAssetUntilSuccessAsync(
                    activityId, content.Id, fileId, token, AssetKind.Video);
                if (!ok || !File.Exists(filePath))
                {
                    AppLog.LogError($"[VideoContentView] Video file does not exist: {filePath}");
                    return false;
                }
            }

            var memCheck = AssetMemoryGuard.Instance.CheckFileBeforeUnpack(filePath, AssetKind.Video, content.Id.ToString());
            if (!memCheck.Allowed)
            {
                AssetMemoryGuard.NotifyBlocked(memCheck);
                return false;
            }

            _currentVideoFilePath = filePath;
            _isPrepared = false;
            videoPlayer.Stop();
            videoPlayer.url = filePath;
            videoPlayer.Prepare();

            var tokenOnDestroy = gameObject.GetCancellationTokenOnDestroy();
            var timeoutSeconds = 10f;
            var elapsed = 0f;
            while (!_isPrepared && elapsed < timeoutSeconds)
            {
                await UniTask.Yield(tokenOnDestroy);
                elapsed += Time.unscaledDeltaTime;
            }

            return _isPrepared;
        }

        private void ApplySettings(VideoContentData data)
        {
            if (data == null)
            {
                return;
            }

            _isBillboarded = data.IsBillboarded;
            _isPerspectivePlaced = data.IsPerspectivePlaced;
            _autoPlay = data.AutoPlay;
            _isMuted = data.IsMuted;
            _isFullscreenDefault = data.IsFullscreen;
            _captionText = data.Caption ?? string.Empty;

            if (videoPlayer != null)
            {
                videoPlayer.isLooping = data.IsLooped;
            }

            if (audioSource != null)
            {
                audioSource.mute = _isMuted;
                audioSource.spatialBlend = data.Is3dSound ? 1f : 0f;
                audioSource.maxDistance = Mathf.Max(0.5f, data.SoundRange);
            }

            RebuildCaptionScheduler();
            UpdateControlIcons();
        }

        private void OnVideoPrepared(VideoPlayer vp)
        {
            var rawWidth = vp.width > 0 ? (float)vp.width : (vp.texture != null ? vp.texture.width : 1280f);
            var rawHeight = vp.height > 0 ? (float)vp.height : (vp.texture != null ? vp.texture.height : 720f);
            var par = vp.pixelAspectRatioDenominator > 0
                ? vp.pixelAspectRatioNumerator / (float)vp.pixelAspectRatioDenominator
                : 1f;
            if (par <= 0.01f) par = 1f;

            var detectedRotation = Mp4RotationUtility.GetVideoRotationDegrees(_currentVideoFilePath);
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
            if (detectedRotation < 0 && !string.IsNullOrEmpty(_currentVideoFilePath))
            {
                var props = NativeCamera.GetVideoProperties(_currentVideoFilePath);
                detectedRotation = ((Mathf.RoundToInt(props.rotation) % 360) + 360) % 360;
            }
#endif
            _videoRotationDegrees = detectedRotation >= 0 ? (((detectedRotation + 45) / 90) * 90) % 360 : 0;
            bool isSwapped = _videoRotationDegrees == 90 || _videoRotationDegrees == 270;

            var effectiveWidth = rawWidth * par;
            _naturalAspect = isSwapped
                ? Mathf.Clamp(rawHeight / Mathf.Max(1f, effectiveWidth), 0.2f, 5f)
                : Mathf.Clamp(effectiveWidth / Mathf.Max(1f, rawHeight), 0.2f, 5f);

            var rtWidth = Mathf.RoundToInt(effectiveWidth);
            var rtHeight = Mathf.RoundToInt(rawHeight);
            var longest = Mathf.Max(rtWidth, rtHeight);
            if (longest > MaxRenderTextureDimension)
            {
                var scale = MaxRenderTextureDimension / (float)longest;
                rtWidth = Mathf.Max(MinRenderTextureDimension, Mathf.RoundToInt(rtWidth * scale));
                rtHeight = Mathf.Max(MinRenderTextureDimension, Mathf.RoundToInt(rtHeight * scale));
            }
            else
            {
                rtWidth = Mathf.Max(MinRenderTextureDimension, rtWidth);
                rtHeight = Mathf.Max(MinRenderTextureDimension, rtHeight);
            }

            AllocateRenderTexture(rtWidth, rtHeight);
            vp.targetTexture = _renderTexture;
            ApplyTextureToDisplay();

            if (_fullscreenRawImage != null)
            {
                _fullscreenRawImage.texture = _renderTexture;
            }
            if (_fullscreenAspectFitter != null)
            {
                _fullscreenAspectFitter.aspectRatio = _naturalAspect;
            }
            UpdateFullscreenVideoOrientation();

            UpdateColliderAndControlsLayout();
            RebuildCaptionScheduler();

            _lastMarkedVideoFrame = -1;
            MarkRenderTextureDirty(-1);

            // Display frame 0 thumbnail even when AutoPlay is disabled (#1505)
            if (!_autoPlay)
            {
                vp.StepForward();
            }
            _isPrepared = true;
            UpdateControlIcons();
        }

        private void MarkRenderTextureDirty(long frameIdx)
        {
            if (_renderTexture == null)
            {
                return;
            }

#if UNITY_VISIONOS
            PolySpatialObjectUtils.MarkDirty(_renderTexture);
#endif
            _lastMarkedVideoFrame = frameIdx;
        }

        private void OnVideoFrameReady(VideoPlayer vp, long frameIdx)
        {
            MarkRenderTextureDirty(frameIdx);
        }

        private void AllocateRenderTexture(int width, int height)
        {
            if (_renderTexture != null && _renderTexture.width == width && _renderTexture.height == height)
            {
                return;
            }

            ReleaseRenderTexture();
            _renderTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = $"VideoRT_{width}x{height}"
            };
            _renderTexture.Create();
            var prevActive = RenderTexture.active;
            RenderTexture.active = _renderTexture;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = prevActive;
#if UNITY_VISIONOS
            PolySpatialObjectUtils.SetStreaming(_renderTexture, true);
#endif
        }

        private void ApplyTextureToDisplay()
        {
            if (videoMeshRenderer == null)
            {
                return;
            }

            if (_runtimeMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("Standard");
                _runtimeMaterial = shader != null ? new Material(shader) : new Material(videoMeshRenderer.sharedMaterial);
                videoMeshRenderer.material = _runtimeMaterial;
            }

            _runtimeMaterial.mainTexture = _renderTexture;
            if (_runtimeMaterial.HasProperty("_BaseMap"))
            {
                _runtimeMaterial.SetTexture("_BaseMap", _renderTexture);
            }
            if (_runtimeMaterial.HasProperty("_Cull"))
            {
                _runtimeMaterial.SetInt("_Cull", 0);
            }
        }

        private void UpdateColliderAndControlsLayout()
        {
            var sx = Mathf.Max(0.05f, Mathf.Abs(transform.localScale.x));
            var sy = Mathf.Max(0.05f, Mathf.Abs(transform.localScale.y));
            var sz = Mathf.Max(0.01f, Mathf.Abs(transform.localScale.z));

            var surfaceWidth = 1f;
            var surfaceHeight = 1f;

            if (!_isPerspectivePlaced)
            {
                var currentAspect = sx / sy;
                if (Mathf.Abs(currentAspect - _naturalAspect) > 0.02f)
                {
                    var baseShortSide = (Mathf.Approximately(sx, 1f) && Mathf.Approximately(sy, 1f))
                        ? DefaultDisplayHeight
                        : Mathf.Min(sx, sy);
                    var targetWorldWidth = _naturalAspect >= 1f
                        ? baseShortSide * _naturalAspect
                        : baseShortSide;
                    var targetWorldHeight = _naturalAspect >= 1f
                        ? baseShortSide
                        : baseShortSide / Mathf.Max(0.2f, _naturalAspect);
                    surfaceWidth = targetWorldWidth / sx;
                    surfaceHeight = targetWorldHeight / sy;
                }
            }

            if (videoDisplayTransform != null)
            {
                bool isSwapped = _videoRotationDegrees == 90 || _videoRotationDegrees == 270;
                videoDisplayTransform.localRotation = Quaternion.Euler(0f, 0f, -_videoRotationDegrees);
                videoDisplayTransform.localScale = isSwapped
                    ? new Vector3(surfaceHeight, surfaceWidth, 1f)
                    : new Vector3(surfaceWidth, surfaceHeight, 1f);
            }

            if (BoxCollider != null)
            {
                BoxCollider.center = Vector3.zero;
                BoxCollider.size = new Vector3(surfaceWidth, surfaceHeight, 1f);
            }

            UpdateVideoFrameBorder(surfaceWidth, surfaceHeight, sx, sy, sz);

            // Always dock horizontal controls upright BELOW the video frame at full video width (#2308),
            // compensating for non-uniform parent scale so round buttons/icons stay 1:1.
            if (controlsCanvas != null)
            {
                var videoWorldWidth = surfaceWidth * sx;
                var videoWorldHeight = surfaceHeight * sy;
                var pxScale = Mathf.Clamp(Mathf.Min(videoWorldWidth, videoWorldHeight) * 0.002f, 0.0005f, 0.0025f);
                controlsCanvas.localScale = new Vector3(pxScale / sx, pxScale / sy, pxScale / sz);

                var barWidth = Mathf.Max(220f, videoWorldWidth / pxScale);
                controlsCanvas.sizeDelta = new Vector2(barWidth, controlsCanvas.sizeDelta.y);

                var barLocalHalfHeight = (controlsCanvas.sizeDelta.y * pxScale * 0.5f) / sy;
                var gapLocal = 0.01f / sy;
                controlsCanvas.localRotation = Quaternion.identity;
                controlsCanvas.localPosition = new Vector3(0f, -surfaceHeight * 0.5f - barLocalHalfHeight - gapLocal, -0.01f / sz);
                EnsureUiBorder(controlsCanvas, BorderPurple, 4f);
                LayoutRebuilder.ForceRebuildLayoutImmediate(controlsCanvas);
            }
        }

        private void UpdateVideoFrameBorder(float surfaceWidth, float surfaceHeight, float sx, float sy, float sz)
        {
            if (_videoBorderLine == null)
            {
                var borderGo = new GameObject("VideoBorder", typeof(LineRenderer));
                borderGo.transform.SetParent(transform, false);
                _videoBorderLine = borderGo.GetComponent<LineRenderer>();
                _videoBorderLine.useWorldSpace = false;
                _videoBorderLine.loop = true;
                _videoBorderLine.positionCount = 4;
                _videoBorderLine.alignment = LineAlignment.TransformZ;
                _videoBorderLine.numCornerVertices = 2;
                _videoBorderLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _videoBorderLine.receiveShadows = false;
                var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _videoBorderMaterial = shader != null ? new Material(shader) { color = BorderPurple } : null;
                if (_videoBorderMaterial != null)
                {
                    _videoBorderLine.material = _videoBorderMaterial;
                }
                _videoBorderLine.startColor = BorderPurple;
                _videoBorderLine.endColor = BorderPurple;
            }

            var videoWorldWidth = surfaceWidth * sx;
            var videoWorldHeight = surfaceHeight * sy;
            var borderWidth = Mathf.Clamp(Mathf.Min(videoWorldWidth, videoWorldHeight) * 0.015f, 0.004f, 0.015f);
            _videoBorderLine.startWidth = borderWidth;
            _videoBorderLine.endWidth = borderWidth;

            var hw = surfaceWidth * 0.5f;
            var hh = surfaceHeight * 0.5f;
            var z = -0.002f / sz;
            _videoBorderLine.SetPosition(0, new Vector3(-hw, -hh, z));
            _videoBorderLine.SetPosition(1, new Vector3(hw, -hh, z));
            _videoBorderLine.SetPosition(2, new Vector3(hw, hh, z));
            _videoBorderLine.SetPosition(3, new Vector3(-hw, hh, z));
        }

        private static void EnsureUiBorder(RectTransform target, Color color, float thickness)
        {
            if (target == null)
            {
                return;
            }

            EnsureBorderStrip(target, "BorderTop", color, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, thickness));
            EnsureBorderStrip(target, "BorderBottom", color, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, thickness));
            EnsureBorderStrip(target, "BorderLeft", color, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(thickness, 0f));
            EnsureBorderStrip(target, "BorderRight", color, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(thickness, 0f));
        }

        private static void EnsureBorderStrip(
            RectTransform parent,
            string name,
            Color color,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPosition,
            Vector2 sizeDelta)
        {
            var existing = parent.Find(name) as RectTransform;
            if (existing == null)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                existing = go.GetComponent<RectTransform>();
                existing.SetParent(parent, false);
                var img = go.GetComponent<Image>();
                img.color = color;
                img.raycastTarget = false;
                var le = go.GetComponent<LayoutElement>();
                le.ignoreLayout = true;
            }
            else
            {
                var img = existing.GetComponent<Image>();
                if (img != null) img.color = color;
            }

            existing.anchorMin = anchorMin;
            existing.anchorMax = anchorMax;
            existing.pivot = pivot;
            existing.anchoredPosition = anchoredPosition;
            existing.sizeDelta = sizeDelta;
            existing.SetAsLastSibling();
        }

        protected override void OnManipulation()
        {
            base.OnManipulation();
            UpdateColliderAndControlsLayout();
        }

        protected override void OnManipulationEnded()
        {
            base.OnManipulationEnded();
            UpdateColliderAndControlsLayout();
        }

        public override async UniTask PlayAsync()
        {
            await base.PlayAsync();

            if (!_isPrepared || videoPlayer == null)
            {
                return;
            }

            bool shouldPlay = _autoPlay && (Content == null || Content.PlayOnStepStart);
            if (shouldPlay && !_hasPlayedOnce)
            {
                _hasPlayedOnce = true;
                videoPlayer.Play();
                if (_isFullscreenDefault && !IsEditModeActive())
                {
                    OpenFullscreen();
                }
            }

            UpdateControlIcons();
        }

        public void TogglePlayPause()
        {
            if (videoPlayer == null || !_isPrepared)
            {
                return;
            }

            if (videoPlayer.isPlaying)
            {
                videoPlayer.Pause();
                HideOwnedCaption();
            }
            else
            {
                _hasPlayedOnce = true;
                videoPlayer.Play();
            }

            UpdateControlIcons();
        }

        public void ToggleMute()
        {
            _isMuted = !_isMuted;
            if (audioSource != null)
            {
                audioSource.mute = _isMuted;
            }
            UpdateControlIcons();
        }

        private void OnSliderChanged(float normalizedValue)
        {
            if (videoPlayer == null || !_isPrepared || videoPlayer.length <= 0.01)
            {
                return;
            }

            videoPlayer.time = Mathf.Clamp01(normalizedValue) * videoPlayer.length;
            _lastCueIndex = -1;
        }

        private void OnLoopPointReached(VideoPlayer vp)
        {
            if (!vp.isLooping)
            {
                HideOwnedCaption();
            }
            _lastCueIndex = -1;
            UpdateControlIcons();
        }

        private void OnVideoError(VideoPlayer vp, string message)
        {
            AppLog.LogError($"[VideoContentView] VideoPlayer error: {message}");
        }

        private void RebuildCaptionScheduler()
        {
            _lastCueIndex = -1;
            var duration = videoPlayer != null ? videoPlayer.length : 0.0;
            _captionScheduler = string.IsNullOrWhiteSpace(_captionText)
                ? null
                : new VideoCaptionScheduler(_captionText, duration);
        }

        private void LateUpdate()
        {
            if (_camera == null)
            {
                _camera = RootObject.Instance?.BaseCamera ?? Camera.main;
            }

            if (Initialized && _isBillboarded && !_isPerspectivePlaced && _camera != null)
            {
                var newRotation = _camera.transform.eulerAngles;
                newRotation.x = 0f;
                newRotation.z = 0f;
                transform.eulerAngles = newRotation;
            }

            UpdatePlaybackProgressAndCaptions();
            if (_fullscreenOverlay != null && _fullscreenOverlay.activeSelf && _fullscreenVideoContainer != null &&
                _fullscreenVideoContainer.rect.size != _lastFullscreenContainerSize)
            {
                UpdateFullscreenVideoOrientation();
            }
        }

        private void UpdatePlaybackProgressAndCaptions()
        {
            if (videoPlayer == null || !_isPrepared)
            {
                return;
            }

            if (videoPlayer.frame >= 0 && videoPlayer.frame != _lastMarkedVideoFrame)
            {
                MarkRenderTextureDirty(videoPlayer.frame);
            }

            if (videoPlayer.length > 0.01)
            {
                var progress = Mathf.Clamp01((float)(videoPlayer.time / videoPlayer.length));
                if (progressSlider != null)
                {
                    progressSlider.SetValueWithoutNotify(progress);
                }
                if (_fullscreenSlider != null)
                {
                    _fullscreenSlider.SetValueWithoutNotify(progress);
                }
            }

            var isFullscreenOpen = _fullscreenOverlay != null && _fullscreenOverlay.activeSelf;

            if (videoPlayer.isPlaying && _captionScheduler != null && _captionScheduler.Cues.Count > 0)
            {
                var cueIdx = _captionScheduler.GetCueIndexAtTime(videoPlayer.time);
                if (cueIdx >= 0 && cueIdx != _lastCueIndex)
                {
                    _lastCueIndex = cueIdx;
                    var cue = _captionScheduler.Cues[cueIdx];
                    _activeCaptionText = cue.Text ?? string.Empty;
                    _activeCaptionHideTime = Time.unscaledTime + Mathf.Max(0.5f, (float)cue.DurationSeconds);

                    if (isFullscreenOpen)
                    {
                        ShowFullscreenCaption(_activeCaptionText);
                    }
                    else
                    {
                        if (CaptionManager.Instance == null)
                        {
                            CaptionManager.Initialize();
                        }
                        CaptionManager.Instance?.ShowCaption(_activeCaptionText, cue.DurationSeconds);
                        _ownsActiveCaption = true;
                    }
                }
            }

            if (isFullscreenOpen && !string.IsNullOrEmpty(_activeCaptionText) &&
                (!videoPlayer.isPlaying || Time.unscaledTime >= _activeCaptionHideTime))
            {
                ClearFullscreenCaption();
            }
        }

        private void ShowFullscreenCaption(string text)
        {
            if (_fullscreenCaptionBar == null || _fullscreenCaptionText == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                _fullscreenCaptionBar.SetActive(false);
                _fullscreenCaptionText.text = string.Empty;
                return;
            }

            _fullscreenCaptionText.text = text;
            _fullscreenCaptionBar.SetActive(true);
        }

        private void ClearFullscreenCaption()
        {
            if (_fullscreenCaptionBar != null)
            {
                _fullscreenCaptionBar.SetActive(false);
            }
            if (_fullscreenCaptionText != null)
            {
                _fullscreenCaptionText.text = string.Empty;
            }
        }

        private void HideOwnedCaption()
        {
            _activeCaptionText = string.Empty;
            _activeCaptionHideTime = 0f;
            ClearFullscreenCaption();

            if (_ownsActiveCaption)
            {
                _ownsActiveCaption = false;
                CaptionManager.Instance?.HideCaption();
            }
        }

        private void UpdateControlIcons()
        {
            var isPlaying = videoPlayer != null && videoPlayer.isPlaying;
            var playSprite = isPlaying ? spritePause : spritePlay;
            var muteSprite = _isMuted ? spriteMute : spriteUnmute;

            if (iconPlayPause != null && playSprite != null) iconPlayPause.sprite = playSprite;
            if (iconMute != null && muteSprite != null) iconMute.sprite = muteSprite;
            if (iconFullscreen != null && spriteFullscreen != null) iconFullscreen.sprite = spriteFullscreen;
            if (_fullscreenPlayPauseIcon != null && playSprite != null) _fullscreenPlayPauseIcon.sprite = playSprite;
            if (_fullscreenMuteIcon != null && muteSprite != null) _fullscreenMuteIcon.sprite = muteSprite;
        }

        private void OnEditorModeChanged(bool isEditMode)
        {
            if (buttonFullscreen != null)
            {
                buttonFullscreen.gameObject.SetActive(!isEditMode);
            }

            if (isEditMode)
            {
                CloseFullscreen();
            }
            else if (isActiveAndEnabled && _isPrepared && _isFullscreenDefault)
            {
                OpenFullscreen();
            }
        }

        public void OpenFullscreen()
        {
            if (IsEditModeActive() || _renderTexture == null)
            {
                return;
            }

            if (_fullscreenOverlay == null)
            {
                CreateFullscreenOverlay();
            }

            _fullscreenRawImage.texture = _renderTexture;
            _fullscreenAspectFitter.aspectRatio = _naturalAspect;
            _fullscreenOverlay.SetActive(true);
            if (_ownsActiveCaption)
            {
                _ownsActiveCaption = false;
                CaptionManager.Instance?.HideCaption();
            }
            if (videoPlayer != null && videoPlayer.isPlaying &&
                !string.IsNullOrEmpty(_activeCaptionText) && Time.unscaledTime < _activeCaptionHideTime)
            {
                ShowFullscreenCaption(_activeCaptionText);
            }
            else
            {
                ClearFullscreenCaption();
            }
            if (_fullscreenVideoContainer != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_fullscreenVideoContainer);
            }
            UpdateFullscreenVideoOrientation();
            UpdateSpatialFullscreenPose();
            UpdateControlIcons();
        }

        private void UpdateFullscreenVideoOrientation()
        {
            if (_fullscreenRawImage == null || _fullscreenVideoContainer == null)
            {
                return;
            }

            var rt = _fullscreenRawImage.rectTransform;
            rt.localRotation = Quaternion.Euler(0f, 0f, -_videoRotationDegrees);
            var containerSize = _fullscreenVideoContainer.rect.size;
            _lastFullscreenContainerSize = containerSize;

            bool isSwapped = _videoRotationDegrees == 90 || _videoRotationDegrees == 270;
            if (isSwapped)
            {
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(containerSize.y, containerSize.x);
            }
            else
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = Vector2.zero;
            }
        }

        private void UpdateSpatialFullscreenPose()
        {
            if (_fullscreenOverlay == null || !_fullscreenOverlay.activeSelf || IsMobileUi())
            {
                return;
            }

            var cam = _camera != null ? _camera : (RootObject.Instance?.BaseCamera ?? Camera.main);
            if (cam == null)
            {
                return;
            }

            var camTransform = cam.transform;
            var flatForward = new Vector3(camTransform.forward.x, 0f, camTransform.forward.z);
            if (flatForward.sqrMagnitude < 0.0001f)
            {
                flatForward = camTransform.forward;
            }
            flatForward.Normalize();

            _fullscreenOverlay.transform.SetPositionAndRotation(
                camTransform.position + flatForward * SpatialFullscreenDistance + Vector3.up * SpatialFullscreenVerticalOffset,
                Quaternion.LookRotation(flatForward, Vector3.up));
        }

        public void CloseFullscreen()
        {
            if (_fullscreenOverlay != null)
            {
                _fullscreenOverlay.SetActive(false);
            }

            ClearFullscreenCaption();

            if (videoPlayer != null && videoPlayer.isPlaying &&
                !string.IsNullOrEmpty(_activeCaptionText) && Time.unscaledTime < _activeCaptionHideTime)
            {
                var remaining = Mathf.Max(0.5f, _activeCaptionHideTime - Time.unscaledTime);
                if (CaptionManager.Instance == null)
                {
                    CaptionManager.Initialize();
                }
                CaptionManager.Instance?.ShowCaption(_activeCaptionText, remaining);
                _ownsActiveCaption = true;
            }
        }

        private void CreateFullscreenOverlay()
        {
            var isMobile = IsMobileUi();
            _fullscreenOverlay = isMobile
                ? new GameObject("VideoFullscreenOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster))
                : new GameObject("VideoFullscreenOverlay", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(TrackedDeviceGraphicRaycaster));

            var canvas = _fullscreenOverlay.GetComponent<Canvas>();
            if (isMobile)
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 100;

                var scaler = _fullscreenOverlay.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080, 1920);
                scaler.matchWidthOrHeight = 0.5f;
            }
            else
            {
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = _camera != null ? _camera : (RootObject.Instance?.BaseCamera ?? Camera.main);
                canvas.sortingOrder = 100;
                _fullscreenOverlay.transform.SetParent(null, false);
                var overlayRect = _fullscreenOverlay.GetComponent<RectTransform>();
                overlayRect.sizeDelta = new Vector2(SpatialFullscreenWidth, SpatialFullscreenHeight);
                overlayRect.localScale = Vector3.one * SpatialFullscreenScale;
            }

            // Dark letterbox background
            var bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(_fullscreenOverlay.transform, false);
            var bgRect = bgGo.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.96f);

            // Aspect-fitted video container with dark purple border
            var containerGo = new GameObject("VideoContainer", typeof(RectTransform), typeof(AspectRatioFitter));
            containerGo.transform.SetParent(bgGo.transform, false);
            _fullscreenVideoContainer = containerGo.GetComponent<RectTransform>();
            _fullscreenVideoContainer.anchorMin = Vector2.zero;
            _fullscreenVideoContainer.anchorMax = Vector2.one;
            _fullscreenVideoContainer.offsetMin = new Vector2(0f, SpatialFullscreenControlsHeight + SpatialFullscreenCaptionHeight + 24f);
            _fullscreenVideoContainer.offsetMax = new Vector2(0f, -48f);
            _fullscreenAspectFitter = containerGo.GetComponent<AspectRatioFitter>();
            _fullscreenAspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _fullscreenAspectFitter.aspectRatio = _naturalAspect;
            EnsureUiBorder(_fullscreenVideoContainer, BorderPurple, 6f);

            // Rotatable video RawImage filling the container
            var videoGo = new GameObject("VideoImage", typeof(RectTransform), typeof(RawImage));
            videoGo.transform.SetParent(_fullscreenVideoContainer, false);
            var videoRect = videoGo.GetComponent<RectTransform>();
            videoRect.anchorMin = Vector2.zero;
            videoRect.anchorMax = Vector2.one;
            videoRect.offsetMin = Vector2.zero;
            videoRect.offsetMax = Vector2.zero;
            _fullscreenRawImage = videoGo.GetComponent<RawImage>();

            // Inline caption strip directly above the controls bar
            _fullscreenCaptionBar = new GameObject("CaptionStrip", typeof(RectTransform), typeof(Image));
            _fullscreenCaptionBar.transform.SetParent(bgGo.transform, false);
            var captionBarRect = _fullscreenCaptionBar.GetComponent<RectTransform>();
            captionBarRect.anchorMin = new Vector2(0f, 0f);
            captionBarRect.anchorMax = new Vector2(1f, 0f);
            captionBarRect.pivot = new Vector2(0.5f, 0f);
            captionBarRect.anchoredPosition = new Vector2(0f, SpatialFullscreenControlsHeight + 8f);
            captionBarRect.sizeDelta = new Vector2(-64f, SpatialFullscreenCaptionHeight);
            var captionBg = _fullscreenCaptionBar.GetComponent<Image>();
            captionBg.color = new Color(0f, 0f, 0f, 0.78f);
            captionBg.raycastTarget = false;
            _fullscreenCaptionBar.SetActive(false);

            var captionTextGo = new GameObject("CaptionText", typeof(RectTransform), typeof(TextMeshProUGUI));
            captionTextGo.transform.SetParent(_fullscreenCaptionBar.transform, false);
            var captionTextRect = captionTextGo.GetComponent<RectTransform>();
            captionTextRect.anchorMin = Vector2.zero;
            captionTextRect.anchorMax = Vector2.one;
            captionTextRect.offsetMin = new Vector2(24f, 8f);
            captionTextRect.offsetMax = new Vector2(-24f, -8f);
            _fullscreenCaptionText = captionTextGo.GetComponent<TextMeshProUGUI>();
            _fullscreenCaptionText.text = string.Empty;
            _fullscreenCaptionText.color = Color.white;
            _fullscreenCaptionText.fontSize = 32f;
            _fullscreenCaptionText.enableAutoSizing = true;
            _fullscreenCaptionText.fontSizeMin = 20f;
            _fullscreenCaptionText.fontSizeMax = 34f;
            _fullscreenCaptionText.alignment = TextAlignmentOptions.Center;
            _fullscreenCaptionText.textWrappingMode = TextWrappingModes.Normal;
            _fullscreenCaptionText.raycastTarget = false;

            // Horizontal bottom control bar
            var barGo = new GameObject("ControlsBar", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
            barGo.transform.SetParent(bgGo.transform, false);
            var barRect = barGo.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 0f);
            barRect.anchorMax = new Vector2(1f, 0f);
            barRect.pivot = new Vector2(0.5f, 0f);
            barRect.sizeDelta = new Vector2(0f, SpatialFullscreenControlsHeight);
            barGo.GetComponent<Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.85f);
            EnsureUiBorder(barRect, BorderPurple, 6f);

            var layout = barGo.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(28, 28, 13, 13);
            layout.spacing = 18f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            CreateOverlayIconButton(barGo.transform, "PlayPauseBtn", spritePlay, out _fullscreenPlayPauseIcon, TogglePlayPause);
            CreateOverlayIconButton(barGo.transform, "MuteBtn", spriteUnmute, out _fullscreenMuteIcon, ToggleMute);

            var sliderGo = new GameObject("Scrubber", typeof(RectTransform), typeof(Slider), typeof(LayoutElement));
            sliderGo.transform.SetParent(barGo.transform, false);
            var sliderLe = sliderGo.GetComponent<LayoutElement>();
            sliderLe.flexibleWidth = 1f;
            sliderLe.minHeight = 40f;
            sliderLe.preferredHeight = 40f;

            var sliderBgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            sliderBgGo.transform.SetParent(sliderGo.transform, false);
            var sliderBgRect = sliderBgGo.GetComponent<RectTransform>();
            sliderBgRect.anchorMin = new Vector2(0f, 0.5f);
            sliderBgRect.anchorMax = new Vector2(1f, 0.5f);
            sliderBgRect.sizeDelta = new Vector2(0f, 12f);
            var sliderBgImg = sliderBgGo.GetComponent<Image>();
            sliderBgImg.color = new Color(1f, 1f, 1f, 0.35f);

            var fillAreaGo = new GameObject("Fill Area", typeof(RectTransform));
            fillAreaGo.transform.SetParent(sliderGo.transform, false);
            var fillAreaRect = fillAreaGo.GetComponent<RectTransform>();
            fillAreaRect.anchorMin = new Vector2(0f, 0.5f);
            fillAreaRect.anchorMax = new Vector2(1f, 0.5f);
            fillAreaRect.offsetMin = new Vector2(0f, -6f);
            fillAreaRect.offsetMax = new Vector2(0f, 6f);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(fillAreaGo.transform, false);
            var fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.sizeDelta = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.color = new Color(65f / 255f, 228f / 255f, 254f / 255f, 1f);

            var handleAreaGo = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleAreaGo.transform.SetParent(sliderGo.transform, false);
            var handleAreaRect = handleAreaGo.GetComponent<RectTransform>();
            handleAreaRect.anchorMin = Vector2.zero;
            handleAreaRect.anchorMax = Vector2.one;
            handleAreaRect.offsetMin = new Vector2(16f, 0f);
            handleAreaRect.offsetMax = new Vector2(-16f, 0f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(handleAreaGo.transform, false);
            var handleRect = handleGo.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(32f, 32f);
            var handleImg = handleGo.GetComponent<Image>();
            handleImg.sprite = spriteCircleBackground;
            handleImg.preserveAspect = true;
            handleImg.color = Color.white;

            _fullscreenSlider = sliderGo.GetComponent<Slider>();
            _fullscreenSlider.fillRect = fillRect;
            _fullscreenSlider.handleRect = handleRect;
            _fullscreenSlider.targetGraphic = handleImg;
            _fullscreenSlider.direction = Slider.Direction.LeftToRight;
            _fullscreenSlider.minValue = 0f;
            _fullscreenSlider.maxValue = 1f;
            _fullscreenSlider.onValueChanged.AddListener(v =>
            {
                if (videoPlayer != null && videoPlayer.length > 0.01)
                {
                    videoPlayer.time = Mathf.Clamp01(v) * videoPlayer.length;
                    _lastCueIndex = -1;
                }
            });

            if (!isMobile)
            {
                CreateOverlayTextButton(barGo.transform, "RecenterBtn", "⟳", UpdateSpatialFullscreenPose);
            }

            CreateOverlayIconButton(barGo.transform, "ExitFullscreenBtn", spriteExitFullscreen, out _, CloseFullscreen);
        }

        private Button CreateOverlayTextButton(Transform parent, string name, string label, UnityEngine.Events.UnityAction onClick, float diameter = 84f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var bgImg = go.GetComponent<Image>();
            bgImg.sprite = spriteCircleBackground;
            bgImg.preserveAspect = true;
            bgImg.color = new Color(0.34f, 0.34f, 0.38f, 0.95f);

            var le = go.GetComponent<LayoutElement>();
            le.minWidth = diameter;
            le.preferredWidth = diameter;
            le.minHeight = diameter;
            le.preferredHeight = diameter;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.onClick.AddListener(onClick);

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            var textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            var tmp = textGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 40f;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            return btn;
        }

        private Button CreateOverlayIconButton(Transform parent, string name, Sprite initialIcon, out Image iconImageOut, UnityEngine.Events.UnityAction onClick, float diameter = 84f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var bgImg = go.GetComponent<Image>();
            bgImg.sprite = spriteCircleBackground;
            bgImg.preserveAspect = true;
            bgImg.color = new Color(0.34f, 0.34f, 0.38f, 0.95f);

            var le = go.GetComponent<LayoutElement>();
            le.minWidth = diameter;
            le.preferredWidth = diameter;
            le.minHeight = diameter;
            le.preferredHeight = diameter;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.onClick.AddListener(onClick);

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(go.transform, false);
            var iconRect = iconGo.GetComponent<RectTransform>();
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = new Vector2(18f, 18f);
            iconRect.offsetMax = new Vector2(-18f, -18f);

            var iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = initialIcon;
            iconImg.preserveAspect = true;
            iconImg.color = Color.white;
            iconImg.raycastTarget = false;
            iconImageOut = iconImg;
            return btn;
        }

        private static bool IsEditModeActive()
        {
            var isEditMode = false;
            if (RootObject.Instance?.LEE?.ActivityManager != null)
            {
                isEditMode |= RootObject.Instance.LEE.ActivityManager.IsEditorMode;
            }
            if (LearningExperienceEngine.LearningExperienceEngine.Instance?.ActivityManagerOld != null)
            {
                isEditMode |= LearningExperienceEngine.LearningExperienceEngine.Instance.ActivityManagerOld.EditModeActive;
            }
            return isEditMode;
        }

        private static bool IsMobileUi()
        {
            return RootObject.Instance?.PlatformManager?.GetUiType() == UiType.Screen;
        }

        private void ReleaseRenderTexture()
        {
            if (_renderTexture != null)
            {
                if (videoPlayer != null && videoPlayer.targetTexture == _renderTexture)
                {
                    videoPlayer.targetTexture = null;
                }
                _renderTexture.Release();
                Destroy(_renderTexture);
                _renderTexture = null;
            }
        }

        private void OnDisable()
        {
            HideOwnedCaption();
            CloseFullscreen();
        }

        public override InteractionCapabilities GetInteractionCapabilities()
        {
            return new InteractionCapabilities
            {
                SupportedTriggers = new[] { TriggerType.Tap, TriggerType.Event, TriggerType.Proximity, TriggerType.SpeechKeyword },
                SupportedReactions = new[] { ReactionType.PlayMedia, ReactionType.StopMedia, ReactionType.SetVisibility, ReactionType.EmitEvent, ReactionType.JumpToStep },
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
                    if (videoPlayer != null && _isPrepared)
                    {
                        _hasPlayedOnce = true;
                        videoPlayer.Play();
                        UpdateControlIcons();
                    }
                    return;
                case ReactionType.StopMedia:
                    if (videoPlayer != null)
                    {
                        videoPlayer.Pause();
                        HideOwnedCaption();
                        UpdateControlIcons();
                    }
                    return;
            }
            await base.ExecuteReactionAsync(rule, evt, ct);
        }

        private void OnDestroy()
        {
            if (_subscribedEditMode)
            {
                _subscribedEditMode = false;
                LearningExperienceEngine.EventManager.OnEditModeChanged -= OnEditorModeChanged;
                if (RootObject.Instance?.LEE?.ActivityManager != null)
                {
                    RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged -= OnEditorModeChanged;
                }
            }

            if (videoPlayer != null)
            {
                videoPlayer.prepareCompleted -= OnVideoPrepared;
                videoPlayer.frameReady -= OnVideoFrameReady;
                videoPlayer.loopPointReached -= OnLoopPointReached;
                videoPlayer.errorReceived -= OnVideoError;
                videoPlayer.Stop();
            }

            HideOwnedCaption();
            ReleaseRenderTexture();

            if (_runtimeMaterial != null)
            {
                Destroy(_runtimeMaterial);
                _runtimeMaterial = null;
            }

            if (_videoBorderMaterial != null)
            {
                Destroy(_videoBorderMaterial);
                _videoBorderMaterial = null;
            }

            if (_fullscreenOverlay != null)
            {
                Destroy(_fullscreenOverlay);
                _fullscreenOverlay = null;
            }
        }
    }
}
