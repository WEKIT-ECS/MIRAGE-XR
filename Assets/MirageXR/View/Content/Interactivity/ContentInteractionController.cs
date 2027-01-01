using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using i5.Toolkit.Core.ServiceCore;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MirageXR.View
{
    [RequireComponent(typeof(ContentView))]
    public class ContentInteractionController : MonoBehaviour
    {
        private static bool _globalHandlersWired;
        private static IInteractionEventBus _wiredBus;

        private ContentView _contentView;
        private XRSimpleInteractable _tapInteractable;
        private GameObject _proximityProbeObject;
        private bool _registered;
        private bool _isPlayingModeGrab;
        private bool _isPlayingModeTap;

        private Content Content => _contentView != null ? _contentView.GetContent() : null;
        private ContentData BaseData => Content?.BaseContentData;

        private void Awake()
        {
            _contentView = GetComponent<ContentView>();
        }

        private void Start()
        {
            EnsureGlobalHandlers();
            RegisterAndSync();
            if (_contentView != null)
            {
                _contentView.OnManipulationStartedEvent.AddListener(OnManipulationStarted);
                _contentView.OnManipulationEndedEvent.AddListener(OnManipulationEnded);
            }
            if (RootObject.Instance?.LEE?.ActivityManager != null)
            {
                RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged += OnEditorModeChanged;
            }
            if (RootObject.Instance?.LEE?.InteractionEventBus != null)
            {
                RootObject.Instance.LEE.InteractionEventBus.OnHydratedStateApplied += ApplyHydratedState;
            }
        }

        private void OnDestroy()
        {
            if (_contentView != null)
            {
                _contentView.OnManipulationStartedEvent.RemoveListener(OnManipulationStarted);
                _contentView.OnManipulationEndedEvent.RemoveListener(OnManipulationEnded);
            }
            if (RootObject.Instance?.LEE?.ActivityManager != null)
            {
                RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged -= OnEditorModeChanged;
            }
            var bus = RootObject.Instance?.LEE?.InteractionEventBus;
            if (bus != null)
            {
                bus.OnHydratedStateApplied -= ApplyHydratedState;
                if (_registered && _contentView != null)
                {
                    bus.Unregister(_contentView.ContentId);
                }
            }
            if (_proximityProbeObject != null)
            {
                Destroy(_proximityProbeObject);
                _proximityProbeObject = null;
            }
        }

        public void RefreshBindings()
        {
            RegisterAndSync();
        }

        private void RegisterAndSync()
        {
            var bus = RootObject.Instance?.LEE?.InteractionEventBus;
            if (bus != null && _contentView != null && _contentView.ContentId != Guid.Empty)
            {
                bus.Register(_contentView);
                _registered = true;
            }

            UpdatePlayModeInteractables();
            ApplyHydratedState();
        }

        private void OnEditorModeChanged(bool isEditor)
        {
            UpdatePlayModeInteractables();
        }

        private void UpdatePlayModeInteractables()
        {
            bool isEditor = RootObject.Instance?.LEE?.ActivityManager?.IsEditorMode ?? false;
            var data = BaseData;
            var triggers = data?.Triggers;
            bool interactionActive = !isEditor && data != null && data.InteractionEnabled;
            bool hasPlacementTarget = data is ModelContentData modelData && modelData.PlacementTarget?.Enabled == true;

            _isPlayingModeGrab = interactionActive && (hasPlacementTarget || HasTriggerType(triggers, TriggerType.Grab) || HasTriggerType(triggers, TriggerType.Release));
            _isPlayingModeTap = interactionActive && !_isPlayingModeGrab && HasTriggerType(triggers, TriggerType.Tap);

            if (_contentView != null)
            {
                _contentView.SetPlayModeInteraction(_isPlayingModeGrab, _isPlayingModeTap, _contentView.PlayModeLocked);
            }

            ConfigureTapInteractable(_isPlayingModeTap);
            ConfigureProximityProbe(interactionActive, triggers);
        }

        private void ConfigureTapInteractable(bool enabled)
        {
            if (!enabled)
            {
                if (_tapInteractable != null)
                {
                    _tapInteractable.enabled = false;
                }
                return;
            }

            if (_tapInteractable == null)
            {
                _tapInteractable = gameObject.GetComponent<XRSimpleInteractable>();
                if (_tapInteractable == null)
                {
                    _tapInteractable = gameObject.AddComponent<XRSimpleInteractable>();
                }
                _tapInteractable.selectEntered.AddListener(_ => FireLocalTrigger(TriggerType.Tap));
                _tapInteractable.activated.AddListener(_ => FireLocalTrigger(TriggerType.Tap));
            }

            _tapInteractable.enabled = true;
        }

        private void ConfigureProximityProbe(bool interactionActive, List<LearningExperienceEngine.DataModel.Trigger> triggers)
        {
            bool needsProximity = interactionActive && (HasTriggerType(triggers, TriggerType.Proximity) || HasTriggerType(triggers, TriggerType.CameraCollision));
            if (!needsProximity)
            {
                if (_proximityProbeObject != null)
                {
                    Destroy(_proximityProbeObject);
                    _proximityProbeObject = null;
                }
                return;
            }

            float radius = 0.75f;
            var proxTrigger = triggers?.FirstOrDefault(t => t != null && t.IsEnabled && t.Type == TriggerType.Proximity);
            if (proxTrigger != null && proxTrigger.ProximityRadiusMeters > 0.05f)
            {
                radius = proxTrigger.ProximityRadiusMeters;
            }

            if (_proximityProbeObject == null)
            {
                _proximityProbeObject = new GameObject("ProximityTriggerProbe");
                _proximityProbeObject.transform.SetParent(transform, false);
                var sphere = _proximityProbeObject.AddComponent<SphereCollider>();
                sphere.isTrigger = true;
                sphere.radius = radius;
                var probe = _proximityProbeObject.AddComponent<ProximityTriggerProbe>();
                probe.OnProbeTriggered += HandleProbeTriggered;
            }
            else
            {
                var sphere = _proximityProbeObject.GetComponent<SphereCollider>();
                if (sphere != null) sphere.radius = radius;
            }
        }

        private void HandleProbeTriggered(TriggerType type)
        {
            FireLocalTrigger(type);
        }

        private void Update()
        {
            if (!_isPlayingModeTap)
            {
                return;
            }

            // Mobile touch / mouse fallback raycast parity for Tap triggers.
            if (Input.GetMouseButtonDown(0))
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                {
                    return;
                }
                var cam = RootObject.Instance?.BaseCamera ?? Camera.main;
                if (cam == null) return;
                var ray = cam.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out var hit, 20f) && hit.transform != null &&
                    (hit.transform == transform || hit.transform.IsChildOf(transform)))
                {
                    FireLocalTrigger(TriggerType.Tap);
                }
            }
        }

        private void OnManipulationStarted(Transform _)
        {
            bool isEditor = RootObject.Instance?.LEE?.ActivityManager?.IsEditorMode ?? false;
            if (!isEditor && _isPlayingModeGrab)
            {
                FireLocalTrigger(TriggerType.Grab);
            }
        }

        private void OnManipulationEnded(Transform _)
        {
            bool isEditor = RootObject.Instance?.LEE?.ActivityManager?.IsEditorMode ?? false;
            if (!isEditor && _isPlayingModeGrab)
            {
                FireLocalTrigger(TriggerType.Release);
            }
        }

        public void FireLocalTrigger(TriggerType triggerType, string explicitEventName = null)
        {
            var content = Content;
            var data = content?.BaseContentData;
            if (content == null || data == null || !data.InteractionEnabled)
            {
                return;
            }

            var stepId = RootObject.Instance?.LEE?.StepManager?.CurrentStep?.Id ?? Guid.Empty;
            var bus = RootObject.Instance?.LEE?.InteractionEventBus;
            var eventName = explicitEventName;

            if (string.IsNullOrWhiteSpace(eventName) && data.Triggers != null)
            {
                var matching = data.Triggers.FirstOrDefault(t => t != null && t.IsEnabled && t.Type == triggerType);
                if (matching != null)
                {
                    eventName = !string.IsNullOrWhiteSpace(matching.OutputEvent)
                        ? matching.OutputEvent
                        : InteractionEventManager.ToWireTriggerType(triggerType);

                    ExecuteDirectRuleActions(matching, stepId, content.Id);
                }
            }

            bus?.NotifyTriggerFiredAsync(stepId, content.Id, triggerType, eventName).Forget();
            LogXApiSafe(triggerType, content.Id, stepId, eventName);
        }

        private void ExecuteDirectRuleActions(LearningExperienceEngine.DataModel.Trigger rule, Guid stepId, Guid contentId)
        {
            if (rule == null) return;

            if (!string.IsNullOrWhiteSpace(rule.PromptInjectionText))
            {
                HandlePromptInjection(rule.PromptInjectionText);
            }

            switch (rule.ReactionType)
            {
                case ReactionType.JumpToStep:
                    if (rule.JumpToStepId.HasValue && rule.JumpToStepId.Value != Guid.Empty)
                    {
                        RootObject.Instance?.LEE?.StepManager?.GoToStep(rule.JumpToStepId.Value);
                    }
                    break;

                case ReactionType.JumpToActivity:
                    if (!string.IsNullOrWhiteSpace(rule.JumpToActivityId))
                    {
                        HandleJumpToActivity(rule.JumpToActivityId);
                    }
                    break;

                case ReactionType.PlayAnimation:
                case ReactionType.PlayMedia:
                case ReactionType.StopMedia:
                case ReactionType.SetVisibility:
                case ReactionType.Highlight:
                    _contentView?.ExecuteReactionAsync(rule, new InteractionEventEnvelope
                    {
                        EventName = rule.OutputEvent ?? string.Empty,
                        SourceContentId = contentId,
                        StepId = stepId
                    }).Forget();
                    break;
            }
        }

        private void ApplyHydratedState()
        {
            var bus = RootObject.Instance?.LEE?.InteractionEventBus;
            if (bus == null || _contentView == null || _contentView.ContentId == Guid.Empty)
            {
                return;
            }

            if (!bus.TryGetHydratedContentState(_contentView.ContentId, out var state) || state == null)
            {
                return;
            }

            if (state.Visible.HasValue)
            {
                _contentView.SetRuntimeVisibility(state.Visible.Value);
            }

            if (state.Location != null)
            {
                transform.SetLocalPositionAndRotation(state.Location.Position, Quaternion.Euler(state.Location.Rotation));
                transform.localScale = state.Location.Scale;
            }

            if (state.Locked.HasValue)
            {
                _contentView.SetPlayModeInteraction(_isPlayingModeGrab, _isPlayingModeTap, state.Locked.Value);
            }

            if (!string.IsNullOrWhiteSpace(state.LastAnimation) && _contentView is ModelContentView modelView)
            {
                modelView.PlayAnimationByName(state.LastAnimation);
            }
        }

        private static void EnsureGlobalHandlers()
        {
            var bus = RootObject.Instance?.LEE?.InteractionEventBus;
            if (bus == null || (_globalHandlersWired && ReferenceEquals(_wiredBus, bus)))
            {
                return;
            }

            if (_wiredBus != null)
            {
                _wiredBus.OnPromptInjectionRequested -= HandlePromptInjection;
                _wiredBus.OnJumpToActivityRequested -= HandleJumpToActivity;
            }

            bus.OnPromptInjectionRequested += HandlePromptInjection;
            bus.OnJumpToActivityRequested += HandleJumpToActivity;
            _wiredBus = bus;
            _globalHandlersWired = true;
        }

        private static void HandlePromptInjection(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt))
            {
                return;
            }

