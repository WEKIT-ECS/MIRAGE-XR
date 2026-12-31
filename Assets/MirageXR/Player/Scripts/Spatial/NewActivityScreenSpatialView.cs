using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Utility.UiKit.Runtime.Extensions;

namespace MirageXR
{
    public class NewActivityScreenSpatialView : ScreenView
    {
        private static readonly Color PlayNormalColor = new Color(0.361f, 0.427f, 0.941f, 1f);
        private static readonly Color PlayHighlightColor = new Color(0.486f, 0.545f, 1f, 1f);
        private static readonly Color PlayPressedColor = new Color(0.275f, 0.333f, 0.784f, 1f);

        private static readonly Color StopNormalColor = new Color(0.839f, 0.271f, 0.271f, 1f);
        private static readonly Color StopHighlightColor = new Color(0.925f, 0.392f, 0.392f, 1f);
        private static readonly Color StopPressedColor = new Color(0.678f, 0.204f, 0.204f, 1f);

        private static readonly Color EditableInputBgColor = new Color(0.102f, 0.102f, 0.110f, 0.92f);
        private static readonly Color ViewInputBgColor = new Color(0.102f, 0.102f, 0.110f, 0f);

        [Header("Buttons")]
        [SerializeField] private Button _buttonBack;
        [SerializeField] private Button _buttonClose;
        [SerializeField] private Button _buttonSettings;
        [SerializeField] private Button _buttonCollaborativeSession;
        [SerializeField] private Button _buttonShare;
        [SerializeField] private Button _buttonAddNewStep;
        [SerializeField] private Button _buttonThumbnail;
        [SerializeField] private Button _buttonDeleteThumbnail;
        [SerializeField] private Button _nextStep;
        [SerializeField] private Button _previousStep;

        [Header("Images")]
        [SerializeField] private RawImage _imageThumbnail;
        [SerializeField] private Image _imageThumbnailTemp;
        [SerializeField] private GameObject _viewThumbnailContainer;
        [SerializeField] private Image _imageViewThumbnail;
        [Header("Text")]
        [SerializeField] private TMP_Text textTitle;
        [Header("Input Fields")]
        [SerializeField] private TMP_InputField inputFieldActivityName;
        [SerializeField] private TMP_InputField inputFieldActivityDescription;
        [Header("Toggles")]
        [SerializeField] private Toggle _toggleEditorMode;
        [Header("Collapsible Info Card")]
        [SerializeField] private Button _btnCollapseInfoCard;
        [SerializeField] private RectTransform _chevronCollapseInfoCard;
        [SerializeField] private GameObject _infoCardBody;
        [SerializeField] private RectTransform _activityInfoCardRect;
        [SerializeField] private GameObject _playActivityDivider;
        [Header("Play / Stop Activity")]
        [SerializeField] private GameObject _playActivityRow;
        [SerializeField] private Button _buttonStartActivity;
        [SerializeField] private TMP_Text _txtStartStopLabel;
        [SerializeField] private Image _imgStartStopIcon;
        [SerializeField] private Sprite _spritePlayIcon;
        [SerializeField] private Sprite _spriteStopIcon;
        [Header("Info Summary Metadata")]
        [SerializeField] private GameObject _rowLicenseSummary;
        [SerializeField] private TMP_Text _txtLicenseSummary;
        [SerializeField] private GameObject _rowCreator;
        [SerializeField] private TMP_Text textCreatorAttribution;
        [SerializeField] private TMP_Text _txtTrainingDate;
        [SerializeField] private Button _btnEditTrainingDate;
        [Header("Containers")]
        [SerializeField] private RectTransform _thumbnaiContainer;
        [SerializeField] private Transform _stepsContainer;
        [SerializeField] private Transform _viewModeStepsContainer;
        [Header("Scroll")]
        [SerializeField] private ScrollRect _infoScrollRect;

