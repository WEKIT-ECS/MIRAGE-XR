using System;
using System.Collections.Generic;
using System.Linq;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Shared capability-driven authoring panel for Content interaction settings across Mobile and Spatial UI.
    /// </summary>
    public class InteractionSettingsPanel : MonoBehaviour
    {
        private Content _content;
        private InteractionCapabilities _capabilities;
        private System.Action _onSaved;
        private Transform _rulesContainer;

        private Toggle _toggleInteractionEnabled;
        private Toggle _toggleVisibleOnStepStart;
        private Toggle _togglePlayOnStepStart;

        private Toggle _togglePlacementEnabled;
        private Toggle _toggleShowGhost;
        private Toggle _toggleGuidingLine;
        private Toggle _toggleLockOnCorrect;
        private Toggle _toggleReturnOnIncorrect;
        private Toggle _toggleCheckRotation;
        private Slider _sliderRotationTolerance;
        private TMP_Text _txtRotationTolerance;
        private TMP_InputField _inputPosTolerance;
        private TMP_Dropdown _dropdownPrimitive;
        private Toggle _toggleInvisibleInPlay;

        private readonly List<RuleRow> _rows = new();

        private sealed class RuleRow
        {
            public GameObject Root;
            public LearningExperienceEngine.DataModel.Trigger Rule;
            public TMP_Dropdown TriggerDropdown;
            public TMP_InputField EventParamInput;
            public TMP_Dropdown ReactionDropdown;
            public TMP_InputField ReactionValueInput;
            public TMP_InputField PromptInput;
            public TMP_InputField JumpStepInput;
        }

        public static InteractionSettingsPanel Show(
            Content content,
            InteractionCapabilities capabilities = null,
            System.Action onSaved = null)
        {
            if (content == null)
            {
                return null;
            }

            var caps = capabilities ?? BuildDefaultCapabilities(content.Type);
            var existing = FindFirstObjectByType<InteractionSettingsPanel>();
            if (existing != null)
            {
                Destroy(existing.gameObject);
            }

            var rootCanvas = CreateOverlayCanvas("InteractionSettingsPanelCanvas");
            var panel = rootCanvas.AddComponent<InteractionSettingsPanel>();
            panel._content = content;
            panel._capabilities = caps;
            panel._onSaved = onSaved;
            panel.BuildUi(rootCanvas.transform);
            return panel;
        }

        public static InteractionCapabilities BuildDefaultCapabilities(ContentType type)
        {
            return type switch
            {
                ContentType.Model => new InteractionCapabilities
                {
                    SupportedTriggers = new[] { TriggerType.Tap, TriggerType.Grab, TriggerType.Release, TriggerType.PlacedCorrect, TriggerType.PlacedIncorrect, TriggerType.Proximity, TriggerType.CameraCollision, TriggerType.CollisionWithOtherObject, TriggerType.Event },
                    SupportedReactions = new[] { ReactionType.SetVisibility, ReactionType.PlayAnimation, ReactionType.Highlight, ReactionType.EmitEvent, ReactionType.JumpToStep, ReactionType.JumpToActivity, ReactionType.InjectAiPrompt },
                    SupportsPlacementTarget = true,
                    SupportsVisibleOnStepStart = true,
                    SupportsPlayOnStepStart = true
                },
                ContentType.Audio => new InteractionCapabilities
                {
                    SupportedTriggers = new[] { TriggerType.Event, TriggerType.Proximity, TriggerType.SpeechKeyword },
                    SupportedReactions = new[] { ReactionType.PlayMedia, ReactionType.StopMedia, ReactionType.SetVisibility, ReactionType.EmitEvent },
                    SupportsVisibleOnStepStart = true,
                    SupportsPlayOnStepStart = true
                },
                ContentType.Video => new InteractionCapabilities
                {
                    SupportedTriggers = new[] { TriggerType.Tap, TriggerType.Event, TriggerType.Proximity, TriggerType.SpeechKeyword },
                    SupportedReactions = new[] { ReactionType.PlayMedia, ReactionType.StopMedia, ReactionType.SetVisibility, ReactionType.EmitEvent, ReactionType.JumpToStep },
                    SupportsVisibleOnStepStart = true,
                    SupportsPlayOnStepStart = true
                },
                ContentType.Instructor => new InteractionCapabilities
                {
                    SupportedTriggers = new[] { TriggerType.SpeechKeyword, TriggerType.Event },
                    SupportedReactions = new[] { ReactionType.InjectAiPrompt, ReactionType.SetVisibility, ReactionType.EmitEvent },
                    SupportsVisibleOnStepStart = true
                },
                _ => new InteractionCapabilities
                {
                    SupportedTriggers = new[] { TriggerType.Tap, TriggerType.Detect, TriggerType.Proximity, TriggerType.Event },
                    SupportedReactions = new[] { ReactionType.SetVisibility, ReactionType.Highlight, ReactionType.EmitEvent, ReactionType.JumpToStep, ReactionType.JumpToActivity, ReactionType.InjectAiPrompt },
                    SupportsVisibleOnStepStart = true
                }
            };
        }

        private void BuildUi(Transform root)
        {
            var dim = CreatePanel(root, "Backdrop", new Color(0f, 0f, 0f, 0.65f));
            StretchFull(dim.GetComponent<RectTransform>());

            var card = CreatePanel(root, "Card", new Color(0.11f, 0.12f, 0.16f, 0.98f));
            var cardRt = card.GetComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.08f, 0.08f);
            cardRt.anchorMax = new Vector2(0.92f, 0.92f);
            cardRt.offsetMin = Vector2.zero;
            cardRt.offsetMax = Vector2.zero;

            var cardLayout = card.AddComponent<VerticalLayoutGroup>();
            cardLayout.padding = new RectOffset(28, 28, 24, 24);
            cardLayout.spacing = 14f;
            cardLayout.childControlWidth = true;
            cardLayout.childControlHeight = false;
            cardLayout.childForceExpandWidth = true;

            CreateHeader(card.transform, $"Interactions — {_content.Type}");

            // Scrollable body
            var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect), typeof(LayoutElement));
            scrollGo.transform.SetParent(card.transform, false);
            scrollGo.GetComponent<Image>().color = new Color(0.08f, 0.09f, 0.12f, 0.6f);
            scrollGo.GetComponent<Mask>().showMaskGraphic = true;
            var scrollLe = scrollGo.GetComponent<LayoutElement>();
            scrollLe.flexibleHeight = 1f;
            scrollLe.minHeight = 200f;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollGo.transform, false);
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.sizeDelta = Vector2.zero;
            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 14, 14);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.content = contentRt;
            scroll.viewport = scrollGo.GetComponent<RectTransform>();
            scroll.horizontal = false;
            scroll.vertical = true;

            // 1. General toggles
            var baseData = _content.BaseContentData;
            _toggleInteractionEnabled = CreateToggleRow(contentGo.transform, "Interaction enabled", baseData?.InteractionEnabled ?? false);
            if (_capabilities.SupportsVisibleOnStepStart)
            {
                _toggleVisibleOnStepStart = CreateToggleRow(contentGo.transform, "Visible on step start", _content.VisibleOnStepStart);
            }
            if (_capabilities.SupportsPlayOnStepStart)
            {
                _togglePlayOnStepStart = CreateToggleRow(contentGo.transform, "Play on step start", _content.PlayOnStepStart);
            }

            // 2. Placement target section (3D Models)
            if (_capabilities.SupportsPlacementTarget && baseData is ModelContentData modelData)
            {
                var pt = modelData.PlacementTarget ?? new PlacementTargetData();
                CreateSectionLabel(contentGo.transform, "3D Target Placement");
                _togglePlacementEnabled = CreateToggleRow(contentGo.transform, "Interactive drop target", pt.Enabled);
                _toggleShowGhost = CreateToggleRow(contentGo.transform, "Show ghost at target", pt.ShowGhostTarget);
                _toggleGuidingLine = CreateToggleRow(contentGo.transform, "Show guiding line", pt.ShowGuidingLine);
                _toggleLockOnCorrect = CreateToggleRow(contentGo.transform, "Lock after correct placement", !pt.Dismountable);
                _toggleReturnOnIncorrect = CreateToggleRow(contentGo.transform, "Return to start on wrong drop", pt.ReturnToStartOnIncorrect);
                _inputPosTolerance = CreateInputRow(contentGo.transform, "Position tolerance (m)", pt.PositionToleranceMeters.ToString("0.00"));
                _toggleCheckRotation = CreateToggleRow(contentGo.transform, "Check rotation tolerance", pt.OrientationToleranceDegrees.HasValue);

                var rotVal = pt.OrientationToleranceDegrees ?? 25f;
                (_sliderRotationTolerance, _txtRotationTolerance) = CreateSliderRow(contentGo.transform, "Rotation tolerance (°)", 5f, 90f, rotVal);

                _dropdownPrimitive = CreateDropdownRow(contentGo.transform, "Primitive Zone shape", Enum.GetNames(typeof(PrimitiveShape)), (int)modelData.PrimitiveShape);
                _toggleInvisibleInPlay = CreateToggleRow(contentGo.transform, "Invisible in Play mode", modelData.InvisibleInPlayMode);

                CreateButton(contentGo.transform, "+ Quick-wire feedback reaction (placed_correct)", new Color(0.24f, 0.42f, 0.72f, 1f), () =>
                {
                    AddRuleRow(new LearningExperienceEngine.DataModel.Trigger
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        IsEnabled = true,
                        Type = TriggerType.PlacedCorrect,
                        OutputEvent = pt.CorrectEventName ?? "placed_correct",
                        ReactionType = ReactionType.EmitEvent
                    });
                });
            }

            // 3. Trigger rules list
            CreateSectionLabel(contentGo.transform, "Trigger Rules");
            var rulesGo = new GameObject("RulesContainer", typeof(RectTransform), typeof(VerticalLayoutGroup));
            rulesGo.transform.SetParent(contentGo.transform, false);
            var rulesVlg = rulesGo.GetComponent<VerticalLayoutGroup>();
            rulesVlg.spacing = 10f;
            rulesVlg.childControlWidth = true;
            rulesVlg.childControlHeight = false;
            rulesVlg.childForceExpandWidth = true;
            _rulesContainer = rulesGo.transform;

            if (baseData?.Triggers != null)
            {
                foreach (var rule in baseData.Triggers)
                {
                    if (rule != null) AddRuleRow(rule);
                }
            }

            CreateButton(contentGo.transform, "+ Add Trigger Rule", new Color(0.26f, 0.30f, 0.40f, 1f), () =>
            {
                AddRuleRow(new LearningExperienceEngine.DataModel.Trigger
                {
                    Id = Guid.NewGuid().ToString("N"),
                    IsEnabled = true,
                    Type = _capabilities.SupportedTriggers.FirstOrDefault(),
                    ReactionType = _capabilities.SupportedReactions.FirstOrDefault()
                });
            });

            // Footer buttons
            var footer = new GameObject("Footer", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            footer.transform.SetParent(card.transform, false);
            footer.GetComponent<LayoutElement>().preferredHeight = 56f;
            var flg = footer.GetComponent<HorizontalLayoutGroup>();
            flg.spacing = 16f;
            flg.childControlWidth = true;
            flg.childControlHeight = true;
            flg.childForceExpandWidth = true;

            CreateButton(footer.transform, "Cancel", new Color(0.28f, 0.28f, 0.33f, 1f), () => Destroy(gameObject));
            CreateButton(footer.transform, "Save", new Color(0.36f, 0.43f, 0.94f, 1f), SaveAndClose);
        }

        private void AddRuleRow(LearningExperienceEngine.DataModel.Trigger rule)
        {
            var rowGo = CreatePanel(_rulesContainer, "RuleRow", new Color(0.16f, 0.18f, 0.24f, 1f));
            var vlg = rowGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 10, 10);
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;

            var triggerNames = _capabilities.SupportedTriggers.Select(t => t.ToString()).ToArray();
            int trigIdx = Math.Max(0, Array.IndexOf(triggerNames, rule.Type.ToString()));
            var trigDd = CreateDropdownRow(rowGo.transform, "When", triggerNames, trigIdx);

            var eventInput = CreateInputRow(rowGo.transform, "Event / Keyword / Radius", !string.IsNullOrEmpty(rule.InputEvent) ? rule.InputEvent : (!string.IsNullOrEmpty(rule.KeywordPhrase) ? rule.KeywordPhrase : rule.OutputEvent ?? string.Empty));

            var reactNames = _capabilities.SupportedReactions.Select(r => r.ToString()).ToArray();
            int reactIdx = Math.Max(0, Array.IndexOf(reactNames, rule.ReactionType.ToString()));
            var reactDd = CreateDropdownRow(rowGo.transform, "Do", reactNames, reactIdx);

            var reactVal = !string.IsNullOrEmpty(rule.OutputEventParameterValue) ? rule.OutputEventParameterValue : (rule.JumpToActivityId ?? rule.OutputEvent ?? string.Empty);
            var reactValInput = CreateInputRow(rowGo.transform, "Param / Clip / ActivityId", reactVal);

            var jumpStepInput = CreateInputRow(rowGo.transform, "JumpToStepId (GUID)", rule.JumpToStepId.HasValue ? rule.JumpToStepId.Value.ToString() : string.Empty);
            var promptInput = CreateInputRow(rowGo.transform, "Notify VI Prompt", rule.PromptInjectionText ?? string.Empty);

            var row = new RuleRow
            {
                Root = rowGo,
                Rule = rule,
                TriggerDropdown = trigDd,
                EventParamInput = eventInput,
                ReactionDropdown = reactDd,
                ReactionValueInput = reactValInput,
                JumpStepInput = jumpStepInput,
                PromptInput = promptInput
            };
            _rows.Add(row);

            CreateButton(rowGo.transform, "Remove Rule", new Color(0.55f, 0.22f, 0.22f, 1f), () =>
            {
                _rows.Remove(row);
                Destroy(rowGo);
            });
        }

        private void SaveAndClose()
        {
            var baseData = _content.BaseContentData;
            if (baseData != null)
            {
                if (_toggleInteractionEnabled != null) baseData.InteractionEnabled = _toggleInteractionEnabled.isOn;
                if (_toggleVisibleOnStepStart != null) _content.VisibleOnStepStart = _toggleVisibleOnStepStart.isOn;
                if (_togglePlayOnStepStart != null) _content.PlayOnStepStart = _togglePlayOnStepStart.isOn;

                if (baseData is ModelContentData modelData && _togglePlacementEnabled != null)
                {
                    modelData.PlacementTarget ??= new PlacementTargetData();
                    modelData.PlacementTarget.Enabled = _togglePlacementEnabled.isOn;
                    modelData.PlacementTarget.ShowGhostTarget = _toggleShowGhost != null && _toggleShowGhost.isOn;
                    modelData.PlacementTarget.ShowGuidingLine = _toggleGuidingLine != null && _toggleGuidingLine.isOn;
                    modelData.PlacementTarget.Dismountable = _toggleLockOnCorrect == null || !_toggleLockOnCorrect.isOn;
                    modelData.PlacementTarget.ReturnToStartOnIncorrect = _toggleReturnOnIncorrect != null && _toggleReturnOnIncorrect.isOn;
                    if (_inputPosTolerance != null && float.TryParse(_inputPosTolerance.text, out var posTol))
                    {
                        modelData.PlacementTarget.PositionToleranceMeters = Mathf.Clamp(posTol, 0.01f, 2f);
                    }
                    modelData.PlacementTarget.OrientationToleranceDegrees = (_toggleCheckRotation != null && _toggleCheckRotation.isOn && _sliderRotationTolerance != null)
                        ? _sliderRotationTolerance.value
                        : (float?)null;
                    if (_dropdownPrimitive != null)
                    {
                        modelData.PrimitiveShape = (PrimitiveShape)_dropdownPrimitive.value;
                    }
                    if (_toggleInvisibleInPlay != null)
                    {
                        modelData.InvisibleInPlayMode = _toggleInvisibleInPlay.isOn;
                    }
                }

                var updatedRules = new List<LearningExperienceEngine.DataModel.Trigger>();
                foreach (var row in _rows)
                {
                    var r = row.Rule ?? new LearningExperienceEngine.DataModel.Trigger();
                    if (string.IsNullOrWhiteSpace(r.Id)) r.Id = Guid.NewGuid().ToString("N");
                    r.IsEnabled = true;
                    r.Type = _capabilities.SupportedTriggers[Mathf.Clamp(row.TriggerDropdown.value, 0, _capabilities.SupportedTriggers.Count - 1)];
                    r.ReactionType = _capabilities.SupportedReactions[Mathf.Clamp(row.ReactionDropdown.value, 0, _capabilities.SupportedReactions.Count - 1)];

                    var eventTxt = row.EventParamInput.text?.Trim();
                    if (r.Type == TriggerType.Event) r.InputEvent = eventTxt;
                    else if (r.Type == TriggerType.SpeechKeyword) r.KeywordPhrase = eventTxt;
                    else if (r.Type == TriggerType.Proximity && float.TryParse(eventTxt, out var rad)) r.ProximityRadiusMeters = Mathf.Max(0.1f, rad);
                    else r.OutputEvent = eventTxt;

                    var reactTxt = row.ReactionValueInput.text?.Trim();
                    if (r.ReactionType == ReactionType.JumpToActivity) r.JumpToActivityId = reactTxt;
                    else if (r.ReactionType == ReactionType.EmitEvent) r.OutputEvent = reactTxt;
                    else r.OutputEventParameterValue = reactTxt;

                    if (Guid.TryParse(row.JumpStepInput.text?.Trim(), out var jumpId) && jumpId != Guid.Empty)
                    {
                        r.JumpToStepId = jumpId;
                    }
                    else
                    {
                        r.JumpToStepId = null;
                    }

                    r.PromptInjectionText = row.PromptInput.text?.Trim();
                    updatedRules.Add(r);
                }
                baseData.Triggers = updatedRules;
            }

            RootObject.Instance?.LEE?.ContentManager?.UpdateContent(_content);
            _onSaved?.Invoke();
            Destroy(gameObject);
        }

        internal static GameObject CreateOverlayCanvas(string name)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            return go;
        }

        internal static GameObject CreatePanel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            return go;
        }

        internal static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        internal static void CreateHeader(Transform parent, string title)
        {
            var go = new GameObject("Header", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().preferredHeight = 46f;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = title;
            tmp.fontSize = 28f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
        }

        internal static void CreateSectionLabel(Transform parent, string text)
        {
            var go = new GameObject("SectionLabel", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().preferredHeight = 32f;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = 22f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = new Color(0.65f, 0.72f, 1f, 1f);
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
        }

        internal static Toggle CreateToggleRow(Transform parent, string label, bool initial)
        {
            var row = new GameObject($"Toggle_{label}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.GetComponent<LayoutElement>().preferredHeight = 42f;
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            lblGo.transform.SetParent(row.transform, false);
            lblGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var tmp = lblGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 20f;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;

            var togGo = new GameObject("Check", typeof(RectTransform), typeof(Image), typeof(Toggle), typeof(LayoutElement));
            togGo.transform.SetParent(row.transform, false);
            togGo.GetComponent<LayoutElement>().preferredWidth = 42f;
            var bg = togGo.GetComponent<Image>();
            bg.color = initial ? new Color(0.36f, 0.43f, 0.94f, 1f) : new Color(0.25f, 0.27f, 0.32f, 1f);
            var tog = togGo.GetComponent<Toggle>();
            tog.targetGraphic = bg;
            tog.isOn = initial;
            tog.onValueChanged.AddListener(on => bg.color = on ? new Color(0.36f, 0.43f, 0.94f, 1f) : new Color(0.25f, 0.27f, 0.32f, 1f));
            return tog;
        }

        internal static TMP_InputField CreateInputRow(Transform parent, string label, string initial)
        {
            var row = new GameObject($"Input_{label}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.GetComponent<LayoutElement>().preferredHeight = 42f;
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            lblGo.transform.SetParent(row.transform, false);
            lblGo.GetComponent<LayoutElement>().preferredWidth = 240f;
            var tmp = lblGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 18f;
            tmp.color = new Color(0.85f, 0.86f, 0.9f, 1f);
            tmp.alignment = TextAlignmentOptions.MidlineLeft;

            var inputGo = new GameObject("Field", typeof(RectTransform), typeof(Image), typeof(TMP_InputField), typeof(LayoutElement));
            inputGo.transform.SetParent(row.transform, false);
            inputGo.GetComponent<Image>().color = new Color(0.20f, 0.22f, 0.28f, 1f);
            inputGo.GetComponent<LayoutElement>().flexibleWidth = 1f;

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(inputGo.transform, false);
            var rt = textGo.GetComponent<RectTransform>();
            StretchFull(rt);
            rt.offsetMin = new Vector2(8f, 2f);
            rt.offsetMax = new Vector2(-8f, -2f);
            var fieldTmp = textGo.GetComponent<TextMeshProUGUI>();
            fieldTmp.fontSize = 18f;
            fieldTmp.color = Color.white;
            fieldTmp.alignment = TextAlignmentOptions.MidlineLeft;

            var input = inputGo.GetComponent<TMP_InputField>();
            input.textComponent = fieldTmp;
            input.text = initial ?? string.Empty;
            return input;
        }

        internal static TMP_Dropdown CreateDropdownRow(Transform parent, string label, string[] options, int initialIndex)
        {
            var row = new GameObject($"Dropdown_{label}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.GetComponent<LayoutElement>().preferredHeight = 42f;
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            lblGo.transform.SetParent(row.transform, false);
            lblGo.GetComponent<LayoutElement>().preferredWidth = 240f;
            var tmp = lblGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 18f;
            tmp.color = new Color(0.85f, 0.86f, 0.9f, 1f);
            tmp.alignment = TextAlignmentOptions.MidlineLeft;

            var ddGo = new GameObject("Dropdown", typeof(RectTransform), typeof(Image), typeof(TMP_Dropdown), typeof(LayoutElement));
            ddGo.transform.SetParent(row.transform, false);
            ddGo.GetComponent<Image>().color = new Color(0.20f, 0.22f, 0.28f, 1f);
            ddGo.GetComponent<LayoutElement>().flexibleWidth = 1f;

            var capGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            capGo.transform.SetParent(ddGo.transform, false);
            StretchFull(capGo.GetComponent<RectTransform>());
            var capTmp = capGo.GetComponent<TextMeshProUGUI>();
            capTmp.fontSize = 18f;
            capTmp.color = Color.white;
            capTmp.alignment = TextAlignmentOptions.MidlineLeft;
            capTmp.rectTransform.offsetMin = new Vector2(8f, 0f);

            var dd = ddGo.GetComponent<TMP_Dropdown>();
            dd.captionText = capTmp;
            dd.ClearOptions();
            dd.AddOptions(options.ToList());
            dd.value = Mathf.Clamp(initialIndex, 0, Math.Max(0, options.Length - 1));
            return dd;
        }

        private static (Slider, TMP_Text) CreateSliderRow(Transform parent, string label, float min, float max, float initial)
        {
            var row = new GameObject($"Slider_{label}", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.GetComponent<LayoutElement>().preferredHeight = 42f;
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            lblGo.transform.SetParent(row.transform, false);
            lblGo.GetComponent<LayoutElement>().preferredWidth = 240f;
            var tmp = lblGo.GetComponent<TextMeshProUGUI>();
            tmp.text = $"{label}: {initial:0}°";
            tmp.fontSize = 18f;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;

            var slGo = new GameObject("Slider", typeof(RectTransform), typeof(Image), typeof(Slider), typeof(LayoutElement));
            slGo.transform.SetParent(row.transform, false);
            slGo.GetComponent<Image>().color = new Color(0.20f, 0.22f, 0.28f, 1f);
            slGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var sl = slGo.GetComponent<Slider>();
            sl.minValue = min;
            sl.maxValue = max;
            sl.value = initial;
            sl.onValueChanged.AddListener(v => tmp.text = $"{label}: {v:0}°");
            return (sl, tmp);
        }

        internal static Button CreateButton(Transform parent, string label, Color color, System.Action onClick)
        {
            var go = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            go.GetComponent<LayoutElement>().preferredHeight = 46f;

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            StretchFull(txtGo.GetComponent<RectTransform>());
            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 19f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;

            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }
    }
}
