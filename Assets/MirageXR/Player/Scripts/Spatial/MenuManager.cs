using System;
using System.Linq;
using Cysharp.Threading.Tasks;
using IngameDebugConsole;
using LearningExperienceEngine.DataModel;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MirageXR
{
    public class MenuManager : Manager<MenuManager>
    {
        [Serializable]
        public class EditorListItem
        {
            public ContentType ContentType;
            public EditorSpatialView EditorView;
        }

        [SerializeField] private SortingScreenSpatialView _sortingScreenSpatialViewPrefab;
        [SerializeField] private RegisterScreenSpatialView _registerScreenSpatialViewPrefab;
        [SerializeField] private QRCodeScannerSpatialView _qrCodeScannerSpatialViewPrefab;
        //[SerializeField] private LoginView_Spatial _signInScreenSpatialViewPrefab;  // TODO SignInScreenSpatialView

        [SerializeField] private CollaborativeSessionPanelView _collabSessionPanel;
        [SerializeField] private CollaborativeSessionSettingsView _collabSessionSettingsPanel;
        [SerializeField] private DateTimePickerSpatialView _dateTimePickerSpatialViewPrefab;
        [SerializeField] private ActivitySharePopupSpatialView _activitySharePopupSpatialViewPrefab;
        [SerializeField] private ActivitySettingsSpatialView _activitySettingsSpatialViewPrefab;
        [SerializeField] private GrantAccessSpatialView _grantAccessSpatialViewPrefab;
        [SerializeField] private InteractionSettingsPanel _interactionSettingsSpatialPrefab;
        [SerializeField] private StepCompletionRulePanel _stepCompletionRuleSpatialPrefab;
        [SerializeField] private RoomScanSettingsSpatialView _roomScanSettingsSpatialViewPrefab;
        [SerializeField] private RoomScanRepositionSpatialView _roomScanRepositionSpatialViewPrefab;
        [SerializeField] private RoomScanGallerySpatialView _roomScanGallerySpatialViewPrefab;
        [SerializeField] private SelectAugmentationScreenSpatialView _selectAugmentationScreenSpatialView;

        [SerializeField] private ImageSelectPopupView imageSelectPopupViewPrefab;
        [SerializeField] private DebugLogManager inGameConsolePrefab;
        [SerializeField] private Dialog dialog;
        [SerializeField] private EditorListItem[] editorPrefabs;

        public static UnityEvent<ScreenName, string> ScreenChanged = new();
        public Dialog Dialog => dialog;

        private ScreenName _currentScreenName;
        private DebugLogManager _inGameConsole;

        public ScreenName CurrentScreenName
        {
            get => _currentScreenName;
            private set => _currentScreenName = value;
        }

        private void Start()
        {
            InitializeAsync().Forget();
        }

        private async UniTask InitializeAsync()
        {
            var permissionManager = RootObject.Instance.LEE.PermissionManager;
            if (!permissionManager.HasPermissions)
            {
                await permissionManager.RequestPermissionsAsync();
            }
            CreateInGameConsole();
            await RootObject.Instance.WaitForInitialization();
            var canvas = GetComponentInParent<Canvas>();
            canvas.worldCamera = RootObject.Instance.BaseCamera;
        }

        public void ShowSortingView()
        {
            PopupsViewer.Instance.Show(_sortingScreenSpatialViewPrefab);
        }

        public void ShowRegisterView()
        {
            PopupsViewer.Instance.Show(_registerScreenSpatialViewPrefab);
        }

        public void ShowSignInView()
        {
            //PopupsViewer.Instance.Show(_signInScreenSpatialViewPrefab);
        }

        public void ShowCollaborativeSessionPanelView()
        {
            PopupsViewer.Instance.Show(_collabSessionPanel);
        }

        public void ShowCollaborativeSessionSettingsPanelView()
        {
            PopupsViewer.Instance.Show(_collabSessionSettingsPanel);
        }

        public void ShowDateTimePickerView(Action<DateTime?> onSelected, DateTime? initialUtc, Guid excludeActivityId)
        {
            if (_dateTimePickerSpatialViewPrefab == null)
            {
                Debug.LogError("[MenuManager] _dateTimePickerSpatialViewPrefab is not assigned.");
                return;
            }

            PopupsViewer.Instance.Show(_dateTimePickerSpatialViewPrefab, onSelected, initialUtc, excludeActivityId);
        }

        public void ShowActivitySharePopupView(Guid activityId, string title, string description, string inviteCode, DateTime? trainingDate)
        {
            if (_activitySharePopupSpatialViewPrefab == null)
            {
                Debug.LogError("[MenuManager] _activitySharePopupSpatialViewPrefab is not assigned.");
                return;
            }

            PopupsViewer.Instance.Show(_activitySharePopupSpatialViewPrefab, activityId, title, description, inviteCode, trainingDate);
        }

        public void ShowActivitySettingsView(
            LearningExperienceEngine.DataModel.Activity activity,
            bool isEditor,
            bool canUpdate,
            bool canShare,
            bool canDuplicate,
            bool canDelete,
            Action onDuplicate,
            Action onDelete,
            Action onMetadataChanged)
        {
            if (_activitySettingsSpatialViewPrefab == null)
            {
                Debug.LogError("[MenuManager] _activitySettingsSpatialViewPrefab is not assigned.");
                return;
            }

            PopupsViewer.Instance.Show(
                _activitySettingsSpatialViewPrefab,
                activity,
                isEditor,
                canUpdate,
                canShare,
                canDuplicate,
                canDelete,
                onDuplicate,
                onDelete,
                onMetadataChanged);
        }

        public void ShowGrantAccessView(Action<LearningExperienceEngine.DataModel.Grant> onGrantSubmitted)
        {
            if (_grantAccessSpatialViewPrefab == null)
            {
                Debug.LogError("[MenuManager] _grantAccessSpatialViewPrefab is not assigned.");
                return;
            }

            PopupsViewer.Instance.Show(_grantAccessSpatialViewPrefab, onGrantSubmitted);
        }

        public void ShowInteractionSettingsView(Content content, LearningExperienceEngine.NewDataModel.InteractionCapabilities capabilities = null, Action onSaved = null)
        {
            if (_interactionSettingsSpatialPrefab == null)
            {
                Debug.LogError("[MenuManager] _interactionSettingsSpatialPrefab is not assigned.");
                return;
            }

            if (content == null)
            {
                return;
            }

            PopupsViewer.Instance.Show(_interactionSettingsSpatialPrefab, content, capabilities, onSaved);
        }

        public void ShowStepCompletionRuleView(ActivityStep step, Action onSaved = null)
        {
            if (_stepCompletionRuleSpatialPrefab == null)
            {
                Debug.LogError("[MenuManager] _stepCompletionRuleSpatialPrefab is not assigned.");
                return;
            }

            if (step == null)
            {
                return;
            }

            PopupsViewer.Instance.Show(_stepCompletionRuleSpatialPrefab, step, onSaved);
        }

        private QRCodeScannerSpatialView _activeQRCodeScannerView;

        public bool IsQRCodeScannerActive => _activeQRCodeScannerView != null &&
                                              !_activeQRCodeScannerView.isMarkedToDelete &&
                                              _activeQRCodeScannerView.gameObject != null &&
                                              _activeQRCodeScannerView.gameObject.activeInHierarchy;

        public void ToggleQRCodeScannerView(Action<QRCodeScanResult> callback = null)
        {
            if (IsQRCodeScannerActive)
            {
                HideQRCodeScannerView();
            }
            else
            {
                ShowQRCodeScannerView(callback);
            }
        }

        public void HideQRCodeScannerView()
        {
            if (_activeQRCodeScannerView != null)
            {
                var view = _activeQRCodeScannerView;
                _activeQRCodeScannerView = null;
                view.Close();
            }
        }

        public void ShowQRCodeScannerView(Action<QRCodeScanResult> callback = null)
        {
            if (IsQRCodeScannerActive)
            {
                return;
            }

            var prefab = _qrCodeScannerSpatialViewPrefab;
            if (prefab == null)
            {
                prefab = Resources.Load<QRCodeScannerSpatialView>("QRCodeScannerSpatialView");
            }

            if (prefab != null)
            {
                var camera = RootObject.Instance?.BaseCamera ?? Camera.main;
                var parent = camera != null ? camera.transform : transform;
                var view = Instantiate(prefab, parent);
                view.Initialization(onClose => HideQRCodeScannerView(), callback);
                _activeQRCodeScannerView = view;
            }
            else
            {
                Debug.LogWarning("[MenuManager] QRCodeScannerSpatialView prefab is not assigned.");
            }
        }
        public void ShowScreen(ScreenName screenName, string args = "")
        {
            ScreenChanged.Invoke(screenName, args);
            CurrentScreenName = screenName;
        }

        public void ShowRoomScanSettingsPanelView()
        {
            if (PopupsViewer.Instance == null || _roomScanSettingsSpatialViewPrefab == null) return;
            var existing = PopupsViewer.Instance.GetComponentInChildren<RoomScanSettingsSpatialView>(true);
            if (existing != null)
            {
                existing.gameObject.SetActive(true);
                existing.transform.SetAsLastSibling();
                return;
            }
            CloseDigitalTwinPopups();
            PopupsViewer.Instance.Show(_roomScanSettingsSpatialViewPrefab);
        }

        private static RoomScanRepositionSpatialView _generatedRepositionPrefab;

        public void ShowRoomScanRepositionPanelView()
        {
            if (_roomScanRepositionSpatialViewPrefab != null)
            {
                PopupsViewer.Instance.Show(_roomScanRepositionSpatialViewPrefab);
                return;
            }

            var resPrefab = Resources.Load<RoomScanRepositionSpatialView>("Screens/RoomScanReposition_Spatial");
            if (resPrefab != null)
            {
                PopupsViewer.Instance.Show(resPrefab);
                return;
            }

            if (_roomScanSettingsSpatialViewPrefab != null)
            {
                if (_generatedRepositionPrefab == null)
                {
                    var clone = Instantiate(_roomScanSettingsSpatialViewPrefab.gameObject);
                    clone.name = "RoomScanReposition_Spatial";
                    DontDestroyOnLoad(clone);
                    clone.SetActive(false);

                    var oldSettings = clone.GetComponent<RoomScanSettingsSpatialView>();
                    var closeBtn = oldSettings != null ? oldSettings.CloseButton : clone.GetComponentInChildren<Button>(true);
                    if (oldSettings != null)
                    {
                        DestroyImmediate(oldSettings);
                    }

                    var repoView = clone.AddComponent<RoomScanRepositionSpatialView>();
                    repoView.SetupCloseButton(closeBtn);
                    _generatedRepositionPrefab = repoView;
                }

                PopupsViewer.Instance.Show(_generatedRepositionPrefab);
            }
        }

        public void ShowRoomScanGalleryView()
        {
            PopupsViewer.Instance.Show(_roomScanGallerySpatialViewPrefab);
        }

        public void CloseDigitalTwinPopups()
        {
            if (PopupsViewer.Instance == null) return;
            var popups = PopupsViewer.Instance.GetComponentsInChildren<PopupBase>(true);
            foreach (var popup in popups)
            {
                if (popup is RoomScanSettingsSpatialView ||
                    popup is RoomScanRepositionSpatialView ||
                    popup is RoomScanGallerySpatialView)
                {
                    popup.Close();
                }
            }
        }

        public void ShowSelectAugmentationScreenSpatialView()
        {
            var types = editorPrefabs.Select(t => t.ContentType).ToList();
            PopupsViewer.Instance.Show(_selectAugmentationScreenSpatialView, types);
        }

        /*public void ShowPopup(PopupName popupName, string args = "")
        {
            PopupChanged.Invoke(popupName, args);
        }*/

        public EditorSpatialView GetEditorPrefab(ContentType contentType)
        {
            foreach (var editorListItem in editorPrefabs)
            {
                if (editorListItem.ContentType == contentType)
                {
                    return editorListItem.EditorView;
                }
            }

            return null;
        }

        public void ShowInGameConsole()
        {
            if (_inGameConsole == null)
            {
                CreateInGameConsole();
            }

            SetCreateInGameConsoleEnable(true);
        }

        public void HideInGameConsole()
        {
            SetCreateInGameConsoleEnable(false);
        }

        public EditorListItem[] GetEditorPrefabs()
        {
            return editorPrefabs;
        }

        public ImageSelectPopupView GetImageSelectPopupViewPrefab()
        {
            return imageSelectPopupViewPrefab;
        }

        private void CreateInGameConsole()
        {
            _inGameConsole = Instantiate(inGameConsolePrefab);
            SetCreateInGameConsoleEnable(false);
        }

        private void SetCreateInGameConsoleEnable(bool value)
        {
            if (_inGameConsole == null)
            {
                return;
            }

            _inGameConsole.GetComponent<Canvas>().enabled = value;
            foreach (Transform obj in _inGameConsole.transform)
            {
                obj.gameObject.SetActive(value);
            }
        }
    }
}
