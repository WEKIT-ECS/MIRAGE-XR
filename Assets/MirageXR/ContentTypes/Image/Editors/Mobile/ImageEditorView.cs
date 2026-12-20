using System;
using System.IO;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine.DataModel;
using MirageXR;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;

public class ImageEditorView : PopupEditorBase
{
    private const float HidedSize = 100f;
    private const float HideAnimationTime = 0.5f;
    private const int MaxPictureSize = 1024;
    private const float ImageHeight = 630f;
    private const float DefaultSize = 0.5f;
    private const string ImageFileName = "image.jpg";

    public override ContentType editorForType => ContentType.Image;

    [SerializeField] private Transform _imageHolder;
    [SerializeField] private Image _image;
    [SerializeField] private Button _btnCaptureImage;
    [SerializeField] private Button _btnOpenGallery;
    [SerializeField] private Button _btnGenerateCaption;
    [SerializeField] private Toggle _toggleOrientation;
    [Header("Image Settings Toggles")]
    [SerializeField] private Toggle _toggleBillboard;
    [SerializeField] private Toggle _togglePerspectivePlacement;

    // Caption handling variables
    [Space]
    [SerializeField] private TMP_InputField _captionText;
    [SerializeField] private TMP_Text _captionPreview;
    [SerializeField] private Button _captionAdd;
    [SerializeField] private Button _captionDone;
    [SerializeField] private Button _captionEditBtn;
    [SerializeField] private Button _captionSaveBtn;
    [SerializeField] private Button _captionSaveBackBtn;
    [SerializeField] private GameObject TopPanel;
    [SerializeField] private GameObject BottomPanel;
    [SerializeField] private GameObject ImageCaptionEditorPrefab;
    [SerializeField] private GameObject ImageCaptionPreviewPrefab;

    [Space]
    [SerializeField] private Button _btnArrow;
    [SerializeField] private RectTransform _panel;
    [SerializeField] private GameObject _arrowDown;
    [SerializeField] private GameObject _arrowUp;
    [Space]
    [SerializeField] private HintViewWithButtonAndToggle _hintPrefab;

    private string _imageCaption = string.Empty;
    private Texture2D _capturedImage;
    private bool _hasNewImage;
    private bool _isBillboarded = true;
    private bool _isPerspectivePlaced;
    private bool _isSaving;
    private bool _isGeneratingCaption;
    private PerspectivePlacementUtility.CapturePose _capturePose;
    private Content<ImageContentData> _imageContent;

