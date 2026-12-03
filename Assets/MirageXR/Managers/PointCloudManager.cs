using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MirageXR;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

public enum SpatialMeshPlatform
{
    iOS = 0,
    Android = 1,
    Quest = 2,
    VisionOS = 3,
}

public class PointCloudManager : MonoBehaviour
{
    [SerializeField] private GameObject _prefabPointCloud;
    [SerializeField] private MeshFilter _prefabSpatialMapMesh;

    [Tooltip("Indexed by SpatialMeshPlatform: 0 = iOS, 1 = Android, 2 = Quest, 3 = VisionOS")]
    [SerializeField] private List<Material> _wireframeMaterials = new();

    [Tooltip("Indexed by SpatialMeshPlatform: 0 = iOS, 1 = Android, 2 = Quest, 3 = VisionOS")]
    [SerializeField] private List<Material> _occlusionMaterials = new();

    private Material ActiveOcclusionMaterial => GetMaterialForCurrentPlatform(_occlusionMaterials);

    private Material ActiveWireframeMaterial => GetMaterialForCurrentPlatform(_wireframeMaterials);

    public static SpatialMeshPlatform? GetCurrentPlatform()
    {
#if UNITY_VISIONOS || VISION_OS
        return SpatialMeshPlatform.VisionOS;
#elif UNITY_META_QUEST || META_QUEST
        return SpatialMeshPlatform.Quest;
#elif UNITY_IOS
        return SpatialMeshPlatform.iOS;
#elif UNITY_ANDROID
        return SpatialMeshPlatform.Android;
#else
        return null;
#endif
    }

    private static Material GetMaterialForCurrentPlatform(List<Material> materials)
    {
        var platform = GetCurrentPlatform();
        if (!platform.HasValue || materials == null)
        {
            return null;
        }

        var index = (int)platform.Value;
        return index >= 0 && index < materials.Count ? materials[index] : null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        EnsurePlatformListSize(_wireframeMaterials);
        EnsurePlatformListSize(_occlusionMaterials);
    }

    private static void EnsurePlatformListSize(List<Material> materials)
    {
        if (materials == null) return;
        var platformCount = Enum.GetValues(typeof(SpatialMeshPlatform)).Length;
        while (materials.Count < platformCount)
        {
            materials.Add(null);
        }
    }
#endif

    private ARSession _arSession;
    private ARPointCloudManager _arPointCloudManager;
    private ARMeshManager _arMeshManager;
    private IViewManager _viewManager;
    private bool _isMeshActive;
    private bool _surfaceCollidersActive;

    public bool HasSpatialMeshes => _arMeshManager != null && _arMeshManager.meshes.Count > 0;

    public void SetSurfaceCollidersActive(bool active)
    {
        if (_surfaceCollidersActive == active) return;
        _surfaceCollidersActive = active;
        UpdateMeshRenderers();
    }