        public ScrollRect InfoScrollRect
        {
            get
            {
                if (_infoScrollRect == null)
                {
                    var scrolls = GetComponentsInChildren<ScrollRect>(true);
                    foreach (var s in scrolls)
                    {
                        if (s.name == "InfoScrollView")
                        {
                            _infoScrollRect = s;
                            break;
                        }
                    }
                }
                return _infoScrollRect;
            }
        }
        [Header("Prefabs")]
        [SerializeField] private StepItemView _stepsItemPrefab;
        [SerializeField] private ImageEditorSpatialView _imageEditorPrefab;
        [Space]
        [Header("Calibration tab")]
        [Header("Buttons and Toggles")]
        [SerializeField] private Button _buttonWireframeVignette;
        [SerializeField] private Button _buttonAssignRoomModel;
        [SerializeField] private Button _buttonDeleteRoomScan;
        [SerializeField] private Toggle _toggleShowRoomScan;
        [SerializeField] private Button _buttonReposition;
        [Header("Game Objects")]
        [SerializeField] private GameObject _panelCalibrated;
        [SerializeField] private GameObject _panelNotCalibrated;
        [SerializeField] private GameObject _panelRoomScanAdded;
        [SerializeField] private GameObject _panelRoomScanNotAdded;
        [SerializeField] private GameObject _panelHeightNotCalibrated;
        [SerializeField] private GameObject _panelAddNewStep;

        private GameObject _addPreviewRow;
        private TabSwitcher _tabSwitcher;
        private bool _isInfoCardCollapsed;
        public TabSwitcher TabSwitcher => _tabSwitcher != null ? _tabSwitcher : (_tabSwitcher = GetComponentInChildren<TabSwitcher>(true));

        protected override void Awake()
        {
            base.Awake();

            var blurredBg = transform.Find("Blurred Background");
            if (blurredBg != null)
            {
                blurredBg.gameObject.SetActive(false);
            }

            if (inputFieldActivityDescription != null)
            {
                inputFieldActivityDescription.lineType = TMP_InputField.LineType.MultiLineNewline;
            }

            NormalizeInputFieldRootRect(inputFieldActivityName);
            NormalizeInputFieldRootRect(inputFieldActivityDescription);
            ApplyInputFieldEditableStyle(inputFieldActivityName, false);
            ApplyInputFieldEditableStyle(inputFieldActivityDescription, false);

            if (_buttonThumbnail == null)
            {
                var btns = GetComponentsInChildren<Button>(true);
                foreach (var b in btns)
                {
                    if (b.name == "AddPreviewButton_Spatial")
                    {
                        _buttonThumbnail = b;
                        break;
                    }
                }
            }

            if (_buttonThumbnail != null)
            {
                var row = _buttonThumbnail.transform.parent;
                if (row != null && row.name == "AddPreviewRow")
                {
                    _addPreviewRow = row.gameObject;
                }
            }

            if (_imageThumbnailTemp == null)
            {
                var img = transform.Find("InfoScrollView/Viewport/Content/ImageContainer/Frame/Image");
                if (img != null)
                {
                    _imageThumbnailTemp = img.GetComponent<Image>();
                }
            }

            if (_thumbnaiContainer == null)
            {
                var frame = transform.Find("InfoScrollView/Viewport/Content/ImageContainer/Frame");
                if (frame != null)
                {
                    _thumbnaiContainer = frame as RectTransform;
                }
            }

            if (_buttonDeleteThumbnail == null)
            {
                var del = transform.Find("InfoScrollView/Viewport/Content/ImageContainer/Frame/Button");
                if (del != null)
                {
                    _buttonDeleteThumbnail = del.GetComponent<Button>();
                }
            }

            if (_buttonDeleteRoomScan == null)
            {
                var delScan = transform.Find("CalibrationScrollView/Viewport/Content/Panel_RoomScan_Added/TopContent/RoomScanNotAdded/Button_DeleteRoomScan")
                           ?? transform.Find("CalibrationScrollView/Viewport/Content/Panel_RoomScan_Added/TopContent/Button_DeleteRoomScan")
                           ?? transform.Find("CalibrationScrollView/Viewport/Content/Panel_RoomScan_Added/Button_DeleteRoomScan");
                if (delScan != null)
                {
                    _buttonDeleteRoomScan = delScan.GetComponent<Button>();
                }
            }

            if (_buttonDeleteRoomScan != null)
            {
                _buttonDeleteRoomScan.gameObject.SetActive(false);
                var interactable = _buttonDeleteRoomScan.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();
                if (interactable != null)
                {
                    interactable.selectEntered.RemoveAllListeners();
                    interactable.selectEntered.AddListener(_ => _buttonDeleteRoomScan.onClick.Invoke());
                }
            }

            if (_btnCollapseInfoCard != null)
            {
                _btnCollapseInfoCard.onClick.RemoveListener(ToggleInfoCardCollapsed);
                _btnCollapseInfoCard.onClick.AddListener(ToggleInfoCardCollapsed);
            }

            if (TabSwitcher != null)
            {
                TabSwitcher.OnTabSwitched += OnTabSwitched;
            }
        }

