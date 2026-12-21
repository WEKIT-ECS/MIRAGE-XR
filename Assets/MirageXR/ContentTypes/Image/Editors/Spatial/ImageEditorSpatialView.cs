using System;
using System.IO;
using Cysharp.Threading.Tasks;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine.DataModel;
using MirageXR;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;

public class ImageEditorSpatialView : EditorSpatialView
{
    private const int MaxPictureSize = 1024;
    private const float ImageHeight = 270f;
    private const float DefaultSize = 0.5f;
    private const string ImageFileName = "image.jpg";

    [SerializeField] private Transform _imageHolder;
    [SerializeField] private Image _image;
    [SerializeField] private Button _btnCaptureImage;
    [SerializeField] private Button _btnOpenGallery;
    [SerializeField] private Button _btnGenerateCaption;
    [SerializeField] private Button _btnAddCaption;
    [SerializeField] private SpatialCaptionSubdialogue _captionSubdialogue;
    [SerializeField] private Button _btnSettings;
    [SerializeField] private TMP_InputField _captionInputField;
    [Header("Image Settings Toggles")]
    [SerializeField] private Toggle _toggleBillboard;
    [SerializeField] private Toggle _togglePerspectivePlacement;
    [Space]
    [SerializeField] private GameObject _AugmentationSettingsPanel;

    private string _text = string.Empty;
    private Texture2D _capturedImage;
    private bool _hasNewImage;
    private bool _isBillboarded = true;
    private bool _isPerspectivePlaced;
    private bool _isSaving;
    private bool _isGeneratingCaption;
    private bool _isSyncingToggles;
    private PerspectivePlacementUtility.CapturePose _capturePose;
    private Content<ImageContentData> _imageContent;

