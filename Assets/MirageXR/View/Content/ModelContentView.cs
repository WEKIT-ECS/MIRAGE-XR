using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Utilities;

using MirageXR;
using Unity.PolySpatial;

namespace MirageXR.View
{
    public class ModelContentView : ContentView
    {
        public Guid Id => Content?.Id ?? Guid.Empty;
        private static ISketchfabManager sketchfabManager => RootObject.Instance.LEE.SketchfabManager;
        private GltfModelController _model;
        private PlacementTargetController _placementTargetController;
        private GameObject _primitiveFallback;
        private CancellationToken _cancellationToken;

        public override InteractionCapabilities GetInteractionCapabilities()
        {
            var animNames = Array.Empty<string>();
            if (_model?.AnimationClips is { Length: > 0 } clips)
            {
                animNames = new string[clips.Length];
                for (int i = 0; i < clips.Length; i++)
                {
                    animNames[i] = clips[i] != null ? clips[i].name : string.Empty;
                }
            }

            return new InteractionCapabilities
            {
                SupportedTriggers = new[]
                {
                    TriggerType.Tap,
                    TriggerType.Grab,
                    TriggerType.Release,
                    TriggerType.PlacedCorrect,
                    TriggerType.PlacedIncorrect,
                    TriggerType.Proximity,
                    TriggerType.CameraCollision,
                    TriggerType.CollisionWithOtherObject,
                    TriggerType.Event
                },
                SupportedReactions = new[]
                {
                    ReactionType.SetVisibility,
                    ReactionType.PlayAnimation,
                    ReactionType.Highlight,
                    ReactionType.EmitEvent,
                    ReactionType.JumpToStep,
                    ReactionType.JumpToActivity,
                    ReactionType.InjectAiPrompt
                },
                SupportsPlacementTarget = true,
                SupportsVisibleOnStepStart = true,
                SupportsPlayOnStepStart = true,
                AvailableAnimationNames = animNames
            };
        }

        public override async UniTask ExecuteReactionAsync(LearningExperienceEngine.DataModel.Trigger rule, InteractionEventEnvelope evt, CancellationToken ct = default)
        {
            if (rule == null) return;
            if (rule.ReactionType == ReactionType.PlayAnimation)
            {
                PlayAnimationByName(rule.OutputEventParameterValue);
                return;
            }
            await base.ExecuteReactionAsync(rule, evt, ct);
        }

        public bool PlayAnimationByName(string clipName)
        {
            if (_model?.AnimationClips == null || _model.AnimationClips.Length == 0)
            {
                return false;
            }
            AnimationClip target = null;
            if (!string.IsNullOrWhiteSpace(clipName))
            {
                foreach (var c in _model.AnimationClips)
                {
                    if (c != null && string.Equals(c.name, clipName.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        target = c;
                        break;
                    }
                }
            }
            target ??= _model.AnimationClips[0];
            if (target == null) return false;
            _model.PlayAnimationClip(target, WrapMode.Once);
            return true;
        }

        public override void ApplyInitialVisibilityForMode(bool isEditorMode)
        {
            base.ApplyInitialVisibilityForMode(isEditorMode);
            if (Content is Content<ModelContentData> modelContent && modelContent.ContentData?.PrimitiveShape != PrimitiveShape.None)
            {
                bool hideMesh = !isEditorMode && modelContent.ContentData.InvisibleInPlayMode;
                if (_primitiveFallback != null && _primitiveFallback.TryGetComponent<Renderer>(out var r))
                {
                    r.enabled = !hideMesh;
                }
            }
        }
            
        protected override async UniTask InitializeContentAsync(Content content)
        {
            await base.InitializeContentAsync(content);
            _cancellationToken = transform.GetCancellationTokenOnDestroy();

            if (content is Content<ModelContentData> modeContent)
            {
                Initialized = await InitializeContentAsync(modeContent);
            }
            else
            {
                AppLog.LogError("content is not a Content<ImageContentData>");
            }
        }

        private async UniTask<bool> InitializeContentAsync(Content<ModelContentData> content)
        {
            bool ok;
            if (content.ContentData.PrimitiveShape != PrimitiveShape.None && string.IsNullOrWhiteSpace(content.ContentData.ModelUid) && content.ContentData.LibraryModel == null)
            {
                ok = InitializePrimitiveZone(content);
            }
            else if (content.ContentData.IsLibraryModel)
            {
                ok = await InitializeLibraryModelAsync(content);
            }
            else
            {
                ok = await InitializeModelAsync(content);
            }

            if (ok)
            {
                EnsurePlacementTarget(content);
            }
            return ok;
        }

        private bool InitializePrimitiveZone(Content<ModelContentData> content)
        {
            if (_primitiveFallback != null)
            {
                Destroy(_primitiveFallback);
            }
            var unityPrimitive = content.ContentData.PrimitiveShape switch
            {
                PrimitiveShape.Sphere => PrimitiveType.Sphere,
                PrimitiveShape.Quad => PrimitiveType.Quad,
                _ => PrimitiveType.Cube
            };
            _primitiveFallback = GameObject.CreatePrimitive(unityPrimitive);
            _primitiveFallback.name = $"PrimitiveZone_{content.ContentData.PrimitiveShape}";
            _primitiveFallback.transform.SetParent(transform, false);
            var primCol = _primitiveFallback.GetComponent<Collider>();
            if (primCol != null) Destroy(primCol);
            var mr = _primitiveFallback.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
                if (shader != null)
                {
                    var mat = new Material(shader);
                    var col = new Color(0.3f, 0.7f, 1f, 0.25f);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
                    mat.renderQueue = 3000;
                    mr.sharedMaterial = mat;
                }
            }
            return true;
        }