        public void ToggleInfoCardCollapsed()
        {
            SetInfoCardCollapsed(!_isInfoCardCollapsed);
        }

        public void SetInfoCardCollapsed(bool collapsed)
        {
            _isInfoCardCollapsed = collapsed;
            if (_infoCardBody != null)
            {
                _infoCardBody.SetActive(!collapsed);
            }
            if (_chevronCollapseInfoCard != null)
            {
                _chevronCollapseInfoCard.localEulerAngles = new Vector3(0f, 0f, collapsed ? -90f : 90f);
            }
            if (_activityInfoCardRect != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_activityInfoCardRect);
            }
            if (InfoScrollRect != null && InfoScrollRect.content != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(InfoScrollRect.content);
            }
        }

        public void SetCollapseButtonVisible(bool visible)
        {
            if (_btnCollapseInfoCard != null)
            {
                _btnCollapseInfoCard.gameObject.SetActive(visible);
            }
        }

        private void OnTabSwitched(int index)
        {
            if (index == 1)
            {
                ResetInfoScrollPosition();
            }
        }

        private void OnDestroy()
        {
            if (_tabSwitcher != null)
            {
                _tabSwitcher.OnTabSwitched -= OnTabSwitched;
            }
        }

        public void SetActionOnInputFieldActivityNameEditEnd(UnityAction<string> action) => inputFieldActivityName.onEndEdit.AddListener(action);
        public void SetActionOnInputFieldActivityDescriptionEditEnd(UnityAction<string> action) => inputFieldActivityDescription.onEndEdit.AddListener(action);
        public void SetInputFieldActivityNameText(string text) => inputFieldActivityName.text = text;
        public void SetInputFieldActivityDescriptionText(string text) => inputFieldActivityDescription.text = text;
        public void SetInputFieldActivityNameTextInteractable(bool value) => ApplyInputFieldEditableStyle(inputFieldActivityName, value);
        public void SetInputFieldActivityDescriptionInteractable(bool value) => ApplyInputFieldEditableStyle(inputFieldActivityDescription, value);

        private static void NormalizeInputFieldRootRect(TMP_InputField field)
        {
            if (field == null)
            {
                return;
            }

            if (field.transform.parent is RectTransform rootRt)
            {
                rootRt.anchorMin = Vector2.zero;
                rootRt.anchorMax = Vector2.one;
                rootRt.anchoredPosition = Vector2.zero;
                rootRt.sizeDelta = Vector2.zero;
            }
        }

        private static void ApplyInputFieldEditableStyle(TMP_InputField field, bool editable)
        {
            if (field == null)
            {
                return;
            }

            field.interactable = editable;

            if (field.image != null)
            {
                field.image.color = editable ? EditableInputBgColor : ViewInputBgColor;
            }

            if (field.textViewport != null)
            {
                field.textViewport.offsetMin = editable ? new Vector2(10f, 6f) : Vector2.zero;
                field.textViewport.offsetMax = editable ? new Vector2(-10f, -6f) : Vector2.zero;
            }
        }

