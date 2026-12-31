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
    /// Reusable authoring panel for ActivityStep.CompletionRule (Any / All prerequisite events, #1427).
    /// </summary>
    public class StepCompletionRulePanel : MonoBehaviour
    {
        private ActivityStep _step;
        private System.Action _onSaved;
        private Toggle _toggleRequireAll;
        private TMP_InputField _inputRequiredEvents;
        private TMP_InputField _inputJumpStepId;
        private TMP_InputField _inputJumpActivityUrl;

        public static StepCompletionRulePanel Show(ActivityStep step, System.Action onSaved = null)
        {
            if (step == null)
            {
                return null;
            }

            var existing = FindFirstObjectByType<StepCompletionRulePanel>();
            if (existing != null)
            {
                Destroy(existing.gameObject);
            }

            var rootCanvas = InteractionSettingsPanel.CreateOverlayCanvas("StepCompletionRulePanelCanvas");
            var panel = rootCanvas.AddComponent<StepCompletionRulePanel>();
            panel._step = step;
            panel._onSaved = onSaved;
            panel.BuildUi(rootCanvas.transform);
            return panel;
        }

        private void BuildUi(Transform root)
        {
            var dim = InteractionSettingsPanel.CreatePanel(root, "Backdrop", new Color(0f, 0f, 0f, 0.65f));
            InteractionSettingsPanel.StretchFull(dim.GetComponent<RectTransform>());

            var card = InteractionSettingsPanel.CreatePanel(root, "Card", new Color(0.11f, 0.12f, 0.16f, 0.98f));
            var cardRt = card.GetComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.10f, 0.25f);
            cardRt.anchorMax = new Vector2(0.90f, 0.75f);
            cardRt.offsetMin = Vector2.zero;
            cardRt.offsetMax = Vector2.zero;

            var layout = card.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(28, 28, 24, 24);
            layout.spacing = 14f;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;

            InteractionSettingsPanel.CreateHeader(card.transform, $"Step Completion Rule — {_step.Name}");

            var rule = _step.CompletionRule ?? new StepCompletionRule();
            _toggleRequireAll = InteractionSettingsPanel.CreateToggleRow(card.transform, "Require ALL events (AND gate)", rule.Mode == StepCompletionMode.All);
            _inputRequiredEvents = InteractionSettingsPanel.CreateInputRow(card.transform, "Required events (comma-sep.)", string.Join(", ", rule.RequiredEvents ?? new List<string>()));
            _inputJumpStepId = InteractionSettingsPanel.CreateInputRow(card.transform, "JumpToStepId (GUID)", rule.JumpToStepId.HasValue ? rule.JumpToStepId.Value.ToString() : string.Empty);
            _inputJumpActivityUrl = InteractionSettingsPanel.CreateInputRow(card.transform, "JumpToActivityId / URL", rule.JumpToActivityUrl ?? string.Empty);

            var footer = new GameObject("Footer", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            footer.transform.SetParent(card.transform, false);
            footer.GetComponent<LayoutElement>().preferredHeight = 56f;
            var flg = footer.GetComponent<HorizontalLayoutGroup>();
            flg.spacing = 16f;
            flg.childControlWidth = true;
            flg.childControlHeight = true;
            flg.childForceExpandWidth = true;

            InteractionSettingsPanel.CreateButton(footer.transform, "Cancel", new Color(0.28f, 0.28f, 0.33f, 1f), () => Destroy(gameObject));
            InteractionSettingsPanel.CreateButton(footer.transform, "Save", new Color(0.36f, 0.43f, 0.94f, 1f), SaveAndClose);
        }

        private void SaveAndClose()
        {
            var required = (_inputRequiredEvents.text ?? string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrEmpty(s))
                .ToList();

            Guid? jumpStep = Guid.TryParse(_inputJumpStepId.text?.Trim(), out var parsed) && parsed != Guid.Empty
                ? parsed
                : (Guid?)null;

            _step.CompletionRule = new StepCompletionRule
            {
                Mode = _toggleRequireAll.isOn ? StepCompletionMode.All : StepCompletionMode.Any,
                RequiredEvents = required,
                JumpToStepId = jumpStep,
                JumpToActivityUrl = string.IsNullOrWhiteSpace(_inputJumpActivityUrl.text) ? null : _inputJumpActivityUrl.text.Trim()
            };

            RootObject.Instance?.LEE?.StepManager?.UpdateStep(_step);
            _onSaved?.Invoke();
            Destroy(gameObject);
        }
    }
}
