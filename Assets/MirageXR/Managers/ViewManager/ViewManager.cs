using System.Linq;
using Cysharp.Threading.Tasks;
using Fusion;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using MirageXR.View;
using UnityEngine;
using UnityEngine.Rendering.Universal;
#if UNITY_VISIONOS
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using UnityEngine.InputSystem;
#endif
#endif

namespace MirageXR
{
    public class ViewManager : IViewManager
    {
        public ActivityView ActivityView
        {
            get
            {
                if (_activityView == null)
                {
                    if (_collaborationManager.IsConnectedToServer)
                    {
                        var list = _collaborationManager.NetworkRunner.GetAllBehaviours<NetworkActivitySynchronizer>();
                        var netSync = list.FirstOrDefault();
                        if (netSync is not null)
                        {
                            _activityView = netSync.ActivityView;
                        }
                    }
                    else
                    {
                        _activityView = Object.FindFirstObjectByType<NetworkActivityView>();
                    }
                }
                return _activityView;
            }  
        }

        public GameObject UiView => _uiView;
        public Camera Camera => _camera;
        public BaseCamera BaseCamera => _baseCamera;
        public bool IsInitialized => _isInitialized;

        private ActivityView _activityView;
        private GameObject _uiView;
        private Camera _camera;
        private BaseCamera _baseCamera;
        private IActivityManager _activityManager;
        private IAssetBundleManager _assetBundleManager;
        private PlatformManager _platformManager;
        private CollaborationManager _collaborationManager;
        private IXRManager _xrManager;
        private bool _isInitialized;

        public UniTask WaitForInitialization()
        {
            return UniTask.WaitUntil(() => _isInitialized);
        }

        public void Initialize(IActivityManager activityManager, IAssetBundleManager assetBundleManager, PlatformManager platformManager, CollaborationManager collaborationManager, IXRManager xrManager)
        {
            UnityEngine.Debug.Log("Initializing [ViewManager] <--");
            _activityManager = activityManager;
            _assetBundleManager = assetBundleManager;
            _platformManager = platformManager;
            _collaborationManager = collaborationManager;
            _xrManager = xrManager;

            _activityManager.OnActivityLoaded += OnActivityLoaded;
            _activityManager.OnActivityClosed += OnActivityClosed;
            collaborationManager.OnPlayerJoinEvent.AddListener(OnPlayerJoinEvent);
            xrManager.OnXRActivated += OnXRActivated;

            CreateCamera();
#if UNITY_VISIONOS
            ConfigureVisionOSInputModule();
#endif
            CreateUiView();
            UnityEngine.Debug.Log("Initializing [ViewManager] -->");
        }

        private void OnXRActivated(bool value)
        {
            if (value && _baseCamera)
            {
                _baseCamera.SetActiveXRObjects(true);
            }
        }

        private void OnPlayerJoinEvent(NetworkRunner runner, PlayerRef player)
        {
            CreateNetworkActivityView();
        }

        private void OnActivityLoaded(Activity activity)
        {
            if (_collaborationManager.IsConnectedToServer)
            {
                CreateNetworkActivityView();
            }
            else
            {
                CreateActivityView();
            }
        }

        private void OnActivityClosed()
        {
            if (_activityView)
            {
                if (_activityView is NetworkActivityView netActivityView)
                {
                    netActivityView.ClearActivity();
                    var netObj = netActivityView.GetComponent<NetworkObject>();
                    if (netObj != null && _collaborationManager?.NetworkRunner != null && netObj.Runner == _collaborationManager.NetworkRunner)
                    {
                        if (netObj.HasStateAuthority)
                        {
                            _collaborationManager.NetworkRunner.Despawn(netObj);
                        }
                        _activityView = null;
                        return;
                    }
                }

                Object.Destroy(_activityView.gameObject);
                _activityView = null;
            }
        }

        private void CreateCamera()
        {
            var type = _platformManager.GetCameraType();
            var prefab = _assetBundleManager.GetCamera(type);
            prefab.SetActiveXRObjects(false);
            _baseCamera = Object.Instantiate(prefab);
            _camera = _baseCamera.Camera;
            var cameraData = _camera.GetUniversalAdditionalCameraData();
            cameraData.antialiasing = AntialiasingMode.None;
        }

        private void CreateUiView()
        {
            var type = _platformManager.GetUiType();
            var prefab = _assetBundleManager.GetUiView(type);
            _uiView = Object.Instantiate(prefab);
        }

#if UNITY_VISIONOS
        private static void ConfigureVisionOSInputModule()
        {
            var eventSystem = EventSystem.current ?? Object.FindFirstObjectByType<EventSystem>();
            if (eventSystem == null)
            {
                UnityEngine.Debug.LogWarning("[ViewManager] No EventSystem found; skipping visionOS InputSystemUIInputModule setup.");
                return;
            }

            if (eventSystem.TryGetComponent<XRUIInputModule>(out var xrInputModule))
            {
                xrInputModule.enabled = false;
            }

            if (!eventSystem.TryGetComponent<InputSystemUIInputModule>(out var uiInputModule))
            {
                uiInputModule = eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
            }

            if (uiInputModule.actionsAsset == null)
            {
                uiInputModule.AssignDefaultActions();
            }

            uiInputModule.pointerBehavior = UIPointerBehavior.AllPointersAsIs;
            uiInputModule.enabled = true;
#if UNITY_EDITOR
            if (!eventSystem.TryGetComponent<VisionOSEditorInputDeduplicator>(out _))
            {
                eventSystem.gameObject.AddComponent<VisionOSEditorInputDeduplicator>();
            }
#endif
            eventSystem.UpdateModules();
            UnityEngine.Debug.Log("[ViewManager] Configured InputSystemUIInputModule (AllPointersAsIs) for PolySpatial on visionOS.");
        }

#if UNITY_EDITOR
        /// <summary>
        /// In Unity Editor local Game View simulation (!m_IsMetalMode), PolySpatial's UnityPlayModeInput
        /// synthesizes TouchscreenPolySpatial events from Mouse.current.leftButton while InputSystemUIInputModule
        /// also binds Mouse/leftButton directly, causing every click to fire twice and immediately flip toggles back.
        /// Suppresses Touchscreen bindings on UI/Click and UI/Point only while local simulation is active.
        /// </summary>
        private sealed class VisionOSEditorInputDeduplicator : MonoBehaviour
        {
            private static readonly string[] TargetActions = { "UI/Click", "UI/Point" };

