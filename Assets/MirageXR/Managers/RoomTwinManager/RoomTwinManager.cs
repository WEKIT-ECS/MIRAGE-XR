using Cysharp.Threading.Tasks;
using GLTFast;
using GLTFast.Loading;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using LearningExperienceEngine.NewDataModel;
using MirageXR.FileCache;
using MirageXR.MemoryGuard;

namespace MirageXR
{
    /// <summary>
    /// The different styles the room twin can be set to:
    /// WireframeVignette: display the wireframe in a round vignette,
    /// TwinVignette: display see-thru VR vignette
    /// FullTwin: Full VR mode
    /// </summary>
    public enum RoomTwinStyle : ushort
    {
        TwinVignette = 1,
        FullTwin = 2,
        Occlusion = 3
    }

    /// <summary>
    /// RoomTwinManager is responsible for loading, calibrating, and configuring
    /// the 3D model of a remote room (the 'room twin'). This uses the RoomShader
    /// to unveil the model.
    /// </summary>
    public class RoomTwinManager : MonoBehaviour, IThumbnailProvider    //TODO: correct fields name
    {
        private string RoomScanBaseEndpoint
        {
            get
            {
                var config = RootObject.Instance?.LEE?.ConfigManager;
                var address = config?.GetNetworkServerAddress();
                if (string.IsNullOrEmpty(address))
                {
                    address = "https://repository.wekit-ecs.com";
                }
                if (address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && address.Contains("repository.wekit-ecs.com"))
                {
                    address = "https://" + address.Substring("http://".Length);
                }
                var port = config?.GetNetworkServerPort();
                var baseUri = string.IsNullOrEmpty(port) ? address.TrimEnd('/') : $"{address.TrimEnd('/')}:{port}";
                return $"{baseUri}/digitaltwin/";
            }
        }

        private string ListEndpoint => RoomScanBaseEndpoint + "list";

        private string ThumbnailEndpoint => RoomScanBaseEndpoint + "thumbnail/get";

        private string ModelEndpoint => RoomScanBaseEndpoint + "get";

        public bool _FullTwinBlendInCompleted = false;
        public bool _WireframeBlendInCompleted = false;

        [SerializeField] private bool ForceRoomTwinDisplay;
        [SerializeField] public string defaultScanName = "esa_iss_columbus_module_1m.glb";
        [SerializeField] private Material RoomTwinShader;
        [SerializeField] public RoomTwinStyle _roomTwinStyle = RoomTwinStyle.FullTwin;

        public event Action OnRoomTwinStateChanged;
        private string _currentDigitalTwinId;
        private LearningExperienceEngine.DataModel.Location _digitalTwinLocation = LearningExperienceEngine.DataModel.Location.GetIdentityLocation();

        public string CurrentDigitalTwinId => _currentDigitalTwinId;
        public DigitalTwinFormat CurrentDigitalTwinFormat => _currentFormat;

        private const string ModelFileExtension = ".dt";
        private const string ThumbnailFileExtension = ".img";

        private LearningExperienceEngine.IAuthorizationManager _authorizationManager;
        private IFileCacheService _fileCacheService;
        private AssetMemoryGuard _memoryGuard = AssetMemoryGuard.Default;

        private GltfImport _gltf;
        private GameObject _roomModel;
        private Animation _legacyAnimation;
        private DigitalTwinFormat _currentFormat = DigitalTwinFormat.Unknown;
        private IDigitalTwinSplatRenderer _splatRenderer;
        private readonly Dictionary<Renderer, Material[]> _originalMaterials = new Dictionary<Renderer, Material[]>();

        private bool _showRoom = false;
        private int _loadGeneration;
        private CancellationTokenSource _activeLoadCts;

        private (int generation, CancellationToken token) BeginLoadOperation()
        {
            CancelActiveLoad();
            _activeLoadCts = new CancellationTokenSource();
            return (_loadGeneration, _activeLoadCts.Token);
        }

        private void CancelActiveLoad()
        {
            _loadGeneration++;
            if (_activeLoadCts != null)
            {
                try
                {
                    _activeLoadCts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // Already disposed.
                }
                _activeLoadCts.Dispose();
                _activeLoadCts = null;
            }
        }

        private bool IsLoadStale(int generation, CancellationToken ct)
        {
            return ct.IsCancellationRequested || generation != _loadGeneration || this == null;
        }

        #region lerp
        private Color _startColor;
        private Color _endColor;
        private Color _lerpColor;

        private bool _loadingCompleted = false;

        private static float _t = 0.0f;
        // increase of value per frame interval
        private const float DeltaA = 1.0f;
        private const float DeltaWF = 0.5f;

        #endregion

        // Start is called before the first frame update
        public async UniTask InitializationAsync(LearningExperienceEngine.IAuthorizationManager authorizationManager, IFileCacheService fileCacheService)
        {
            UnityEngine.Debug.Log("Initializing [RoomTwinManager] <--");

            _authorizationManager = authorizationManager;
            _fileCacheService = fileCacheService;

            if (RootObject.Instance?.LEE?.ActivityManager != null)
            {
                RootObject.Instance.LEE.ActivityManager.OnActivityLoaded += OnActivityLoaded;
                RootObject.Instance.LEE.ActivityManager.OnActivityClosed += OnActivityClosed;
            }
            if (RootObject.Instance?.CalibrationManager != null)
            {
                RootObject.Instance.CalibrationManager.OnCalibrated += OnCalibrated;
            }

            var activeActivity = RootObject.Instance?.LEE?.ActivityManager?.Activity;
            if (activeActivity != null && !string.IsNullOrEmpty(activeActivity.DigitalTwin))
            {
                await ApplyActivityDigitalTwinAsync(activeActivity);
            }

            UnityEngine.Debug.Log("[RoomTwinManager] registering ImmersionChanged event");
#if UNITY_VISIONOS
            Unity.PolySpatial.VolumeCamera.ImmersionChanged += OnImmersionChanged;
#endif
            UnityEngine.Debug.Log("Initializing [RoomTwinManager] -->");
        }

        private void OnDestroy()
        {
            CancelActiveLoad();
            if (RootObject.Instance?.LEE?.ActivityManager != null)
            {
                RootObject.Instance.LEE.ActivityManager.OnActivityLoaded -= OnActivityLoaded;
                RootObject.Instance.LEE.ActivityManager.OnActivityClosed -= OnActivityClosed;
            }
            if (RootObject.Instance?.CalibrationManager != null)
            {
                RootObject.Instance.CalibrationManager.OnCalibrated -= OnCalibrated;
            }
#if UNITY_VISIONOS
            Unity.PolySpatial.VolumeCamera.ImmersionChanged -= OnImmersionChanged;
#endif
            _splatRenderer?.Unload();
            if (_gltf is IDisposable disposableGltf)
            {
                disposableGltf.Dispose();
                _gltf = null;
            }
        }

