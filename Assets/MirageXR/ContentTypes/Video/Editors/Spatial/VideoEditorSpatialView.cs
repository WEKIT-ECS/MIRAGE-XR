using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine.DataModel;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;
#if UNITY_VISIONOS
using Unity.PolySpatial;
#endif

namespace MirageXR
{
    public class VideoEditorSpatialView : EditorSpatialView, IPointerDownHandler, IPointerUpHandler
    {
        private const string VideoFileName = "video.mp4";
        private const float DefaultDisplayHeight = 0.5f;
        private const int MaxPreviewRenderTextureDimension = 1280;
        private const int MinPreviewRenderTextureDimension = 64;

        [SerializeField] private Button _btnCaptureVideo;
        [SerializeField] private Button _btnOpenGallery;
        [SerializeField] private Button _btnGenerateCaption;
        [SerializeField] private Button _btnAddCaption;
        [SerializeField] private SpatialCaptionSubdialogue _captionSubdialogue;
        [SerializeField] private SpatialRecordingSubdialogue _recordingSubdialogue;
        [SerializeField] private Button _btnSettings;
        [SerializeField] private Button _playButton;
        [SerializeField] private Button _pauseButton;
        [SerializeField] private TMP_InputField _captionInputField;
        [Header("Video Settings Toggles")]
        [SerializeField] private Toggle _toggleAutoPlay;
        [SerializeField] private Toggle _toggleMute;
        [SerializeField] private Toggle _toggleFullscreen;
        [SerializeField] private Toggle _toggleBillboard;
        [SerializeField] private Toggle _togglePerspectivePlacement;
        [Space]
        [SerializeField] private GameObject _AugmentationSettingsPanel;
        [Space]
        [SerializeField] private RenderTexture renderTex;
        [SerializeField] private RawImage _videoDisplay;
        [SerializeField] private VideoPlayer _videoPlayer;
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private Slider _slider;

        private bool _slide;
        private Content<VideoContentData> _videoContent;
        private string _videoFilePath;
        private string _tempRecordedPath;
        private bool _videoWasRecorded;
        private bool _isSaving;
        private bool _isGeneratingCaption;
        private bool _isSyncingToggles;
        private RenderTexture _runtimeRenderTexture;
        private long _lastMarkedPreviewFrame = -1;
        private bool _pendingAutoPlay;
        private bool _isSpatialRecording;
#if UNITY_EDITOR
        private EditorWebcamVideoRecorder _activeEditorRecorder;
#endif
        private float _videoAspect = 16f / 9f;
        private PerspectivePlacementUtility.CapturePose _capturePose;

        private bool _autoPlay = true;
        private bool _isMuted;
        private bool _isFullscreen;
        private bool _isBillboarded = true;
        private bool _isPerspectivePlaced;
        private string _caption = string.Empty;

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            _showBackground = false;
            base.Initialization(onClose, args);

            _videoContent = Content as Content<VideoContentData>;

            if (_videoContent?.ContentData != null)
            {
                _autoPlay = _videoContent.ContentData.AutoPlay;
                _isMuted = _videoContent.ContentData.IsMuted;
                _isFullscreen = _videoContent.ContentData.IsFullscreen;
                _isBillboarded = _videoContent.ContentData.IsBillboarded;
                _isPerspectivePlaced = _videoContent.ContentData.IsPerspectivePlaced;
                if (_isPerspectivePlaced && _isBillboarded)
                {
                    _isBillboarded = false;
                }
                _caption = _videoContent.ContentData.Caption ?? string.Empty;
            }