    public async Task InitializationAsync(IViewManager viewManager)
    {
        UnityEngine.Debug.Log("Initializing [PointCloudManager] <--");
        _viewManager = viewManager;
#if !UNITY_ANDROID && !UNITY_IOS && !UNITY_VISIONOS
        return;
#endif
        var mainCamera = _viewManager.Camera;

        _arSession = MirageXR.Utilities.FindOrCreateComponent<ARSession>(_viewManager.BaseCamera.gameObject);

#if !UNITY_VISIONOS && !UNITY_IOS
        // if on Android, then add the pointcloud prefab (not supported on VisionOS)
        _arPointCloudManager = MirageXR.Utilities.FindOrCreateComponent<ARPointCloudManager>(_viewManager.BaseCamera.gameObject);
        _arPointCloudManager.pointCloudPrefab = _prefabPointCloud;
#else 
        Transform baseCameraTransform = _viewManager.BaseCamera.transform;
        Transform childHolder = baseCameraTransform.Find("ARMeshManager");
        if (childHolder == null)
        {
            var go = new GameObject("ARMeshManager");
            go.transform.SetParent(baseCameraTransform, false);
            childHolder = go.transform;
        }
        _arMeshManager = MirageXR.Utilities.FindOrCreateComponent<ARMeshManager>(childHolder.gameObject);
        if (_prefabSpatialMapMesh != null)
        {
            _arMeshManager.meshPrefab = _prefabSpatialMapMesh;
        }
        _arMeshManager.meshesChanged += OnMeshesChanged;
#endif

        await Task.Yield();

        LearningExperienceEngine.EventManager.OnEditModeChanged += SetAllPointCloudsActive;
        LearningExperienceEngine.EventManager.OnWorkplaceLoaded += OnWorkplaceLoaded;
        if (RootObject.Instance != null && RootObject.Instance.LEE != null && RootObject.Instance.LEE.ActivityManager != null)
        {
            RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged += SetAllPointCloudsActive;
            RootObject.Instance.LEE.ActivityManager.OnActivityLoaded += OnActivityLoaded;
        }
        SetAllPointCloudsActive(IsEditModeActive());
        UnityEngine.Debug.Log("Initializing [PointCloudManager] -->");
    }

    public void Unsubscribe()
    {
#if UNITY_ANDROID || UNITY_IOS || UNITY_VISIONOS
        LearningExperienceEngine.EventManager.OnEditModeChanged -= SetAllPointCloudsActive;
        LearningExperienceEngine.EventManager.OnWorkplaceLoaded -= OnWorkplaceLoaded;
        if (RootObject.Instance != null && RootObject.Instance.LEE != null && RootObject.Instance.LEE.ActivityManager != null)
        {
            RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged -= SetAllPointCloudsActive;
            RootObject.Instance.LEE.ActivityManager.OnActivityLoaded -= OnActivityLoaded;
        }
#endif
#if UNITY_IOS || UNITY_VISIONOS
        if (_arMeshManager != null)
        {
            _arMeshManager.meshesChanged -= OnMeshesChanged;
        }
#endif
    }

    public async Task<bool> ResetAsync()
    {
#if !UNITY_ANDROID && !UNITY_IOS && !UNITY_VISIONOS
        return true;
#endif
        if (!_arSession)
        {
            Debug.LogError("ARSession is null");
            return false;
        }

#if UNITY_ANDROID

        if (_arPointCloudManager != null)
        {
            foreach (var arPointCloud in _arPointCloudManager.trackables)
            {
                if (arPointCloud != null)
                {
                    Destroy(arPointCloud.gameObject);
                }
            }

            Destroy(_arPointCloudManager);
            _arPointCloudManager = null;
        }

#elif UNITY_IOS || UNITY_VISIONOS

        if (_arMeshManager != null)
        {
            Destroy(_arMeshManager);
            _arMeshManager = null;
        }

#endif

        //_arSession.Reset();
        await Task.Yield();

        await InitializationAsync(_viewManager);
        //_arPointCloudManager.enabled = true;

        return true;
    }

    public void SetMeshActive(bool active)
    {
        _isMeshActive = active;
#if UNITY_ANDROID
        if (_arPointCloudManager != null)
        {
            _arPointCloudManager.enabled = active;
            foreach (var cloud in _arPointCloudManager.trackables)
            {
                if (cloud != null && cloud.gameObject != null)
                {
                    cloud.gameObject.SetActive(active);
                }
            }
        }
#elif UNITY_IOS || UNITY_VISIONOS
        if (_arMeshManager != null)
        {
            _arMeshManager.enabled = true; // Keep meshing active for occlusion
            UpdateMeshRenderers();
        }
#endif
    }

#if UNITY_IOS || UNITY_VISIONOS
    private void OnMeshesChanged(ARMeshesChangedEventArgs args)
    {
        UpdateMeshRenderers();
        if (args.added != null && args.added.Count > 0)
        {
            RootObject.Instance?.PlaneManager?.UpdatePlanes();
        }
    }
#endif