        private void EnsurePlacementTarget(Content<ModelContentData> content)
        {
            if (content?.ContentData?.PlacementTarget?.Enabled == true)
            {
                if (_placementTargetController == null)
                {
                    _placementTargetController = gameObject.GetComponent<PlacementTargetController>() ?? gameObject.AddComponent<PlacementTargetController>();
                }
                _placementTargetController.Initialize(this, content, _model != null ? _model.transform : (_primitiveFallback != null ? _primitiveFallback.transform : null));
            }
            else if (_placementTargetController != null)
            {
                _placementTargetController.Initialize(this, content, null);
            }
            GetComponent<ContentInteractionController>()?.RefreshBindings();
        }

        protected override void InitializeBoxCollider()
        {
            if (!Initialized)
            {
                return;
            }

            BoxCollider = gameObject.GetComponent<BoxCollider>();
            if (!BoxCollider)
            {
                BoxCollider = gameObject.AddComponent<BoxCollider>();
            }

            var bounds = GetModelRendererBounds();
            BoxCollider.size = bounds.size;
            BoxCollider.center = bounds.center;
        }

        protected override async UniTask OnContentUpdatedAsync(Content content)
        {
            if (content is not Content<ModelContentData> newModelContent || Content is not Content<ModelContentData> oldModelContent)
            {
                return;
            }

            if (newModelContent.ContentData.ModelUid != oldModelContent.ContentData.ModelUid)
            {
                if (_model != null)
                {
                    Destroy(_model.gameObject);
                }
                Initialized = false;
                Initialized = await InitializeContentAsync(newModelContent);
                if (Initialized)
                {
                    InitializeBoxCollider();
                }
            }
            else if (_model != null)
            {
               _model.UpdateView(newModelContent.ContentData.ResetPosition, newModelContent.ContentData.FitToScreen, newModelContent.ContentData.Scale);
               InitializeBoxCollider();
            }

            await base.OnContentUpdatedAsync(content);
            EnsurePlacementTarget(newModelContent);
        }

        private Bounds GetModelRendererBounds()
        {
            if (_model == null)
            {
                return new Bounds(Vector3.zero, Vector3.one);
            }

            var renderers = _model.GetComponentsInChildren<Renderer>();
            var first = true;
            var bounds = new Bounds(Vector3.zero, Vector3.zero);

            foreach (var renderer in renderers)
            {
                if (ShouldSkipBoundsRenderer(renderer))
                {
                    continue;
                }

                if (TryGetRendererLocalBounds(renderer, out var rendererBounds))
                {
                    EncapsulateTransformedBounds(ref bounds, ref first, rendererBounds, renderer.transform.localToWorldMatrix);
                }
                else
                {
                    EncapsulateWorldBounds(ref bounds, ref first, renderer.bounds);
                }
            }

            return first ? new Bounds(Vector3.zero, Vector3.one) : bounds;
        }

        private static bool ShouldSkipBoundsRenderer(Renderer renderer)
        {
            if (renderer.GetComponent<LineRenderer>() != null)
            {
                return true;
            }
            if (renderer.GetComponent<ParticleSystem>() != null)
            {
                return true;
            }
            return renderer.GetComponentInParent<BoundingBoxHandle>() != null;
        }

        private static bool TryGetRendererLocalBounds(Renderer renderer, out Bounds bounds)
        {
            if (renderer is SkinnedMeshRenderer skinnedMeshRenderer)
            {
                bounds = skinnedMeshRenderer.localBounds;
                return true;
            }
            
            var meshFilter = renderer.GetComponent<MeshFilter>();
            if (meshFilter != null && meshFilter.sharedMesh != null)
            {
                bounds = meshFilter.sharedMesh.bounds;
                return true;
            }

            bounds = new Bounds();
            return false;
        }