            if (_btnCaptureVideo != null) _btnCaptureVideo.onClick.AddListener(OnStartRecordingVideo);
            if (_btnOpenGallery != null) _btnOpenGallery.onClick.AddListener(OpenGallery);
            if (_btnAddCaption != null)
            {
                _btnAddCaption.onClick.AddListener(OpenCaptionSubdialogue);
            }
            else if (_btnGenerateCaption != null)
            {
                _btnGenerateCaption.onClick.AddListener(() => GenerateCaptionAsync().Forget());
            }
            if (_captionSubdialogue != null)
            {
                _captionSubdialogue.Configure(GenerateCaptionTextAsync, updated => _caption = updated ?? string.Empty);
            }
            if (_recordingSubdialogue != null)
            {
                _recordingSubdialogue.Configure("Camera recording", OnStartSpatialVideoCapture, OnStopSpatialVideoCapture, OnCancelSpatialVideoCapture);
            }
            if (_btnSettings != null) _btnSettings.onClick.AddListener(OpenSettings);
            WireSettingsCloseButton();
            if (_playButton != null) _playButton.onClick.AddListener(Play);
            if (_pauseButton != null) _pauseButton.onClick.AddListener(Pause);

            if (_captionInputField != null)
            {
                _captionInputField.SetTextWithoutNotify(_caption);
                _captionInputField.onValueChanged.AddListener(val => _caption = val);
            }

            WireToggle(_toggleAutoPlay, _autoPlay, val => _autoPlay = val);
            WireToggle(_toggleMute, _isMuted, OnMuteToggleChanged);
            WireToggle(_toggleFullscreen, _isFullscreen, val => _isFullscreen = val);
            WireToggle(_toggleBillboard, _isBillboarded, OnBillboardToggleChanged);
            WireToggle(_togglePerspectivePlacement, _isPerspectivePlaced, OnPerspectiveToggleChanged);

            if (_playButton != null) _playButton.gameObject.SetActive(false);
            if (_pauseButton != null) _pauseButton.gameObject.SetActive(false);
            if (_videoDisplay != null) _videoDisplay.gameObject.SetActive(false);
            if (_slider != null) _slider.gameObject.SetActive(false);

            UpdatePreviewAudioMute();
            UpdateView();
        }

        private static void SetToggleWithoutNotify(Toggle toggle, bool value)
        {
            if (toggle == null)
            {
                return;
            }

            toggle.SetIsOnWithoutNotify(value);
            toggle.GetComponent<SwitchToggle>()?.ForceUpdateView();
        }

        private static void WireToggle(Toggle toggle, bool initialValue, UnityEngine.Events.UnityAction<bool> handler)
        {
            if (toggle == null)
            {
                return;
            }

            SetToggleWithoutNotify(toggle, initialValue);
            toggle.onValueChanged.AddListener(handler);
        }

        private void OnMuteToggleChanged(bool value)
        {
            _isMuted = value;
            UpdatePreviewAudioMute();
        }

        private void UpdatePreviewAudioMute()
        {
            if (_audioSource != null)
            {
                _audioSource.mute = _isMuted;
            }
            else if (_videoPlayer != null && _videoPlayer.audioOutputMode == VideoAudioOutputMode.AudioSource)
            {
                var targetAudio = _videoPlayer.GetTargetAudioSource(0);
                if (targetAudio != null)
                {
                    targetAudio.mute = _isMuted;
                }
            }
            if (_videoPlayer != null && _videoPlayer.audioOutputMode == VideoAudioOutputMode.Direct)
            {
                _videoPlayer.SetDirectAudioMute(0, _isMuted);
            }
        }

        private void OnBillboardToggleChanged(bool value)
        {
            if (_isSyncingToggles)
            {
                return;
            }

            _isSyncingToggles = true;
            try
            {
                _isBillboarded = value;
                if (value && _isPerspectivePlaced)
                {
                    _isPerspectivePlaced = false;
                    SetToggleWithoutNotify(_togglePerspectivePlacement, false);
                }
            }
            finally
            {
                _isSyncingToggles = false;
            }
        }

        private void OnPerspectiveToggleChanged(bool value)
        {
            if (_isSyncingToggles)
            {
                return;
            }

            _isSyncingToggles = true;
            try
            {
                _isPerspectivePlaced = value;
                if (value && _isBillboarded)
                {
                    _isBillboarded = false;
                    SetToggleWithoutNotify(_toggleBillboard, false);
                }
            }
            finally
            {
                _isSyncingToggles = false;
            }
        }