#if FUSION2
            var collab = RootObject.Instance?.CollaborationManager;
            if (collab != null && collab.IsConnectedToServer && !collab.IsSharedModeMasterClient)
            {
                // Observing collaborators receive LXR's syndicated 654 reply without duplicate OpenAI calls.
                return;
            }
#endif
            RootObject.Instance?.VirtualInstructorOrchestrator?.InjectPromptAsync(prompt).Forget();
        }

        private static void HandleJumpToActivity(string rawTarget)
        {
            if (string.IsNullOrWhiteSpace(rawTarget) || !Guid.TryParse(rawTarget.Trim(), out var targetActivityId) || targetActivityId == Guid.Empty)
            {
                Debug.LogWarning($"[ContentInteractionController] Invalid JumpToActivity target: '{rawTarget}'");
                return;
            }

            JumpToActivityAsync(targetActivityId).Forget();
        }

        private static async UniTaskVoid JumpToActivityAsync(Guid targetActivityId)
        {
            var lee = RootObject.Instance?.LEE;
            if (lee?.ActivityManager == null)
            {
                return;
            }

            await lee.ActivityManager.LoadActivityAsync(targetActivityId);
#if FUSION2
            var collab = RootObject.Instance?.CollaborationManager;
            if (collab != null && collab.IsConnectedToServer)
            {
                var nextCode = lee.ActivityManager.EnsureInvitationCode();
                await collab.SwitchSessionAsync(nextCode, nextCode, targetActivityId, notifyPeers: true);
            }
#endif
        }

        private static bool HasTriggerType(List<LearningExperienceEngine.DataModel.Trigger> triggers, TriggerType type)
        {
            return triggers != null && triggers.Any(t => t != null && t.IsEnabled && t.Type == type);
        }

        private static void LogXApiSafe(TriggerType type, Guid contentId, Guid stepId, string eventName)
        {
            var activityId = RootObject.Instance?.LEE?.ActivityManager?.ActivityId ?? Guid.Empty;
            var xapi = ServiceManager.GetService<ExperienceService>();
            if (xapi != null && activityId != Guid.Empty)
            {
                bool? success = type == TriggerType.PlacedCorrect
                    ? true
                    : (type == TriggerType.PlacedIncorrect ? false : (bool?)null);
                xapi.LogInteractionEvent(InteractionEventManager.ToWireTriggerType(type), activityId, stepId, contentId, eventName, success);
            }
        }
    }

    public sealed class ProximityTriggerProbe : MonoBehaviour
    {
        public event System.Action<TriggerType> OnProbeTriggered;

        private void OnTriggerEnter(Collider other)
        {
            if (other == null) return;
            var cam = RootObject.Instance?.BaseCamera ?? Camera.main;
            if (cam != null && (other.transform == cam.transform || other.transform.IsChildOf(cam.transform) || other.CompareTag("MainCamera") || other.CompareTag("Player")))
            {
                OnProbeTriggered?.Invoke(TriggerType.Proximity);
                OnProbeTriggered?.Invoke(TriggerType.CameraCollision);
            }
            else if (other.GetComponentInParent<ContentView>() != null)
            {
                OnProbeTriggered?.Invoke(TriggerType.CollisionWithOtherObject);
            }
        }
    }
}