    public override void Initialization(Action<PopupBase> onClose, params object[] args)
    {
        _showBackground = false;
        base.Initialization(onClose, args);

        _imageContent = Content as Content<ImageContentData>;
        if (_imageContent?.ContentData != null)
        {
            _text = _imageContent.ContentData.Text ?? string.Empty;
            _isBillboarded = _imageContent.ContentData.IsBillboarded;
            _isPerspectivePlaced = _imageContent.ContentData.IsPerspectivePlaced;
            if (_isPerspectivePlaced && _isBillboarded)
            {
                _isBillboarded = false;
            }
        }

        if (_captionInputField != null)
        {
            _captionInputField.SetTextWithoutNotify(_text);
            _captionInputField.onValueChanged.AddListener(val => _text = val);
        }

        WireToggle(_toggleBillboard, _isBillboarded, OnBillboardToggleChanged);
        WireToggle(_togglePerspectivePlacement, _isPerspectivePlaced, OnPerspectiveToggleChanged);

        UpdateView();
        if (_btnCaptureImage != null) _btnCaptureImage.onClick.AddListener(OnCaptureImage);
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
            _captionSubdialogue.Configure(GenerateCaptionTextAsync, updated => _text = updated ?? string.Empty);
        }
        if (_btnSettings != null) _btnSettings.onClick.AddListener(OpenSettings);
        WireSettingsCloseButton();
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
        _captionSubdialogue?.Open(_text);
    }

    private async UniTaskVoid GenerateCaptionAsync()
    {
        var generated = await GenerateCaptionTextAsync();
        if (!string.IsNullOrWhiteSpace(generated))
        {
            _text = generated;
            if (_captionInputField != null)
            {
                _captionInputField.text = _text;
            }
        }
    }

    private async UniTask<string> GenerateCaptionTextAsync()
    {
        if (_isGeneratingCaption)
        {
            return null;
        }

        if (_capturedImage == null)
        {
            Toast.Instance?.Show("Please take or pick an image first.");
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

            var generated = await aiManager.GenerateImageCaptionAsync(_capturedImage);
            if (!string.IsNullOrWhiteSpace(generated))
            {
                return generated.Trim();
            }

            CaptionGenerationUiHelper.ShowError("Caption Generation Failed", "Could not generate caption. The server endpoint may be unavailable.", aiManager);
            return null;
        }
        catch (Exception ex)
        {
            AppLog.LogError($"[ImageEditorSpatialView] Failed generating image caption: {ex.Message}");
            CaptionGenerationUiHelper.ShowError("Caption Generation Failed", "Failed generating image caption.", aiManager, ex);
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
        if (_capturedImage) Destroy(_capturedImage);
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

        var existingFileModel = _imageContent?.ContentData?.Image;
        var prevLocation = _imageContent?.Location;
        var hasExistingImage = IsContentUpdate && existingFileModel != null && existingFileModel.Id != Guid.Empty;

        if (_capturedImage == null && !hasExistingImage)
        {
            Toast.Instance?.Show("No image captured.");
            return;
        }

        _isSaving = true;
        if (_btnAccept != null) _btnAccept.interactable = false;

        try
        {
            var activityId = RootObject.Instance.LEE.ActivityManager.ActivityId;
            var shouldUploadNewFile = _hasNewImage || !hasExistingImage;
            var fileId = Guid.NewGuid();

            _imageContent = CreateContent<ImageContentData>(ContentType.Image);
            _imageContent.ContentData.IsBillboarded = _isBillboarded && !_isPerspectivePlaced;
            _imageContent.ContentData.IsPerspectivePlaced = _isPerspectivePlaced;
            var captionText = _captionSubdialogue != null
                ? _text
                : (_captionInputField != null ? _captionInputField.text : _text);
            _imageContent.ContentData.Text = string.IsNullOrWhiteSpace(captionText) ? null : captionText.Trim();

            var aspect = _capturedImage != null
                ? _capturedImage.width / (float)Mathf.Max(1, _capturedImage.height)
                : 1f;

            if (_isPerspectivePlaced)
            {
                var pose = _capturePose.IsValid
                    ? _capturePose
                    : PerspectivePlacementUtility.CapturePose.FromCamera(RootObject.Instance?.BaseCamera ?? Camera.main);
                _imageContent.Location = PerspectivePlacementUtility.ComputeLocalLocation(
                    pose,
                    aspect,
                    PerspectivePlacementUtility.GetActiveStepTransform());
            }
            else if (IsContentUpdate && prevLocation != null)
            {
                _imageContent.Location = prevLocation;
                if (_hasNewImage && _capturedImage != null)
                {
                    _imageContent.Location.Scale = CalculateScale(_capturedImage.width, _capturedImage.height);
                }
            }
            else if (_capturedImage != null)
            {
                _imageContent.Location.Scale = CalculateScale(_capturedImage.width, _capturedImage.height);
            }

            if (shouldUploadNewFile)
            {
                await SaveImageAsync(activityId, _imageContent.Id, fileId);
                _imageContent.ContentData.Image = await RootObject.Instance.LEE.AssetsManager.CreateFileAsync(activityId, _imageContent.Id, fileId);
            }
            else
            {
                _imageContent.ContentData.Image = existingFileModel;
            }

            if (IsContentUpdate)
            {
                RootObject.Instance.LEE.ContentManager.UpdateContent(_imageContent);
            }
            else
            {
                RootObject.Instance.LEE.ContentManager.AddContent(_imageContent);
            }

            if (shouldUploadNewFile)
            {
                try
                {
                    await RootObject.Instance.LEE.AssetsManager.UploadFileAsync(activityId, _imageContent.Id, fileId);
                }
                catch (Exception ex)
                {
                    AppLog.LogError($"[ImageEditorSpatialView] Failed uploading image to LXR: {ex.Message}");
                    Toast.Instance?.Show("Image saved locally, but upload failed.");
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

    private Vector3 CalculateScale(int textureWidth, int textureHeight)
    {
        if (textureWidth == textureHeight)
        {
            return new Vector3(DefaultSize, DefaultSize, PerspectivePlacementUtility.ContentDepthScale);
        }

        return textureWidth > textureHeight
            ? new Vector3(textureWidth / (float)textureHeight * DefaultSize, DefaultSize, PerspectivePlacementUtility.ContentDepthScale)
            : new Vector3(DefaultSize, textureHeight / (float)textureWidth * DefaultSize, PerspectivePlacementUtility.ContentDepthScale);
    }

    private async UniTask SaveImageAsync(Guid activityId, Guid contentId, Guid fileId)
    {
        if (_capturedImage == null)
        {
            return;
        }

        var bytes = _capturedImage.EncodeToJPG();
        var folder = RootObject.Instance.LEE.AssetsManager.GetContentFileFolderPath(activityId, contentId, fileId);
        Directory.CreateDirectory(folder);
        var filePath = Path.Combine(folder, ImageFileName);
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }
        await File.WriteAllBytesAsync(filePath, bytes);
    }

    private void UpdateView()
    {
        if (_imageContent?.ContentData?.Image == null || _imageContent.ContentData.Image.Id == Guid.Empty)
        {
            return;
        }

        var activityId = RootObject.Instance.LEE.ActivityManager.ActivityId;
        var folder = RootObject.Instance.LEE.AssetsManager.GetContentFileFolderPath(activityId, _imageContent.Id, _imageContent.ContentData.Image.Id);
        var imagePath = Path.Combine(folder, ImageFileName);
        if (!File.Exists(imagePath))
        {
            return;
        }

        var texture2D = MirageXR.Utilities.LoadTexture(imagePath);
        if (texture2D != null)
        {
            SetPreview(texture2D, isNewImage: false);
        }
    }

    private void OnCaptureImage()
    {
        RootObject.Instance.ImageTargetManager.enabled = false;
        _capturePose = PerspectivePlacementUtility.CapturePose.FromCamera(RootObject.Instance?.BaseCamera ?? Camera.main);
        NativeCameraController.TakePicture(OnPictureTaken);
    }

    private void OpenGallery()
    {
        SpatialMediaPicker.PickImage(path =>
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            var texture2D = SpatialMediaPicker.LoadImageTexture(path, MaxPictureSize);
            if (texture2D == null)
            {
                Debug.Log("Couldn't load texture from " + path);
                return;
            }

            _capturePose = default;
            SetPreview(texture2D, isNewImage: true);
        });
    }

    private void OnPictureTaken(bool result, Texture2D texture2D)
    {
        RootObject.Instance.ImageTargetManager.enabled = true;
        if (!result || texture2D == null)
        {
            return;
        }

        SetPreview(texture2D, isNewImage: true);
    }

    private void SetPreview(Texture2D texture2D, bool isNewImage)
    {
        if (_capturedImage)
        {
            Destroy(_capturedImage);
        }

        _capturedImage = texture2D;
        _hasNewImage = isNewImage;

        if (_image != null)
        {
            _image.gameObject.SetActive(true);
            _image.sprite = MirageXR.Utilities.TextureToSprite(_capturedImage);
        }

        if (_imageHolder != null && _image != null)
        {
            var rtImageHolder = (RectTransform)_imageHolder;
            var rtImage = (RectTransform)_image.transform;
            var width = (float)_capturedImage.width / Mathf.Max(1, _capturedImage.height) * ImageHeight;
            rtImageHolder.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, ImageHeight);
            rtImage.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)transform);
    }
}
