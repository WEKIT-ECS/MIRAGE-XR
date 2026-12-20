using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine.DataModel;
using MirageXR;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ContentType = LearningExperienceEngine.DataModel.ContentType;
using Image = UnityEngine.UI.Image;

public class VideoEditorView : PopupEditorBase
{
    private const float HidedSize = 100f;
    private const float HideAnimationTime = 0.5f;
    private const float ImageHeight = 630f;
    private const float DefaultDisplayHeight = 0.5f;
    private const string VideoFileName = "video.mp4";

    public override ContentType editorForType => ContentType.Video;

    [SerializeField] private Transform _imageHolder;
    [SerializeField] private Image _image;
    [SerializeField] private Button _btnCaptureVideo;
    [SerializeField] private Button _btnOpenGallery;
    [SerializeField] private Button _btnGenerateCaption;
    [SerializeField] private Button _btnAddCaption;
    [SerializeField] private TMP_InputField _captionInputField;
    [SerializeField] private GameObject _topPanel;
    [SerializeField] private GameObject _bottomPanel;
    [SerializeField] private GameObject _captionEditorPrefab;
    [SerializeField] private GameObject _captionPreviewPrefab;
    [Header("Video Settings Toggles")]
    [SerializeField] private Toggle _toggleAutoPlay;
    [SerializeField] private Toggle _toggleMute;
    [SerializeField] private Toggle _toggleFullscreen;
    [SerializeField] private Toggle _toggleBillboard;
    [SerializeField] private Toggle _togglePerspectivePlacement;
    [Space]
    [SerializeField] private Button _btnArrow;
    [SerializeField] private RectTransform _panel;
    [SerializeField] private GameObject _arrowDown;
    [SerializeField] private GameObject _arrowUp;
    [Space]
    [SerializeField] private HintViewWithButtonAndToggle _hintPrefab;

    private Content<VideoContentData> _videoContent;
    private string _videoFilePath;
    private string _tempRecordedPath;
    private bool _videoWasRecorded;
    private bool _isSaving;
    private bool _isGeneratingCaption;
    private float _videoAspect = 16f / 9f;
    private PerspectivePlacementUtility.CapturePose _capturePose;

