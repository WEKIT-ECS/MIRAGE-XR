using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace MirageXR
{
    /// <summary>
    /// Displays a radial directional arrow in front of the user's camera pointing
    /// toward the active action step (task station) location whenever it is outside
    /// the current field of view. Works in both Edit Mode and View Mode.
    /// </summary>
    public class TaskStationLocator : MonoBehaviour, IDisposable
    {
        private const float DefaultDistanceFromCamera = 1.0f;
        private const float ViewportMargin = 0.05f;

        private GameObject _arrowInstance;
        private bool _isLocatorEnabled = true;
        private float _distanceFromCamera = DefaultDistanceFromCamera;
        private bool _isInitialized;

        public bool IsLocatorEnabled => _isLocatorEnabled;

        public void Initialize(GameObject locatorArrowPrefab, bool isEnabled)
        {
            _isLocatorEnabled = isEnabled;

            if (_arrowInstance != null)
            {
                Destroy(_arrowInstance);
                _arrowInstance = null;
            }

            if (locatorArrowPrefab == null)
            {
                Debug.LogWarning("[TaskStationLocator] LocatorArrow prefab is not assigned on GridManager.");
                return;
            }

            _arrowInstance = Instantiate(locatorArrowPrefab);
            _arrowInstance.name = "LocatorArrow";
            foreach (var meshRenderer in _arrowInstance.GetComponentsInChildren<MeshRenderer>(true))
            {
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            _arrowInstance.SetActive(false);
            _isInitialized = true;
        }

        public void SetLocatorEnabled(bool value)
        {
            _isLocatorEnabled = value;
            if (!_isLocatorEnabled)
            {
                SetArrowVisible(false);
            }
        }

        private void LateUpdate()
        {
            if (!_isInitialized || _arrowInstance == null)
            {
                return;
            }

            if (!_isLocatorEnabled)
            {
                SetArrowVisible(false);
                return;
            }

            var target = ResolveActiveStepTransform();
            if (target == null)
            {
                SetArrowVisible(false);
                return;
            }

            var cam = RootObject.Instance != null && RootObject.Instance.BaseCamera != null
                ? RootObject.Instance.BaseCamera
                : Camera.main;

            if (TryCalculateArrowPose(cam, target.position, _distanceFromCamera, out var arrowPosition, out var arrowRotation))
            {
                _arrowInstance.transform.SetPositionAndRotation(arrowPosition, arrowRotation);
                SetArrowVisible(true);
            }
            else
            {
                SetArrowVisible(false);
            }
        }

        private static Transform ResolveActiveStepTransform()
        {
            var root = RootObject.Instance;
            if (root == null || root.LEE?.ActivityManager == null || root.LEE.ActivityManager.Activity == null)
            {
                return null;
            }

            var stepView = root.ViewManager?.ActivityView?.StepView;
            if (stepView == null || !stepView.gameObject.activeInHierarchy)
            {
                return null;
            }

            return stepView.transform;
        }

        /// <summary>
        /// Computes the world-space position and rotation for the radial locator arrow.
        /// Returns false when the target is already visible within the camera viewport
        /// or when no camera is available.
        /// </summary>
        public static bool TryCalculateArrowPose(
            Camera camera,
            Vector3 targetWorldPosition,
            float distanceFromCamera,
            out Vector3 arrowWorldPosition,
            out Quaternion arrowWorldRotation)
        {
            arrowWorldPosition = Vector3.zero;
            arrowWorldRotation = Quaternion.identity;

            if (camera == null)
            {
                return false;
            }

            var viewportPos = camera.WorldToViewportPoint(targetWorldPosition);

            // Target is already visible in front of the camera.
            if (viewportPos.z > camera.nearClipPlane &&
                viewportPos.x >= ViewportMargin && viewportPos.x <= 1f - ViewportMargin &&
                viewportPos.y >= ViewportMargin && viewportPos.y <= 1f - ViewportMargin)
            {
                return false;
            }

            var cameraTransform = camera.transform;
            var localDir = cameraTransform.InverseTransformPoint(targetWorldPosition);

            float angleDeg;
            if (Mathf.Abs(localDir.x) < 1e-4f && Mathf.Abs(localDir.y) < 1e-4f)
            {
                // Target is directly behind the camera: point to the right to guide the user to turn around.
                angleDeg = 90f;
            }
            else
            {
                angleDeg = Mathf.Atan2(localDir.x, localDir.y) * Mathf.Rad2Deg;
            }

            arrowWorldPosition = cameraTransform.position + cameraTransform.forward * distanceFromCamera;
            arrowWorldRotation = cameraTransform.rotation * Quaternion.Euler(0f, 0f, -angleDeg);
            return true;
        }

        private void SetArrowVisible(bool visible)
        {
            if (_arrowInstance != null && _arrowInstance.activeSelf != visible)
            {
                _arrowInstance.SetActive(visible);
            }
        }

        public void Dispose()
        {
            if (_arrowInstance != null)
            {
                Destroy(_arrowInstance);
                _arrowInstance = null;
            }
            _isInitialized = false;
        }

        private void OnDestroy()
        {
            Dispose();
        }
    }
}