        private void OnCalibrated(bool isCalibrated)
        {
            ApplyLocationTransform();
        }

        private void OnActivityLoaded(LearningExperienceEngine.DataModel.Activity activity)
        {
            ApplyActivityDigitalTwinAsync(activity).Forget();
        }

        private void OnActivityClosed()
        {
            UnloadDigitalTwin();
        }

        public void UnloadDigitalTwin()
        {
            CancelActiveLoad();
            SetRoomTwinVisibility(false);
            _splatRenderer?.Unload();
            if (_roomModel != null)
            {
                Destroy(_roomModel);
                _roomModel = null;
            }
            _originalMaterials.Clear();
            _loadingCompleted = false;
            _legacyAnimation = null;
            if (_gltf is IDisposable disposableGltf)
            {
                disposableGltf.Dispose();
            }
            _gltf = null;
            _currentFormat = DigitalTwinFormat.Unknown;
            _currentDigitalTwinId = null;
            _digitalTwinLocation = LearningExperienceEngine.DataModel.Location.GetIdentityLocation();
            _roomTwinStyle = RoomTwinStyle.FullTwin;
            OnRoomTwinStateChanged?.Invoke();
        }

        public void ClearDigitalTwin()
        {
            UnloadDigitalTwin();
            if (RootObject.Instance?.LEE?.ActivityManager?.Activity != null)
            {
                RootObject.Instance.LEE.ActivityManager.SetDigitalTwin(null, null, null);
            }
            MenuManager.Instance?.CloseDigitalTwinPopups();
            OnRoomTwinStateChanged?.Invoke();
        }

        public LearningExperienceEngine.DataModel.Location GetRoomTwinLocation()
        {
            return _digitalTwinLocation ?? LearningExperienceEngine.DataModel.Location.GetIdentityLocation();
        }

        public void SetRoomTwinLocation(LearningExperienceEngine.DataModel.Location location)
        {
            _digitalTwinLocation = location ?? LearningExperienceEngine.DataModel.Location.GetIdentityLocation();
            ApplyLocationTransform();
            OnRoomTwinStateChanged?.Invoke();
        }

        public void ApplyLocationTransform()
        {
            if (_roomModel == null) return;

            var anchor = RootObject.Instance?.CalibrationManager?.Anchor;
            if (anchor != null && _roomModel.transform.parent != anchor)
            {
                _roomModel.transform.SetParent(anchor, false);
            }

            var loc = GetRoomTwinLocation();
            _roomModel.transform.localPosition = loc.Position;
            _roomModel.transform.localEulerAngles = loc.Rotation;
            _roomModel.transform.localScale = (loc.Scale == Vector3.zero) ? Vector3.one : loc.Scale;
        }

        public async UniTask<bool> AssignDigitalTwinAsync(string scanId, bool isDefaultUrl = false)
        {
            if (string.IsNullOrWhiteSpace(scanId))
            {
                Debug.LogWarning("[RoomTwinManager] Ignoring request to assign a digital twin without an id.", this);
                return false;
            }

            var (generation, ct) = BeginLoadOperation();
            var targetActivityId = RootObject.Instance?.LEE?.ActivityManager?.Activity?.Id ?? Guid.Empty;

            _currentDigitalTwinId = scanId;
            _digitalTwinLocation = LearningExperienceEngine.DataModel.Location.GetIdentityLocation();
            _roomTwinStyle = RoomTwinStyle.FullTwin;

            bool success;
            if (isDefaultUrl || (scanId != null && DigitalTwinFormatDetector.IsSupportedLocalFilePath(scanId) && File.Exists(scanId)))
            {
                success = await LoadRoomTwinModelFromURLInternalAsync(scanId, generation, ct);
            }
            else
            {
                RootObject.Instance?.RoomTwinLibraryManager?.Add(scanId);
                success = await LoadRoomTwinModelFromIdInternalAsync(scanId, generation, ct);
            }

            if (IsLoadStale(generation, ct))
            {
                return false;
            }

            if (success)
            {
                var currentActivity = RootObject.Instance?.LEE?.ActivityManager?.Activity;
                if (targetActivityId != Guid.Empty && (currentActivity == null || currentActivity.Id != targetActivityId))
                {
                    UnloadDigitalTwin();
                    return false;
                }

                ApplyLocationTransform();
                SetRoomTwinStyle(_roomTwinStyle);
                SetRoomTwinVisibility(true);

                if (currentActivity != null)
                {
                    RootObject.Instance.LEE.ActivityManager.SetDigitalTwin(scanId, _digitalTwinLocation, _roomTwinStyle.ToString());
                }
            }

            OnRoomTwinStateChanged?.Invoke();
            return success;
        }

        public void UpdateAndPersistStyle(RoomTwinStyle style)
        {
            SetRoomTwinStyle(style);
            if (RootObject.Instance?.LEE?.ActivityManager?.Activity != null)
            {
                RootObject.Instance.LEE.ActivityManager.SetDigitalTwinStyle(style.ToString());
            }
            OnRoomTwinStateChanged?.Invoke();
        }

        public void UpdateAndPersistLocation(LearningExperienceEngine.DataModel.Location location)
        {
            SetRoomTwinLocation(location);
            if (RootObject.Instance?.LEE?.ActivityManager?.Activity != null)
            {
                RootObject.Instance.LEE.ActivityManager.SetDigitalTwinLocation(location);
            }
            OnRoomTwinStateChanged?.Invoke();
        }