        private void EncapsulateTransformedBounds(ref Bounds bounds, ref bool first, Bounds sourceBounds, Matrix4x4 localToWorld)
        {
            var min = sourceBounds.min;
            var max = sourceBounds.max;

            EncapsulatePoint(ref bounds, ref first, localToWorld.MultiplyPoint3x4(new Vector3(min.x, min.y, min.z)));
            EncapsulatePoint(ref bounds, ref first, localToWorld.MultiplyPoint3x4(new Vector3(min.x, min.y, max.z)));
            EncapsulatePoint(ref bounds, ref first, localToWorld.MultiplyPoint3x4(new Vector3(min.x, max.y, min.z)));
            EncapsulatePoint(ref bounds, ref first, localToWorld.MultiplyPoint3x4(new Vector3(min.x, max.y, max.z)));
            EncapsulatePoint(ref bounds, ref first, localToWorld.MultiplyPoint3x4(new Vector3(max.x, min.y, min.z)));
            EncapsulatePoint(ref bounds, ref first, localToWorld.MultiplyPoint3x4(new Vector3(max.x, min.y, max.z)));
            EncapsulatePoint(ref bounds, ref first, localToWorld.MultiplyPoint3x4(new Vector3(max.x, max.y, min.z)));
            EncapsulatePoint(ref bounds, ref first, localToWorld.MultiplyPoint3x4(new Vector3(max.x, max.y, max.z)));
        }

        private void EncapsulateWorldBounds(ref Bounds bounds, ref bool first, Bounds worldBounds)
        {
            var min = worldBounds.min;
            var max = worldBounds.max;

            EncapsulatePoint(ref bounds, ref first, new Vector3(min.x, min.y, min.z));
            EncapsulatePoint(ref bounds, ref first, new Vector3(min.x, min.y, max.z));
            EncapsulatePoint(ref bounds, ref first, new Vector3(min.x, max.y, min.z));
            EncapsulatePoint(ref bounds, ref first, new Vector3(min.x, max.y, max.z));
            EncapsulatePoint(ref bounds, ref first, new Vector3(max.x, min.y, min.z));
            EncapsulatePoint(ref bounds, ref first, new Vector3(max.x, min.y, max.z));
            EncapsulatePoint(ref bounds, ref first, new Vector3(max.x, max.y, min.z));
            EncapsulatePoint(ref bounds, ref first, new Vector3(max.x, max.y, max.z));
        }

        private void EncapsulatePoint(ref Bounds bounds, ref bool first, Vector3 worldPoint)
        {
            var localPoint = transform.InverseTransformPoint(worldPoint);
            if (first)
            {
                bounds = new Bounds(localPoint, Vector3.zero);
                first = false;
            }
            else
            {
                bounds.Encapsulate(localPoint);
            }
        }

        public override async UniTask PlayAsync()
        {
            await base.PlayAsync();

            if (_model == null || (Content != null && !Content.PlayOnStepStart))
            {
                return;
            }

            var animationClips = _model.AnimationClips;
            if (animationClips is { Length: > 0 })
            {
                _model.PlayAnimationClip(animationClips[0], WrapMode.Loop);
            }
        }

        private async UniTask<bool> InitializeModelAsync(Content<ModelContentData> content)
        {
            if (content.ContentData.ModelUid == null)
            {
                AppLog.LogError("ModelContentData.Model is null");
                return false;
            }

            var activityId = RootObject.Instance.ViewManager.ActivityView.ActivityId;
            var sketchfabManager = RootObject.Instance.LEE.SketchfabManager;
            if (!sketchfabManager.IsModelCached(content.ContentData.ModelUid))
            {
                var result = await sketchfabManager.TryCacheModelFromServerUntilSuccessAsync(activityId, content.ContentData.ModelUid, _cancellationToken);
                if (this == null || _cancellationToken.IsCancellationRequested)
                {
                    return false;
                }
                if (!result)
                {
                    AppLog.LogError($"model {content.ContentData.ModelUid} doesn't cached");
                    return false;
                }
            }
            _model = await sketchfabManager.LoadCachedModelAsync(content.ContentData.ModelUid, transform, _cancellationToken);

            if (this == null || _cancellationToken.IsCancellationRequested)
            {
                if (_model != null)
                {
                    Destroy(_model.gameObject);
                    _model = null;
                }
                return false;
            }

            if (_model is null)
            {
                AppLog.LogError($"Can't load model with id {content.ContentData.ModelUid}");
                return false;
            }

            _model.UpdateView(content.ContentData.ResetPosition, content.ContentData.FitToScreen, content.ContentData.Scale);

            // Capture initial local rotation (e.g. loader validation)
            Quaternion initialChildRotation = _model.transform.localRotation;
            
            // Add Custom Bounding Box
            var bb = _model.gameObject.AddComponent<SimpleBoundingBox>();
            bb.Target = _model.transform;
            bb.Setup(content.Id.ToString());

            if (_model.GetComponent<VisionOSHoverEffect>() == null)
            {
                _model.gameObject.AddComponent<VisionOSHoverEffect>();
            }

            bb.OnScaleEnded += scale =>
            {
                // We use the first component as uniform scale
                float newScale = scale.x;
                
                content.ContentData.Scale = newScale;
                content.ContentData.FitToScreen = false;
                content.ContentData.ResetPosition = false;

                InitializeBoxCollider();
                CommitModelTransformUpdate(content, newScale);
            };
            
            bb.OnRotationEnded += rotation =>
            {
                // Apply rotation to Parent (this object) s.t. Parent * InitialChild = TargetRotation
                // Parent = Target * Inverse(InitialChild)
                transform.rotation = rotation * Quaternion.Inverse(initialChildRotation);
                
                // Reset Child to its initial local rotation (preserving loader fix)
                _model.transform.localRotation = initialChildRotation;
                
                content.Location.Position = transform.localPosition;
                content.Location.Rotation = transform.localEulerAngles;
                content.Location.Scale = transform.localScale;
                
                content.ContentData.FitToScreen = false;
                content.ContentData.ResetPosition = false;

                InitializeBoxCollider();
                CommitModelTransformUpdate(content, content.ContentData.Scale);
            };

            var gridManager = RootObject.Instance?.GridManager;
            if (gridManager != null)
            {
                bb.ScaleStarted.AddListener(() => gridManager.onScaleStarted?.Invoke(gameObject));
                bb.ScaleStopped.AddListener(() => gridManager.onScaleStopped?.Invoke(gameObject));
                bb.RotateStarted.AddListener(() => gridManager.onRotateStarted?.Invoke(gameObject));
                bb.RotateStopped.AddListener(() => gridManager.onRotateStopped?.Invoke(gameObject));
            }

            return true;
        }

