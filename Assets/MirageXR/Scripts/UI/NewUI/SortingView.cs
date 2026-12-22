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
    [SerializeField] private Toggle _toggleByDate;
    [SerializeField] private Toggle _toggleByRelevance;
    [SerializeField] private Toggle _toggleGroupByTags;

    private Toggle _toggleByTrainingDate;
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
            var sortGroup = _toggleByDate.group ?? _toggleByRelevance.group;
            EnsureTrainingDateToggle(sortGroup);
            SetToggleLabel(_toggleByDate, "By creation date");

            if (sortGroup != null)
            {
                sortGroup.allowSwitchOff = false;
                _toggleByDate.group = sortGroup;
                _toggleByRelevance.group = sortGroup;
                if (_toggleByTrainingDate != null)
                {
                    _toggleByTrainingDate.group = sortGroup;
                }
            }
        }

        SetToggles();

        _toggleShowAll.onValueChanged.AddListener(ShowAll);
        _toggleMyAssignments.onValueChanged.AddListener(ShowMyAssignments);
        _toggleMyActivities.onValueChanged.AddListener(ShowMyActivities);
        _toggleByDate.onValueChanged.AddListener(SortByDate);
        _toggleByRelevance.onValueChanged.AddListener(SortByRelevance);
        if (_toggleByTrainingDate != null)
        {
            _toggleByTrainingDate.onValueChanged.AddListener(SortByTrainingDate);
        }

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
                _toggleByTrainingDate?.SetIsOnWithoutNotify(true);
                _toggleByDate.SetIsOnWithoutNotify(false);
                _toggleByRelevance.SetIsOnWithoutNotify(false);
                break;
            case LearningExperienceEngine.UserSettings.SortBy.DATE:
                _toggleByDate.SetIsOnWithoutNotify(true);
                _toggleByRelevance.SetIsOnWithoutNotify(false);
                _toggleByTrainingDate?.SetIsOnWithoutNotify(false);
                break;
            case LearningExperienceEngine.UserSettings.SortBy.RELEVEANCE:
                _toggleByRelevance.SetIsOnWithoutNotify(true);
                _toggleByDate.SetIsOnWithoutNotify(false);
                _toggleByTrainingDate?.SetIsOnWithoutNotify(false);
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
            _toggleByRelevance.SetIsOnWithoutNotify(false);
            _toggleByTrainingDate?.SetIsOnWithoutNotify(false);

            _parentView.OnSortByChanged();
            Close();
        }
    }

    private void SortByTrainingDate(bool value)
    {
        if (value)
        {
            LearningExperienceEngine.UserSettings.currentSortby = LearningExperienceEngine.UserSettings.SortBy.TRAINING_DATE;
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
            _toggleByDate.SetIsOnWithoutNotify(false);
            _toggleByTrainingDate?.SetIsOnWithoutNotify(false);

            _parentView.OnSortByChanged();
            Close();
        }
    }

    private void EnsureTrainingDateToggle(ToggleGroup sortGroup)
    {
        if (_toggleByTrainingDate != null || _toggleByDate == null)
        {
            return;
        }

        var parent = _toggleByDate.transform.parent;
        var clone = Instantiate(_toggleByDate.gameObject, parent);
        clone.name = "ByTrainingDate";
        clone.transform.SetSiblingIndex(_toggleByDate.transform.GetSiblingIndex());
        _toggleByTrainingDate = clone.GetComponent<Toggle>();
        if (_toggleByTrainingDate != null)
        {
            _toggleByTrainingDate.onValueChanged.RemoveAllListeners();
            _toggleByTrainingDate.group = sortGroup;
            SetToggleLabel(_toggleByTrainingDate, "By training date");
        }
    }

    private static void SetToggleLabel(Toggle toggle, string text)
    {
        if (toggle == null) return;
        var tmp = toggle.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null)
        {
            tmp.text = text;
        }
    }
}