        public async UniTask ApplyActivityDigitalTwinAsync(LearningExperienceEngine.DataModel.Activity activity)
        {
            if (activity == null || string.IsNullOrEmpty(activity.DigitalTwin))
            {
                UnloadDigitalTwin();
                return;
            }

            var (generation, ct) = BeginLoadOperation();
            var targetActivityId = activity.Id;

            if (Enum.TryParse<RoomTwinStyle>(activity.DigitalTwinStyle, true, out var parsedStyle))
            {
                _roomTwinStyle = parsedStyle;
            }
            else
            {
                _roomTwinStyle = RoomTwinStyle.FullTwin;
            }

            _digitalTwinLocation = activity.DigitalTwinLocation ?? LearningExperienceEngine.DataModel.Location.GetIdentityLocation();
            if (_digitalTwinLocation.Scale == Vector3.zero)
            {
                _digitalTwinLocation.Scale = Vector3.one;
            }

            _currentDigitalTwinId = activity.DigitalTwin;
            RootObject.Instance?.RoomTwinLibraryManager?.Add(_currentDigitalTwinId);

            bool loaded;
            if (_currentDigitalTwinId == defaultScanName)
            {
                loaded = await LoadRoomTwinModelFromURLInternalAsync(Path.Combine(Application.streamingAssetsPath, defaultScanName), generation, ct);
            }
            else
            {
                loaded = await LoadRoomTwinModelFromIdInternalAsync(_currentDigitalTwinId, generation, ct);
            }

            if (IsLoadStale(generation, ct))
            {
                return;
            }

            var currentActivity = RootObject.Instance?.LEE?.ActivityManager?.Activity;
            if (currentActivity == null || currentActivity.Id != targetActivityId)
            {
                UnloadDigitalTwin();
                return;
            }

            if (loaded)
            {
                ApplyLocationTransform();
                SetRoomTwinStyle(_roomTwinStyle);
                SetRoomTwinVisibility(true);
            }
            OnRoomTwinStateChanged?.Invoke();
        }

        // Update is called once per frame
        private void Update()
        {
            if (!_loadingCompleted || _roomModel == null || _currentFormat == DigitalTwinFormat.Spz)
            {
                return;
            }

            switch (_roomTwinStyle)
            {
                case RoomTwinStyle.FullTwin:
                    // FullTwin displays the full model with original materials without modifying anything
                    break;

                case RoomTwinStyle.TwinVignette when !_WireframeBlendInCompleted:
                case RoomTwinStyle.Occlusion when !_WireframeBlendInCompleted:
                    {
                        var angle = Mathf.Lerp(5f, 60f, _t);
                        GrowVignettesInChildRenderers(_roomModel, angle);

                        _t += DeltaWF * Time.deltaTime;

                        if (_t > 1.0f)
                        {
                            _WireframeBlendInCompleted = true;
                            _t = 0.0f;
                            GrowVignettesInChildRenderers(_roomModel, 60f);
                        }

                        break;
                    }
            }
        }

        public async Task<string[]> GetListOfRoomScansAsync()
        {
            using (UnityWebRequest webRequest = UnityWebRequest.Get(ListEndpoint))
            {
                webRequest.certificateHandler = new BypassCertificateHandler();
                AuthorizationHeaders.Apply(webRequest, _authorizationManager);
                await webRequest.SendWebRequest();
                if (webRequest.result == UnityWebRequest.Result.Success)
                {
                    AvatarListReponse avatars = JsonConvert.DeserializeObject<AvatarListReponse>(webRequest.downloadHandler.text);
                    avatars.Data.RemoveAll(string.IsNullOrWhiteSpace);
                    avatars.Data.Sort();
                    return avatars.Data.ToArray();
                }
                else
                {
                    Debug.LogError("Error fetching room scan list: " + webRequest.error);
                    return new string[0];
                }
            }
        }

        /// <summary>
        /// Public method for loading a Digital Twin from a local file path or web URL.
        /// Automatically detects whether the payload is a .spz Gaussian Splat or a .glb/.gltf mesh,
        /// and guards platform memory headroom before downloading and before unpacking.
        /// </summary>
        /// <param name="url">file path or web url of the model</param>
        public UniTask<bool> LoadRoomTwinModelFromURLAsync(string url)
        {
            var (generation, ct) = BeginLoadOperation();
            return LoadRoomTwinModelFromURLInternalAsync(url, generation, ct);
        }

        private async UniTask<bool> LoadRoomTwinModelFromURLInternalAsync(string url, int generation, CancellationToken ct)
        {
            if (IsLoadStale(generation, ct))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                Debug.LogWarning("[RoomTwinManager] Ignoring request to load a room model without a URL.", this);
                return false;
            }

            string label = Path.GetFileName(url);
            if (string.IsNullOrWhiteSpace(label))
            {
                label = url;
            }

            // Local file on disk: sniff magic bytes directly (works regardless of extension).
            if (File.Exists(url))
            {
                var localFormat = DigitalTwinFormatDetector.DetectFromFile(url);
                var localKind = ToMemoryKind(localFormat);
                if (!await EnsureFileFitsInMemoryAsync(url, localKind, label) || IsLoadStale(generation, ct))
                {
                    return false;
                }

                await UnloadPreviousRoomTwinBeforeLoadAsync();
                if (IsLoadStale(generation, ct))
                {
                    return false;
                }

                if (localFormat == DigitalTwinFormat.Spz)
                {
                    return await InstantiateSpzRoomTwinFromFileAsync(url, Path.GetFileNameWithoutExtension(url), generation, ct);
                }

                return await LoadGltfRoomTwinAsync(url, generation, ct);
            }

            var authHeaders = AuthorizationHeaders.Create(_authorizationManager);
            var pathFormat = DigitalTwinFormatDetector.DetectFromPathOrUrl(url);
            if (pathFormat == DigitalTwinFormat.Glb)
            {
                if (!await EnsureRemoteFitsInMemoryAsync(url, authHeaders, AssetMemoryKind.GlbMesh, label) || IsLoadStale(generation, ct))
                {
                    return false;
                }

                await UnloadPreviousRoomTwinBeforeLoadAsync();
                if (IsLoadStale(generation, ct))
                {
                    return false;
                }

                return await LoadGltfRoomTwinAsync(url, generation, ct);
            }

            var remoteKind = pathFormat == DigitalTwinFormat.Spz ? AssetMemoryKind.SpzSplat : AssetMemoryKind.GlbMesh;
            if (!await EnsureRemoteFitsInMemoryAsync(url, authHeaders, remoteKind, label) || IsLoadStale(generation, ct))
            {
                return false;
            }

            long maxDownloadBytes = _memoryGuard.GetMaxSafeDownloadBytes(remoteKind);

            // Remote .spz URL, Android StreamingAssets URI, or extensionless URL: download and inspect magic bytes.
            byte[] downloadedBytes = await DownloadBytesAsync(url, maxDownloadBytes, label, remoteKind, ct);
            if (IsLoadStale(generation, ct))
            {
                return false;
            }

            if (downloadedBytes == null || downloadedBytes.Length == 0)
            {
                Debug.LogError($"[RoomTwinManager] Failed to download digital twin from '{url}'.", this);
                return false;
            }

            var detectedFormat = DigitalTwinFormatDetector.DetectFromBytes(downloadedBytes);
            bool isSpz = detectedFormat == DigitalTwinFormat.Spz ||
                         (detectedFormat == DigitalTwinFormat.Unknown && pathFormat == DigitalTwinFormat.Spz);
            var unpackKind = isSpz ? AssetMemoryKind.SpzSplat : AssetMemoryKind.GlbMesh;