        private void Update()
        {
            if (_videoPlayer == null)
            {
                return;
            }

            if (_videoPlayer.isPlaying && !_slide && _videoPlayer.frameCount > 0 && _slider != null)
            {
                _slider.value = (float)_videoPlayer.frame / _videoPlayer.frameCount;
            }

            if (_videoPlayer.isPrepared && _videoPlayer.targetTexture != null &&
                _videoPlayer.frame >= 0 && _videoPlayer.frame != _lastMarkedPreviewFrame)
            {
                MarkPreviewTextureDirty(_videoPlayer.targetTexture, _videoPlayer.frame);
            }
        }

        private void Pause()
        {
            _pendingAutoPlay = false;
            _videoPlayer?.Pause();
            if (_playButton != null) _playButton.gameObject.SetActive(true);
            if (_pauseButton != null) _pauseButton.gameObject.SetActive(false);
        }

        private void Play()
        {
            UpdatePreviewAudioMute();
            if (_videoPlayer != null)
            {
                if (_videoPlayer.isPrepared)
                {
                    _videoPlayer.Play();
                }
                else if (!string.IsNullOrEmpty(_videoFilePath) && File.Exists(_videoFilePath))
                {
                    _pendingAutoPlay = true;
                    _videoPlayer.Prepare();
                }
            }
            if (_playButton != null) _playButton.gameObject.SetActive(false);
            if (_pauseButton != null) _pauseButton.gameObject.SetActive(true);
        }

