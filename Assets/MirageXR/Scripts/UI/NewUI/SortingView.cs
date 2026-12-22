using System;
using MirageXR;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SortingView : PopupBase
{
    [SerializeField] private Button _btnClose;
    [SerializeField] private Toggle _toggleSmallCards;
    [SerializeField] private Toggle _toggleBigCards;

    [SerializeField] private Toggle _toggleShowAll;
    [SerializeField] private Toggle _toggleMyAssignments;
    [SerializeField] private Toggle _toggleMyActivities;
    [SerializeField] private Toggle _toggleByScheduledDate;
    [SerializeField] private Toggle _toggleByDate;
    [SerializeField] private Toggle _toggleByRelevance;
    [SerializeField] private Toggle _toggleGroupByTags;

    private ActivityListView_v2 _parentView;
    private int _baseBottomPadding = -1;

    public override void Initialization(Action<PopupBase> onClose, params object[] args)
    {
        base.Initialization(onClose, args);

        _btnClose.onClick.AddListener(Close);

        if (_toggleGroupByTags != null)
        {
            _toggleGroupByTags.group = null;
        }

        if (_toggleByDate != null && _toggleByRelevance != null)
        {
            var sortGroup = _toggleByScheduledDate?.group ?? _toggleByDate.group ?? _toggleByRelevance.group;
            if (_toggleByScheduledDate == null)
            {
                EnsureScheduledDateToggle(sortGroup);
            }

            SetToggleLabel(_toggleByScheduledDate, "By scheduled date");
            SetToggleLabel(_toggleByDate, "By creation date");
            SetToggleLabel(_toggleByRelevance, "By relevance");

            if (sortGroup != null)
            {
                sortGroup.allowSwitchOff = false;
                if (_toggleByScheduledDate != null)
                {
                    _toggleByScheduledDate.group = sortGroup;
                }
                _toggleByDate.group = sortGroup;
                _toggleByRelevance.group = sortGroup;
            }
        }

        SetToggles();

        _toggleShowAll.onValueChanged.AddListener(ShowAll);
        _toggleMyAssignments.onValueChanged.AddListener(ShowMyAssignments);
        _toggleMyActivities.onValueChanged.AddListener(ShowMyActivities);
        if (_toggleByScheduledDate != null)
        {
            _toggleByScheduledDate.onValueChanged.AddListener(SortByScheduledDate);
        }
        _toggleByDate.onValueChanged.AddListener(SortByDate);
        _toggleByRelevance.onValueChanged.AddListener(SortByRelevance);

        _toggleSmallCards.onValueChanged.AddListener(ShowSmallCard);
        _toggleBigCards.onValueChanged.AddListener(ShowBigCard);

        if (_toggleGroupByTags != null)
        {
            _toggleGroupByTags.onValueChanged.AddListener(OnGroupByTagsChanged);
        }

        ApplyBottomSafeAreaPadding();
    }

    private void ApplyBottomSafeAreaPadding()
    {
        var layoutGroup = GetComponent<VerticalLayoutGroup>();
        if (layoutGroup == null)
        {
            return;
        }

        if (_baseBottomPadding < 0)
        {
            _baseBottomPadding = layoutGroup.padding.bottom;
        }

        float bottomInsetPixels = Screen.safeArea.yMin;
        int extraBottomPadding = 0;
        if (bottomInsetPixels > 0f)
        {
            var canvas = GetComponentInParent<Canvas>();
            float scaleFactor = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
            extraBottomPadding = Mathf.CeilToInt(bottomInsetPixels / scaleFactor);
        }

        layoutGroup.padding.bottom = _baseBottomPadding + extraBottomPadding;
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)transform);
    }

    private void OnGroupByTagsChanged(bool value)
    {
        LearningExperienceEngine.UserSettings.groupByTags = value;
        PlayerPrefs.Save();
        _parentView.UpdateView();
    }

    private void SetToggles()
    {
        if (LearningExperienceEngine.UserSettings.showBigCards)
        {
            _toggleBigCards.SetIsOnWithoutNotify(true);
            _toggleSmallCards.SetIsOnWithoutNotify(false);
        }
        else
        {
            _toggleSmallCards.SetIsOnWithoutNotify(true);
            _toggleBigCards.SetIsOnWithoutNotify(false);
        }

        switch (LearningExperienceEngine.UserSettings.currentShowby)
        {
            case LearningExperienceEngine.UserSettings.ShowBy.ALL:
                _toggleShowAll.SetIsOnWithoutNotify(true);
                _toggleMyAssignments.SetIsOnWithoutNotify(false);
                _toggleMyActivities.SetIsOnWithoutNotify(false);
                break;
            case LearningExperienceEngine.UserSettings.ShowBy.MYACTIVITIES:
                _toggleMyActivities.SetIsOnWithoutNotify(true);
                _toggleShowAll.SetIsOnWithoutNotify(false);
                _toggleMyAssignments.SetIsOnWithoutNotify(false);
                break;
            case LearningExperienceEngine.UserSettings.ShowBy.MYASSIGNMENTS:
                _toggleMyAssignments.SetIsOnWithoutNotify(true);
                _toggleShowAll.SetIsOnWithoutNotify(false);
                _toggleMyActivities.SetIsOnWithoutNotify(false);
                break;
        }

        switch (LearningExperienceEngine.UserSettings.currentSortby)
        {
            case LearningExperienceEngine.UserSettings.SortBy.TRAINING_DATE:
                _toggleByScheduledDate?.SetIsOnWithoutNotify(true);
                _toggleByDate.SetIsOnWithoutNotify(false);
                _toggleByRelevance.SetIsOnWithoutNotify(false);
                break;
            case LearningExperienceEngine.UserSettings.SortBy.DATE:
                _toggleByDate.SetIsOnWithoutNotify(true);
                _toggleByRelevance.SetIsOnWithoutNotify(false);
                _toggleByScheduledDate?.SetIsOnWithoutNotify(false);
                break;
            case LearningExperienceEngine.UserSettings.SortBy.RELEVEANCE:
                _toggleByRelevance.SetIsOnWithoutNotify(true);
                _toggleByDate.SetIsOnWithoutNotify(false);
                _toggleByScheduledDate?.SetIsOnWithoutNotify(false);
                break;
        }

        if (_toggleGroupByTags != null)
        {
            _toggleGroupByTags.SetIsOnWithoutNotify(LearningExperienceEngine.UserSettings.groupByTags);
        }
    }

    protected override bool TryToGetArguments(params object[] args)
    {
        try
        {
            _parentView = (ActivityListView_v2)args[0];
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void ShowSmallCard(bool value)
    {
        if (value)
        {
            LearningExperienceEngine.UserSettings.showBigCards = false;
            PlayerPrefs.Save();
            _toggleBigCards.SetIsOnWithoutNotify(false);
            _parentView.UpdateView();
            Close();
        }
    }

    private void ShowBigCard(bool value)
    {
        if (value)
        {
            LearningExperienceEngine.UserSettings.showBigCards = true;
            PlayerPrefs.Save();
            _toggleSmallCards.SetIsOnWithoutNotify(false);
            _parentView.UpdateView();
            Close();
        }
    }

    private void ShowAll(bool value)
    {
        if (value)
        {
            LearningExperienceEngine.UserSettings.currentShowby = LearningExperienceEngine.UserSettings.ShowBy.ALL;
            _toggleMyAssignments.SetIsOnWithoutNotify(false);
            _toggleMyActivities.SetIsOnWithoutNotify(false);

            _parentView.OnShowByChanged();
            Close();
        }
    }

    private void ShowMyAssignments(bool value)
    {
        if (value)
        {
            LearningExperienceEngine.UserSettings.currentShowby = LearningExperienceEngine.UserSettings.ShowBy.MYASSIGNMENTS;
            _toggleShowAll.SetIsOnWithoutNotify(false);
            _toggleMyActivities.SetIsOnWithoutNotify(false);

            _parentView.OnShowByChanged();
            Close();
        }
    }

    private void ShowMyActivities(bool value)
    {
        if (value)
        {
            LearningExperienceEngine.UserSettings.currentShowby = LearningExperienceEngine.UserSettings.ShowBy.MYACTIVITIES;
            _toggleShowAll.SetIsOnWithoutNotify(false);
            _toggleMyAssignments.SetIsOnWithoutNotify(false);

            _parentView.OnShowByChanged();
            Close();
        }
    }

    private void SortByDate(bool value)
    {
        if (value)
        {
            LearningExperienceEngine.UserSettings.currentSortby = LearningExperienceEngine.UserSettings.SortBy.DATE;
            PlayerPrefs.Save();
            _toggleByRelevance.SetIsOnWithoutNotify(false);
            _toggleByScheduledDate?.SetIsOnWithoutNotify(false);

            _parentView.OnSortByChanged();
            Close();
        }
    }

    private void SortByScheduledDate(bool value)
    {
        if (value)
        {
            LearningExperienceEngine.UserSettings.currentSortby = LearningExperienceEngine.UserSettings.SortBy.TRAINING_DATE;
            PlayerPrefs.Save();
            _toggleByDate.SetIsOnWithoutNotify(false);
            _toggleByRelevance.SetIsOnWithoutNotify(false);

            _parentView.OnSortByChanged();
            Close();
        }
    }

    private void SortByRelevance(bool value)
    {
        if (value)
        {
            LearningExperienceEngine.UserSettings.currentSortby = LearningExperienceEngine.UserSettings.SortBy.RELEVEANCE;
            PlayerPrefs.Save();
            _toggleByDate.SetIsOnWithoutNotify(false);
            _toggleByScheduledDate?.SetIsOnWithoutNotify(false);

            _parentView.OnSortByChanged();
            Close();
        }
    }

    private void EnsureScheduledDateToggle(ToggleGroup sortGroup)
    {
        if (_toggleByScheduledDate != null || _toggleByDate == null)
        {
            return;
        }

        // RoundCheckbox prefab puts Text (TMP) and Toggle as siblings under the row root.
        var row = _toggleByDate.transform.parent != null ? _toggleByDate.transform.parent : _toggleByDate.transform;
        var container = row.parent;
        var clone = Instantiate(row.gameObject, container);
        clone.name = "ByScheduledDate";
        clone.transform.SetSiblingIndex(row.GetSiblingIndex());
        _toggleByScheduledDate = clone.GetComponentInChildren<Toggle>(true);
        if (_toggleByScheduledDate != null)
        {
            _toggleByScheduledDate.onValueChanged.RemoveAllListeners();
            _toggleByScheduledDate.group = sortGroup;
            SetToggleLabel(_toggleByScheduledDate, "By scheduled date");
        }
    }

    private static void SetToggleLabel(Toggle toggle, string text)
    {
        if (toggle == null) return;
        var tmp = toggle.GetComponentInChildren<TMP_Text>(true)
            ?? (toggle.transform.parent != null ? toggle.transform.parent.GetComponentInChildren<TMP_Text>(true) : null);
        if (tmp != null)
        {
            tmp.text = text;
        }
    }
}
