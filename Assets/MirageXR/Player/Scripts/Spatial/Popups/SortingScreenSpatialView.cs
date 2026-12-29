using System;
using System.Collections.Generic;
using LearningExperienceEngine;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    public class SortingScreenSpatialView : PopupBase
    {
        public static event System.Action OnSortingSettingsChanged;

        [SerializeField] private Button _btnClose;
        [SerializeField] private Toggle _toggleGroupByTags;

        private Toggle _toggleShowAll;
        private Toggle _toggleMyAssignments;
        private Toggle _toggleMyActivities;

        private Toggle _toggleByTrainingDate;
        private Toggle _toggleByCreationDate;
        private Toggle _toggleByRelevance;

        protected override bool TryToGetArguments(params object[] args)
        {
            return true;
        }

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);

            _btnClose?.onClick.AddListener(Close);

            ConfigureFilterSection();
            ConfigureSortBySection();
            ConfigureGroupSection();

            var sortPanel = FindChildByName("Panel_SortBy");
            if (sortPanel != null && sortPanel.parent is RectTransform contentRect)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
            }
            if (transform is RectTransform rootRect)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);
            }
        }

        private void ConfigureFilterSection()
        {
            var panel = FindChildByName("Panel_Filters");
            if (panel == null) return;

            var group = panel.GetComponent<ToggleGroup>() ?? panel.gameObject.AddComponent<ToggleGroup>();
            group.allowSwitchOff = false;

            var toggles = CollectItemToggles(panel);
            if (toggles.Count < 3) return;

            _toggleShowAll = toggles[0];
            _toggleMyAssignments = toggles[1];
            _toggleMyActivities = toggles[2];

            var bottomContent = panel.Find("BottomContent");

            // Hide obsolete legacy Moodle placeholder filters (e.g. 4th "Not enrolled" toggle).
            for (var i = 3; i < toggles.Count; i++)
            {
                if (toggles[i] != null)
                {
                    var row = FindDirectChildRow(toggles[i].transform, bottomContent ?? panel);
                    row.SetActive(false);
                }
            }

            SetupRadioToggle(_toggleShowAll, group, "Show all", UserSettings.currentShowby == UserSettings.ShowBy.ALL, isOn =>
            {
                if (!isOn) return;
                UserSettings.currentShowby = UserSettings.ShowBy.ALL;
                OnSortingSettingsChanged?.Invoke();
            });
            SetupRadioToggle(_toggleMyAssignments, group, "My assignments", UserSettings.currentShowby == UserSettings.ShowBy.MYASSIGNMENTS, isOn =>
            {
                if (!isOn) return;
                UserSettings.currentShowby = UserSettings.ShowBy.MYASSIGNMENTS;
                OnSortingSettingsChanged?.Invoke();
            });
            SetupRadioToggle(_toggleMyActivities, group, "My activities", UserSettings.currentShowby == UserSettings.ShowBy.MYACTIVITIES, isOn =>
            {
                if (!isOn) return;
                UserSettings.currentShowby = UserSettings.ShowBy.MYACTIVITIES;
                OnSortingSettingsChanged?.Invoke();
            });

            ResizeSectionPanel(panel, 3, "Header");
        }

        private void ConfigureSortBySection()
        {
            var panel = FindChildByName("Panel_SortBy");
            if (panel == null) return;

            var group = panel.GetComponent<ToggleGroup>() ?? panel.gameObject.AddComponent<ToggleGroup>();
            group.allowSwitchOff = false;

            var toggles = CollectItemToggles(panel);
            if (toggles.Count < 2) return;

            var bottomContent = panel.Find("BottomContent");

            // Ensure a 3rd toggle exists for "By training date" (cloning the first item row).
            if (toggles.Count < 3)
            {
                var templateRow = FindDirectChildRow(toggles[0].transform, bottomContent ?? panel);
                var clone = Instantiate(templateRow, templateRow.transform.parent);
                clone.name = "Toggle_ByTrainingDate";
                clone.transform.SetSiblingIndex(templateRow.transform.GetSiblingIndex());
                var clonedToggle = clone.GetComponentInChildren<Toggle>(true);
                if (clonedToggle != null)
                {
                    toggles.Insert(0, clonedToggle);
                }
            }

            if (toggles.Count < 3) return;

            _toggleByTrainingDate = toggles[0];
            _toggleByCreationDate = toggles[1];
            _toggleByRelevance = toggles[2];

            SetupRadioToggle(_toggleByTrainingDate, group, "By training date", UserSettings.currentSortby == UserSettings.SortBy.TRAINING_DATE, isOn =>
            {
                if (!isOn) return;
                UserSettings.currentSortby = UserSettings.SortBy.TRAINING_DATE;
                OnSortingSettingsChanged?.Invoke();
            });
            SetupRadioToggle(_toggleByCreationDate, group, "By creation date", UserSettings.currentSortby == UserSettings.SortBy.DATE, isOn =>
            {
                if (!isOn) return;
                UserSettings.currentSortby = UserSettings.SortBy.DATE;
                OnSortingSettingsChanged?.Invoke();
            });
            SetupRadioToggle(_toggleByRelevance, group, "By relevance", UserSettings.currentSortby == UserSettings.SortBy.RELEVEANCE, isOn =>
            {
                if (!isOn) return;
                UserSettings.currentSortby = UserSettings.SortBy.RELEVEANCE;
                OnSortingSettingsChanged?.Invoke();
            });

            ResizeSectionPanel(panel, 3, "TopContent");
        }

        private void ConfigureGroupSection()
        {
            if (_toggleGroupByTags == null)
            {
                var allToggles = GetComponentsInChildren<Toggle>(true);
                foreach (var toggle in allToggles)
                {
                    var parentText = toggle.transform.parent != null ? toggle.transform.parent.GetComponentInChildren<TMP_Text>(true) : null;
                    if (parentText != null && parentText.text != null && parentText.text.IndexOf("Group by tags", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _toggleGroupByTags = toggle;
                        break;
                    }
                }

                if (_toggleGroupByTags == null)
                {
                    var groupPanel = FindChildByName("Panel_Groups");
                    if (groupPanel != null)
                    {
                        _toggleGroupByTags = groupPanel.GetComponentInChildren<Toggle>(true);
                    }
                }
            }

            if (_toggleGroupByTags != null)
            {
                _toggleGroupByTags.group = null;
                _toggleGroupByTags.onValueChanged.RemoveListener(OnGroupByTagsChanged);
                _toggleGroupByTags.SetIsOnWithoutNotify(UserSettings.groupByTags);
                _toggleGroupByTags.onValueChanged.AddListener(OnGroupByTagsChanged);
            }
        }

        private void OnGroupByTagsChanged(bool value)
        {
            UserSettings.groupByTags = value;
            PlayerPrefs.Save();
            OnSortingSettingsChanged?.Invoke();
        }

        private Transform FindChildByName(string childName)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == childName)
                {
                    return t;
                }
            }
            return null;
        }

        private static List<Toggle> CollectItemToggles(Transform panel)
        {
            var result = new List<Toggle>();
            foreach (var toggle in panel.GetComponentsInChildren<Toggle>(true))
            {
                if (toggle != null && toggle.gameObject.activeInHierarchy)
                {
                    result.Add(toggle);
                }
            }
            if (result.Count == 0)
            {
                result.AddRange(panel.GetComponentsInChildren<Toggle>(true));
            }
            return result;
        }

        private static void SetupRadioToggle(Toggle toggle, ToggleGroup group, string label, bool isOn, UnityEngine.Events.UnityAction<bool> handler)
        {
            if (toggle == null) return;
            toggle.onValueChanged.RemoveAllListeners();
            toggle.group = group;
            SetToggleLabel(toggle, label);
            toggle.SetIsOnWithoutNotify(isOn);
            toggle.onValueChanged.AddListener(handler);
        }

        private static GameObject FindDirectChildRow(Transform descendant, Transform container)
        {
            if (descendant == null) return null;
            if (container != null)
            {
                var current = descendant;
                while (current != null && current.parent != null)
                {
                    if (current.parent == container)
                    {
                        return current.gameObject;
                    }
                    current = current.parent;
                }
            }

            return descendant.parent != null ? descendant.parent.gameObject : descendant.gameObject;
        }

        private static void ResizeSectionPanel(Transform panel, int activeRowCount, string headerChildName)
        {
            if (panel is not RectTransform panelRect) return;

            var bottomContent = panel.Find("BottomContent") as RectTransform;
            var headerRect = panel.Find(headerChildName) as RectTransform;
            var headerHeight = headerRect != null && headerRect.sizeDelta.y > 0f ? headerRect.sizeDelta.y : 60f;

            var rowHeight = 60f;
            var paddingVertical = 0f;
            var spacing = 0f;

            if (bottomContent != null)
            {
                for (var i = 0; i < bottomContent.childCount; i++)
                {
                    var child = bottomContent.GetChild(i);
                    if (child.gameObject.activeSelf && child is RectTransform childRect && childRect.sizeDelta.y > 0f)
                    {
                        rowHeight = childRect.sizeDelta.y;
                        break;
                    }
                }

                var vlg = bottomContent.GetComponent<VerticalLayoutGroup>();
                if (vlg != null)
                {
                    paddingVertical = vlg.padding.top + vlg.padding.bottom;
                    spacing = vlg.spacing;
                }
            }

            var targetHeight = headerHeight + paddingVertical + (activeRowCount * rowHeight) + (Mathf.Max(0, activeRowCount - 1) * spacing);
            panelRect.sizeDelta = new Vector2(panelRect.sizeDelta.x, targetHeight);

            var layoutElement = panelRect.GetComponent<LayoutElement>();
            if (layoutElement != null && layoutElement.preferredHeight > 0f)
            {
                layoutElement.preferredHeight = targetHeight;
            }

            if (bottomContent != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(bottomContent);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);
        }

        private static void SetToggleLabel(Toggle toggle, string text)
        {
            var container = toggle.transform.parent != null ? toggle.transform.parent : toggle.transform;
            var tmp = container.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null)
            {
                tmp.text = text;
            }
        }
    }
}
