using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Utility.UiKit.Runtime.Extensions;

namespace MirageXR
{
    public class StepsScreenSpatialView : ScreenView
    {
        [SerializeField] private Button _buttonBack;
        [SerializeField] private Button _buttonClose;
        [SerializeField] private Button _buttonCompletionRule;
        [SerializeField] private GameObject _augmentationToggle; // hide this in view mode
        [SerializeField] private Toggle _editModeToggle;
        [SerializeField] private Button _nextStep;
        [SerializeField] private Button _previousStep;
        [SerializeField] private Button _confirmHyperlinkPosition;

        
        [Header("Augmentations tab")]
        [SerializeField] private Button _buttonAddAugmentation;
        [SerializeField] private Transform _stepContainer;
        [SerializeField] private ContetItemView _contetItemViewPrefab;
        [Space]
        [Header("Marker tab")]
        [SerializeField] private Button _buttonAddImage;
        [SerializeField] private Button _buttonAddNewImage;
        [SerializeField] private Button _buttonDelete;
        [SerializeField] private Image _imageMarker;
        [Space]
        [Header("Info tab")]
        [Header("Title and description")]
        [SerializeField] private TMP_InputField titleInput;
        [SerializeField] private TMP_InputField descriptionInput;
        [SerializeField] private SpatialHyperlinkObjectView spatialHyperlinkPrefab;
        [SerializeField] private Color[] diamondColors = new Color[]
        {
        };
        private int _currentColorIndex = 0;
        [Header("Media")]
        [SerializeField] private GameObject containerAddNewFile;
        [SerializeField] private Button buttonAddNewFile;
        [SerializeField] private Transform containerMedia;
        [SerializeField] private StepsMediaListItemView stepsMediaListItemViewPrefab;
        [Header("Detect Media")]
        [SerializeField] private DetectMediaListItemView _detectMediaListItemViewPrefab;
        [SerializeField] private GameObject _toggleAllUsersContainer;
        [SerializeField] private Toggle _toggleAllUsers;
        [Header("Full Image Overlay")]
        [SerializeField] private GameObject _fullImageOverlay;
        [SerializeField] private RawImage _fullImageDisplay;
        [SerializeField] private Button _buttonCloseFullImage;
        [SerializeField] private GameObject _fullImageLoadingSpinner;
        [Header("Tools")]
        [SerializeField] private GameObject containerAddNewTool;
        [SerializeField] private Button buttonAddNewTool;
        [SerializeField] private Transform containerTools;
        [SerializeField] private StepsToolsListItemView stepsToolsListItemViewPrefab;
        [Header("Game Objects")]
        [SerializeField] private GameObject _panelAddNewStep;
        [SerializeField] private GameObject _hyperlinkDialog;
        [Header("Toggles")]
        [SerializeField] private Toggle _toggleEditorMode;

        private TabSwitcher _tabSwitcher;
        public TabSwitcher TabSwitcher => _tabSwitcher != null ? _tabSwitcher : (_tabSwitcher = GetComponentInChildren<TabSwitcher>(true));

        public void SwitchToStepsTab()
        {
            TabSwitcher?.SwitchTab(0);
        }

        public void SwitchToInfoTab()
        {
            TabSwitcher?.SwitchTab(1);
        }

        public void SetActionOnToggleEditModeValueChanged(UnityAction<bool> action) => _editModeToggle.SafeSetListener(action);
        public void SetActionOnButtonBackClick(UnityAction action) => _buttonBack.SafeSetListener(action);
        public void SetActionOnButtonCloseClick(UnityAction action) => _buttonClose.SafeSetListener(action);
        public void SetActionOnButtonCompletionRuleClick(UnityAction action) => _buttonCompletionRule?.SafeSetListener(action);
        public void SetButtonCompletionRuleActive(bool value)
        {
            if (_buttonCompletionRule != null)
            {
                _buttonCompletionRule.gameObject.SetActive(value);
            }
        }
        public void SetActionOnButtonAddAugmentationClick(UnityAction action) => _buttonAddAugmentation.SafeSetListener(action);
        public void SetActionOnButtonNextStepClick(UnityAction action) => _nextStep.SafeSetListener(action);
        public void SetActionOnButtonPreviousStepClick(UnityAction action) => _previousStep.SafeSetListener(action);
        public void SetActionOnButtonConfirmHyperlinkPositionClick(UnityAction action) => _confirmHyperlinkPosition.SafeSetListener(action);
        public Transform GetStepContainer() => _stepContainer;
        public ContetItemView GetContetItemViewPrefab() => _contetItemViewPrefab;