    public override void Initialization(Action<PopupBase> onClose, params object[] args)
    {
        _showBackground = false;
        base.Initialization(onClose, args);
        _imageContent = Content as Content<ImageContentData>;

        if (_imageContent?.ContentData != null)
        {
            _imageCaption = _imageContent.ContentData.Text ?? string.Empty;
            _isBillboarded = _imageContent.ContentData.IsBillboarded;
            _isPerspectivePlaced = _imageContent.ContentData.IsPerspectivePlaced;
        }

        if (_btnCaptureImage != null) _btnCaptureImage.onClick.AddListener(OnCaptureImage);
        if (_btnOpenGallery != null) _btnOpenGallery.onClick.AddListener(OpenGallery);
        if (_btnGenerateCaption != null) _btnGenerateCaption.onClick.AddListener(() => GenerateCaptionAsync().Forget());
        if (_btnArrow != null) _btnArrow.onClick.AddListener(OnArrowButtonPressed);

        if (_arrowDown != null) _arrowDown.SetActive(true);
        if (_arrowUp != null) _arrowUp.SetActive(false);

        if (_captionAdd != null) _captionAdd.onClick.AddListener(OnCaptionAddClicked);
        if (_captionDone != null) _captionDone.onClick.AddListener(OnDoneAddingCaption);
        if (_captionEditBtn != null) _captionEditBtn.onClick.AddListener(OnEditButtonClicked);
        if (_captionSaveBtn != null) _captionSaveBtn.onClick.AddListener(OnDoneButtonSaveCaption);
        if (_captionSaveBackBtn != null) _captionSaveBackBtn.onClick.AddListener(OnDoneButtonClick);

        if (_captionText != null)
        {
            _captionText.SetTextWithoutNotify(_imageCaption);
            _captionText.onValueChanged.AddListener(val => _imageCaption = val);
        }
        if (_captionPreview != null)
        {
            _captionPreview.text = _imageCaption;
        }

        WireToggle(_toggleBillboard, _isBillboarded, OnBillboardToggleChanged);
        WireToggle(_togglePerspectivePlacement, _isPerspectivePlaced, OnPerspectiveToggleChanged);

        // Ensure main editor chrome is visible on open even if caption is edited before an image is assigned (#1859)
        ShowMainPanels();

        UpdateView();
        RootView_v2.Instance?.HideBaseView();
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

    private void OnDestroy()
    {
        if (_capturedImage) Destroy(_capturedImage);
        RootView_v2.Instance?.ShowBaseView();
    }

    private async UniTaskVoid GenerateCaptionAsync()
    {
        if (_isGeneratingCaption)
        {
            return;
        }

        if (_capturedImage == null)
        {
            Toast.Instance?.Show("Please take or pick an image first.");
            return;
        }

        _isGeneratingCaption = true;
        if (_btnGenerateCaption != null) _btnGenerateCaption.interactable = false;

        try
        {
            var aiManager = RootObject.Instance?.LEE?.ArtificialIntelligenceManager;
            if (aiManager == null)
            {
                Toast.Instance?.Show("AI service is not available.");
                return;
            }

            var generated = await aiManager.GenerateImageCaptionAsync(_capturedImage);
            if (!string.IsNullOrWhiteSpace(generated))
            {
                _imageCaption = generated.Trim();
                if (_captionText != null) _captionText.text = _imageCaption;
                if (_captionPreview != null) _captionPreview.text = _imageCaption;
            }
            else
            {
                Toast.Instance?.Show("Could not generate caption. The server endpoint may be unavailable.");
            }
        }
        catch (Exception ex)
        {
            AppLog.LogError($"[ImageEditorView] Failed generating image caption: {ex.Message}");
            Toast.Instance?.Show("Failed generating image caption.");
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
            _imageContent.ContentData.Text = string.IsNullOrWhiteSpace(_imageCaption) ? null : _imageCaption.Trim();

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
                    AppLog.LogError($"[ImageEditorView] Failed uploading image to LXR: {ex.Message}");
                    Toast.Instance?.Show("Image saved locally, but upload failed.");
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

    private void OnCaptureImage()
    {
        RootObject.Instance.ImageTargetManager.enabled = false;
        _capturePose = PerspectivePlacementUtility.CapturePose.FromCamera(RootObject.Instance?.BaseCamera ?? Camera.main);
        NativeCameraController.TakePicture(OnPictureTaken);
    }

    private void OpenGallery()
    {
        NativeGallery.GetImageFromGallery(path =>
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            var texture2D = NativeGallery.LoadImageAtPath(path, MaxPictureSize, false);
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

        // Preserve any caption already entered before an image was assigned (#1859)
        if (_captionPreview != null)
        {
            _captionPreview.text = _imageCaption;
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)transform);
    }

    private void ShowMainPanels()
    {
        if (TopPanel != null) TopPanel.SetActive(true);
        if (BottomPanel != null) BottomPanel.SetActive(true);
        if (ImageCaptionEditorPrefab != null) ImageCaptionEditorPrefab.SetActive(false);
        if (ImageCaptionPreviewPrefab != null) ImageCaptionPreviewPrefab.SetActive(false);
    }

    public void OnCaptionAddClicked()
    {
        if (_captionText != null) _captionText.SetTextWithoutNotify(_imageCaption);
        if (TopPanel != null) TopPanel.SetActive(false);
        if (BottomPanel != null) BottomPanel.SetActive(false);
        if (ImageCaptionPreviewPrefab != null) ImageCaptionPreviewPrefab.SetActive(false);
        if (ImageCaptionEditorPrefab != null) ImageCaptionEditorPrefab.SetActive(true);
    }

    public void OnDoneAddingCaption()
    {
        _imageCaption = _captionText != null ? _captionText.text : _imageCaption;
        if (_captionPreview != null) _captionPreview.text = _imageCaption;
        if (ImageCaptionEditorPrefab != null) ImageCaptionEditorPrefab.SetActive(false);
        if (ImageCaptionPreviewPrefab != null) ImageCaptionPreviewPrefab.SetActive(true);
        // Keep top/bottom panels available if preview panel is absent so UI is never stranded (#1859)
        if (ImageCaptionPreviewPrefab == null)
        {
            ShowMainPanels();
        }
    }

    public void OnEditButtonClicked()
    {
        if (_captionText != null) _captionText.SetTextWithoutNotify(_imageCaption);
        if (TopPanel != null) TopPanel.SetActive(false);
        if (BottomPanel != null) BottomPanel.SetActive(false);
        if (ImageCaptionPreviewPrefab != null) ImageCaptionPreviewPrefab.SetActive(false);
        if (ImageCaptionEditorPrefab != null) ImageCaptionEditorPrefab.SetActive(true);
    }

    private void OnDoneButtonClick()
    {
        // Cancel / back from caption editor: always restore main panels (#1859)
        ShowMainPanels();
    }

    private void OnDoneButtonSaveCaption()
    {
        _imageCaption = _captionText != null ? _captionText.text : _imageCaption;
        if (_captionPreview != null) _captionPreview.text = _imageCaption;
        ShowMainPanels();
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
