using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    /// <summary>
    /// Prefab-backed authoring popup for Content interaction settings across Mobile and Spatial UI.
    /// Opened via <see cref="PopupsViewer.Show"/> using the platform's dedicated popup prefab.
    /// </summary>
    public class InteractionSettingsPanel : PopupBase
    {
        [Header("Header & Actions")]
        [SerializeField] private TMP_Text _txtHeader;
        [SerializeField] private Button _btnClose;
        [SerializeField] private Button _btnCancel;
        [SerializeField] private Button _btnSave;
        [SerializeField] private Button _btnAddRule;

        [Header("Common Flags")]
        [SerializeField] private Toggle _toggleInteractionEnabled;
        [SerializeField] private GameObject _rowVisibleOnStepStart;
        [SerializeField] private Toggle _toggleVisibleOnStepStart;
        [SerializeField] private GameObject _rowPlayOnStepStart;
        [SerializeField] private Toggle _togglePlayOnStepStart;

        [Header("3D Model Placement Target")]
        [SerializeField] private GameObject _placementSectionRoot;
        [SerializeField] private Toggle _togglePlacementEnabled;
        [SerializeField] private Toggle _toggleShowGhost;
        [SerializeField] private Toggle _toggleGuidingLine;
        [SerializeField] private Toggle _toggleLockOnCorrect;
        [SerializeField] private Toggle _toggleReturnOnIncorrect;
        [SerializeField] private TMP_InputField _inputPosTolerance;
        [SerializeField] private Toggle _toggleCheckRotation;
        [SerializeField] private TMP_InputField _inputRotationTolerance;
        [SerializeField] private Button _btnPrimitiveShape;
        [SerializeField] private TMP_Text _txtPrimitiveShape;
        [SerializeField] private Toggle _toggleInvisibleInPlay;

        [Header("Trigger Rules")]
        [SerializeField] private Transform _rulesContainer;
        [SerializeField] private InteractionRuleRowView _ruleRowPrefab;

        private Content _content;
        private InteractionCapabilities _capabilities;
        private Action _onSaved;
        private readonly List<InteractionRuleRowView> _rows = new();
        private readonly PrimitiveShape[] _primitiveShapes = (PrimitiveShape[])Enum.GetValues(typeof(PrimitiveShape));
        private int _primitiveIndex;

        public static InteractionCapabilities BuildDefaultCapabilities(ContentType type)
        {
            return type switch
            {
                ContentType.Model => new InteractionCapabilities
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

        protected override bool TryToGetArguments(params object[] args)
        {
            _content = null;
            _capabilities = null;
            _onSaved = null;

            if (args == null)
            {
                return false;
            }

            foreach (var arg in args)
            {
                switch (arg)
                {
                    case Content content:
                        _content = content;
                        break;
                    case InteractionCapabilities caps:
                        _capabilities = caps;
                        break;
                    case Action callback:
                        _onSaved = callback;
                        break;
                }
            }

            if (_content == null)
            {
                return false;
            }

            _capabilities ??= BuildDefaultCapabilities(_content.Type);
            return true;
        }

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);
            transform.localScale = Vector3.one;

            WireStaticListeners();

            if (_content == null)
            {
                return;
            }

            if (_txtHeader != null)
            {
                _txtHeader.text = $"Interactions — {_content.Type}";
            }

            var baseData = _content.BaseContentData;
            SetToggleValue(_toggleInteractionEnabled, baseData?.InteractionEnabled ?? false);

            if (_rowVisibleOnStepStart != null)
            {
                _rowVisibleOnStepStart.SetActive(_capabilities.SupportsVisibleOnStepStart);
            }
            SetToggleValue(_toggleVisibleOnStepStart, _content.VisibleOnStepStart);

            if (_rowPlayOnStepStart != null)
            {
                _rowPlayOnStepStart.SetActive(_capabilities.SupportsPlayOnStepStart);
            }
            SetToggleValue(_togglePlayOnStepStart, _content.PlayOnStepStart);

            bool showPlacement = _capabilities.SupportsPlacementTarget && baseData is ModelContentData;
            if (_placementSectionRoot != null)
            {
                _placementSectionRoot.SetActive(showPlacement);
            }

            if (showPlacement && baseData is ModelContentData modelData)
            {
                var pt = modelData.PlacementTarget ?? new PlacementTargetData();
                SetToggleValue(_togglePlacementEnabled, pt.Enabled);
                SetToggleValue(_toggleShowGhost, pt.ShowGhostTarget);
                SetToggleValue(_toggleGuidingLine, pt.ShowGuidingLine);
                SetToggleValue(_toggleLockOnCorrect, pt.SnapOnCorrect);
                SetToggleValue(_toggleReturnOnIncorrect, pt.ReturnToStartOnIncorrect);

                if (_inputPosTolerance != null)
                {
                    _inputPosTolerance.text = pt.PositionToleranceMeters.ToString("0.00", CultureInfo.InvariantCulture);
                }

                SetToggleValue(_toggleCheckRotation, pt.OrientationToleranceDegrees.HasValue);
                if (_inputRotationTolerance != null)
                {
                    _inputRotationTolerance.text = (pt.OrientationToleranceDegrees ?? 15f).ToString("0.#", CultureInfo.InvariantCulture);
                    _inputRotationTolerance.interactable = pt.OrientationToleranceDegrees.HasValue;
                }

                _primitiveIndex = Mathf.Max(0, Array.IndexOf(_primitiveShapes, modelData.PrimitiveShape));
                RefreshPrimitiveLabel();
                SetToggleValue(_toggleInvisibleInPlay, modelData.InvisibleInPlayMode);
            }

            RebuildRuleRows(baseData?.Triggers);
        }

        private void WireStaticListeners()
        {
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

            if (_btnAddRule != null)
            {
                _btnAddRule.onClick.RemoveListener(OnAddRuleClicked);
                _btnAddRule.onClick.AddListener(OnAddRuleClicked);
            }

            if (_btnPrimitiveShape != null)
            {
                _btnPrimitiveShape.onClick.RemoveListener(CyclePrimitiveShape);
                _btnPrimitiveShape.onClick.AddListener(CyclePrimitiveShape);
            }

            if (_toggleCheckRotation != null)
            {
                _toggleCheckRotation.onValueChanged.RemoveListener(OnCheckRotationChanged);
                _toggleCheckRotation.onValueChanged.AddListener(OnCheckRotationChanged);
            }
        }

        private void OnCheckRotationChanged(bool enabled)
        {
            if (_inputRotationTolerance != null)
            {
                _inputRotationTolerance.interactable = enabled;
            }
        }

        private void CyclePrimitiveShape()
        {
            if (_primitiveShapes.Length == 0)
            {
                return;
            }

            _primitiveIndex = (_primitiveIndex + 1) % _primitiveShapes.Length;
            RefreshPrimitiveLabel();
        }

        private void RefreshPrimitiveLabel()
        {
            if (_txtPrimitiveShape != null && _primitiveShapes.Length > 0)
            {
                _txtPrimitiveShape.text = _primitiveShapes[Mathf.Clamp(_primitiveIndex, 0, _primitiveShapes.Length - 1)].ToString();
            }
        }

        private void RebuildRuleRows(List<LearningExperienceEngine.DataModel.Trigger> existingRules)
        {
            foreach (var row in _rows)
            {
                if (row != null)
                {
                    Destroy(row.gameObject);
                }
            }
            _rows.Clear();

            if (existingRules == null)
            {
                return;
            }

            foreach (var rule in existingRules.Where(r => r != null))
            {
                AddRuleRow(rule);
            }
        }

        private void OnAddRuleClicked()
        {
            AddRuleRow(new LearningExperienceEngine.DataModel.Trigger
            {
                Id = Guid.NewGuid().ToString("N"),
                IsEnabled = true,
                Type = _capabilities?.SupportedTriggers?.FirstOrDefault() ?? TriggerType.Tap,
                ReactionType = _capabilities?.SupportedReactions?.FirstOrDefault() ?? ReactionType.EmitEvent
            });
        }

        private void AddRuleRow(LearningExperienceEngine.DataModel.Trigger rule)
        {
            if (_ruleRowPrefab == null || _rulesContainer == null)
            {
                Debug.LogError("[InteractionSettingsPanel] _ruleRowPrefab or _rulesContainer is not assigned.");
                return;
            }

            var row = Instantiate(_ruleRowPrefab, _rulesContainer);
            row.Initialize(rule, _capabilities.SupportedTriggers, _capabilities.SupportedReactions, RemoveRuleRow);
            _rows.Add(row);
        }

        private void RemoveRuleRow(InteractionRuleRowView row)
        {
            if (row == null)
            {
                return;
            }

            _rows.Remove(row);
            Destroy(row.gameObject);
        }

        private void SaveAndClose()
        {
            if (_content == null)
            {
                Close();
                return;
            }

            if (_toggleVisibleOnStepStart != null && _capabilities.SupportsVisibleOnStepStart)
            {
                _content.VisibleOnStepStart = _toggleVisibleOnStepStart.isOn;
            }

            if (_togglePlayOnStepStart != null && _capabilities.SupportsPlayOnStepStart)
            {
                _content.PlayOnStepStart = _togglePlayOnStepStart.isOn;
            }

            var baseData = _content.BaseContentData;
            if (baseData != null)
            {
                if (_toggleInteractionEnabled != null)
                {
                    baseData.InteractionEnabled = _toggleInteractionEnabled.isOn;
                }

                if (_capabilities.SupportsPlacementTarget && baseData is ModelContentData modelData)
                {
                    modelData.PlacementTarget ??= new PlacementTargetData();
                    modelData.PlacementTarget.Enabled = _togglePlacementEnabled != null && _togglePlacementEnabled.isOn;
                    modelData.PlacementTarget.ShowGhostTarget = _toggleShowGhost != null && _toggleShowGhost.isOn;
                    modelData.PlacementTarget.ShowGuidingLine = _toggleGuidingLine != null && _toggleGuidingLine.isOn;
                    modelData.PlacementTarget.SnapOnCorrect = _toggleLockOnCorrect != null && _toggleLockOnCorrect.isOn;
                    modelData.PlacementTarget.ReturnToStartOnIncorrect = _toggleReturnOnIncorrect != null && _toggleReturnOnIncorrect.isOn;

                    if (_inputPosTolerance != null && float.TryParse(_inputPosTolerance.text, NumberStyles.Float, CultureInfo.InvariantCulture, out var posTol))
                    {
                        modelData.PlacementTarget.PositionToleranceMeters = Mathf.Clamp(posTol, 0.01f, 2f);
                    }

                    if (_toggleCheckRotation != null && _toggleCheckRotation.isOn &&
                        _inputRotationTolerance != null &&
                        float.TryParse(_inputRotationTolerance.text, NumberStyles.Float, CultureInfo.InvariantCulture, out var rotTol))
                    {
                        modelData.PlacementTarget.OrientationToleranceDegrees = Mathf.Clamp(rotTol, 1f, 180f);
                    }
                    else
                    {
                        modelData.PlacementTarget.OrientationToleranceDegrees = null;
                    }

                    modelData.PrimitiveShape = _primitiveShapes[Mathf.Clamp(_primitiveIndex, 0, _primitiveShapes.Length - 1)];

                    if (_toggleInvisibleInPlay != null)
                    {
                        modelData.InvisibleInPlayMode = _toggleInvisibleInPlay.isOn;
                    }
                }

                var updatedRules = new List<LearningExperienceEngine.DataModel.Trigger>(_rows.Count);
                foreach (var row in _rows)
                {
                    if (row != null)
                    {
                        updatedRules.Add(row.BuildTrigger());
                    }
                }
                baseData.Triggers = updatedRules;
            }

            RootObject.Instance?.LEE?.ContentManager?.UpdateContent(_content);
            _onSaved?.Invoke();
            Close();
        }

        internal static void SetToggleValue(Toggle toggle, bool value)
        {
            if (toggle == null)
            {
                return;
            }

            toggle.SetIsOnWithoutNotify(value);
            var switchToggle = toggle.GetComponent<SwitchToggle>();
            if (switchToggle != null)
            {
                switchToggle.EnsureInitialized();
                switchToggle.ForceUpdateView();
            }
        }
    }
}
