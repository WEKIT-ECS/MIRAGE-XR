using System;
using System.Collections.Generic;
using System.Globalization;
using LearningExperienceEngine.DataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Prefab-backed row view for a single trigger/reaction rule inside <see cref="InteractionSettingsPanel"/>.
    /// Uses cycle buttons for TriggerType and ReactionType to remain reliable inside WorldSpace Spatial XR and Mobile ScrollViews.
    /// </summary>
    public class InteractionRuleRowView : MonoBehaviour
    {
        [SerializeField] private Button _btnTriggerType;
        [SerializeField] private TMP_Text _txtTriggerType;
        [SerializeField] private TMP_InputField _inputEventParam;
        [SerializeField] private Button _btnReactionType;
        [SerializeField] private TMP_Text _txtReactionType;
        [SerializeField] private TMP_InputField _inputReactionValue;
        [SerializeField] private TMP_InputField _inputPrompt;
        [SerializeField] private TMP_InputField _inputJumpStep;
        [SerializeField] private Button _btnRemove;

        private LearningExperienceEngine.DataModel.Trigger _rule;
        private IReadOnlyList<TriggerType> _supportedTriggers;
        private IReadOnlyList<ReactionType> _supportedReactions;
        private int _triggerIndex;
        private int _reactionIndex;
        private Action<InteractionRuleRowView> _onRemove;

        public void Initialize(
            LearningExperienceEngine.DataModel.Trigger rule,
            IReadOnlyList<TriggerType> supportedTriggers,
            IReadOnlyList<ReactionType> supportedReactions,
            Action<InteractionRuleRowView> onRemove)
        {
            _rule = rule ?? new LearningExperienceEngine.DataModel.Trigger
            {
                Id = Guid.NewGuid().ToString("N"),
                IsEnabled = true
            };
            _supportedTriggers = supportedTriggers != null && supportedTriggers.Count > 0
                ? supportedTriggers
                : new[] { TriggerType.Tap, TriggerType.Event };
            _supportedReactions = supportedReactions != null && supportedReactions.Count > 0
                ? supportedReactions
                : new[] { ReactionType.SetVisibility, ReactionType.EmitEvent };
            _onRemove = onRemove;

            _triggerIndex = FindIndex(_supportedTriggers, _rule.Type);
            _reactionIndex = FindIndex(_supportedReactions, _rule.ReactionType);

            RefreshTypeLabels();

            if (_inputEventParam != null)
            {
                _inputEventParam.text = !string.IsNullOrWhiteSpace(_rule.InputEvent)
                    ? _rule.InputEvent
                    : (!string.IsNullOrWhiteSpace(_rule.KeywordPhrase)
                        ? _rule.KeywordPhrase
                        : (_rule.Type == TriggerType.Proximity
                            ? _rule.ProximityRadiusMeters.ToString("0.00", CultureInfo.InvariantCulture)
                            : (_rule.OutputEvent ?? string.Empty)));
            }

            if (_inputReactionValue != null)
            {
                _inputReactionValue.text = !string.IsNullOrWhiteSpace(_rule.JumpToActivityId)
                    ? _rule.JumpToActivityId
                    : (!string.IsNullOrWhiteSpace(_rule.OutputEventParameterValue)
                        ? _rule.OutputEventParameterValue
                        : (_rule.OutputEvent ?? string.Empty));
            }

            if (_inputPrompt != null)
            {
                _inputPrompt.text = _rule.PromptInjectionText ?? string.Empty;
            }

            if (_inputJumpStep != null)
            {
                _inputJumpStep.text = _rule.JumpToStepId.HasValue ? _rule.JumpToStepId.Value.ToString() : string.Empty;
            }

            if (_btnTriggerType != null)
            {
                _btnTriggerType.onClick.RemoveListener(CycleTriggerType);
                _btnTriggerType.onClick.AddListener(CycleTriggerType);
            }

            if (_btnReactionType != null)
            {
                _btnReactionType.onClick.RemoveListener(CycleReactionType);
                _btnReactionType.onClick.AddListener(CycleReactionType);
            }

            if (_btnRemove != null)
            {
                _btnRemove.onClick.RemoveListener(HandleRemoveClicked);
                _btnRemove.onClick.AddListener(HandleRemoveClicked);
            }
        }

        public LearningExperienceEngine.DataModel.Trigger BuildTrigger()
        {
            var r = _rule ?? new LearningExperienceEngine.DataModel.Trigger();
            if (string.IsNullOrWhiteSpace(r.Id))
            {
                r.Id = Guid.NewGuid().ToString("N");
            }

            r.IsEnabled = true;
            r.Type = _supportedTriggers[Mathf.Clamp(_triggerIndex, 0, _supportedTriggers.Count - 1)];
            r.ReactionType = _supportedReactions[Mathf.Clamp(_reactionIndex, 0, _supportedReactions.Count - 1)];

            var eventTxt = _inputEventParam != null ? _inputEventParam.text?.Trim() : string.Empty;
            if (r.Type == TriggerType.Event)
            {
                r.InputEvent = eventTxt;
            }
            else if (r.Type == TriggerType.SpeechKeyword)
            {
                r.KeywordPhrase = eventTxt;
            }
            else if (r.Type == TriggerType.Proximity && float.TryParse(eventTxt, NumberStyles.Float, CultureInfo.InvariantCulture, out var rad))
            {
                r.ProximityRadiusMeters = Mathf.Max(0.1f, rad);
            }
            else
            {
                r.OutputEvent = eventTxt;
            }

            var reactTxt = _inputReactionValue != null ? _inputReactionValue.text?.Trim() : string.Empty;
            if (r.ReactionType == ReactionType.JumpToActivity)
            {
                r.JumpToActivityId = reactTxt;
            }
            else if (r.ReactionType == ReactionType.EmitEvent)
            {
                r.OutputEvent = reactTxt;
            }
            else
            {
                r.OutputEventParameterValue = reactTxt;
            }

            var jumpTxt = _inputJumpStep != null ? _inputJumpStep.text?.Trim() : string.Empty;
            if (Guid.TryParse(jumpTxt, out var jumpId) && jumpId != Guid.Empty)
            {
                r.JumpToStepId = jumpId;
            }
            else
            {
                r.JumpToStepId = null;
            }

            r.PromptInjectionText = _inputPrompt != null ? _inputPrompt.text?.Trim() : string.Empty;
            return r;
        }

        private void CycleTriggerType()
        {
            if (_supportedTriggers == null || _supportedTriggers.Count == 0)
            {
                return;
            }

            _triggerIndex = (_triggerIndex + 1) % _supportedTriggers.Count;
            RefreshTypeLabels();
        }

        private void CycleReactionType()
        {
            if (_supportedReactions == null || _supportedReactions.Count == 0)
            {
                return;
            }

            _reactionIndex = (_reactionIndex + 1) % _supportedReactions.Count;
            RefreshTypeLabels();
        }

        private void RefreshTypeLabels()
        {
            if (_txtTriggerType != null && _supportedTriggers != null && _supportedTriggers.Count > 0)
            {
                _txtTriggerType.text = _supportedTriggers[Mathf.Clamp(_triggerIndex, 0, _supportedTriggers.Count - 1)].ToString();
            }

            if (_txtReactionType != null && _supportedReactions != null && _supportedReactions.Count > 0)
            {
                _txtReactionType.text = _supportedReactions[Mathf.Clamp(_reactionIndex, 0, _supportedReactions.Count - 1)].ToString();
            }
        }

        private void HandleRemoveClicked()
        {
            _onRemove?.Invoke(this);
        }

        private static int FindIndex<T>(IReadOnlyList<T> items, T target)
        {
            if (items == null)
            {
                return 0;
            }

            for (int i = 0; i < items.Count; i++)
            {
                if (EqualityComparer<T>.Default.Equals(items[i], target))
                {
                    return i;
                }
            }

            return 0;
        }
    }
}