            if (!await EnsureBytesFitInMemoryAsync(downloadedBytes, unpackKind, label) || IsLoadStale(generation, ct))
            {
                return false;
            }

            await UnloadPreviousRoomTwinBeforeLoadAsync();
            if (IsLoadStale(generation, ct))
            {
                return false;
            }

            if (isSpz)
            {
                return await InstantiateSpzRoomTwinAsync(downloadedBytes, url, generation, ct);
            }

            return await LoadGltfFromBytesAsync(downloadedBytes, url, generation, ct);
        }

        public UniTask<bool> LoadRoomTwinModelFromId(string id)
        {
            var (generation, ct) = BeginLoadOperation();
            return LoadRoomTwinModelFromIdInternalAsync(id, generation, ct);
        }

        private async UniTask<bool> LoadRoomTwinModelFromIdInternalAsync(string id, int generation, CancellationToken ct)
        {
            if (IsLoadStale(generation, ct))
            {
                return false;
            }

            if (_fileCacheService == null)
            {
                Debug.LogError("[RoomTwinManager] Not initialized, cannot load environment models.", this);
                return false;
            }

            if (string.IsNullOrWhiteSpace(id))
            {
                Debug.LogWarning("[RoomTwinManager] Ignoring request to load a room model without an id.", this);
                return false;
            }

            string url = ModelEndpoint + "?digitaltwin_name=" + id;
            var authHeaders = AuthorizationHeaders.Create(_authorizationManager);
            var hintFormat = DigitalTwinFormatDetector.DetectFromPathOrUrl(id);
            var hintKind = hintFormat == DigitalTwinFormat.Spz ? AssetMemoryKind.SpzSplat : AssetMemoryKind.GlbMesh;

            // Check remote Content-Length via HEAD before downloading uncached assets.
            bool isAlreadyCached = false;
            using (var existing = await _fileCacheService.EnvironmentModels.Cache.TryAcquireAsync(CacheRequest.CreateKey(url)))
            {
                isAlreadyCached = existing != null;
            }

            if (IsLoadStale(generation, ct))
            {
                return false;
            }

            if (!isAlreadyCached)
            {
                if (!await EnsureRemoteFitsInMemoryAsync(url, authHeaders, hintKind, id) || IsLoadStale(generation, ct))
                {
                    return false;
                }
            }

            long maxDownloadBytes = _memoryGuard.GetMaxSafeDownloadBytes(hintKind);
            var request = new CacheRequest(url, authHeaders, ModelFileExtension, maxDownloadBytes: maxDownloadBytes);

            for (int attempt = 0; ; attempt++)
            {
                bool fromCache = false;
                bool loaded = false;

                try
                {
                    using var cachedFile = await _fileCacheService.EnvironmentModels.GetFileAsync(request, ct);
                    if (IsLoadStale(generation, ct))
                    {
                        return false;
                    }

                    if (cachedFile == null)
                    {
                        Debug.LogError($"[RoomTwinManager] Loading digital twin failed! ({url})", this);
                        return false;
                    }

                    fromCache = cachedFile.FromCache;
                    var format = DigitalTwinFormatDetector.DetectFromFile(cachedFile.Path);
                    var kind = ToMemoryKind(format);

                    // Inspect file headers (GLB JSON + embedded image headers, or SPZ header) before
                    // unpacking. Do NOT evict a valid cached file if the device lacks memory headroom.
                    if (!await EnsureFileFitsInMemoryAsync(cachedFile.Path, kind, id) || IsLoadStale(generation, ct))
                    {
                        return false;
                    }

                    // Release any previously loaded twin before unpacking so old and new twins never
                    // occupy GPU/CPU RAM simultaneously.
                    await UnloadPreviousRoomTwinBeforeLoadAsync();
                    if (IsLoadStale(generation, ct))
                    {
                        return false;
                    }

                    if (format == DigitalTwinFormat.Spz)
                    {
                        loaded = await InstantiateSpzRoomTwinFromFileAsync(cachedFile.Path, id, generation, ct);
                    }
                    else
                    {
                        var gltf = await LoadGltfFileAsync(cachedFile.Path, ct);
                        if (IsLoadStale(generation, ct))
                        {
                            gltf?.Dispose();
                            return false;
                        }

                        if (gltf != null)
                        {
                            loaded = await InstantiateRoomTwinAsync(gltf, generation, ct);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
                catch (Exception e)
                {
                    Debug.LogError($"[RoomTwinManager] Exception loading environment model '{id}': {e}", this);
                    loaded = false;
                }

                if (loaded)
                {
                    return true;
                }

                if (IsLoadStale(generation, ct))
                {
                    return false;
                }

                await _fileCacheService.EnvironmentModels.Cache.RemoveAsync(request.Key);
                if (!fromCache || attempt > 0)
                {
                    Debug.LogError($"[RoomTwinManager] Loading digital twin failed! ({url})", this);
                    return false;
                }

                Debug.LogWarning($"[RoomTwinManager] Cached digital twin '{id}' failed to load, re-downloading.");
            }
        }

        /// <summary>
        /// Switch digital room twin on or off
        /// </summary>
        /// <param name="show">if true, display the room twin, otherwise deactivate it</param>
        public void SetRoomTwinVisibility(bool show) //TODO: replace with two functions - ShowRoomTwin() and HideRoomTwin()
        {
            _showRoom = show;
            if (_roomModel != null)
            {
                _roomModel.SetActive(_showRoom);
            }
            _splatRenderer?.SetVisible(_showRoom);
            if (show) // show
            {
                //_loadingCompleted = false;
                //if (_roomModel)
                //{
                //    Destroy(_roomModel);
                //}
                SetRoomTwinStyle(_roomTwinStyle);
                //await LoadRoomTwinModelFromURLAsync(Path.Combine(Application.streamingAssetsPath, defaultScanName));
            }
            else // hide
            {
                _t = 0.0f;
                _FullTwinBlendInCompleted = true;
                _WireframeBlendInCompleted = true;
            }
            RootObject.Instance?.PointCloudManager?.UpdateMeshRenderers();
            OnRoomTwinStateChanged?.Invoke();
        }

        /// <summary>
        /// Set the Room Twin style to the values of the settings panel
        /// </summary>
        /// <param name="theStyle">a value from enum RoomTwinStyle</param>
        public void SetRoomTwinStyle(RoomTwinStyle theStyle)
        {
            _roomTwinStyle = theStyle;

            if (_roomModel == null)
            {
                OnRoomTwinStateChanged?.Invoke();
                return;
            }

            // Gaussian Splat twins do not use mesh Renderers/RoomTwinShader materials;
            // keep splat rendering intact without running mesh material replacement.
            if (_currentFormat == DigitalTwinFormat.Spz)
            {
                _t = 0.0f;
                _FullTwinBlendInCompleted = true;
                _WireframeBlendInCompleted = true;
                RootObject.Instance?.PointCloudManager?.UpdateMeshRenderers();
                return;
            }

            switch (_roomTwinStyle)
            {
                // set up the animations in the update loop accordingly
                case RoomTwinStyle.FullTwin:
                    RestoreOriginalMaterials(_roomModel);
                    _t = 0.0f;
                    _FullTwinBlendInCompleted = true;
                    _WireframeBlendInCompleted = true;
                    break;
                case RoomTwinStyle.TwinVignette:
                    ApplyHologramMaterial(_roomModel, RoomTwinShader, suppressOcclusion: true);
                    _t = 0.0f;
                    _FullTwinBlendInCompleted = true;
                    _WireframeBlendInCompleted = false;
                    break;
                case RoomTwinStyle.Occlusion:
                    ApplyHologramMaterial(_roomModel, RoomTwinShader, suppressOcclusion: false);
                    _t = 0.0f;
                    _FullTwinBlendInCompleted = true;
                    _WireframeBlendInCompleted = false;
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }

            RootObject.Instance?.PointCloudManager?.UpdateMeshRenderers();
        }

        public bool IsRoomShowing()
        {
            return _showRoom && _roomModel != null && _roomModel.activeInHierarchy;
        }

        public RoomTwinStyle GetRoomTwinStyle()
        {
            return _roomTwinStyle;
        }

        /// <summary>
        /// Load the Room Twin model from a url
        /// </summary>
        /// <param name="url"></param>
        private async UniTask<bool> LoadGltfRoomTwinAsync(string url, int generation, CancellationToken ct)
        {
            var headers = new List<HttpHeader>();
            foreach (var header in AuthorizationHeaders.Create(_authorizationManager))
            {
                headers.Add(new HttpHeader(header.Key, header.Value));
            }

            var downloadProvider = new AuthenticatedDownloadProvider(headers.ToArray());
            var gltf = new GltfImport(downloadProvider);

            // Load the glTF and pass along the settings
            var success = await gltf.Load(url, CreateImportSettings());
            if (IsLoadStale(generation, ct))
            {
                gltf.Dispose();
                return false;
            }

            if (!success)
            {
                gltf.Dispose();
                Debug.LogError("Loading glTF failed!", this);
                return false;
            }

            return await InstantiateRoomTwinAsync(gltf, generation, ct);
        } // LoadGltfRoomTwin

        private static ImportSettings CreateImportSettings()
        {
            // Create a settings object and configure it accordingly
            return new ImportSettings
            {
                GenerateMipMaps = true,
                AnisotropicFilterLevel = 3,
                NodeNameMethod = NameImportMethod.OriginalUnique
                //, AnimationMethod = AnimationMethod.Legacy
            };
        }

        private static async Task<GltfImport> LoadGltfFileAsync(string path, CancellationToken cancellationToken)
        {
            var gltf = new GltfImport();
            bool success = false;
            try
            {
                success = await gltf.LoadFile(path, null, CreateImportSettings(), cancellationToken);
                return success ? gltf : null;
            }
            finally
            {
                if (!success)
                {
                    gltf.Dispose();
                }
            }
        }

        private static AssetMemoryKind ToMemoryKind(DigitalTwinFormat format)
        {
            return format == DigitalTwinFormat.Spz ? AssetMemoryKind.SpzSplat : AssetMemoryKind.GlbMesh;
        }

        private bool HasLoadedRoomTwin => _roomModel != null || _gltf != null || _splatRenderer != null;

        private async UniTask UnloadPreviousRoomTwinBeforeLoadAsync()
        {
            if (!HasLoadedRoomTwin)
            {
                return;
            }

            _splatRenderer?.Unload();

            if (_roomModel != null)
            {
                Destroy(_roomModel);
                _roomModel = null;
            }

            if (_gltf != null)
            {
                _gltf.Dispose();
                _gltf = null;
            }

            _originalMaterials.Clear();
            _legacyAnimation = null;
            _loadingCompleted = false;
            _currentFormat = DigitalTwinFormat.Unknown;

            // Release previous glTF/mesh textures and splat buffers before loading a new twin
            // so constrained platforms (e.g. visionOS 5 GB Jetsam cap) stay within budget.
            await Resources.UnloadUnusedAssets();
        }

        private async UniTask<bool> EnsureRemoteFitsInMemoryAsync(
            string url,
            IReadOnlyDictionary<string, string> headers,
            AssetMemoryKind kind,
            string label)
        {
            var result = await _memoryGuard.CheckRemoteBeforeDownloadAsync(url, headers, kind, label);
            if (result.Allowed)
            {
                return true;
            }

            if (HasLoadedRoomTwin)
            {
                await UnloadPreviousRoomTwinBeforeLoadAsync();
                result = _memoryGuard.CheckCanAllocate(
                    result.EstimatedPeakBytes,
                    result.EstimatedSteadyStateBytes,
                    label,
                    kind,
                    result.Details);
                if (result.Allowed)
                {
                    return true;
                }
            }

            AssetMemoryGuard.NotifyBlocked(result);
            return false;
        }

        private async UniTask<bool> EnsureFileFitsInMemoryAsync(string filePath, AssetMemoryKind kind, string label)
        {
            var result = _memoryGuard.CheckFileBeforeUnpack(filePath, kind, label);
            if (result.Allowed)
            {
                return true;
            }

            if (HasLoadedRoomTwin)
            {
                await UnloadPreviousRoomTwinBeforeLoadAsync();
                result = _memoryGuard.CheckCanAllocate(
                    result.EstimatedPeakBytes,
                    result.EstimatedSteadyStateBytes,
                    label,
                    kind,
                    result.Details);
                if (result.Allowed)
                {
                    return true;
                }
            }

            AssetMemoryGuard.NotifyBlocked(result);
            return false;
        }

        private async UniTask<bool> EnsureBytesFitInMemoryAsync(byte[] data, AssetMemoryKind kind, string label)
        {
            var result = _memoryGuard.CheckBytesBeforeUnpack(data, kind, label);
            if (result.Allowed)
            {
                return true;
            }

            if (HasLoadedRoomTwin)
            {
                await UnloadPreviousRoomTwinBeforeLoadAsync();
                result = _memoryGuard.CheckCanAllocate(
                    result.EstimatedPeakBytes,
                    result.EstimatedSteadyStateBytes,
                    label,
                    kind,
                    result.Details);
                if (result.Allowed)
                {
                    return true;
                }
            }

            AssetMemoryGuard.NotifyBlocked(result);
            return false;
        }

        private async UniTask<byte[]> DownloadBytesAsync(
            string url,
            long? maxDownloadBytes = null,
            string label = null,
            AssetMemoryKind kind = AssetMemoryKind.Unknown,
            CancellationToken ct = default)
        {
            using var webRequest = UnityWebRequest.Get(url);
            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                webRequest.certificateHandler = new BypassCertificateHandler();
                AuthorizationHeaders.Apply(webRequest, _authorizationManager);
            }

            long maxBytes = maxDownloadBytes ?? 0L;
            bool exceededLimit = false;
            long observedBytes = 0L;

            try
            {
                if (maxBytes > 0L)
                {
                    var operation = webRequest.SendWebRequest();
                    while (!operation.isDone)
                    {
                        if (ct.IsCancellationRequested)
                        {
                            webRequest.Abort();
                            return null;
                        }

                        string contentLengthHeader = webRequest.GetResponseHeader("Content-Length");
                        if (!string.IsNullOrWhiteSpace(contentLengthHeader) &&
                            long.TryParse(contentLengthHeader.Trim(), out long contentLength) &&
                            contentLength > maxBytes)
                        {
                            exceededLimit = true;
                            observedBytes = contentLength;
                            webRequest.Abort();
                            break;
                        }

                        long downloaded = (long)webRequest.downloadedBytes;
                        if (downloaded > maxBytes)
                        {
                            exceededLimit = true;
                            observedBytes = downloaded;
                            webRequest.Abort();
                            break;
                        }

                        await UniTask.Yield(PlayerLoopTiming.Update);
                    }
                }
                else
                {
                    var operation = webRequest.SendWebRequest();
                    while (!operation.isDone)
                    {
                        if (ct.IsCancellationRequested)
                        {
                            webRequest.Abort();
                            return null;
                        }

                        await UniTask.Yield(PlayerLoopTiming.Update);
                    }
                }

                if (ct.IsCancellationRequested)
                {
                    return null;
                }

                if (exceededLimit)
                {
                    var estimate = AssetMemoryEstimator.EstimateFromCompressedSize(kind, observedBytes, _memoryGuard.MemoryProvider.IsVisionOS);
                    var blocked = _memoryGuard.CheckEstimate(estimate, label ?? url, kind);
                    AssetMemoryGuard.NotifyBlocked(blocked);
                    return null;
                }

                if (webRequest.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogError($"[RoomTwinManager] Error downloading '{url}': {webRequest.error}", this);
                    return null;
                }
                return webRequest.downloadHandler.data;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception e)
            {
                Debug.LogError($"[RoomTwinManager] Exception downloading '{url}': {e.Message}", this);
                return null;
            }
        }

        private async UniTask<bool> LoadGltfFromBytesAsync(byte[] data, string sourceUrl, int generation, CancellationToken ct)
        {
            var gltf = new GltfImport();
            Uri baseUri = Uri.TryCreate(sourceUrl, UriKind.Absolute, out var parsedUri) ? parsedUri : null;
            bool success = await gltf.LoadGltfBinary(data, baseUri, CreateImportSettings());
            if (IsLoadStale(generation, ct))
            {
                gltf.Dispose();
                return false;
            }

            if (!success)
            {
                gltf.Dispose();
                Debug.LogError($"Loading glTF binary failed! ({sourceUrl})", this);
                return false;
            }

            return await InstantiateRoomTwinAsync(gltf, generation, ct);
        }

        private static IDigitalTwinSplatRenderer CreateSplatRenderer()
        {
#if UNITY_VISIONOS && !UNITY_EDITOR
            return new VisionOSGaussianSplatRenderer();
#else
            return new UnitySplatsDigitalTwinRenderer();
#endif
        }

        /// <summary>
        /// Replaces the current room model with a Gaussian Splat (.spz) twin streamed directly from disk.
        /// </summary>
        private UniTask<bool> InstantiateSpzRoomTwinFromFileAsync(string filePath, string label, int generation, CancellationToken ct)
        {
            return InstantiateSpzRoomTwinInternalAsync(
                (renderer, parent, token) => renderer.LoadSpzFileAsync(filePath, parent, label, token),
                generation,
                ct);
        }

        /// <summary>
        /// Replaces the current room model with a Gaussian Splat (.spz) twin from an in-memory buffer.
        /// </summary>
        private UniTask<bool> InstantiateSpzRoomTwinAsync(byte[] spzBytes, string label, int generation, CancellationToken ct)
        {
            return InstantiateSpzRoomTwinInternalAsync(
                (renderer, parent, token) => renderer.LoadSpzAsync(spzBytes, parent, label, token),
                generation,
                ct);
        }

        private async UniTask<bool> InstantiateSpzRoomTwinInternalAsync(
            Func<IDigitalTwinSplatRenderer, GameObject, CancellationToken, UniTask<bool>> loadAction,
            int generation,
            CancellationToken ct)
        {
            await UnloadPreviousRoomTwinBeforeLoadAsync();
            if (IsLoadStale(generation, ct))
            {
                return false;
            }

            var createdModel = new GameObject("DigitalRoomTwinModel");
            _roomModel = createdModel;
            createdModel.transform.parent = transform;
            ApplyLocationTransform();

            // Keep _roomModel active during loading so PolySpatial registers its RealityKit entity on visionOS.
            bool targetVisible = ForceRoomTwinDisplay || _showRoom;
            createdModel.SetActive(true);

            _splatRenderer ??= CreateSplatRenderer();
            bool loaded;
            try
            {
                loaded = await loadAction(_splatRenderer, createdModel, ct);
            }
            catch (OperationCanceledException)
            {
                loaded = false;
            }

            if (!loaded || IsLoadStale(generation, ct))
            {
                if (_roomModel == createdModel)
                {
                    _splatRenderer?.Unload();
                    Destroy(createdModel);
                    _roomModel = null;
                    _currentFormat = DigitalTwinFormat.Unknown;
                    _loadingCompleted = false;
                }
                else if (createdModel != null)
                {
                    Destroy(createdModel);
                }
                return false;
            }

            _currentFormat = DigitalTwinFormat.Spz;
            _loadingCompleted = true;
            _FullTwinBlendInCompleted = true;
            _WireframeBlendInCompleted = true;
            SetRoomTwinStyle(_roomTwinStyle);
            SetRoomTwinVisibility(targetVisible);
            return true;
        }

        /// <summary>
        /// Replaces the current room model with an instance of the loaded glTF (which is then owned by this manager).
        /// </summary>
        private async UniTask<bool> InstantiateRoomTwinAsync(GltfImport gltf, int generation, CancellationToken ct)
        {
            if (IsLoadStale(generation, ct))
            {
                gltf.Dispose();
                return false;
            }

            _splatRenderer?.Unload();

            if (_roomModel != null)
            {
                Destroy(_roomModel);
            }

            if (_gltf != null && _gltf != gltf)
            {
                _gltf.Dispose();
            }

            _gltf = gltf;
            _currentFormat = DigitalTwinFormat.Glb;

            var createdModel = new GameObject("DigitalRoomTwinModel");
            _roomModel = createdModel;
            createdModel.transform.parent = transform;
            createdModel.SetActive(false);
            createdModel.AddComponent<MeshRenderer>();

            var instantiator = new GameObjectInstantiator(_gltf, createdModel.transform);
            await _gltf.InstantiateMainSceneAsync(instantiator); // transform

            if (IsLoadStale(generation, ct))
            {
                if (_roomModel == createdModel)
                {
                    Destroy(createdModel);
                    _roomModel = null;
                    _originalMaterials.Clear();
                    _legacyAnimation = null;
                    _loadingCompleted = false;
                    _currentFormat = DigitalTwinFormat.Unknown;
                }
                else if (createdModel != null)
                {
                    Destroy(createdModel);
                }

                if (_gltf == gltf)
                {
                    _gltf.Dispose();
                    _gltf = null;
                }
                else
                {
                    gltf.Dispose();
                }

                return false;
            }

            ApplyLocationTransform();

            // Cache original imported materials before any style is applied
            CacheOriginalMaterials(_roomModel);

            _legacyAnimation = instantiator.SceneInstance.LegacyAnimation;

            // activate
            _loadingCompleted = true;
            _FullTwinBlendInCompleted = true;
            _WireframeBlendInCompleted = true;
            SetRoomTwinStyle(_roomTwinStyle);
            SetRoomTwinVisibility(ForceRoomTwinDisplay || _showRoom);

            return true;

            //if (legacyAnimation != null)
            //{
            //    var clips = gltf.GetAnimationClips();
            //    if (clips != null && clips.Length > 0 && clips[0] != null)
            //    {
            //        legacyAnimation.clip = clips[0];
            //        legacyAnimation.clip.wrapMode = UnityEngine.WrapMode.Loop;
            //        legacyAnimation.clip.legacy = true;
            //        legacyAnimation.clip.EnsureQuaternionContinuity();
            //        legacyAnimation.playAutomatically = true;
            //        legacyAnimation.Play(clips[0].name);
            //    }
            //}
        }

        private void CacheOriginalMaterials(GameObject roomTwin)
        {
            _originalMaterials.Clear();
            if (roomTwin == null) return;

            var renderers = roomTwin.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in renderers)
            {
                if (renderer != null && renderer.sharedMaterials != null)
                {
                    _originalMaterials[renderer] = renderer.sharedMaterials;
                }
            }
        }

        private void RestoreOriginalMaterials(GameObject roomTwin)
        {
            if (roomTwin == null) return;

            foreach (var kvp in _originalMaterials)
            {
                if (kvp.Key != null && kvp.Value != null)
                {
                    kvp.Key.sharedMaterials = kvp.Value;
                }
            }
        }

        private void ApplyHologramMaterial(GameObject roomTwin, Material theShader, bool suppressOcclusion = false)
        {
            if (roomTwin == null || theShader == null) return;

            var renderers = roomTwin.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                int matCount = renderer.sharedMaterials != null && renderer.sharedMaterials.Length > 0 ? renderer.sharedMaterials.Length : 1;
                var mats = new Material[matCount];
                _originalMaterials.TryGetValue(renderer, out var origMats);

                for (int i = 0; i < matCount; i++)
                {
                    var matInstance = new Material(theShader);

                    Material origMat = null;
                    if (origMats != null && i < origMats.Length)
                    {
                        origMat = origMats[i];
                    }

                    if (origMat != null)
                    {
                        Texture origTex = null;
                        if (origMat.HasProperty("_BaseMap") && origMat.GetTexture("_BaseMap") != null)
                        {
                            origTex = origMat.GetTexture("_BaseMap");
                        }
                        else if (origMat.HasProperty("_MainTex") && origMat.GetTexture("_MainTex") != null)
                        {
                            origTex = origMat.GetTexture("_MainTex");
                        }
                        else if (origMat.HasProperty("baseColorTexture") && origMat.GetTexture("baseColorTexture") != null)
                        {
                            origTex = origMat.GetTexture("baseColorTexture");
                        }
                        else if (origMat.HasProperty("_baseColorTexture") && origMat.GetTexture("_baseColorTexture") != null)
                        {
                            origTex = origMat.GetTexture("_baseColorTexture");
                        }

                        if (origTex != null)
                        {
                            matInstance.SetTexture("_BaseMap", origTex);
                            if (matInstance.HasProperty("_MainTex"))
                            {
                                matInstance.SetTexture("_MainTex", origTex);
                            }
                        }

                        Color origCol = Color.white;
                        if (origMat.HasProperty("_BaseColor"))
                        {
                            origCol = origMat.GetColor("_BaseColor");
                        }
                        else if (origMat.HasProperty("_Color"))
                        {
                            origCol = origMat.GetColor("_Color");
                        }
                        else if (origMat.HasProperty("baseColorFactor"))
                        {
                            origCol = origMat.GetColor("baseColorFactor");
                        }

                        if (matInstance.HasProperty("_Color"))
                        {
                            matInstance.SetColor("_Color", origCol);
                        }
                        if (matInstance.HasProperty("_BaseColor"))
                        {
                            matInstance.SetColor("_BaseColor", origCol);
                        }
                    }

                    if (matInstance.HasProperty("_Distance_Mask_Opacity"))
                    {
                        matInstance.SetFloat("_Distance_Mask_Opacity", 0.0f);
                    }
                    if (matInstance.HasProperty("_Vignette_Mask_Opacity"))
                    {
                        matInstance.SetFloat("_Vignette_Mask_Opacity", 1.0f);
                    }
                    if (matInstance.HasProperty("_Vignette_Mask_Angle"))
                    {
                        matInstance.SetFloat("_Vignette_Mask_Angle", 60.0f);
                    }

                    if (suppressOcclusion)
                    {
                        matInstance.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 1;
                        if (matInstance.HasProperty("_ZTest"))
                        {
                            matInstance.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
                        }
                    }
                    else
                    {
                        matInstance.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                        if (matInstance.HasProperty("_ZTest"))
                        {
                            matInstance.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual); 
                        }
                    }

                    if (matInstance.HasProperty("_Surface"))
                    {
                        matInstance.SetFloat("_Surface", 1.0f);
                    }
                    if (matInstance.HasProperty("_ZWrite"))
                    {
                        matInstance.SetFloat("_ZWrite", 0.0f);
                    }
                    if (matInstance.HasProperty("_SrcBlend"))
                    {
                        matInstance.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    }
                    if (matInstance.HasProperty("_DstBlend"))
                    {
                        matInstance.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    }

                    mats[i] = matInstance;
                }
                renderer.materials = mats;
            }
        }

        private static void SetAlphaInChildRenderers(GameObject roomTwin, float alpha)
        {
            if (roomTwin == null) return;

            var renderers = roomTwin.GetComponentsInChildren(typeof(Renderer));
            foreach (var component in renderers)
            {
                var childRenderer = (Renderer)component;
                if (childRenderer == null || childRenderer.material == null) continue;

                childRenderer.material.SetOverrideTag("RenderType", "Transparent");
                childRenderer.material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                childRenderer.material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                childRenderer.material.SetInt("_ZWrite", 0);
                childRenderer.material.DisableKeyword("_ALPHATEST_ON");
                childRenderer.material.EnableKeyword("_ALPHABLEND_ON");
                childRenderer.material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                childRenderer.material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

                if (childRenderer.material.HasProperty("_Color"))
                {
                    var col = childRenderer.material.GetColor("_Color");
                    col.a = alpha;
                    childRenderer.material.SetColor("_Color", col);
                }
                else if (childRenderer.material.HasProperty("_BaseColor"))
                {
                    var col = childRenderer.material.GetColor("_BaseColor");
                    col.a = alpha;
                    childRenderer.material.SetColor("_BaseColor", col);
                }
                else if (childRenderer.material.HasProperty("baseColorFactor"))
                {
                    var col = childRenderer.material.GetColor("baseColorFactor");
                    col.a = alpha;
                    childRenderer.material.SetColor("baseColorFactor", col);
                }
            }
        }

        private void AddShaderToChildRenderers(GameObject roomTwin, Material theShader)
        {
            ApplyHologramMaterial(roomTwin, theShader);
        }

        private static void GrowVignettesInChildRenderers(GameObject roomTwin, float angle)
        {
            if (roomTwin == null) return;
            var renderers = roomTwin.GetComponentsInChildren<Renderer>(true);
            foreach (var childRenderer in renderers)
            {
                if (childRenderer == null) continue;
                var mats = childRenderer.materials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != null)
                    {
                        if (mats[i].HasProperty("_Vignette_Mask_Angle"))
                        {
                            mats[i].SetFloat("_Vignette_Mask_Angle", angle);
                        }
                        if (mats[i].HasProperty("_Fade_Distance"))
                        {
                            mats[i].SetFloat("_Fade_Distance", angle);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Hook a dimmer up with the digital crown (supported in VisionOS 2)
        /// </summary>
        private void OnImmersionChanged(double? oldAmount, double? newAmount)
        {
            Debug.LogInfo($"Immersion amount: {newAmount:P0}");
            if (!_loadingCompleted || !newAmount.HasValue)
            {
                return;
            }

            if (Math.Abs(newAmount.Value - 1.0) < 0.01d)
            {
                SetRoomTwinVisibility(true);
                SetRoomTwinStyle(RoomTwinStyle.FullTwin);
            }
            else if (newAmount == 0.0d)
            {
                SetRoomTwinVisibility(false);
                SetRoomTwinStyle(RoomTwinStyle.TwinVignette);
            }
            else
            {
                _showRoom = true;
                if (_roomModel != null)
                {
                    _roomModel.SetActive(true);
                }
                _splatRenderer?.SetVisible(true);
                if (_roomTwinStyle != RoomTwinStyle.TwinVignette)
                {
                    SetRoomTwinStyle(RoomTwinStyle.TwinVignette);
                }
                else
                {
                    RootObject.Instance?.PointCloudManager?.UpdateMeshRenderers();
                }
                if (_currentFormat != DigitalTwinFormat.Spz)
                {
                    float angle = Mathf.Lerp(10f, 60f, (float)newAmount.Value);
                    GrowVignettesInChildRenderers(_roomModel, angle);
                }
            }
        }

        /// <inheritdoc/>
        public async UniTask<Texture2D> GetThumbnailAsync(string scanId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(scanId))
            {
                return null;
            }

            if (_fileCacheService == null)
            {
                Debug.LogError("[RoomTwinManager] Not initialized, cannot load thumbnails.", this);
                return null;
            }

            string thumbnailUrl = ThumbnailEndpoint + "?digitaltwin_name=" + scanId;
            try
            {
                var request = new CacheRequest(thumbnailUrl, AuthorizationHeaders.Create(_authorizationManager), ThumbnailFileExtension);
                Texture2D thumbnail = await CachedTextureLoader.LoadAsync(_fileCacheService.Thumbnails, request, cancellationToken);
                if (thumbnail == null)
                {
                    Debug.LogError("Error fetching thumbnail: " + thumbnailUrl);
                }

                return thumbnail;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                Debug.LogError($"Exception fetching thumbnail {thumbnailUrl}: {e.Message}");
                return null;
            }
        }
    }

    public class AuthenticatedDownloadProvider : IDownloadProvider
    {
        private readonly HttpHeader[] _headers;

        public AuthenticatedDownloadProvider(HttpHeader[] headers)
        {
            _headers = headers;
        }

        public async Task<IDownload> Request(Uri url)
        {
            var req = new CustomHeaderDownload(url, RegisterHttpHeaders);
            await req.WaitAsync();
            return req;
        }

        public async Task<ITextureDownload> RequestTexture(Uri url, bool nonReadable)
        {
#if UNITY_WEBREQUEST_TEXTURE
            var req = new CustomHeaderTextureDownload(url, nonReadable, RegisterHttpHeaders);
            await req.WaitAsync();
            return req;
#else
            return null;
#endif
        }

        private void RegisterHttpHeaders(UnityWebRequest request)
        {
            request.certificateHandler = new BypassCertificateHandler();
            if (_headers != null)
            {
                foreach (var header in _headers)
                {
                    request.SetRequestHeader(header.Key, header.Value);
                }
            }
        }
    }
}