    private bool _autoPlay = true;
    private bool _isMuted;
    private bool _isFullscreen;
    private bool _isBillboarded = true;
    private bool _isPerspectivePlaced;
    private string _caption = string.Empty;
    private MobileCaptionSubdialogue _captionSubdialogue;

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
            _caption = _videoContent.ContentData.Caption ?? string.Empty;
        }

        if (_btnCaptureVideo != null) _btnCaptureVideo.onClick.AddListener(OnStartRecordingVideo);
        if (_btnOpenGallery != null) _btnOpenGallery.onClick.AddListener(OpenGallery);
        if (_btnGenerateCaption != null) _btnGenerateCaption.onClick.AddListener(() => GenerateCaptionAsync().Forget());
        if (_btnAddCaption != null) _btnAddCaption.onClick.AddListener(() => _captionSubdialogue?.OpenEditor(_caption));
        if (_btnArrow != null) _btnArrow.onClick.AddListener(OnArrowButtonPressed);

        _captionSubdialogue = new MobileCaptionSubdialogue(
            transform,
            _captionEditorPrefab,
            _captionPreviewPrefab,
            new[] { _topPanel, _bottomPanel },
            GenerateCaptionTextAsync,
            updatedCaption =>
            {
                _caption = updatedCaption ?? string.Empty;
                if (_captionInputField != null)
                {
                    _captionInputField.SetTextWithoutNotify(_caption);
                }
            });
        _captionSubdialogue.SetCaption(_caption);

        if (_captionInputField != null)
        {
            _captionInputField.SetTextWithoutNotify(_caption);
            _captionInputField.onValueChanged.AddListener(val => _caption = val);
        }

        WireToggle(_toggleAutoPlay, _autoPlay, val => _autoPlay = val);
        WireToggle(_toggleMute, _isMuted, val => _isMuted = val);
        WireToggle(_toggleFullscreen, _isFullscreen, val => _isFullscreen = val);
        WireToggle(_toggleBillboard, _isBillboarded, OnBillboardToggleChanged);
        WireToggle(_togglePerspectivePlacement, _isPerspectivePlaced, OnPerspectiveToggleChanged);

        if (_arrowDown != null) _arrowDown.SetActive(true);
        if (_arrowUp != null) _arrowUp.SetActive(false);

        RootView_v2.Instance?.HideBaseView();
        UpdateView();
    }

    private static void WireToggle(Toggle toggle, bool initialValue, UnityEngine.Events.UnityAction<bool> handler)
    {
        if (toggle == null)
        {
            return;
        }

        toggle.SetIsOnWithoutNotify(initialValue);
        toggle.onValueChanged.AddListener(handler);
    }

    private void OnBillboardToggleChanged(bool value)
    {
        _isBillboarded = value;
        if (value && _isPerspectivePlaced)
        {
            _isPerspectivePlaced = false;
            _togglePerspectivePlacement?.SetIsOnWithoutNotify(false);
        }
    }

    private void OnPerspectiveToggleChanged(bool value)
    {
        _isPerspectivePlaced = value;
        if (value && _isBillboarded)
        {
            _isBillboarded = false;
            _toggleBillboard?.SetIsOnWithoutNotify(false);
        }
    }

    private void OnDestroy()
    {
        if (_image != null && _image.sprite != null && _image.sprite.texture != null)
        {
            Destroy(_image.sprite.texture);
        }
        _captionSubdialogue?.Dispose();
        _captionSubdialogue = null;
        TryDeleteTempRecording();
        RootView_v2.Instance?.ShowBaseView();
    }

    private void UpdateView()
    {
        if (_videoContent?.ContentData?.Video == null || _videoContent.ContentData.Video.Id == Guid.Empty)
        {
            return;
        }

        var activityId = RootObject.Instance.LEE.ActivityManager.ActivityId;
        var folder = RootObject.Instance.LEE.AssetsManager.GetContentFileFolderPath(activityId, _videoContent.Id, _videoContent.ContentData.Video.Id);
        var path = Path.Combine(folder, VideoFileName);
        if (!File.Exists(path))
        {
            return;
        }

        _videoFilePath = path;
        SetPreview(NativeCameraController.GetVideoThumbnail(path));
    }

    private void OnStartRecordingVideo()
    {
        RootObject.Instance.ImageTargetManager.enabled = false;
        _capturePose = PerspectivePlacementUtility.CapturePose.FromCamera(RootObject.Instance?.BaseCamera ?? Camera.main);

        var fileName = $"MirageXR_Video_{DateTime.UtcNow.Ticks}.mp4";
        _tempRecordedPath = Path.Combine(Application.temporaryCachePath, fileName);
        NativeCameraController.StartRecordingVideo(_tempRecordedPath, OnRecordingFinished);
    }

    private void OnRecordingFinished(bool result, string filePath)
    {
        RootObject.Instance.ImageTargetManager.enabled = true;
        if (!result || string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            return;
        }

        _videoWasRecorded = true;
        _videoFilePath = filePath;
        SetPreview(NativeCameraController.GetVideoThumbnail(filePath));
    }

    private void OpenGallery()
    {
        NativeGallery.GetVideoFromGallery(path =>
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }

            _videoWasRecorded = true;
            _videoFilePath = path;
            _capturePose = default;
            SetPreview(NativeCameraController.GetVideoThumbnail(path));
        });
    }

    private async UniTaskVoid GenerateCaptionAsync()
    {
        var transcript = await GenerateCaptionTextAsync();
        if (!string.IsNullOrWhiteSpace(transcript))
        {
            _caption = transcript.Trim();
            if (_captionInputField != null)
            {
                _captionInputField.text = _caption;
            }
            _captionSubdialogue?.SetCaption(_caption);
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

        try
        {
            var aiManager = RootObject.Instance?.LEE?.ArtificialIntelligenceManager;
            if (aiManager == null)
            {
                Toast.Instance?.Show("AI service is not available.");
                return null;
            }

            var sttModel = aiManager.GetSttModels()?.FirstOrDefault()?.ApiName ?? "openai";
            var bytes = await File.ReadAllBytesAsync(_videoFilePath);
            // Send as audio/mp4 for compatibility with current LXR /stt/ content-type validation (WEKIT-ECS/lxr#353)
            var transcript = await aiManager.ConvertSpeechToTextAsync(bytes, VideoFileName, "audio/mp4", sttModel);

            if (!string.IsNullOrWhiteSpace(transcript))
            {
                return transcript.Trim();
            }

            Toast.Instance?.Show("Could not generate captions for this video.");
            return null;
        }
        catch (Exception ex)
        {
            AppLog.LogError($"[VideoEditorView] Failed generating video caption: {ex.Message}");
            Toast.Instance?.Show("Failed generating video captions.");
            return null;
        }
        finally
        {
            _isGeneratingCaption = false;
            if (_btnGenerateCaption != null) _btnGenerateCaption.interactable = true;
        }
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
            _videoContent.ContentData.IsLooped = true;
            _videoContent.ContentData.Is3dSound = false;
            _videoContent.ContentData.SoundRange = 1f;
            _videoContent.ContentData.AutoPlay = _autoPlay;
            _videoContent.ContentData.IsMuted = _isMuted;
            _videoContent.ContentData.IsFullscreen = _isFullscreen;
            _videoContent.ContentData.IsBillboarded = _isBillboarded && !_isPerspectivePlaced;
            _videoContent.ContentData.IsPerspectivePlaced = _isPerspectivePlaced;
            var caption = _captionInputField != null ? _captionInputField.text : _caption;
            _videoContent.ContentData.Caption = string.IsNullOrWhiteSpace(caption) ? null : caption.Trim();

            if (shouldUploadNewFile)
            {
                await SaveVideoToAssetsFolderAsync(activityId, _videoContent.Id, fileId);
                _videoContent.ContentData.Video = await RootObject.Instance.LEE.AssetsManager.CreateFileAsync(activityId, _videoContent.Id, fileId);
                TryDeleteTempRecording();
            }
            else
            {
                _videoContent.ContentData.Video = existingFileModel;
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
                    AppLog.LogError($"[VideoEditorView] Failed uploading video to LXR: {ex.Message}");
                    Toast.Instance?.Show("Video saved locally, but upload failed.");
                }
            }

            var showHint = !IsContentUpdate && _hintPrefab != null && !LearningExperienceEngine.UserSettings.dontShowNewAugmentationHint;
            var hintPrefab = _hintPrefab;
            Close();

            if (showHint)
            {
                PopupsViewer.Instance.Show(hintPrefab);
            }
        }
        finally
        {
            _isSaving = false;
            if (_btnAccept != null) _btnAccept.interactable = true;
        }
    }

    private async UniTask SaveVideoToAssetsFolderAsync(Guid activityId, Guid contentId, Guid fileId)
    {
        if (string.IsNullOrEmpty(_videoFilePath) || !File.Exists(_videoFilePath))
        {
            throw new FileNotFoundException("Recorded or selected video file not found.", _videoFilePath);
        }

        var folder = RootObject.Instance.LEE.AssetsManager.GetContentFileFolderPath(activityId, contentId, fileId);
        Directory.CreateDirectory(folder);
        var destPath = Path.Combine(folder, VideoFileName);

        var videoBytes = await File.ReadAllBytesAsync(_videoFilePath);
        await File.WriteAllBytesAsync(destPath, videoBytes);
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
            AppLog.LogWarning($"[VideoEditorView] Could not delete temp recording: {ex.Message}");
        }
        finally
        {
            _tempRecordedPath = null;
        }
    }

    private void SetPreview(Texture2D texture2D)
    {
        if (!texture2D || _image == null)
        {
            return;
        }

        if (_image.sprite && _image.sprite.texture)
        {
            Destroy(_image.sprite.texture);
        }

        _videoAspect = Mathf.Clamp(texture2D.width / (float)Mathf.Max(1, texture2D.height), 0.2f, 5f);
        _image.sprite = MirageXR.Utilities.TextureToSprite(texture2D);

        if (_imageHolder != null)
        {
            var rtImageHolder = (RectTransform)_imageHolder;
            var rtImage = (RectTransform)_image.transform;
            var width = _videoAspect * ImageHeight;
            rtImageHolder.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, ImageHeight);
            rtImage.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)transform);
    }

    private void OnArrowButtonPressed()
    {
        if (_panel == null || _arrowDown == null || _arrowUp == null)
        {
            return;
        }

        if (_arrowDown.activeSelf)
        {
            _panel.DOAnchorPosY(-_panel.rect.height + HidedSize, HideAnimationTime);
            _arrowDown.SetActive(false);
            _arrowUp.SetActive(true);
        }
        else
        {
            _panel.DOAnchorPosY(0.0f, HideAnimationTime);
            _arrowDown.SetActive(true);
            _arrowUp.SetActive(false);
        }
    }
}
