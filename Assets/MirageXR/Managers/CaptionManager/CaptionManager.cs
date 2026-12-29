using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// System-wide caption manager responsible for rendering captions across MirageXR.
    /// Supports a hybrid display mode via platform-specific view prefabs:
    /// - Screen space HUD overlay on Mobile (CaptionMobileView)
    /// - Smooth head-following (tag-along) World Space canvas on Spatial / XR headsets (CaptionSpatialView)
    ///
    /// Any component in the system can trigger captions via:
    /// - CaptionManager.Instance.ShowCaption(text, duration, speaker)
    /// - EventManager.ShowCaption(text, duration, speaker)
    /// </summary>
    public class CaptionManager : MonoBehaviour
    {
        private const string MobilePrefabResourcePath = "Prefabs/UI/Mobile/CaptionMobileView";
        private const string SpatialPrefabResourcePath = "Prefabs/UI/Spatial/CaptionSpatialView";

        public static CaptionManager Instance { get; private set; }

        [Header("UI Components")]
        [SerializeField] private Canvas _canvas;
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private RectTransform _panelRectTransform;
        [SerializeField] private TextMeshProUGUI _captionText;
        [SerializeField] private Image _backgroundImage;

        [Header("Spatial Head-Following Settings")]
        [SerializeField] private float _spatialDistance = 0.8f;
        [SerializeField] private float _spatialVerticalOffset = 0.12f;
        [SerializeField] private float _spatialBaseScale = 0.00045f;
        [SerializeField] private float _spatialMinDistance = 0.40f;
        [SerializeField] private float _spatialOcclusionClearance = 0.06f;
        [SerializeField] private LayerMask _spatialOcclusionMask = 1 << 2; // Ignore Raycast (ARMeshManager spatial map chunks)
        [SerializeField] private float _followSpeed = 4.0f;

        [Header("Display Settings")]
        [SerializeField] private float _fadeDuration = 0.2f;
        [SerializeField] private bool _autoAttachToCamera = true;

        private Transform _cameraTransform;
        private bool _isSpatial;
        private Coroutine _displayCoroutine;
        private Coroutine _fadeCoroutine;

        private static bool IsSpatialUi()
        {
            return RootObject.Instance?.PlatformManager?.GetUiType() == UiType.Spatial;
        }

        /// <summary>
        /// Initializes the CaptionManager singleton by locating an existing instance or
        /// instantiating the platform-appropriate caption view prefab from Resources.
        /// </summary>
        public static CaptionManager Initialize()
        {
            if (Instance != null)
            {
                return Instance;
            }

            var existing = FindObjectOfType<CaptionManager>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            var prefabPath = IsSpatialUi() ? SpatialPrefabResourcePath : MobilePrefabResourcePath;
            var prefab = Resources.Load<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogError($"[CaptionManager] Failed to load caption view prefab at Resources/{prefabPath}.");
                return null;
            }

            var go = Instantiate(prefab);
            go.name = prefab.name;
            Instance = go.GetComponent<CaptionManager>();
            if (Instance == null)
            {
                Debug.LogError($"[CaptionManager] Prefab '{prefab.name}' does not have a CaptionManager component.");
            }

            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            EventManager.OnShowCaption += ShowCaption;
            EventManager.OnHideCaption += HideCaption;
            LearningExperienceEngine.UserSettings.CaptionsSettingChanged += OnCaptionsSettingChanged;
        }

        private void Start()
        {
            InitializePlatformMode();
            HideImmediately();
        }

        private void OnDestroy()
        {
            EventManager.OnShowCaption -= ShowCaption;
            EventManager.OnHideCaption -= HideCaption;
            LearningExperienceEngine.UserSettings.CaptionsSettingChanged -= OnCaptionsSettingChanged;

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void InitializePlatformMode()
        {
            _isSpatial = IsSpatialUi();

            UpdateActiveCamera();

            if (_canvas == null)
            {
                return;
            }

            if (_isSpatial)
            {
                _canvas.renderMode = RenderMode.WorldSpace;

                // On spatial, unparent from camera to allow smooth damping follow without micro-jitter
                transform.SetParent(null);

                if (_cameraTransform != null)
                {
                    ComputeSpatialTargetPose(out var targetPosition, out var targetRotation, out var targetScale);
                    transform.position = targetPosition;
                    transform.rotation = targetRotation;
                    _canvas.transform.localScale = Vector3.one * targetScale;
                }
                else
                {
                    _canvas.transform.localScale = Vector3.one * _spatialBaseScale;
                }
            }
            else
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                if (_autoAttachToCamera && _cameraTransform != null)
                {
                    transform.SetParent(_cameraTransform);
                }
            }
        }

        private void LateUpdate()
        {
            if (!_isSpatial)
            {
                return;
            }

            UpdateActiveCamera();

            if (_cameraTransform == null)
            {
                return;
            }

            ComputeSpatialTargetPose(out var targetPosition, out var targetRotation, out var targetScale);

            float currentDistSqr = (transform.position - _cameraTransform.position).sqrMagnitude;
            float targetDistSqr = (targetPosition - _cameraTransform.position).sqrMagnitude;
            float effectiveSpeed = targetDistSqr < currentDistSqr ? _followSpeed * 3f : _followSpeed;
            float t = Mathf.Clamp01(Time.deltaTime * effectiveSpeed);

            transform.position = Vector3.Lerp(transform.position, targetPosition, t);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, t);
            if (_canvas != null)
            {
                _canvas.transform.localScale = Vector3.Lerp(
                    _canvas.transform.localScale,
                    Vector3.one * targetScale,
                    t);
            }
        }

        private void ComputeSpatialTargetPose(out Vector3 targetPosition, out Quaternion targetRotation, out float targetScale)
        {
            Vector3 nominalOffset = _cameraTransform.forward * _spatialDistance -
                                    _cameraTransform.up * _spatialVerticalOffset;
            float nominalDistance = nominalOffset.magnitude;
            Vector3 rayDir = nominalDistance > 0.0001f ? nominalOffset / nominalDistance : _cameraTransform.forward;

            float panelWidthPx = _panelRectTransform != null && _panelRectTransform.rect.width > 1f
                ? _panelRectTransform.rect.width
                : 800f;
            float halfWidthAtNominal = panelWidthPx * _spatialBaseScale * 0.5f;

            float actualDistance = ComputeOcclusionSafeDistance(
                _cameraTransform.position,
                rayDir,
                _cameraTransform.right,
                nominalDistance,
                halfWidthAtNominal,
                _spatialMinDistance,
                _spatialOcclusionClearance,
                _spatialOcclusionMask);

            targetPosition = _cameraTransform.position + rayDir * actualDistance;
            targetRotation = Quaternion.LookRotation(rayDir, Vector3.up);
            float scaleRatio = nominalDistance > 0.0001f ? (actualDistance / nominalDistance) : 1f;
            targetScale = _spatialBaseScale * scaleRatio;
        }

        /// <summary>
        /// Casts along the center and horizontal edges of the caption panel against the spatial-map
        /// occlusion layer mask and pulls the caption closer if a surface lies within nominal distance.
        /// </summary>
        public static float ComputeOcclusionSafeDistance(
            Vector3 origin,
            Vector3 rayDirection,
            Vector3 cameraRight,
            float nominalDistance,
            float halfPanelWidthAtNominal,
            float minDistance,
            float clearance,
            int occlusionLayerMask)
        {
            if (nominalDistance <= 0f || rayDirection.sqrMagnitude <= 1e-6f)
            {
                return Mathf.Max(0f, nominalDistance);
            }

            if (occlusionLayerMask == 0)
            {
                return nominalDistance;
            }

            Vector3 dir = rayDirection.normalized;
            float safeClearance = Mathf.Max(0f, clearance);
            float maxCastDistance = nominalDistance + safeClearance;
            float nearestHit = float.PositiveInfinity;

            if (Physics.SphereCast(origin, 0.04f, dir, out var centerHit, maxCastDistance, occlusionLayerMask, QueryTriggerInteraction.Ignore))
            {
                float centerProjectedDist = Vector3.Dot(centerHit.point - origin, dir);
                if (centerProjectedDist > 0f)
                {
                    nearestHit = Mathf.Min(nearestHit, centerProjectedDist);
                }
            }

            if (halfPanelWidthAtNominal > 0.001f && cameraRight.sqrMagnitude > 1e-6f)
            {
                Vector3 right = cameraRight.normalized;
                for (int i = -1; i <= 1; i += 2)
                {
                    Vector3 edgeOffset = dir * nominalDistance + right * (i * halfPanelWidthAtNominal);
                    float edgeDist = edgeOffset.magnitude;
                    Vector3 edgeDir = edgeOffset / edgeDist;
                    if (Physics.Raycast(origin, edgeDir, out var edgeHit, edgeDist + safeClearance, occlusionLayerMask, QueryTriggerInteraction.Ignore))
                    {
                        float projectedDist = Vector3.Dot(edgeHit.point - origin, dir);
                        if (projectedDist > 0f)
                        {
                            nearestHit = Mathf.Min(nearestHit, projectedDist);
                        }
                    }
                }
            }

            if (float.IsPositiveInfinity(nearestHit))
            {
                return nominalDistance;
            }

            return Mathf.Clamp(nearestHit - safeClearance, Mathf.Min(minDistance, nominalDistance), nominalDistance);
        }

        private void UpdateActiveCamera()
        {
            if (_cameraTransform == null || !_cameraTransform.gameObject.activeInHierarchy)
            {
                _cameraTransform = RootObject.Instance?.BaseCamera?.transform ?? Camera.main?.transform;
            }
        }

        /// <summary>
        /// Displays a caption with optional speaker attribution for a specified duration in seconds.
        /// If captions are disabled in UserSettings, this call is ignored.
        /// </summary>
        /// <param name="text">The text content to display.</param>
        /// <param name="duration">Duration in seconds to keep the caption visible.</param>
        /// <param name="speaker">Optional speaker name to prefix.</param>
        public void ShowCaption(string text, float duration = 5f, string speaker = null)
        {
            if (!LearningExperienceEngine.UserSettings.showCaptions)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            if (_captionText == null)
            {
                Debug.LogError("[CaptionManager] CaptionText reference is not assigned on the view prefab.");
                return;
            }

            string formattedText = !string.IsNullOrEmpty(speaker)
                ? $"<b>{speaker}:</b> {text.Trim()}"
                : text.Trim();

            _captionText.text = formattedText;

            if (_isSpatial && _canvasGroup != null && _canvasGroup.alpha <= 0.01f)
            {
                UpdateActiveCamera();
                if (_cameraTransform != null)
                {
                    ComputeSpatialTargetPose(out var targetPosition, out var targetRotation, out var targetScale);
                    transform.position = targetPosition;
                    transform.rotation = targetRotation;
                    if (_canvas != null)
                    {
                        _canvas.transform.localScale = Vector3.one * targetScale;
                    }
                }
            }

            if (_displayCoroutine != null)
            {
                StopCoroutine(_displayCoroutine);
            }

            _displayCoroutine = StartCoroutine(DisplayCaptionRoutine(Mathf.Max(1.0f, duration)));
        }

        /// <summary>
        /// Hides the active caption with a smooth fade.
        /// </summary>
        public void HideCaption()
        {
            if (_displayCoroutine != null)
            {
                StopCoroutine(_displayCoroutine);
                _displayCoroutine = null;
            }

            FadeTo(0f);
        }

        /// <summary>
        /// Clears text and immediately hides caption.
        /// </summary>
        public void Clear()
        {
            HideImmediately();
            if (_captionText != null)
            {
                _captionText.text = string.Empty;
            }
        }

        private void OnCaptionsSettingChanged(bool enabled)
        {
            if (!enabled)
            {
                HideImmediately();
            }
        }

        private IEnumerator DisplayCaptionRoutine(float duration)
        {
            FadeTo(1f);
            yield return new WaitForSeconds(duration);
            FadeTo(0f);
            _displayCoroutine = null;
        }

        private void FadeTo(float targetAlpha)
        {
            if (_canvasGroup == null) return;

            if (_fadeCoroutine != null)
            {
                StopCoroutine(_fadeCoroutine);
            }

            _fadeCoroutine = StartCoroutine(FadeRoutine(targetAlpha, _fadeDuration));
        }

        private IEnumerator FadeRoutine(float targetAlpha, float duration)
        {
            float startAlpha = _canvasGroup.alpha;
            float elapsed = 0f;

            if (duration <= 0.001f)
            {
                _canvasGroup.alpha = targetAlpha;
                yield break;
            }

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                _canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, elapsed / duration);
                yield return null;
            }

            _canvasGroup.alpha = targetAlpha;
            _fadeCoroutine = null;
        }

        private void HideImmediately()
        {
            if (_displayCoroutine != null)
            {
                StopCoroutine(_displayCoroutine);
                _displayCoroutine = null;
            }

            if (_fadeCoroutine != null)
            {
                StopCoroutine(_fadeCoroutine);
                _fadeCoroutine = null;
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
            }
        }
    }
}
