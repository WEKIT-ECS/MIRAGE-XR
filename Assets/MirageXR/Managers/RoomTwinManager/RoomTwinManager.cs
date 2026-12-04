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

        private const string ModelFileExtension = ".glb";
        private const string ThumbnailFileExtension = ".img";

        private LearningExperienceEngine.IAuthorizationManager _authorizationManager;
        private IFileCacheService _fileCacheService;

        private GltfImport _gltf;
        private GameObject _roomModel;
        private Animation _legacyAnimation;
        private readonly Dictionary<Renderer, Material[]> _originalMaterials = new Dictionary<Renderer, Material[]>();

        private bool _showRoom = false;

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
            else
            {
                // load a local model first as the default
                await LoadRoomTwinModelFromURLAsync(Path.Combine(Application.streamingAssetsPath, defaultScanName));
            }

            UnityEngine.Debug.Log("[RoomTwinManager] registering ImmersionChanged event");
#if UNITY_VISIONOS
            Unity.PolySpatial.VolumeCamera.ImmersionChanged += OnImmersionChanged;
#endif
            UnityEngine.Debug.Log("Initializing [RoomTwinManager] -->");
        }

        private void OnDestroy()
        {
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
            SetRoomTwinVisibility(false);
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

            _currentDigitalTwinId = scanId;
            _digitalTwinLocation = LearningExperienceEngine.DataModel.Location.GetIdentityLocation();
            _roomTwinStyle = RoomTwinStyle.FullTwin;

            bool success;
            if (isDefaultUrl || (scanId != null && scanId.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) && File.Exists(scanId)))
            {
                success = await LoadRoomTwinModelFromURLAsync(scanId);
            }
            else
            {
                RootObject.Instance?.RoomTwinLibraryManager?.Add(scanId);
                success = await LoadRoomTwinModelFromId(scanId);
            }

            if (success)
            {
                ApplyLocationTransform();
                SetRoomTwinStyle(_roomTwinStyle);
                SetRoomTwinVisibility(true);

                if (RootObject.Instance?.LEE?.ActivityManager?.Activity != null)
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

            if (_currentDigitalTwinId == defaultScanName)
            {
                await LoadRoomTwinModelFromURLAsync(Path.Combine(Application.streamingAssetsPath, defaultScanName));
            }
            else
            {
                await LoadRoomTwinModelFromId(_currentDigitalTwinId);
            }

            ApplyLocationTransform();
            SetRoomTwinStyle(_roomTwinStyle);
            SetRoomTwinVisibility(true);
            OnRoomTwinStateChanged?.Invoke();
        }

        // Update is called once per frame
        private void Update()
        {
            if (!_loadingCompleted || _roomModel == null)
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
        /// Public method for loading the Room Model,
        /// calls internal LoadGltfRoomTwin
        /// </summary>
        /// <param name="url">file path or web url of the model</param>
        public async UniTask<bool> LoadRoomTwinModelFromURLAsync(string url)
        {
            return await LoadGltfRoomTwinAsync(url);
        }

        public async UniTask<bool> LoadRoomTwinModelFromId(string id)
        {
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

            GltfImport gltf;
            try
            {
                var request = new CacheRequest(url, AuthorizationHeaders.Create(_authorizationManager), ModelFileExtension);
                gltf = await _fileCacheService.EnvironmentModels.LoadAsync(request, LoadGltfFileAsync);
            }
            catch (Exception e)
            {
                Debug.LogError($"[RoomTwinManager] Exception loading environment model '{id}': {e}", this);
                return false;
            }

            if (gltf == null)
            {
                Debug.LogError($"Loading glTF failed! ({url})", this);
                return false;
            }

            await InstantiateRoomTwinAsync(gltf);
            return true;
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
        private async UniTask<bool> LoadGltfRoomTwinAsync(string url)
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
            if (!success)
            {
                gltf.Dispose();
                Debug.LogError("Loading glTF failed!", this);
                return false;
            }

            await InstantiateRoomTwinAsync(gltf);
            return true;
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

        /// <summary>
        /// Replaces the current room model with an instance of the loaded glTF (which is then owned by this manager).
        /// </summary>
        private async UniTask InstantiateRoomTwinAsync(GltfImport gltf)
        {
            if (_roomModel != null)
            {
                Destroy(_roomModel);
            }

            if (_gltf != null && _gltf != gltf)
            {
                _gltf.Dispose();
            }

            _gltf = gltf;

            _roomModel = new GameObject("DigitalRoomTwinModel");
            _roomModel.transform.parent = transform;
            _roomModel.SetActive(false);
            _roomModel.AddComponent<MeshRenderer>();

            var instantiator = new GameObjectInstantiator(_gltf, _roomModel.transform);
            await _gltf.InstantiateMainSceneAsync(instantiator); // transform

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
                if (_roomTwinStyle != RoomTwinStyle.TwinVignette)
                {
                    SetRoomTwinStyle(RoomTwinStyle.TwinVignette);
                }
                else
                {
                    RootObject.Instance?.PointCloudManager?.UpdateMeshRenderers();
                }
                float angle = Mathf.Lerp(10f, 60f, (float)newAmount.Value);
                GrowVignettesInChildRenderers(_roomModel, angle);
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
