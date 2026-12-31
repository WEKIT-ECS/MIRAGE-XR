using System;
using System.Collections.Generic;
using System.Linq;
using LearningExperienceEngine.DataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Prefab-backed authoring popup for ActivityStep.CompletionRule (Any / All prerequisite events, #1427).
    /// Opened via <see cref="PopupsViewer.Show"/> using the platform's dedicated popup prefab.
    /// </summary>
    public class StepCompletionRulePanel : PopupBase
    {
        [SerializeField] private TMP_Text _txtHeader;
        [SerializeField] private Button _btnClose;
        [SerializeField] private Button _btnCancel;
        [SerializeField] private Button _btnSave;
        [SerializeField] private Toggle _toggleRequireAll;
        [SerializeField] private TMP_InputField _inputRequiredEvents;
        [SerializeField] private TMP_InputField _inputJumpStepId;
        [SerializeField] private TMP_InputField _inputJumpActivityUrl;

        private ActivityStep _step;
        private Action _onSaved;

        protected override bool TryToGetArguments(params object[] args)
        {
            _step = null;
            _onSaved = null;

            if (args == null)
            {
                return false;
            }

            foreach (var arg in args)
            {
                switch (arg)
                {
                    case ActivityStep step:
                        _step = step;
                        break;
                    case Action callback:
                        _onSaved = callback;
                        break;
                }
            }

            return _step != null;
        }

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);
            transform.localScale = Vector3.one;

            if (_btnClose != null)
            {
                _btnClose.onClick.RemoveListener(Close);
                _btnClose.onClick.AddListener(Close);
            }

            if (_btnCancel != null)
            {
                _btnCancel.onClick.RemoveListener(Close);
                _btnCancel.onClick.AddListener(Close);
            }

            if (_btnSave != null)
            {
                _btnSave.onClick.RemoveListener(SaveAndClose);
                _btnSave.onClick.AddListener(SaveAndClose);
            }

            if (_step == null)
            {
                return;
            }

            if (_txtHeader != null)
            {
                _txtHeader.text = $"Step Completion Rule — {_step.Name}";
            }

            var rule = _step.CompletionRule ?? new StepCompletionRule();
            InteractionSettingsPanel.SetToggleValue(_toggleRequireAll, rule.Mode == StepCompletionMode.All);

            if (_inputRequiredEvents != null)
            {
                _inputRequiredEvents.text = string.Join(", ", rule.RequiredEvents ?? new List<string>());
            }

            if (_inputJumpStepId != null)
            {
                _inputJumpStepId.text = rule.JumpToStepId.HasValue ? rule.JumpToStepId.Value.ToString() : string.Empty;
            }

            if (_inputJumpActivityUrl != null)
            {
                _inputJumpActivityUrl.text = rule.JumpToActivityUrl ?? string.Empty;
            }
        }

        private void SaveAndClose()
        {
            if (_step == null)
            {
                Close();
                return;
            }

            var required = (_inputRequiredEvents != null ? _inputRequiredEvents.text ?? string.Empty : string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrEmpty(s))
                .ToList();

            var jumpRaw = _inputJumpStepId != null ? _inputJumpStepId.text?.Trim() : string.Empty;
            Guid? jumpStep = Guid.TryParse(jumpRaw, out var parsed) && parsed != Guid.Empty
                ? parsed
                : (Guid?)null;

            var jumpUrl = _inputJumpActivityUrl != null ? _inputJumpActivityUrl.text : string.Empty;

            _step.CompletionRule = new StepCompletionRule
            {
                Mode = _toggleRequireAll != null && _toggleRequireAll.isOn ? StepCompletionMode.All : StepCompletionMode.Any,
                RequiredEvents = required,
                JumpToStepId = jumpStep,
                JumpToActivityUrl = string.IsNullOrWhiteSpace(jumpUrl) ? null : jumpUrl.Trim()
            };

            RootObject.Instance?.LEE?.StepManager?.UpdateStep(_step);
            _onSaved?.Invoke();
            Close();
        }
    }
}