        public static string GetPlayButtonLabel(bool isPlaying, bool isResumable)
        {
            return isPlaying ? "Stop activity" : (isResumable ? "Resume activity" : "Play activity");
        }

        private Button _buttonResetProgress;
        private Button _buttonUndoEdit;
        private Button _buttonRedoEdit;
        private UnityAction _onResetProgressAction;
        private UnityAction _onUndoEditAction;
        private UnityAction _onRedoEditAction;

        public void SetActionOnButtonResetProgressClick(UnityAction action)
        {
            _onResetProgressAction = action;
            EnsureResetProgressButton();
            _buttonResetProgress?.SafeSetListener(action);
        }

        public void SetActionOnButtonUndoClick(UnityAction action)
        {
            _onUndoEditAction = action;
            EnsureUndoRedoButtons();
            _buttonUndoEdit?.SafeSetListener(action);
        }

        public void SetActionOnButtonRedoClick(UnityAction action)
        {
            _onRedoEditAction = action;
            EnsureUndoRedoButtons();
            _buttonRedoEdit?.SafeSetListener(action);
        }

        public void SetResetProgressButtonVisible(bool visible)
        {
            if (visible) EnsureResetProgressButton();
            if (_buttonResetProgress != null)
            {
                _buttonResetProgress.gameObject.SetActive(visible);
            }
        }

        public void SetUndoRedoState(bool visible, bool canUndo, bool canRedo)
        {
            if (visible) EnsureUndoRedoButtons();
            if (_buttonUndoEdit != null)
            {
                _buttonUndoEdit.gameObject.SetActive(visible);
                _buttonUndoEdit.interactable = canUndo;
            }
            if (_buttonRedoEdit != null)
            {
                _buttonRedoEdit.gameObject.SetActive(visible);
                _buttonRedoEdit.interactable = canRedo;
            }
        }

