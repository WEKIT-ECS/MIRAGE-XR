using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace MirageXR.View
{
    public class ContentView : MonoBehaviour, IInteractionCapable
    {
        public Guid Id => Content?.Id ?? Guid.Empty;
        public Guid ContentId => Id;
        public UnityEvent<Transform> OnManipulationStartedEvent => _onManipulationStarted;
        public UnityEvent<Transform> OnManipulationEvent => _onManipulationEvent;
        public UnityEvent<Transform> OnManipulationEndedEvent => _onManipulationEnded;

        public bool PlayModeGrabEnabled { get; set; }
        public bool PlayModeTapEnabled { get; set; }
        public bool PlayModeLocked { get; set; }
        
        public bool Interactable
        {
            get => GetInteractable();
            set => SetInteractable(value);
        }

        protected bool IsInteractable;
        protected Content Content;
        protected BoxCollider BoxCollider;
        protected bool Initialized;

        private bool _isSelected;

        private readonly UnityEvent<Transform> _onManipulationStarted = new();
        private readonly UnityEvent<Transform> _onManipulationEvent = new();
        private readonly UnityEvent<Transform> _onManipulationEnded = new();
        private bool _isHighlighted;

        public virtual InteractionCapabilities GetInteractionCapabilities()
        {
            return new InteractionCapabilities
            {
                SupportedTriggers = new[] { TriggerType.Tap, TriggerType.Event, TriggerType.Proximity },
                SupportedReactions = new[] { ReactionType.SetVisibility, ReactionType.Highlight, ReactionType.EmitEvent, ReactionType.JumpToStep, ReactionType.JumpToActivity, ReactionType.InjectAiPrompt },
                SupportsVisibleOnStepStart = true,
                SupportsPlayOnStepStart = false,
                SupportsPlacementTarget = false
            };
        }

        public virtual UniTask ExecuteReactionAsync(LearningExperienceEngine.DataModel.Trigger rule, InteractionEventEnvelope evt, CancellationToken ct = default)
        {
            if (rule == null)
            {
                return UniTask.CompletedTask;
            }

            switch (rule.ReactionType)
            {
                case ReactionType.SetVisibility:
                    bool visible = !string.Equals(rule.OutputEventParameterValue, "false", StringComparison.OrdinalIgnoreCase);
                    SetRuntimeVisibility(visible);
                    break;

                case ReactionType.Highlight:
                    bool on = !string.Equals(rule.OutputEventParameterValue, "false", StringComparison.OrdinalIgnoreCase);
                    SetHighlight(on);
                    break;
            }

            return UniTask.CompletedTask;
        }

        public virtual void SetRuntimeVisibility(bool visible)
        {
            if (gameObject != null && gameObject.activeSelf != visible)
            {
                gameObject.SetActive(visible);
            }
        }

        public virtual void SetHighlight(bool highlighted)
        {
            if (_isHighlighted == highlighted)
            {
                return;
            }
            _isHighlighted = highlighted;
            var renderers = GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                if (r == null || r.material == null) continue;
                if (highlighted)
                {
                    if (r.material.HasProperty("_EmissionColor"))
                    {
                        r.material.EnableKeyword("_EMISSION");
                        r.material.SetColor("_EmissionColor", new Color(0.25f, 0.55f, 1f, 1f) * 0.6f);
                    }
                }
                else
                {
                    if (r.material.HasProperty("_EmissionColor"))
                    {
                        r.material.SetColor("_EmissionColor", Color.black);
                    }
                }
            }
        }

        public virtual void ApplyInitialVisibilityForMode(bool isEditorMode)
        {
            if (isEditorMode)
            {
                SetRuntimeVisibility(true);
            }
            else if (Content != null && !Content.VisibleOnStepStart)
            {
                SetRuntimeVisibility(false);
            }
        }

        public virtual async UniTask InitializeAsync(Content content)
        {
            var ct = this.GetCancellationTokenOnDestroy();
            await UniTask.WaitUntil(() => this == null || (RootObject.Instance?.ViewManager?.ActivityView != null && RootObject.Instance.ViewManager.ActivityView.ActivityId != Guid.Empty));
            if (this == null || ct.IsCancellationRequested)
            {
                return;
            }

            name = $"Content_{content.Type}_{content.Id}";
            transform.SetLocalPositionAndRotation(content.Location.Position, Quaternion.Euler(content.Location.Rotation));
            transform.localScale = content.Location.Scale;
            Content = content;

            await InitializeContentAsync(content);
            if (this == null || ct.IsCancellationRequested)
            {
                return;
            }

            InitializeBoxCollider();
            InitializeManipulator();

            var isEditor = RootObject.Instance?.LEE?.ActivityManager?.IsEditorMode ?? false;
            ApplyInitialVisibilityForMode(isEditor);

            RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged += OnEditorModeChanged;
        }

        private void OnEditorModeChanged(bool value)
        {
            Interactable = value;
            ApplyInitialVisibilityForMode(value);
        }

        public Content GetContent() => Content;

        public virtual async UniTask PlayAsync()
        {
            await UniTask.WaitUntil(() => Initialized);
        }

        public void UpdateContent(Content content)
        {
            OnContentUpdatedAsync(content).Forget();
        }

        public virtual bool IsLocked
        {
            get => Content?.Location?.IsLocked ?? false;
            set
            {
                if (Content?.Location != null)
                {
                    Content.Location.IsLocked = value;
                }
                UpdateLockState();
            }
        }

        public virtual void SetLocked(bool locked)
        {
            IsLocked = locked;
        }

        protected virtual void UpdateLockState()
        {
            SetInteractable(IsInteractable);
        }

        public virtual void SetPlayModeInteraction(bool grabEnabled, bool tapEnabled, bool playModeLocked)
        {
            PlayModeGrabEnabled = grabEnabled;
            PlayModeTapEnabled = tapEnabled;
            PlayModeLocked = playModeLocked;
            SetInteractable(IsInteractable);
        }

        protected virtual void SetInteractable(bool value)
        {
            IsInteractable = value;
            bool shouldBeEditManipulatable = value && !IsLocked;
            bool shouldBePlayGrabbable = !value && PlayModeGrabEnabled && !PlayModeLocked;

            var generalGrabTransformer = gameObject.GetComponent<XRGeneralGrabTransformer>();
            if (generalGrabTransformer != null)
            {
                generalGrabTransformer.enabled = shouldBeEditManipulatable || shouldBePlayGrabbable;
                generalGrabTransformer.allowTwoHandedScaling = shouldBeEditManipulatable;
            }

            var xrGrabInteractable = gameObject.GetComponent<XRGrabInteractable>();
            if (xrGrabInteractable)
            {
                xrGrabInteractable.enabled = shouldBeEditManipulatable || shouldBePlayGrabbable;
            }
        }

        protected virtual bool GetInteractable()
        {
            return IsInteractable;
        }

        protected virtual UniTask InitializeContentAsync(Content content)
        {
            Initialized = false;
            return UniTask.CompletedTask;
        }

        protected virtual void InitializeBoxCollider()
        {
            if (this == null)
            {
                return;
            }

            BoxCollider = gameObject.GetComponent<BoxCollider>();
            if (BoxCollider == null)
            {
                BoxCollider = gameObject.AddComponent<BoxCollider>();
                BoxCollider.size = Vector3.one;
            }
        }

        protected virtual void InitializeManipulator()
        {
            if (this == null)
            {
                return;
            }

            var rigidBody = gameObject.AddComponent<Rigidbody>();
            rigidBody.isKinematic = true;
            rigidBody.useGravity = false;

            var generalGrabTransformer = gameObject.AddComponent<XRGeneralGrabTransformer>();
            generalGrabTransformer.enabled = false;
            generalGrabTransformer.allowTwoHandedScaling = true;

            var xrGrabInteractable = gameObject.AddComponent<XRGrabInteractable>();
            xrGrabInteractable.enabled = false;
            xrGrabInteractable.movementType = XRBaseInteractable.MovementType.Instantaneous;
            xrGrabInteractable.useDynamicAttach = true;
            xrGrabInteractable.matchAttachPosition = true;
            xrGrabInteractable.matchAttachRotation = true;
            xrGrabInteractable.snapToColliderVolume = false;
            xrGrabInteractable.throwOnDetach = false;
            xrGrabInteractable.reinitializeDynamicAttachEverySingleGrab = false;
            xrGrabInteractable.selectMode = InteractableSelectMode.Multiple;
            xrGrabInteractable.allowGazeInteraction = true;
            xrGrabInteractable.allowGazeSelect = true;
            xrGrabInteractable.allowGazeAssistance = true;
            xrGrabInteractable.selectEntered.AddListener(_ => OnManipulationStarted());
            xrGrabInteractable.selectExited.AddListener(_ => OnManipulationEnded());

            SetInteractable(RootObject.Instance.LEE.ActivityManager.IsEditorMode);
        }

        protected void Update()
        {
            if (_isSelected)
            {
                OnManipulation();
            }
        }

        protected virtual void OnManipulationStarted()
        {
            _isSelected = true;
            _onManipulationStarted.Invoke(transform);

            var gridManager = RootObject.Instance?.GridManager;
            if (gridManager != null && (gridManager.snapEnabled || gridManager.snapToSurface))
            {
                gridManager.onManipulationStarted?.Invoke(gameObject);
            }
        }

        protected virtual void OnManipulation()
        {
            _onManipulationEvent.Invoke(transform);   
        }

        protected virtual void OnManipulationEnded()
        {
            _isSelected = false;

            var isEditorMode = RootObject.Instance?.LEE?.ActivityManager?.IsEditorMode ?? true;
            if (isEditorMode)
            {
                var gridManager = RootObject.Instance?.GridManager;
                if (gridManager != null && (gridManager.snapEnabled || gridManager.snapToSurface))
                {
                    gridManager.onManipulationEnded?.Invoke(gameObject);
                }

                Content.Location.Position = transform.localPosition;
                Content.Location.Rotation = transform.localEulerAngles;
                Content.Location.Scale = transform.localScale;
            }
            _onManipulationEnded.Invoke(transform);
        }

        protected virtual UniTask OnContentUpdatedAsync(Content content)
        {
            transform.SetLocalPositionAndRotation(content.Location.Position, Quaternion.Euler(content.Location.Rotation));
            transform.localScale = content.Location.Scale;
            Content = content;
            UpdateLockState();

            return UniTask.CompletedTask;
        }

        protected virtual void OnDestroy()
        {
            if (RootObject.Instance?.LEE?.ActivityManager != null)
            {
                RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged -= OnEditorModeChanged;
            }
        }
    }
}