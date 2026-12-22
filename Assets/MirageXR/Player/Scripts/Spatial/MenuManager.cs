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

        private static DateTimePickerSpatialView _generatedDateTimePickerPrefab;
        private static ActivitySharePopupSpatialView _generatedActivitySharePrefab;

        public void ShowDateTimePickerView(Action<DateTime?> onSelected, DateTime? initialUtc, Guid excludeActivityId)
        {
            if (_dateTimePickerSpatialViewPrefab != null)
            {
                PopupsViewer.Instance.Show(_dateTimePickerSpatialViewPrefab, onSelected, initialUtc, excludeActivityId);
                return;
            }

            if (_generatedDateTimePickerPrefab == null)
            {
                var go = new GameObject("DateTimePicker_Spatial", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(DateTimePickerSpatialView));
                DontDestroyOnLoad(go);
                go.SetActive(false);
                _generatedDateTimePickerPrefab = go.GetComponent<DateTimePickerSpatialView>();
            }

            PopupsViewer.Instance.Show(_generatedDateTimePickerPrefab, onSelected, initialUtc, excludeActivityId);
        }

        public void ShowActivitySharePopupView(Guid activityId, string title, string description, string inviteCode, DateTime? trainingDate)
        {
            if (_activitySharePopupSpatialViewPrefab != null)
            {
                PopupsViewer.Instance.Show(_activitySharePopupSpatialViewPrefab, activityId, title, description, inviteCode, trainingDate);
                return;
            }

            if (_generatedActivitySharePrefab == null)
            {
                var go = new GameObject("ActivitySharePopup_Spatial", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ActivitySharePopupSpatialView));
                DontDestroyOnLoad(go);
                go.SetActive(false);
                _generatedActivitySharePrefab = go.GetComponent<ActivitySharePopupSpatialView>();
            }

            PopupsViewer.Instance.Show(_generatedActivitySharePrefab, activityId, title, description, inviteCode, trainingDate);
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