        private async UniTask<bool> InitializeLibraryModelAsync(Content<ModelContentData> content)
        {
            if (content.ContentData.LibraryModel == null)
            {
                AppLog.LogError("ModelContentData.LibraryModel is null");
                return false;
            }

            var prefabName = $"Library/{content.ContentData.LibraryModel.Catalog}/{content.ContentData.LibraryModel.ModelName}";
            var prefab = await Addressables.LoadAssetAsync<GameObject>(prefabName).Task;
            if (this == null || _cancellationToken.IsCancellationRequested || prefab == null)
            {
                return false;
            }
            var item = Instantiate(prefab, transform);
            _model = item.AddComponent<GltfModelController>();
            
            // Capture initial
            Quaternion initialChildRotation = _model.transform.localRotation;
            
            // Add Custom Bounding Box
            var bb = item.AddComponent<SimpleBoundingBox>();
            bb.Target = item.transform;
            bb.Setup(content.Id.ToString());
            bb.OnScaleEnded += scale =>
            {
                // We use the first component as uniform scale
                float newScale = scale.x;
                
                content.ContentData.Scale = newScale;
                content.ContentData.FitToScreen = false;
                content.ContentData.ResetPosition = false;

                InitializeBoxCollider();
                CommitModelTransformUpdate(content, newScale);
            };

            bb.OnRotationEnded += rotation =>
            {
                transform.rotation = rotation * Quaternion.Inverse(initialChildRotation);
                item.transform.localRotation = initialChildRotation;

                content.Location.Position = transform.localPosition;
                content.Location.Rotation = transform.localEulerAngles;
                content.Location.Scale = transform.localScale;
                
                content.ContentData.FitToScreen = false;
                content.ContentData.ResetPosition = false;

                InitializeBoxCollider();
                CommitModelTransformUpdate(content, content.ContentData.Scale);
            };

            var gridManager = RootObject.Instance?.GridManager;
            if (gridManager != null)
            {
                bb.ScaleStarted.AddListener(() => gridManager.onScaleStarted?.Invoke(gameObject));
                bb.ScaleStopped.AddListener(() => gridManager.onScaleStopped?.Invoke(gameObject));
                bb.RotateStarted.AddListener(() => gridManager.onRotateStarted?.Invoke(gameObject));
                bb.RotateStopped.AddListener(() => gridManager.onRotateStopped?.Invoke(gameObject));
            }

            return true;
        }

        private void CommitModelTransformUpdate(Content<ModelContentData> content, float modelScale)
        {
#if FUSION2
            var netContent = GetComponent<NetworkContent>();
            if (netContent != null && netContent.Object != null && !netContent.Object.HasStateAuthority)
            {
                netContent.RequestModelTransformUpdate(
                    transform.localPosition,
                    transform.localEulerAngles,
                    transform.localScale,
                    modelScale,
                    fitToScreen: false,
                    resetPosition: false);
                return;
            }
#endif
            RootObject.Instance.LEE.ContentManager.UpdateContent(content);
        }
    }
}
