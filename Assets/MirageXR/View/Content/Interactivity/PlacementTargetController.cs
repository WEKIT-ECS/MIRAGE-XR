using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.DataModel;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace MirageXR.View
{
    public readonly struct PlacementEvaluationResult
    {
        public readonly bool IsCorrect;
        public readonly float PositionErrorMeters;
        public readonly float OrientationErrorDegrees;

        public PlacementEvaluationResult(bool isCorrect, float positionErrorMeters, float orientationErrorDegrees)
        {
            IsCorrect = isCorrect;
            PositionErrorMeters = positionErrorMeters;
            OrientationErrorDegrees = orientationErrorDegrees;
        }
    }

    public class PlacementTargetController : MonoBehaviour
    {
        private static readonly Color GhostNormalColor = new Color(0.25f, 0.72f, 1f, 0.35f);
        private static readonly Color GhostValidColor = new Color(0.22f, 0.88f, 0.45f, 0.5f);

        private ModelContentView _owner;
        private Content<ModelContentData> _content;
        private GameObject _ghostTarget;
        private Material _ghostMaterial;
        private LineRenderer _guidingLine;
        private XRGrabInteractable _ghostGrab;
        private XRGeneralGrabTransformer _ghostTransformer;
        private bool _isDragging;

        public static PlacementEvaluationResult EvaluatePlacement(
            Vector3 currentLocalPos,
            Quaternion currentLocalRot,
            PlacementTargetData target)
        {
            if (target == null || target.TargetLocation == null)
            {
                return new PlacementEvaluationResult(false, float.MaxValue, float.MaxValue);
            }

            float posErr = Vector3.Distance(currentLocalPos, target.TargetLocation.Position);
            float tolPos = Mathf.Max(0.01f, target.PositionToleranceMeters);
            float rotErr = Quaternion.Angle(currentLocalRot, Quaternion.Euler(target.TargetLocation.Rotation));
            bool posOk = posErr <= tolPos;
            bool rotOk = !target.OrientationToleranceDegrees.HasValue || rotErr <= Mathf.Max(0.1f, target.OrientationToleranceDegrees.Value);

            return new PlacementEvaluationResult(posOk && rotOk, posErr, rotErr);
        }

        public void Initialize(ModelContentView owner, Content<ModelContentData> content, Transform modelVisualRoot)
        {
            _owner = owner;
            _content = content;

            if (_owner != null)
            {
                _owner.OnManipulationStartedEvent.RemoveListener(OnModelDragStarted);
                _owner.OnManipulationEvent.RemoveListener(OnModelDragging);
                _owner.OnManipulationEndedEvent.RemoveListener(OnModelDragEnded);
                _owner.OnManipulationStartedEvent.AddListener(OnModelDragStarted);
                _owner.OnManipulationEvent.AddListener(OnModelDragging);
                _owner.OnManipulationEndedEvent.AddListener(OnModelDragEnded);
            }

            if (RootObject.Instance?.LEE?.ActivityManager != null)
            {
                RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged -= OnEditorModeChanged;
                RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged += OnEditorModeChanged;
            }

            var target = _content?.ContentData?.PlacementTarget;
            if (target == null || !target.Enabled)
            {
                DestroyGuides();
                return;
            }

            if (target.TargetLocation == null)
            {
                target.TargetLocation = new Location
                {
                    Position = _content.Location.Position + new Vector3(0.25f, 0f, 0f),
                    Rotation = _content.Location.Rotation,
                    Scale = _content.Location.Scale
                };
            }

            EnsureGhostTarget(modelVisualRoot, target);
            EnsureGuidingLine(target);
            RefreshModeVisibility();
        }

        private void OnEditorModeChanged(bool _)
        {
            RefreshModeVisibility();
        }

        private void EnsureGhostTarget(Transform modelVisualRoot, PlacementTargetData target)
        {
            if (_ghostTarget != null)
            {
                UpdateGhostPose(target.TargetLocation);
                return;
            }

            var parent = transform.parent;
            _ghostTarget = new GameObject($"GhostTarget_{_content.Id}");
            if (parent != null)
            {
                _ghostTarget.transform.SetParent(parent, false);
            }

            // PolySpatial-safe URP Lit/Unlit Transparent material.
            var shader = Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Universal Render Pipeline/Lit")
                         ?? Shader.Find("Standard");
            _ghostMaterial = shader != null ? new Material(shader) : null;
            if (_ghostMaterial != null)
            {
                ConfigureTransparentMaterial(_ghostMaterial, GhostNormalColor);
            }

            var clonesAdded = 0;
            if (modelVisualRoot != null)
            {
                var filters = modelVisualRoot.GetComponentsInChildren<MeshFilter>(true);
                foreach (var mf in filters)
                {
                    if (mf == null || mf.sharedMesh == null) continue;
                    var childGo = new GameObject($"GhostMesh_{clonesAdded}");
                    childGo.transform.SetParent(_ghostTarget.transform, false);
                    childGo.transform.localPosition = modelVisualRoot.InverseTransformPoint(mf.transform.position);
                    childGo.transform.localRotation = Quaternion.Inverse(modelVisualRoot.rotation) * mf.transform.rotation;
                    childGo.transform.localScale = mf.transform.lossyScale;

                    var newMf = childGo.AddComponent<MeshFilter>();
                    newMf.sharedMesh = mf.sharedMesh;
                    var newMr = childGo.AddComponent<MeshRenderer>();
                    if (_ghostMaterial != null)
                    {
                        newMr.sharedMaterial = _ghostMaterial;
                    }
                    clonesAdded++;
                }
            }

            if (clonesAdded == 0)
            {
                var fallback = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(fallback.GetComponent<Collider>());
                fallback.transform.SetParent(_ghostTarget.transform, false);
                fallback.transform.localScale = Vector3.one * 0.2f;
                var mr = fallback.GetComponent<MeshRenderer>();
                if (_ghostMaterial != null && mr != null)
                {
                    mr.sharedMaterial = _ghostMaterial;
                }
            }

            var box = _ghostTarget.AddComponent<BoxCollider>();
            box.size = Vector3.one * 0.25f;
            var rb = _ghostTarget.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            _ghostTransformer = _ghostTarget.AddComponent<XRGeneralGrabTransformer>();
            _ghostTransformer.allowTwoHandedScaling = false;

            _ghostGrab = _ghostTarget.AddComponent<XRGrabInteractable>();
            _ghostGrab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            _ghostGrab.throwOnDetach = false;
            _ghostGrab.selectExited.AddListener(_ => CommitGhostTargetLocation());

            UpdateGhostPose(target.TargetLocation);
        }

        private void EnsureGuidingLine(PlacementTargetData target)
        {
            if (!target.ShowGuidingLine)
            {
                if (_guidingLine != null)
                {
                    Destroy(_guidingLine.gameObject);
                    _guidingLine = null;
                }
                return;
            }

            if (_guidingLine == null)
            {
                var lineGo = new GameObject("GuidingLine");
                lineGo.transform.SetParent(transform, false);
                _guidingLine = lineGo.AddComponent<LineRenderer>();
                _guidingLine.positionCount = 2;
                _guidingLine.startWidth = 0.006f;
                _guidingLine.endWidth = 0.006f;
                _guidingLine.useWorldSpace = true;
                var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
                if (shader != null)
                {
                    _guidingLine.material = new Material(shader) { color = GhostNormalColor };
                }
                _guidingLine.startColor = GhostNormalColor;
                _guidingLine.endColor = GhostNormalColor;
            }
        }

        private void RefreshModeVisibility()
        {
            var target = _content?.ContentData?.PlacementTarget;
            if (target == null || !target.Enabled)
            {
                if (_ghostTarget != null) _ghostTarget.SetActive(false);
                if (_guidingLine != null) _guidingLine.gameObject.SetActive(false);
                return;
            }

            bool isEditor = RootObject.Instance?.LEE?.ActivityManager?.IsEditorMode ?? false;
            if (_ghostTarget != null)
            {
                _ghostTarget.SetActive(isEditor || target.ShowGhostTarget);
            }
            if (_ghostGrab != null) _ghostGrab.enabled = isEditor;
            if (_ghostTransformer != null) _ghostTransformer.enabled = isEditor;
            if (_guidingLine != null) _guidingLine.gameObject.SetActive(target.ShowGuidingLine);
        }

        private void UpdateGhostPose(Location loc)
        {
            if (_ghostTarget == null || loc == null) return;
            _ghostTarget.transform.SetLocalPositionAndRotation(loc.Position, Quaternion.Euler(loc.Rotation));
            _ghostTarget.transform.localScale = loc.Scale == Vector3.zero ? Vector3.one : loc.Scale;
        }

        private void CommitGhostTargetLocation()
        {
            // Commit ONLY on drag-end to keep LXR's server-side diff/undo stack clean (#368).
            if (_content?.ContentData?.PlacementTarget == null || _ghostTarget == null)
            {
                return;
            }

            _content.ContentData.PlacementTarget.TargetLocation = new Location
            {
                Position = _ghostTarget.transform.localPosition,
                Rotation = _ghostTarget.transform.localEulerAngles,
                Scale = _ghostTarget.transform.localScale
            };
            RootObject.Instance?.LEE?.ContentManager?.UpdateContent(_content);
        }

        private void OnModelDragStarted(Transform _)
        {
            _isDragging = true;
        }

        private void OnModelDragging(Transform modelTransform)
        {
            if (!_isDragging || _ghostMaterial == null) return;
            bool isEditor = RootObject.Instance?.LEE?.ActivityManager?.IsEditorMode ?? false;
            if (isEditor) return;

            var eval = EvaluatePlacement(modelTransform.localPosition, modelTransform.localRotation, _content?.ContentData?.PlacementTarget);
            SetMaterialColor(_ghostMaterial, eval.IsCorrect ? GhostValidColor : GhostNormalColor);
        }

        private void OnModelDragEnded(Transform modelTransform)
        {
            _isDragging = false;
            bool isEditor = RootObject.Instance?.LEE?.ActivityManager?.IsEditorMode ?? false;
            if (isEditor) return;

            var target = _content?.ContentData?.PlacementTarget;
            if (target == null || !target.Enabled) return;

            var eval = EvaluatePlacement(modelTransform.localPosition, modelTransform.localRotation, target);
            var stepId = RootObject.Instance?.LEE?.StepManager?.CurrentStep?.Id ?? System.Guid.Empty;
            var interactionCtrl = GetComponent<ContentInteractionController>();
            var bus = RootObject.Instance?.LEE?.InteractionEventBus;

            if (eval.IsCorrect)
            {
                SetMaterialColor(_ghostMaterial, GhostValidColor);
                if (target.SnapOnCorrect && target.TargetLocation != null)
                {
                    modelTransform.SetLocalPositionAndRotation(target.TargetLocation.Position, Quaternion.Euler(target.TargetLocation.Rotation));
                }

                bool locked = !target.Dismountable;
                if (locked && _owner != null)
                {
                    _owner.SetPlayModeInteraction(false, _owner.PlayModeTapEnabled, true);
                }

                var snappedLoc = new Location
                {
                    Position = modelTransform.localPosition,
                    Rotation = modelTransform.localEulerAngles,
                    Scale = modelTransform.localScale,
                    IsLocked = locked
                };

                bus?.NotifyPlacementStateChangedAsync(stepId, _content.Id, true, locked, snappedLoc).Forget();
                interactionCtrl?.FireLocalTrigger(TriggerType.PlacedCorrect, target.CorrectEventName);
            }
            else
            {
                SetMaterialColor(_ghostMaterial, GhostNormalColor);
                if (target.ReturnToStartOnIncorrect && _content.Location != null)
                {
                    modelTransform.SetLocalPositionAndRotation(_content.Location.Position, Quaternion.Euler(_content.Location.Rotation));
                }

                interactionCtrl?.FireLocalTrigger(TriggerType.PlacedIncorrect, target.IncorrectEventName);
            }
        }

        private void LateUpdate()
        {
            if (_guidingLine != null && _guidingLine.gameObject.activeInHierarchy && _ghostTarget != null)
            {
                _guidingLine.SetPosition(0, transform.position);
                _guidingLine.SetPosition(1, _ghostTarget.transform.position);
            }
        }

        private static void ConfigureTransparentMaterial(Material mat, Color color)
        {
            SetMaterialColor(mat, color);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.renderQueue = 3000;
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        }

        private static void SetMaterialColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        }

        private void DestroyGuides()
        {
            if (_ghostTarget != null)
            {
                Destroy(_ghostTarget);
                _ghostTarget = null;
            }
            if (_guidingLine != null)
            {
                Destroy(_guidingLine.gameObject);
                _guidingLine = null;
            }
            if (_ghostMaterial != null)
            {
                Destroy(_ghostMaterial);
                _ghostMaterial = null;
            }
        }

        private void OnDestroy()
        {
            if (_owner != null)
            {
                _owner.OnManipulationStartedEvent.RemoveListener(OnModelDragStarted);
                _owner.OnManipulationEvent.RemoveListener(OnModelDragging);
                _owner.OnManipulationEndedEvent.RemoveListener(OnModelDragEnded);
            }
            if (RootObject.Instance?.LEE?.ActivityManager != null)
            {
                RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged -= OnEditorModeChanged;
            }
            DestroyGuides();
        }
    }
}