    public void UpdateMeshRenderers()
    {
#if UNITY_IOS || UNITY_VISIONOS
        if (_arMeshManager == null) return;
        var origin = _arMeshManager.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>();
        var trackablesParent = origin != null ? origin.TrackablesParent : _arMeshManager.transform;
        if (trackablesParent != null)
        {
            bool suppressOcclusion = ShouldSuppressOcclusion();
            bool isEditMode = IsEditModeActive();

            foreach (Transform child in trackablesParent)
            {
                if (child != null)
                {
                    if (child.GetComponent<ARPlane>() != null ||
                        child.GetComponent<ARFoundationPlaneBehaviour>() != null ||
                        child.GetComponent<ARPointCloud>() != null ||
                        child.GetComponent<ARAnchor>() != null)
                    {
                        continue;
                    }

                    // Ensure the mesh chunk is on Layer 2 (Ignore Raycast)
                    child.gameObject.layer = 2;

                    // When in edit mode, disable colliders unless surface snapping is active
                    var col = child.GetComponent<Collider>();
                    if (col != null)
                    {
                        col.enabled = !isEditMode || _surfaceCollidersActive;
                    }

                    var renderer = child.GetComponent<MeshRenderer>();
                    if (renderer != null)
                    {
                        var wireframeMat = ActiveWireframeMaterial;
                        var occlusionMat = ActiveOcclusionMaterial;

                        if (_isMeshActive)
                        {
                            renderer.enabled = true;
                            if (wireframeMat != null) renderer.sharedMaterial = wireframeMat;
                        }
                        else if (!suppressOcclusion && occlusionMat != null)
                        {
                            renderer.enabled = true;
                            renderer.sharedMaterial = occlusionMat;
                        }
                        else
                        {
                            renderer.enabled = false;
                            renderer.sharedMaterials = System.Array.Empty<Material>();
                        }
                    }
                }
            }
        }
#endif
    }

    private bool IsEditModeActive()
    {
        if (RootObject.Instance != null && RootObject.Instance.GridManager != null)
        {
            return RootObject.Instance.GridManager.IsEditModeActive();
        }

        bool editMode = false;
        if (LearningExperienceEngine.LearningExperienceEngine.Instance != null && LearningExperienceEngine.LearningExperienceEngine.Instance.ActivityManagerOld != null)
        {
            editMode = LearningExperienceEngine.LearningExperienceEngine.Instance.ActivityManagerOld.EditModeActive;
        }
        if (RootObject.Instance != null && RootObject.Instance.LEE != null && RootObject.Instance.LEE.ActivityManager != null)
        {
            editMode |= RootObject.Instance.LEE.ActivityManager.IsEditorMode;
        }
        return editMode;
    }

    private void OnWorkplaceLoaded()
    {
        SetAllPointCloudsActive(IsEditModeActive());
    }

    private void OnActivityLoaded(LearningExperienceEngine.DataModel.Activity activity)
    {
        SetAllPointCloudsActive(IsEditModeActive());
    }

    private bool ShouldSuppressOcclusion()
    {
        var rtm = RootObject.Instance?.RoomTwinManager;
        if (rtm != null && rtm.IsRoomShowing())
        {
            return rtm.GetRoomTwinStyle() != RoomTwinStyle.Occlusion;
        }

        if (IsEditModeActive())
        {
            return true;
        }

        return false;
    }

    private void SetAllPointCloudsActive(bool isEditMode)
    {
        bool shouldDisplay = false;
        if (isEditMode)
        {
            var gridManager = RootObject.Instance != null ? RootObject.Instance.GridManager : null;
            if (gridManager != null)
            {
                shouldDisplay = gridManager.showMesh;
            }
            else
            {
                shouldDisplay = LearningExperienceEngine.UserSettings.showMesh;
            }
        }

        SetMeshActive(shouldDisplay);
        RootObject.Instance?.PlaneManager?.UpdatePlanes();
    }
}