        private void EnsureResetProgressButton()
        {
            if (_buttonResetProgress != null || _buttonStartActivity == null) return;
            var parent = _buttonStartActivity.transform.parent;
            if (parent == null) return;

            var go = new GameObject("ButtonResetProgress", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.layer = _buttonStartActivity.gameObject.layer;
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = new Color(0.28f, 0.28f, 0.34f, 0.9f);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 40f;
            le.minWidth = 130f;

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            txtGo.layer = go.layer;
            txtGo.transform.SetParent(go.transform, false);
            var rt = txtGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(8f, 0f);
            rt.offsetMax = new Vector2(-8f, 0f);
            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            if (_txtStartStopLabel != null) tmp.font = _txtStartStopLabel.font;
            tmp.text = "Reset progress";
            tmp.fontSize = 15f;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;

            _buttonResetProgress = go.GetComponent<Button>();
            if (_onResetProgressAction != null) _buttonResetProgress.SafeSetListener(_onResetProgressAction);
            go.SetActive(false);
        }

        private void EnsureUndoRedoButtons()
        {
            if (_buttonUndoEdit != null && _buttonRedoEdit != null) return;
            var parent = _buttonAddNewStep != null ? _buttonAddNewStep.transform.parent : (_buttonStartActivity != null ? _buttonStartActivity.transform.parent : null);
            if (parent == null) return;

            if (_buttonUndoEdit == null)
            {
                _buttonUndoEdit = CreateSmallActionButton(parent, "ButtonUndoEdit", "Undo");
                if (_onUndoEditAction != null) _buttonUndoEdit.SafeSetListener(_onUndoEditAction);
            }
            if (_buttonRedoEdit == null)
            {
                _buttonRedoEdit = CreateSmallActionButton(parent, "ButtonRedoEdit", "Redo");
                if (_onRedoEditAction != null) _buttonRedoEdit.SafeSetListener(_onRedoEditAction);
            }
        }

        private Button CreateSmallActionButton(Transform parent, string name, string label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = new Color(0.25f, 0.27f, 0.36f, 0.92f);
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = 72f;
            le.preferredHeight = 36f;

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            txtGo.layer = go.layer;
            txtGo.transform.SetParent(go.transform, false);
            var rt = txtGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            if (_txtStartStopLabel != null) tmp.font = _txtStartStopLabel.font;
            tmp.text = label;
            tmp.fontSize = 14f;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;

            var btn = go.GetComponent<Button>();
            go.SetActive(false);
            return btn;
        }

        public void SetActionOnButtonStartActivityClick(UnityAction action) => _buttonStartActivity?.SafeSetListener(action);

        public void SetPlayStopButtonState(bool visible, bool isPlaying, bool isResumable = false)
        {
            if (_playActivityDivider != null)
            {
                _playActivityDivider.SetActive(visible);
            }
            if (_playActivityRow != null)
            {
                _playActivityRow.SetActive(visible);
            }
            if (_buttonStartActivity == null)
            {
                return;
            }

            _buttonStartActivity.gameObject.SetActive(visible);
            if (_txtStartStopLabel != null)
            {
                _txtStartStopLabel.text = GetPlayButtonLabel(isPlaying, isResumable);
            }
            SetResetProgressButtonVisible(visible && !isPlaying && isResumable);
            if (_imgStartStopIcon != null)
            {
                var sprite = isPlaying ? _spriteStopIcon : _spritePlayIcon;
                if (sprite != null)
                {
                    _imgStartStopIcon.sprite = sprite;
                }
            }

            var colors = _buttonStartActivity.colors;
            colors.normalColor = isPlaying ? StopNormalColor : PlayNormalColor;
            colors.highlightedColor = isPlaying ? StopHighlightColor : PlayHighlightColor;
            colors.pressedColor = isPlaying ? StopPressedColor : PlayPressedColor;
            colors.selectedColor = colors.normalColor;
            _buttonStartActivity.colors = colors;
        }

        public void SetActionOnButtonBackClick(UnityAction action) => _buttonBack.SafeSetListener(action);
        public void SetActionOnButtonCloseClick(UnityAction action) => _buttonClose.SafeSetListener(action);
        public void SetActionOnButtonSettingsClick(UnityAction action) => _buttonSettings.SafeSetListener(action);
        public void SetActionOnButtonCollaborativeSessionClick(UnityAction action) => _buttonCollaborativeSession.SafeSetListener(action);
        public void SetActionOnButtonAddNewStepClick(UnityAction action) => _buttonAddNewStep.SafeSetListener(action);
        public void SetActionOnButtonThumbnailClick(UnityAction action) => _buttonThumbnail.SafeSetListener(action);
        public void SetActionOnButtonDeleteThumbnailClick(UnityAction action) => _buttonDeleteThumbnail?.SafeSetListener(action);
        public void SetActionOnButtonShareClick(UnityAction action)
        {
            FindButtonShare();
            _buttonShare?.SafeSetListener(action);
        }

        public void SetActionOnTrainingDateClick(UnityAction action)
        {
            _btnEditTrainingDate?.SafeSetListener(action);
        }

        public void SetButtonDeleteThumbnailActive(bool active)
        {
            if (_buttonDeleteThumbnail != null)
            {
                _buttonDeleteThumbnail.gameObject.SetActive(active);
                if (active)
                {
                    _buttonDeleteThumbnail.transform.SetAsLastSibling();
                }
            }
        }

        public void SetButtonThumbnailActive(bool active)
        {
            if (_buttonThumbnail != null)
            {
                _buttonThumbnail.gameObject.SetActive(active);
            }
            if (_addPreviewRow != null)
            {
                _addPreviewRow.SetActive(active);
            }
        }

        public void SetThumbnailContainerActive(bool active)
        {
            if (_thumbnaiContainer != null)
            {
                _thumbnaiContainer.gameObject.SetActive(active);
                var imageContainer = _thumbnaiContainer.parent;
                if (imageContainer != null && imageContainer.name == "ImageContainer")
                {
                    imageContainer.gameObject.SetActive(active);
                }
            }
        }

        public void SetViewThumbnail(Sprite sprite, bool visible)
        {
            if (_viewThumbnailContainer != null)
            {
                _viewThumbnailContainer.SetActive(visible && sprite != null);
            }
            if (_imageViewThumbnail != null)
            {
                _imageViewThumbnail.sprite = sprite;
                _imageViewThumbnail.enabled = visible && sprite != null;
            }
        }

        public void SetActionOnButtonNextStepClick(UnityAction action) => _nextStep.SafeSetListener(action);
        public void SetActionOnButtonPreviousStepClick(UnityAction action) => _previousStep.SafeSetListener(action);
        public void RemoveActionOnToggleEditorValueChanged(UnityAction<bool> action) => _toggleEditorMode.SafeRemoveListener(action);
        public void SetActionOnToggleEditorValueChanged(UnityAction<bool> action) => _toggleEditorMode.SafeAddListener(action);
        public void SetIsToggleEditorOn(bool value) => _toggleEditorMode.SafeSetIsOn(value);
        public void SetToggleEditorModeActive(bool active)
        {
            if (_toggleEditorMode != null) _toggleEditorMode.gameObject.SetActive(active);
        }

        public void SetLicenseSummaryText(string summary)
        {
            bool hasText = !string.IsNullOrWhiteSpace(summary);
            if (_rowLicenseSummary != null) _rowLicenseSummary.SetActive(hasText);
            if (_txtLicenseSummary != null) _txtLicenseSummary.text = hasText ? summary : string.Empty;
        }

        public void SetCreatorAttributionText(string creatorName, bool visible)
        {
            bool show = visible && !string.IsNullOrWhiteSpace(creatorName);
            if (_rowCreator != null) _rowCreator.SetActive(show);
            if (textCreatorAttribution != null)
            {
                textCreatorAttribution.text = show ? creatorName : string.Empty;
            }
        }

        public void SetTrainingDateDisplay(string formattedDate, bool editable)
        {
            if (_txtTrainingDate != null)
            {
                _txtTrainingDate.text = string.IsNullOrEmpty(formattedDate) ? "Not scheduled" : formattedDate;
            }
            if (_btnEditTrainingDate != null)
            {
                _btnEditTrainingDate.gameObject.SetActive(editable);
                _btnEditTrainingDate.interactable = editable;
            }
        }

        public void SetPanelAddNewStepActive(bool value) => _panelAddNewStep.SetActive(value);
        public Vector2 GetImageThumbnailContainerSize()
        {
            if (_thumbnaiContainer != null)
            {
                var size = _thumbnaiContainer.rect.size;
                if (size.x > 1f && size.y > 1f)
                {
                    return size;
                }
                if (_thumbnaiContainer.sizeDelta.x > 1f && _thumbnaiContainer.sizeDelta.y > 1f)
                {
                    return _thumbnaiContainer.sizeDelta;
                }
            }
            return new Vector2(165f, 165f);
        }

        public void SetImageThumbnailActive(bool value)
        {
            if (_imageThumbnail != null)
            {
                _imageThumbnail.gameObject.SetActive(value && _imageThumbnail.texture != null);
            }
            if (_imageThumbnailTemp != null)
            {
                _imageThumbnailTemp.gameObject.SetActive(value && _imageThumbnailTemp.sprite != null);
            }
        }

        public void SetImageThumbnailTexture(Sprite sprite)
        {
            if (_imageThumbnail != null)
            {
                _imageThumbnail.texture = sprite != null ? sprite.texture : null;
                _imageThumbnail.gameObject.SetActive(sprite != null);
            }
            if (_imageThumbnailTemp != null)
            {
                _imageThumbnailTemp.sprite = sprite;
                _imageThumbnailTemp.gameObject.SetActive(sprite != null);
            }
        }

        public void SetTitleText(string text) => textTitle.text = text;

        public void SetImageThumbnailSize(Vector2 size)
        {
            if (_imageThumbnail != null)
            {
                _imageThumbnail.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x);
                _imageThumbnail.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y);
            }
            if (_imageThumbnailTemp != null)
            {
                _imageThumbnailTemp.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x);
                _imageThumbnailTemp.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y);
            }
        }

        public Transform GetStepsContainer() => _stepsContainer;
        public Transform GetViewModeStepsContainer() => _viewModeStepsContainer;

        public Transform GetActiveStepsContainer(bool isEditorMode)
        {
            if (_viewModeStepsContainer != null)
            {
                _viewModeStepsContainer.gameObject.SetActive(!isEditorMode);
            }
            return isEditorMode ? _stepsContainer : (_viewModeStepsContainer != null ? _viewModeStepsContainer : _stepsContainer);
        }

        public StepItemView GetStepsItemPrefab() => _stepsItemPrefab;

        public void SetStepsTabVisible(bool visible)
        {
            TabSwitcher?.SetTabVisible(0, visible);
        }

        public void SwitchToStepsTab()
        {
            TabSwitcher?.SwitchTab(0);
        }

        public void SwitchToInfoTab()
        {
            TabSwitcher?.SwitchTab(1);
            ResetInfoScrollPosition();
        }

        public void ResetInfoScrollPosition()
        {
            if (gameObject.activeInHierarchy)
            {
                StartCoroutine(ResetInfoScrollPositionCoroutine());
            }
            else
            {
                ApplyScrollToTop();
            }
        }

        private IEnumerator ResetInfoScrollPositionCoroutine()
        {
            ApplyScrollToTop();
            yield return null;
            Canvas.ForceUpdateCanvases();
            ApplyScrollToTop();
        }

        private void ApplyScrollToTop()
        {
            var scroll = InfoScrollRect;
            if (scroll != null)
            {
                if (scroll.content != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                    var pos = scroll.content.anchoredPosition;
                    pos.y = 0f;
                    scroll.content.anchoredPosition = pos;
                }
                scroll.velocity = Vector2.zero;
                scroll.verticalNormalizedPosition = 1f;
            }
        }

        public void SetActionOnButtonWireframeVignetteClick(UnityAction action) => _buttonWireframeVignette.SafeSetListener(action);
        public void SetActionOnButtonAssignRoomModelClick(UnityAction action) => _buttonAssignRoomModel.SafeSetListener(action);
        public void SetActionOnButtonDeleteRoomScanClick(UnityAction action) => _buttonDeleteRoomScan?.SafeSetListener(action);
        public void SetActionOnToggleShowRoomScanValueChanged(UnityAction<bool> action) => _toggleShowRoomScan.SafeSetListener(action);
        public void SetIsToggleShowRoomScanOnWithoutNotify(bool value) => _toggleShowRoomScan.SafeSetIsOn(value);
        public void SetActionOnButtonRepositionClick(UnityAction action) => _buttonReposition.SafeSetListener(action);

        public void SetButtonDeleteRoomScanActive(bool active)
        {
            if (_buttonDeleteRoomScan != null)
            {
                _buttonDeleteRoomScan.gameObject.SetActive(active);
                if (active)
                {
                    _buttonDeleteRoomScan.transform.SetAsLastSibling();
                }
            }
        }

        public void SetWireframeVignetteInteractable(bool value)
        {
            if (_buttonWireframeVignette != null)
            {
                _buttonWireframeVignette.interactable = value;
            }
        }

        public void SetShowRoomScanInteractable(bool value)
        {
            if (_toggleShowRoomScan != null)
            {
                _toggleShowRoomScan.interactable = value;
            }
        }

        public void SetAssignRoomModelInteractable(bool value)
        {
            if (_buttonAssignRoomModel != null)
            {
                _buttonAssignRoomModel.interactable = value;
            }
        }

        public void SetRepositionInteractable(bool value)
        {
            if (_buttonReposition != null)
            {
                _buttonReposition.interactable = value;
            }
        }

        private void FindButtonShare()
        {
            if (_buttonShare != null)
            {
                return;
            }

            foreach (var button in GetComponentsInChildren<Button>(true))
            {
                if (button.name == "Button_Round_Simple_Spatial_Share")
                {
                    _buttonShare = button;
                    return;
                }
            }
        }
    }
}