        private void WireSettingsCloseButton()
        {
            if (_AugmentationSettingsPanel == null)
            {
                return;
            }

            var closeTransform = _AugmentationSettingsPanel.transform.Find("MainPanel/Screen/Header/Button_Round_Simple_Spatial_Close");
            var closeButton = closeTransform != null ? closeTransform.GetComponent<Button>() : null;
            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(CloseSettings);
                closeButton.onClick.AddListener(CloseSettings);
            }
        }

        private void OpenSettings()
        {
            _captionSubdialogue?.Close();
            if (_AugmentationSettingsPanel != null)
            {
                _AugmentationSettingsPanel.SetActive(true);
            }
        }

        private void CloseSettings()
        {
            if (_AugmentationSettingsPanel != null)
            {
                _AugmentationSettingsPanel.SetActive(false);
            }
        }

        private void OpenCaptionSubdialogue()
        {
            CloseSettings();
            _captionSubdialogue?.Open(_caption);
        }

        private async UniTaskVoid GenerateCaptionAsync()
        {
            var generated = await GenerateCaptionTextAsync();
            if (!string.IsNullOrWhiteSpace(generated))
            {
                _caption = generated;
                if (_captionInputField != null)
                {
                    _captionInputField.text = _caption;
                }
            }
        }

        private async UniTask<string> GenerateCaptionTextAsync()
        {
            if (_isGeneratingCaption)
            {
                return null;
            }

            if (string.IsNullOrEmpty(_videoFilePath) || !File.Exists(_videoFilePath))
            {
                Toast.Instance?.Show("Record or pick a video first.");
                return null;
            }

            _isGeneratingCaption = true;
            if (_btnGenerateCaption != null) _btnGenerateCaption.interactable = false;
            var useGlobalLoadView = _captionSubdialogue == null || !_captionSubdialogue.gameObject.activeInHierarchy;
            if (useGlobalLoadView)
            {
                LoadView.Instance?.Show();
            }

            LearningExperienceEngine.NewDataModel.IArtificialIntelligenceManager aiManager = null;
            try
            {
                aiManager = RootObject.Instance?.LEE?.ArtificialIntelligenceManager;
                if (aiManager == null)
                {
                    CaptionGenerationUiHelper.ShowError("Caption Generation Failed", "AI service is not available.", null);
                    return null;
                }

                var sttModel = aiManager.GetSttModels()?.FirstOrDefault()?.ApiName ?? "openai";
                var bytes = await File.ReadAllBytesAsync(_videoFilePath);
                // Send as audio/mp4 for compatibility with current LXR /stt/ validation (WEKIT-ECS/lxr#353)
                var transcript = await aiManager.ConvertSpeechToTextAsync(bytes, VideoFileName, "audio/mp4", sttModel);

                if (!string.IsNullOrWhiteSpace(transcript))
                {
                    return transcript.Trim();
                }

                CaptionGenerationUiHelper.ShowError("Caption Generation Failed", "Could not generate captions for this video.", aiManager);
                return null;
            }
            catch (Exception ex)
            {
                AppLog.LogError($"[VideoEditorSpatialView] Failed generating video caption: {ex.Message}");
                CaptionGenerationUiHelper.ShowError("Caption Generation Failed", "Failed generating video captions.", aiManager, ex);
                return null;
            }
            finally
            {
                if (useGlobalLoadView)
                {
                    LoadView.Instance?.Hide();
                }
                _isGeneratingCaption = false;
                if (_btnGenerateCaption != null) _btnGenerateCaption.interactable = true;
            }
        }

        private void OnDestroy()
        {
            CancelActiveSpatialRecordingIfAny();
            ClearVideoPreview();
            TryDeleteTempRecording();
        }

        protected override void OnAccept()
        {
            OnAcceptAsync().Forget();
        }

        private async UniTask OnAcceptAsync()
        {
            if (_isSaving)
            {
                return;
            }

            var existingFileModel = _videoContent?.ContentData?.Video;
            var prevLocation = _videoContent?.Location;
            var hasExistingVideo = IsContentUpdate && existingFileModel != null && existingFileModel.Id != Guid.Empty;

            if (!_videoWasRecorded && !hasExistingVideo)
            {
                Toast.Instance?.Show("No video recorded.");
                return;
            }

            _isSaving = true;
            if (_btnAccept != null) _btnAccept.interactable = false;

            try
            {
                var activityId = RootObject.Instance.LEE.ActivityManager.ActivityId;
                var shouldUploadNewFile = _videoWasRecorded || !hasExistingVideo;
                var fileId = Guid.NewGuid();

                _videoContent = CreateContent<VideoContentData>(ContentType.Video);
                _videoContent.ContentData.Is3dSound = false;
                _videoContent.ContentData.IsLooped = true;
                _videoContent.ContentData.SoundRange = 1f;
                _videoContent.ContentData.AutoPlay = _autoPlay;
                _videoContent.ContentData.IsMuted = _isMuted;
                _videoContent.ContentData.IsFullscreen = _isFullscreen;
                _videoContent.ContentData.IsBillboarded = _isBillboarded && !_isPerspectivePlaced;
                _videoContent.ContentData.IsPerspectivePlaced = _isPerspectivePlaced;
                var caption = _captionSubdialogue != null
                    ? _caption
                    : (_captionInputField != null ? _captionInputField.text : _caption);
                _videoContent.ContentData.Caption = string.IsNullOrWhiteSpace(caption) ? null : caption.Trim();

                if (shouldUploadNewFile)
                {
                    await SaveVideoAsync(activityId, _videoContent.Id, fileId);
                    _videoContent.ContentData.Video = await RootObject.Instance.LEE.AssetsManager.CreateFileAsync(activityId, _videoContent.Id, fileId);
                    TryDeleteTempRecording();
                }
                else
                {
                    _videoContent.ContentData.Video = existingFileModel;
                }

                if (_videoPlayer != null && _videoPlayer.width > 0 && _videoPlayer.height > 0)
                {
                    var rot = Mp4RotationUtility.GetVideoRotationDegrees(_videoFilePath);
                    var isSwapped = rot == 90 || rot == 270;
                    _videoAspect = isSwapped
                        ? Mathf.Clamp(_videoPlayer.height / (float)_videoPlayer.width, 0.2f, 5f)
                        : Mathf.Clamp(_videoPlayer.width / (float)_videoPlayer.height, 0.2f, 5f);
                }

                if (_isPerspectivePlaced)
                {
                    var pose = _capturePose.IsValid
                        ? _capturePose
                        : PerspectivePlacementUtility.CapturePose.FromCamera(RootObject.Instance?.BaseCamera ?? Camera.main);
                    _videoContent.Location = PerspectivePlacementUtility.ComputeLocalLocation(
                        pose,
                        _videoAspect,
                        PerspectivePlacementUtility.GetActiveStepTransform());
                }
                else if (IsContentUpdate && prevLocation != null)
                {
                    _videoContent.Location = prevLocation;
                }
                else
                {
                    var location = Location.GetDefaultStartLocation();
                    location.Scale = _videoAspect >= 1f
                        ? new Vector3(DefaultDisplayHeight * _videoAspect, DefaultDisplayHeight, PerspectivePlacementUtility.ContentDepthScale)
                        : new Vector3(DefaultDisplayHeight, DefaultDisplayHeight / Mathf.Max(0.2f, _videoAspect), PerspectivePlacementUtility.ContentDepthScale);
                    _videoContent.Location = location;
                }

                if (IsContentUpdate)
                {
                    RootObject.Instance.LEE.ContentManager.UpdateContent(_videoContent);
                }
                else
                {
                    RootObject.Instance.LEE.ContentManager.AddContent(_videoContent);
                }

                if (shouldUploadNewFile)
                {
                    try
                    {
                        await RootObject.Instance.LEE.AssetsManager.UploadFileAsync(activityId, _videoContent.Id, fileId);
                    }
                    catch (Exception ex)
                    {
                        AppLog.LogError($"[VideoEditorSpatialView] Failed uploading video to LXR: {ex.Message}");
                        Toast.Instance?.Show("Video saved locally, but upload failed.");
                    }
                }

                Close();
            }
            finally
            {
                _isSaving = false;
                if (_btnAccept != null) _btnAccept.interactable = true;
            }
        }

        private async UniTask SaveVideoAsync(Guid activityId, Guid contentId, Guid fileId)
        {
            if (string.IsNullOrEmpty(_videoFilePath) || !File.Exists(_videoFilePath))
            {
                throw new FileNotFoundException("Recorded or selected video file not found.", _videoFilePath);
            }

            var videoBytes = await File.ReadAllBytesAsync(_videoFilePath);
            var folder = RootObject.Instance.LEE.AssetsManager.GetContentFileFolderPath(activityId, contentId, fileId);
            Directory.CreateDirectory(folder);
            var filePath = Path.Combine(folder, VideoFileName);
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
            await File.WriteAllBytesAsync(filePath, videoBytes);
        }

        private void TryDeleteTempRecording()
        {
            if (string.IsNullOrEmpty(_tempRecordedPath))
            {
                return;
            }

            try
            {
                if (File.Exists(_tempRecordedPath))
                {
                    File.Delete(_tempRecordedPath);
                }
            }
            catch (Exception ex)
            {
                AppLog.LogWarning($"[VideoEditorSpatialView] Could not delete temp recording: {ex.Message}");
            }
            finally
            {
                _tempRecordedPath = null;
            }
        }

        private void UpdateView()
        {
            if (_videoContent?.ContentData?.Video == null || _videoContent.ContentData.Video.Id == Guid.Empty)
            {
                return;
            }

            var activityId = RootObject.Instance.LEE.ActivityManager.ActivityId;
            var folder = RootObject.Instance.LEE.AssetsManager.GetContentFileFolderPath(activityId, _videoContent.Id, _videoContent.ContentData.Video.Id);
            var videoPath = Path.Combine(folder, VideoFileName);
            if (!File.Exists(videoPath))
            {
                return;
            }

            _videoFilePath = videoPath;
            SetupVideoPlayer(videoPath);
        }

        private RenderTexture EnsurePreviewRenderTexture(int width, int height)
        {
            var clampedWidth = Mathf.Clamp(width, MinPreviewRenderTextureDimension, MaxPreviewRenderTextureDimension);
            var clampedHeight = Mathf.Clamp(height, MinPreviewRenderTextureDimension, MaxPreviewRenderTextureDimension);

            if (width > MaxPreviewRenderTextureDimension || height > MaxPreviewRenderTextureDimension)
            {
                var scale = MaxPreviewRenderTextureDimension / (float)Mathf.Max(width, height);
                clampedWidth = Mathf.Max(MinPreviewRenderTextureDimension, Mathf.RoundToInt(width * scale));
                clampedHeight = Mathf.Max(MinPreviewRenderTextureDimension, Mathf.RoundToInt(height * scale));
            }

            if (_runtimeRenderTexture != null &&
                _runtimeRenderTexture.width == clampedWidth &&
                _runtimeRenderTexture.height == clampedHeight)
            {
                return _runtimeRenderTexture;
            }

            ReleaseRuntimeRenderTexture();
            _runtimeRenderTexture = new RenderTexture(clampedWidth, clampedHeight, 0, RenderTextureFormat.ARGB32)
            {
                name = "VideoEditorSpatialPreviewRT",
                useMipMap = false,
                autoGenerateMips = false
            };
            _runtimeRenderTexture.Create();
            var prevActive = RenderTexture.active;
            RenderTexture.active = _runtimeRenderTexture;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = prevActive;
#if UNITY_VISIONOS
            PolySpatialObjectUtils.SetStreaming(_runtimeRenderTexture, true);
#endif
            return _runtimeRenderTexture;
        }

        private void MarkPreviewTextureDirty(RenderTexture target, long frameIdx)
        {
            if (target == null)
            {
                return;
            }

#if UNITY_VISIONOS
            PolySpatialObjectUtils.MarkDirty(target);
#endif
            _lastMarkedPreviewFrame = frameIdx;
        }

        private void OnPreviewFrameReady(VideoPlayer vp, long frameIdx)
        {
            if (vp != null && vp.targetTexture != null)
            {
                MarkPreviewTextureDirty(vp.targetTexture, frameIdx);
            }
        }

        private void ReleaseRuntimeRenderTexture()
        {
            if (_runtimeRenderTexture == null)
            {
                return;
            }

            if (_videoPlayer != null && _videoPlayer.targetTexture == _runtimeRenderTexture)
            {
                _videoPlayer.targetTexture = null;
            }

            if (_videoDisplay != null && _videoDisplay.texture == _runtimeRenderTexture)
            {
                _videoDisplay.texture = null;
            }

            if (RenderTexture.active == _runtimeRenderTexture)
            {
                RenderTexture.active = null;
            }

            _runtimeRenderTexture.Release();
            Destroy(_runtimeRenderTexture);
            _runtimeRenderTexture = null;
        }

        private void OnPreviewVideoPrepared(VideoPlayer vp)
        {
            if (vp == null)
            {
                return;
            }

            var target = renderTex;
            if (target == null)
            {
                var width = vp.width > 0 ? (int)vp.width : MaxPreviewRenderTextureDimension;
                var height = vp.height > 0 ? (int)vp.height : 720;
                target = EnsurePreviewRenderTexture(width, height);
            }

            vp.targetTexture = target;
            if (_videoDisplay != null)
            {
                _videoDisplay.texture = target;
                _videoDisplay.gameObject.SetActive(true);
            }

            _lastMarkedPreviewFrame = -1;
            MarkPreviewTextureDirty(target, -1);

            if (_pendingAutoPlay)
            {
                _pendingAutoPlay = false;
                Play();
            }
            else if (!vp.isPlaying)
            {
                vp.StepForward();
            }
        }

        private void SetupVideoPlayer(string videoPath)
        {
            if (!File.Exists(videoPath))
            {
                Debug.LogError($"Video file not found: {videoPath}");
                return;
            }

            if (_videoPlayer == null)
            {
                return;
            }

            _lastMarkedPreviewFrame = -1;
            _pendingAutoPlay = false;

            if (_slider != null)
            {
                _slider.gameObject.SetActive(true);
                _slider.value = 0;
            }

            if (!_videoPlayer.gameObject.activeSelf)
            {
                _videoPlayer.gameObject.SetActive(true);
            }

            _videoPlayer.Stop();
            _videoPlayer.source = VideoSource.Url;
            _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            _videoPlayer.waitForFirstFrame = true;
            _videoPlayer.sendFrameReadyEvents = true;
            _videoPlayer.prepareCompleted -= OnPreviewVideoPrepared;
            _videoPlayer.prepareCompleted += OnPreviewVideoPrepared;
            _videoPlayer.frameReady -= OnPreviewFrameReady;
            _videoPlayer.frameReady += OnPreviewFrameReady;

            if (renderTex != null)
            {
#if UNITY_VISIONOS
                PolySpatialObjectUtils.SetStreaming(renderTex, true);
#endif
                _videoPlayer.targetTexture = renderTex;
                if (_videoDisplay != null)
                {
                    _videoDisplay.texture = renderTex;
                    _videoDisplay.gameObject.SetActive(true);
                }
            }

            _videoPlayer.url = videoPath;
            UpdatePreviewAudioMute();
            if (_playButton != null) _playButton.gameObject.SetActive(true);
            if (_pauseButton != null) _pauseButton.gameObject.SetActive(false);

            _videoPlayer.Prepare();
        }

        private void OnStartRecordingVideo()
        {
            _capturePose = PerspectivePlacementUtility.CapturePose.FromCamera(RootObject.Instance?.BaseCamera ?? Camera.main);

            if (_recordingSubdialogue != null)
            {
                CloseSettings();
                _captionSubdialogue?.Close();
                _recordingSubdialogue.Open();
                return;
            }

            RootObject.Instance.ImageTargetManager.enabled = false;
            var fileName = $"MirageXR_Video_{DateTime.UtcNow.Ticks}.mp4";
            _tempRecordedPath = Path.Combine(Application.temporaryCachePath, fileName);
            NativeCameraController.StartRecordingVideo(_tempRecordedPath, StopRecordingVideo);
        }

        private void OnStartSpatialVideoCapture()
        {
            if (_isSpatialRecording)
            {
                return;
            }

            _capturePose = PerspectivePlacementUtility.CapturePose.FromCamera(RootObject.Instance?.BaseCamera ?? Camera.main);
            var fileName = $"MirageXR_Video_{DateTime.UtcNow.Ticks}.mp4";
            _tempRecordedPath = Path.Combine(Application.temporaryCachePath, fileName);

            if (RootObject.Instance?.ImageTargetManager != null)
            {
                RootObject.Instance.ImageTargetManager.enabled = false;
            }

#if UNITY_EDITOR
            _activeEditorRecorder = EditorWebcamVideoRecorder.StartHeadlessRecording(_tempRecordedPath, OnSpatialRecordingCompleted);
            if (_activeEditorRecorder != null)
            {
                _isSpatialRecording = true;
                _recordingSubdialogue?.SetRecordingState(true, "Press again to stop recording");
            }
            else
            {
                // Fallback file picker was launched immediately
                _recordingSubdialogue?.Close();
            }
#elif UNITY_VISIONOS
            if (NativeCameraController.StartVisionOSVideoRecording(_tempRecordedPath))
            {
                _isSpatialRecording = true;
                _recordingSubdialogue?.SetRecordingState(true, "Press again to stop recording");
            }
            else
            {
                if (RootObject.Instance?.ImageTargetManager != null)
                {
                    RootObject.Instance.ImageTargetManager.enabled = true;
                }
                Toast.Instance?.Show("Could not start camera recording.");
                _recordingSubdialogue?.SetRecordingState(false, "Press to record");
            }
#else
            _recordingSubdialogue?.Close();
            NativeCameraController.StartRecordingVideo(_tempRecordedPath, StopRecordingVideo);
#endif
        }

        private void OnStopSpatialVideoCapture()
        {
            if (!_isSpatialRecording)
            {
                return;
            }

            _recordingSubdialogue?.SetBusyState("Saving...");
#if UNITY_EDITOR
            if (_activeEditorRecorder != null)
            {
                _activeEditorRecorder.RequestStopAndSave();
            }
            else
            {
                OnSpatialRecordingCompleted(false, null);
            }
#elif UNITY_VISIONOS
            NativeCameraController.StopVisionOSVideoRecording(OnSpatialRecordingCompleted);
#else
            NativeCameraController.StopRecordVideo();
#endif
        }

        private void OnCancelSpatialVideoCapture()
        {
            CancelActiveSpatialRecordingIfAny();
            if (RootObject.Instance?.ImageTargetManager != null)
            {
                RootObject.Instance.ImageTargetManager.enabled = true;
            }
            TryDeleteTempRecording();
        }

        private void CancelActiveSpatialRecordingIfAny()
        {
            if (!_isSpatialRecording)
            {
                return;
            }

            _isSpatialRecording = false;
#if UNITY_EDITOR
            if (_activeEditorRecorder != null)
            {
                var recorder = _activeEditorRecorder;
                _activeEditorRecorder = null;
                recorder.RequestCancel();
            }
#elif UNITY_VISIONOS
            NativeCameraController.CancelVisionOSVideoRecording();
#endif
        }

        private void OnSpatialRecordingCompleted(bool result, string filePath)
        {
            _isSpatialRecording = false;
#if UNITY_EDITOR
            _activeEditorRecorder = null;
#endif
            _recordingSubdialogue?.Close();
            StopRecordingVideo(result, filePath);
        }

        private void StopRecordingVideo(bool result, string filePath)
        {
            _videoWasRecorded = result;
            if (RootObject.Instance?.ImageTargetManager != null)
            {
                RootObject.Instance.ImageTargetManager.enabled = true;
            }

            if (result && !string.IsNullOrEmpty(filePath))
            {
                _videoFilePath = filePath;
                SetupVideoPlayer(_videoFilePath);
            }
        }

        private void OpenGallery()
        {
            SpatialMediaPicker.PickVideo(path =>
            {
                if (!string.IsNullOrEmpty(path))
                {
                    _videoFilePath = path;
                    _videoWasRecorded = true;
                    _capturePose = default;
                    SetupVideoPlayer(_videoFilePath);
                }
            });
        }

        private void ClearVideoPreview()
        {
            _lastMarkedPreviewFrame = -1;
            _pendingAutoPlay = false;

            if (_videoPlayer != null)
            {
                _videoPlayer.prepareCompleted -= OnPreviewVideoPrepared;
                _videoPlayer.frameReady -= OnPreviewFrameReady;
                _videoPlayer.Stop();
                _videoPlayer.targetTexture = null;
            }

            if (_videoDisplay != null)
            {
                _videoDisplay.texture = null;
                _videoDisplay.gameObject.SetActive(false);
            }

            if (renderTex != null)
            {
                RenderTexture.active = renderTex;
                GL.Clear(true, true, Color.clear);
                RenderTexture.active = null;
            }

            ReleaseRuntimeRenderTexture();

            if (_playButton != null) _playButton.gameObject.SetActive(false);
            if (_pauseButton != null) _pauseButton.gameObject.SetActive(false);
            if (_slider != null) _slider.gameObject.SetActive(false);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _slide = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_videoPlayer != null && _videoPlayer.frameCount > 0 && _slider != null)
            {
                var frame = _slider.value * _videoPlayer.frameCount;
                _videoPlayer.frame = (long)frame;
            }
            _slide = false;
        }
    }
}