        public void SetActionOnButtonAddImageClick(UnityAction action) => _buttonAddImage.SafeSetListener(action);
        public void SetActionOnButtonAddNewImageClick(UnityAction action) => _buttonAddNewImage.SafeSetListener(action);
        public void SetActionOnButtonDeleteClick(UnityAction action) => _buttonDelete.SafeSetListener(action);

        public void SetActionOnToggleEditorValueChanged(UnityAction<bool> action) => _toggleEditorMode.SafeAddListener(action);
        public void RemoveActionOnToggleEditorValueChanged(UnityAction<bool> action) => _toggleEditorMode.SafeRemoveListener(action);
        public void SetIsToggleEditorOn(bool value) => _toggleEditorMode.isOn = value;
        public void SetPanelAddNewStepActive(bool value) => _panelAddNewStep.SetActive(value);
        public void SetHyperlinkDialogActive(bool value) => _hyperlinkDialog.SetActive(value);

        public void SetActionOnTitleInputEndEdit(UnityAction<string> onEndEdit) => titleInput.onEndEdit.AddListener(onEndEdit);
        public void SetTitleInputText(string text) => titleInput.text = text;
        public void SetTitleInputInteractable(bool value) => titleInput.interactable  = value;
        public void SetActionOnDescriptionInputEndEdit(UnityAction<string> onEndEdit) => descriptionInput.onEndEdit.AddListener(onEndEdit);
        public void SetActionOnDescriptionInputStartEdit(UnityAction<string> onStartEdit) => descriptionInput.onEndEdit.AddListener(onStartEdit);
        public void SetDescriptionInputText(string text) => descriptionInput.text = text;
        public TMP_InputField GetDescriptionInputField() => descriptionInput;
        public void SetDescriptionInputInteractable(bool value) => descriptionInput.interactable  = value;

        public void SetActiveContainerMediaAddNewFile(bool value) => containerAddNewFile.SetActive(value);
        public void SetActionOnButtonMediaAddNewFileClick(UnityAction action) => buttonAddNewFile.SafeSetListener(action);
        public Transform GetContainerMedia() => containerMedia;
        public StepsMediaListItemView GetStepsMediaListItemViewPrefab() => stepsMediaListItemViewPrefab;
        public DetectMediaListItemView GetDetectMediaListItemViewPrefab() => _detectMediaListItemViewPrefab;
        public GameObject GetToggleAllUsersContainer() => _toggleAllUsersContainer;
        public Toggle GetToggleAllUsers() => _toggleAllUsers;
        public GameObject GetFullImageOverlay() => _fullImageOverlay;
        public RawImage GetFullImageDisplay() => _fullImageDisplay;
        public Button GetButtonCloseFullImage() => _buttonCloseFullImage;
        public GameObject GetFullImageLoadingSpinner() => _fullImageLoadingSpinner;

        public void SetActiveContainerToolsAddNewToolClick(bool value) => containerAddNewTool.SetActive(value);
        public void SetActionOnButtonToolsAddNewToolClick(UnityAction action) => buttonAddNewTool.SafeSetListener(action);
        public Transform GetContainerTools() => containerTools;
        public StepsToolsListItemView GetStepsToolsListItemViewPrefab() => stepsToolsListItemViewPrefab;
        
        public GameObject CreateHyperlinkPrefab(Vector3 startPosition, string linkText)
        {
            var spawnPosition = startPosition;

            var spawnParent = GameObject.Find("Anchor")?.transform;
            var hyperlinkInstance = Instantiate(spatialHyperlinkPrefab.gameObject, spawnPosition, Quaternion.identity, spawnParent);
            hyperlinkInstance.name = "hyperlink__" + linkText;
            var spatialView = hyperlinkInstance.GetComponent<SpatialHyperlinkObjectView>();

            if (spatialView != null)
            {
                spatialView.SetText(linkText);
                var diamondColor = GetNextColor();
                spatialView.SetDiamondColor(diamondColor);
            }
            else
            {
                Debug.LogError("SpatialHyperlinkObjectView component not found on the prefab.");
            }
            return hyperlinkInstance;
        }
        private Color GetNextColor()
        {
            var color = diamondColors[_currentColorIndex];
            _currentColorIndex = (_currentColorIndex + 1) % diamondColors.Length;
            return color;
        }
    }
}