            private InputSystemUIInputModule _uiInputModule;
            private Component _unityPlayModeInput;
            private FieldInfo _isMetalModeField;
            private InputActionAsset _overriddenAsset;
            private readonly List<(string actionName, int bindingIndex)> _overriddenBindings = new();

            private void OnEnable()
            {
                _uiInputModule = GetComponent<InputSystemUIInputModule>();
                SyncOverrides();
            }

            private void LateUpdate()
            {
                SyncOverrides();
            }

            private void OnDisable()
            {
                ClearOverrides();
            }

            private void OnDestroy()
            {
                ClearOverrides();
            }

            private bool IsLocalSimulationActive()
            {
                if (_unityPlayModeInput == null)
                {
                    var playModeInputObj = GameObject.Find("PolySpatialUnityPlayModeInput");
                    if (playModeInputObj != null)
                    {
                        foreach (var component in playModeInputObj.GetComponents<Component>())
                        {
                            if (component != null && component.GetType().FullName == "Unity.PolySpatial.InputDevices.UnityPlayModeInput")
                            {
                                _unityPlayModeInput = component;
                                _isMetalModeField = component.GetType().GetField("m_IsMetalMode", BindingFlags.Instance | BindingFlags.NonPublic);
                                break;
                            }
                        }
                    }
                }

                if (_unityPlayModeInput is UnityEngine.Behaviour behaviour && behaviour.enabled && _isMetalModeField != null)
                {
                    return !(bool)_isMetalModeField.GetValue(_unityPlayModeInput);
                }

                return false;
            }

            private void SyncOverrides()
            {
                if (_uiInputModule == null)
                {
                    _uiInputModule = GetComponent<InputSystemUIInputModule>();
                    if (_uiInputModule == null)
                    {
                        return;
                    }
                }

                var shouldSuppressTouch = IsLocalSimulationActive();
                var currentAsset = _uiInputModule.actionsAsset;

                if (!shouldSuppressTouch || currentAsset == null)
                {
                    ClearOverrides();
                    return;
                }

                if (_overriddenAsset == currentAsset && _overriddenBindings.Count > 0)
                {
                    return;
                }

                ClearOverrides();
                ApplyOverrides(currentAsset);
            }

            private void ApplyOverrides(InputActionAsset asset)
            {
                _overriddenAsset = asset;
                foreach (var actionName in TargetActions)
                {
                    var action = asset.FindAction(actionName, throwIfNotFound: false);
                    if (action == null)
                    {
                        continue;
                    }

                    var bindings = action.bindings;
                    for (var i = 0; i < bindings.Count; i++)
                    {
                        var path = bindings[i].path;
                        if (!string.IsNullOrEmpty(path) && path.IndexOf("<Touchscreen>", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            action.ApplyBindingOverride(i, string.Empty);
                            _overriddenBindings.Add((actionName, i));
                        }
                    }
                }
            }

            private void ClearOverrides()
            {
                if (_overriddenAsset != null)
                {
                    foreach (var (actionName, bindingIndex) in _overriddenBindings)
                    {
                        var action = _overriddenAsset.FindAction(actionName, throwIfNotFound: false);
                        if (action != null && bindingIndex >= 0 && bindingIndex < action.bindings.Count)
                        {
                            action.RemoveBindingOverride(bindingIndex);
                        }
                    }
                }

                _overriddenBindings.Clear();
                _overriddenAsset = null;
            }
        }
#endif
#endif

        private void CreateNetworkActivityView()
        {
            if (_activityView is not NetworkActivityView _)
            {
                if (_activityView)
                {
                    Object.Destroy(_activityView.gameObject);
                }

                var networkRunner = _collaborationManager.NetworkRunner;
                if (networkRunner && networkRunner.IsSharedModeMasterClient)
                {
                    var prefab = _assetBundleManager.GetActivityViewPrefab(true);
                    var networkObjectPrefab = prefab.GetComponent<NetworkObject>();
                    var networkObj = networkRunner.Spawn(networkObjectPrefab);
                    _activityView = networkObj.GetComponent<NetworkActivityView>();
                }
            }
        }

        private void CreateActivityView()
        {
            if (!_activityView || _activityView is NetworkActivityView _)
            {
                if (_activityView)
                {
                    Object.Destroy(_activityView.gameObject);
                }

                var prefab = _assetBundleManager.GetActivityViewPrefab();
                _activityView = Object.Instantiate(prefab);
            }
        }
    }
}