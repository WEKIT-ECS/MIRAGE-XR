using DG.Tweening;
using MirageXR;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.DTOs;
using LearningExperienceEngine.NewDataModel;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public class ActivityListView_v2 : BaseView
{
    private const float HIDED_SIZE = 80f;
    private const float HIDE_ANIMATION_TIME = 0.5f;

    [SerializeField] private Button _btnFilter;
    [SerializeField] private Button _btnSortOrder;
    [SerializeField] private RectTransform _sortOrderIcon;
    [SerializeField] private Transform _listTransform;
    [SerializeField] private ActivityListItem_v2 _smallItemPrefab;
    [SerializeField] private ActivityListItem_v2 _bigItemPrefab;
    [SerializeField] private SortingView _sortingPrefab;

    [Space]
    [SerializeField] private Button _btnArrow;
    [SerializeField] private GameObject _backToActivity;
    [SerializeField] private Button _btnBackToActivity;
    [SerializeField] private Button _btnRestartActivity;
    [SerializeField] private RectTransform _panel;
    [SerializeField] private GameObject _arrowDown;
    [SerializeField] private GameObject _arrowUp;
    [SerializeField] private TMP_Text _txtShowby;
    [SerializeField] private TMP_Text _txtSortby;
    [SerializeField] private Button _btnScanQRCode;
    [SerializeField] private QRCodeScannerMobileView _qrScannerViewPrefab;

    private QRCodeScannerMobileView _activeScannerView;

    private List<LearningExperienceEngine.SessionContainer> _content;
    private readonly List<ActivityListItem_v2> _items = new List<ActivityListItem_v2>();
    private bool _interactable = true;
    private static bool _orderByRelavance = false;
    private bool _sortAscending = false;
    private Vector2 _panelSize;

    public List<LearningExperienceEngine.SessionContainer> content => _content;

    //private List<Activity> _activities;
    
    private RootView_v2 rootView => (RootView_v2)_parentView;

    public override void Initialization(BaseView parentView)
    {
        base.Initialization(parentView);

        _btnFilter.onClick.AddListener(OnByDateClick);
        if (_btnSortOrder != null)
        {
            _btnSortOrder.onClick.AddListener(OnSortOrderToggleClicked);
        }
        UpdateSortOrderIcon();
        _btnBackToActivity.onClick.AddListener(OnBackToActivityButton);
        _btnRestartActivity.onClick.AddListener(OnRestartActivityButton);
        _backToActivity.gameObject.SetActive(false);
        _btnArrow.onClick.AddListener(OnArrowButtonPressed);
        _arrowDown.SetActive(true);
        _arrowUp.SetActive(false);

        if (_btnScanQRCode != null)
        {
            _btnScanQRCode.onClick.AddListener(OnScanQRCodeClicked);
        }

        _panelSize = _panel.sizeDelta;

        LearningExperienceEngine.EventManager.OnStartActivity += ShowBackButtons;
        RootObject.Instance.LEE.ActivityManager.OnActivitiesFetched += OnActivitiesFetched;
        if (RootObject.Instance.LEE.ActivityEventManager != null)
        {
            RootObject.Instance.LEE.ActivityEventManager.OnSummariesUpdated += OnSummariesUpdated;
            RootObject.Instance.LEE.ActivityEventManager.OnActivityListInvalidated += OnActivityListInvalidated;
        }
        RootObject.Instance.LEE.AuthorizationManager.OnLoginCompleted += OnLoginCompleted;
        RootObject.Instance.LEE.AuthorizationManager.OnPrivilegesChanged += OnPrivilegesChanged;
        UpdateCreateButtonState();

        //RootObject.Instance.ActivityManager.OnActivitiesFetched += OnActivitiesFetched;
    }

    private void OnPrivilegesChanged()
    {
        UpdateCreateButtonState();
        foreach (var item in _items)
        {
            if (item != null)
            {
                item.RefreshDeletePermission();
            }
        }
    }

    private void UpdateCreateButtonState()
    {
        if (rootView?.bottomPanelView?.btnCreate != null)
        {
            rootView.bottomPanelView.btnCreate.gameObject.SetActive(RootObject.Instance.LEE.AuthorizationManager.CanCreateActivity);
        }
    }

    private void OnLoginCompleted(string accessToken)
    {
        RootObject.Instance.LEE.ActivityManager.FetchActivitiesAsync();
    }

    private string _activeTagFilter;
    private ActivityResponse _lastResponse;
    private System.Threading.CancellationTokenSource _listRefreshDebounceCts;

    private void OnSummariesUpdated(IReadOnlyDictionary<Guid, ActivityStateSummary> summaries)
    {
        if (summaries == null) return;
        foreach (var item in _items)
        {
            if (item == null) continue;
            var act = item.GetComponent<ActivityListItem_v2>();
            if (act != null && RootObject.Instance?.LEE?.ActivityEventManager != null &&
                summaries.TryGetValue(GetItemActivityId(act), out var summary))
            {
                act.SetActivityStateSummary(summary);
            }
        }
    }

    private static Guid GetItemActivityId(ActivityListItem_v2 item)
    {
        return item != null ? item.ActivityId : Guid.Empty;
    }

    private void OnActivityListInvalidated(ActivityListInvalidatedPayload payload)
    {
        if (!gameObject.activeInHierarchy)
        {
            return;
        }

        _listRefreshDebounceCts?.Cancel();
        _listRefreshDebounceCts?.Dispose();
        _listRefreshDebounceCts = new System.Threading.CancellationTokenSource();
        DebouncedReloadActivitiesAsync(_listRefreshDebounceCts.Token).Forget();
    }

    private async UniTaskVoid DebouncedReloadActivitiesAsync(System.Threading.CancellationToken ct)
    {
        try
        {
            await UniTask.Delay(750, cancellationToken: ct);
            if (!ct.IsCancellationRequested && this != null && gameObject.activeInHierarchy)
            {
                await RootObject.Instance.LEE.ActivityManager.FetchActivitiesAsync();
            }
        }
        catch (OperationCanceledException) { }
    }

    private void OnActivitiesFetched(ActivityResponse activityResponse)
    {
        _lastResponse = activityResponse;
        UpdateCreateButtonState();

        _items.ForEach(item => Destroy(item.gameObject));
        _items.Clear();

        IEnumerable<Activity> activities = activityResponse?.Activities ?? Enumerable.Empty<Activity>();
        if (!string.IsNullOrEmpty(_activeTagFilter))
        {
            activities = activities.Where(a => a.Tags != null && a.Tags.Contains(_activeTagFilter));
        }

        IOrderedEnumerable<Activity> ordered;
        var sortBy = LearningExperienceEngine.UserSettings.currentSortby;
        if (LearningExperienceEngine.UserSettings.groupByTags)
        {
            ordered = activities
                .OrderBy(a => HasPrimaryTag(a) ? 0 : 1)
                .ThenBy(a => GetPrimaryTag(a), StringComparer.OrdinalIgnoreCase);

            if (sortBy == LearningExperienceEngine.UserSettings.SortBy.TRAINING_DATE)
            {
                ordered = ordered.ThenBy(a => a.TrainingDate.HasValue ? 0 : 1);
                ordered = _sortAscending
                    ? ordered
                        .ThenBy(a => a.TrainingDate ?? DateTime.MaxValue)
                        .ThenBy(a => a.CreationDate)
                    : ordered
                        .ThenByDescending(a => a.TrainingDate ?? DateTime.MinValue)
                        .ThenByDescending(a => a.CreationDate);
            }
            else if (sortBy == LearningExperienceEngine.UserSettings.SortBy.RELEVEANCE)
            {
                ordered = _sortAscending
                    ? ordered
                        .ThenBy(ActivityListItem_v2.IsCurrentUserAssigned)
                        .ThenBy(ActivityListItem_v2.IsCurrentUserAuthor)
                        .ThenBy(a => a.TrainingDate ?? a.CreationDate)
                    : ordered
                        .ThenByDescending(ActivityListItem_v2.IsCurrentUserAssigned)
                        .ThenByDescending(ActivityListItem_v2.IsCurrentUserAuthor)
                        .ThenByDescending(a => a.TrainingDate ?? a.CreationDate);
            }
            else
            {
                ordered = _sortAscending
                    ? ordered.ThenBy(a => a.CreationDate)
                    : ordered.ThenByDescending(a => a.CreationDate);
            }
        }
        else
        {
            ordered = CalendarDateHelper.SortActivities(
                activities,
                sortBy,
                ActivityListItem_v2.IsCurrentUserAssigned,
                ActivityListItem_v2.IsCurrentUserAuthor,
                _sortAscending);
        }

        var prefab = !LearningExperienceEngine.UserSettings.showBigCards ? _smallItemPrefab : _bigItemPrefab;
        var evtMgr = RootObject.Instance?.LEE?.ActivityEventManager;
        foreach (var activity in ordered)
        {
            var item = Instantiate(prefab, _listTransform);
            item.Init(activity, OnActivityClick, OnActivityDelete, OnTagClicked);
            if (evtMgr != null && evtMgr.TryGetSummary(activity.Id, out var summary))
            {
                item.SetActivityStateSummary(summary);
            }
            _items.Add(item);
        }

        evtMgr?.RefreshSummariesAsync().Forget();
        UpdateSortLabel();
        OnShowByChanged();
    }

    private static bool HasPrimaryTag(Activity activity)
    {
        return activity?.Tags != null && activity.Tags.Any(t => !string.IsNullOrWhiteSpace(t));
    }

    private static string GetPrimaryTag(Activity activity)
    {
        if (activity?.Tags == null) return string.Empty;
        var first = activity.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
        return first != null ? first.Trim() : string.Empty;
    }

    private void UpdateSortLabel()
    {
        if (_txtSortby == null) return;
        _txtSortby.text = LearningExperienceEngine.UserSettings.currentSortby switch
        {
            LearningExperienceEngine.UserSettings.SortBy.TRAINING_DATE => "By Schedule",
            LearningExperienceEngine.UserSettings.SortBy.RELEVEANCE => "By Relevance",
            _ => "By Creation Date"
        };
    }

    private void OnSortOrderToggleClicked()
    {
        _sortAscending = !_sortAscending;
        UpdateSortOrderIcon();
        UpdateView();
    }

    private void UpdateSortOrderIcon()
    {
        if (_sortOrderIcon != null)
        {
            _sortOrderIcon.localScale = new Vector3(1f, _sortAscending ? -1f : 1f, 1f);
        }
    }

    private void OnTagClicked(string tag)
    {
        if (_activeTagFilter == tag)
        {
            _activeTagFilter = null;
        }
        else
        {
            _activeTagFilter = tag;
        }

        if (_lastResponse != null)
        {
            OnActivitiesFetched(_lastResponse);
        }
    }

    private void OnActivityClick(Activity activity)
    {
        if (_activeScannerView != null)
        {
            _activeScannerView.Close();
            _activeScannerView = null;
        }

        OnActivityClickAsync(activity).Forget();
    }

    private async UniTask OnActivityClickAsync(Activity activity)
    {
        LoadView.Instance.Show();
        try
        {
            await RootObject.Instance.LEE.ActivityManager.LoadActivityAsync(activity.Id);
#if FUSION2
            var collab = RootObject.Instance?.CollaborationManager;
            if (collab != null && collab.IsConnectedToServer)
            {
                var nextCode = RootObject.Instance.LEE.ActivityManager.EnsureInvitationCode();
                collab.SwitchSessionAsync(nextCode, nextCode, activity.Id, notifyPeers: true).Forget();
            }
#endif
            if (PlatformManager.GetDeviceFormat() != DeviceFormat.Tablet)
            {
                RootView_v2.Instance?.activityView?.MinimizeMenu();
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"Failed to load activity '{activity.Name}' ({activity.Id})");
            Debug.LogException(ex);
            if (DialogWindow.Instance != null)
            {
                DialogWindow.Instance.Show("Error", $"Activity '{activity.Name}' is unavailable or access has ended.", new DialogButtonContent("OK"));
            }
            else if (MenuManager.Instance?.Dialog != null)
            {
                MenuManager.Instance.Dialog.ShowMiddle("Error", $"Activity '{activity.Name}' is unavailable or access has ended.", "OK", () => { });
            }
        }
        finally
        {
            LoadView.Instance.Hide();
        }
    }

    private void OnActivityDelete(Activity activity)
    {
        OnActivityDeleteAsync(activity).Forget();
    }

    private async UniTask OnActivityDeleteAsync(Activity activity)
    {
        LoadView.Instance.Show();
        await RootObject.Instance.LEE.ActivityManager.DeleteActivityAsync(activity.Id);
        await RootObject.Instance.LEE.ActivityManager.FetchActivitiesAsync();
        LoadView.Instance.Hide();
    }

    /*private void OnActivitiesFetched(List<Activity> activities)
    {
        _activities = activities;
        UpdateView();
    }*/

    private void OnDestroy()
    {
        LearningExperienceEngine.EventManager.OnStartActivity -= ShowBackButtons;

        if (RootObject.Instance?.LEE?.ActivityManager != null)
        {
            RootObject.Instance.LEE.ActivityManager.OnActivitiesFetched -= OnActivitiesFetched;
        }
        if (RootObject.Instance?.LEE?.ActivityEventManager != null)
        {
            RootObject.Instance.LEE.ActivityEventManager.OnSummariesUpdated -= OnSummariesUpdated;
            RootObject.Instance.LEE.ActivityEventManager.OnActivityListInvalidated -= OnActivityListInvalidated;
        }
        _listRefreshDebounceCts?.Cancel();
        _listRefreshDebounceCts?.Dispose();
        _listRefreshDebounceCts = null;
        if (RootObject.Instance?.LEE?.AuthorizationManager != null)
        {
            RootObject.Instance.LEE.AuthorizationManager.OnLoginCompleted -= OnLoginCompleted;
            RootObject.Instance.LEE.AuthorizationManager.OnPrivilegesChanged -= OnPrivilegesChanged;
        }

        if (_activeScannerView != null)
        {
            Destroy(_activeScannerView.gameObject);
            _activeScannerView = null;
        }
    }

    /*private static async Task<List<LearningExperienceEngine.SessionContainer>> FetchContent()
    {
        var dictionary = new Dictionary<string, LearningExperienceEngine.SessionContainer>();

        if (_orderByRelavance)
        {
            var activityList = await LearningExperienceEngine.LearningExperienceEngine.Instance.MoodleManager.GetArlemList();
            return OrderByRelavance(activityList).Values.ToList();
        }

        var localList = await LearningExperienceEngine.LocalFiles.GetDownloadedActivities();
        localList.ForEach(t =>
        {
            if (dictionary.ContainsKey(t.id))
            {
                dictionary[t.id].Activity = t;
            }
            else
            {
                dictionary.Add(t.id, new LearningExperienceEngine.SessionContainer { Activity = t });
            }
        });

        var remoteList = await LearningExperienceEngine.LearningExperienceEngine.Instance.MoodleManager.GetArlemList();
        remoteList?.ForEach(t =>
        {
            if (dictionary.ContainsKey(t.sessionid))
            {
                dictionary[t.sessionid].Session = t;
            }
            else
            {
                dictionary.Add(t.sessionid, new LearningExperienceEngine.SessionContainer { Session = t });
            }
        });

        return dictionary.Values.ToList();
    }*/

    public void ShowBackButtons()
    {
        _backToActivity.SetActive(true);
    }

    public void HideBackButtons()
    {
        _backToActivity.SetActive(false);
    }

    public async UniTask FetchAndUpdateView()
    {
        LoadView.Instance.Show(true);
        await RootObject.Instance.LEE.ActivityManager.FetchActivitiesAsync();
        LoadView.Instance.Hide();
    }

    public void UpdateView()
    {
        if (_lastResponse != null)
        {
            OnActivitiesFetched(_lastResponse);
        }
        else
        {
            FetchAndUpdateView().Forget();
        }
    }

    private void OnByDateClick()
    {
        PopupsViewer.Instance.Show(_sortingPrefab, this);
    }

    private void OnBackToActivityButton()
    {
        RootView_v2.Instance.OnActivityLoaded();
    }

    private void OnRestartActivityButton()
    {
        RestartActivityAsync().AsAsyncVoid();
    }

    private async Task RestartActivityAsync()
    {
        LoadView.Instance.Show();
        RootView_v2.Instance.OnActivityLoaded();
        await LearningExperienceEngine.LearningExperienceEngine.Instance.ActivityManagerOld.ActivateFirstAction();
        LoadView.Instance.Hide();
    }

    private async void OnNewActivityChanged()
    {
        LoadView.Instance.Show();
        await RootObject.Instance.EditorSceneService.LoadEditorAsync();
        await LearningExperienceEngine.LearningExperienceEngine.Instance.ActivityManagerOld.CreateNewActivity();
        LoadView.Instance.Hide();
    }

    public void ExpandPanel()
    {
        if (_arrowUp != null && _arrowUp.activeSelf)
        {
            OnArrowButtonPressed();
        }
    }

    private void OnArrowButtonPressed()
    {
        if (_arrowDown.activeSelf)
        {
            _panel.DOSizeDelta(new Vector2(_panelSize.x, -_panel.rect.height + HIDED_SIZE), HIDE_ANIMATION_TIME);
            _arrowDown.SetActive(false);
            _arrowUp.SetActive(true);
            rootView.bottomPanelView.Hide();
        }
        else
        {
            _panel.DOSizeDelta(_panelSize, 0.5f);
            _arrowDown.SetActive(true);
            _arrowUp.SetActive(false);
            rootView.bottomPanelView.Show();
        }
    }

    private void OnScanQRCodeClicked()
    {
        if (_activeScannerView != null)
        {
            _activeScannerView.Close();
            _activeScannerView = null;
            if (PlatformManager.GetDeviceFormat() != DeviceFormat.Tablet)
            {
                ExpandPanel();
            }
            return;
        }

        if (PlatformManager.GetDeviceFormat() != DeviceFormat.Tablet)
        {
            if (_arrowDown != null && _arrowDown.activeSelf)
            {
                OnArrowButtonPressed();
            }
        }

        var prefab = _qrScannerViewPrefab;
        if (prefab == null)
        {
            prefab = Resources.Load<QRCodeScannerMobileView>("QRCodeScannerMobileView");
        }

        if (prefab != null)
        {
            var canvas = RootView_v2.Instance?.canvas ?? GetComponentInParent<Canvas>();
            Transform parentTransform = canvas != null ? canvas.transform : transform;
            _activeScannerView = Instantiate(prefab, parentTransform);
            _activeScannerView.transform.SetSiblingIndex(0);
            _activeScannerView.Initialization(OnScannerClosed);
        }
        else
        {
            Debug.LogError("[ActivityListView_v2] QRCodeScannerMobileView prefab not assigned and not found in Resources.");
        }
    }

    private void OnScannerClosed(PopupBase popup)
    {
        _activeScannerView = null;
    }

    public void OnShowByChanged()
    {
        var showBy = LearningExperienceEngine.UserSettings.currentShowby;

        if (_txtShowby != null)
        {
            switch (showBy)
            {
                case LearningExperienceEngine.UserSettings.ShowBy.ALL:
                    _txtShowby.text = "Show All";
                    break;
                case LearningExperienceEngine.UserSettings.ShowBy.MYACTIVITIES:
                    _txtShowby.text = "My Activities";
                    break;
                case LearningExperienceEngine.UserSettings.ShowBy.MYASSIGNMENTS:
                    _txtShowby.text = "My Assignments";
                    break;
            }
        }

        foreach (var item in _items)
        {
            if (item == null) continue;
            switch (showBy)
            {
                case LearningExperienceEngine.UserSettings.ShowBy.ALL:
                    item.gameObject.SetActive(true);
                    break;
                case LearningExperienceEngine.UserSettings.ShowBy.MYACTIVITIES:
                    item.gameObject.SetActive(item.userIsAuthor);
                    break;
                case LearningExperienceEngine.UserSettings.ShowBy.MYASSIGNMENTS:
                    item.gameObject.SetActive(item.userIsEnroled);
                    break;
            }
        }
    }

    public void OnSortByChanged()
    {
        _orderByRelavance = LearningExperienceEngine.UserSettings.currentSortby == LearningExperienceEngine.UserSettings.SortBy.RELEVEANCE;
        UpdateSortLabel();
        UpdateView();
    }

    private static Dictionary<string, LearningExperienceEngine.SessionContainer> OrderByRelavance(List<LearningExperienceEngine.Session> activityList)
    {
        var dictionary = new Dictionary<string, LearningExperienceEngine.SessionContainer>();

        var sessionContainersByDate = new List<KeyValuePair<DateTime, LearningExperienceEngine.SessionContainer>>();

        foreach (var activity in activityList)
        {
            LearningExperienceEngine.SessionContainer sessionContainer = new LearningExperienceEngine.SessionContainer { Session = activity };

            if (sessionContainer.hasDeadline)
            {
                if (DateTime.TryParse(sessionContainer.Session.deadline, out var date))
                {
                    sessionContainersByDate.Add(new KeyValuePair<DateTime, LearningExperienceEngine.SessionContainer>(date, sessionContainer));
                }
                else
                {
                    Debug.LogError("Cannot convert date");
                }
            }
        }

        List<KeyValuePair<DateTime, LearningExperienceEngine.SessionContainer>> sortedDateList = sessionContainersByDate.OrderBy(d => d.Value).ToList();

        foreach (var keypair in sortedDateList)
        {
            keypair.Deconstruct(out var date, out var sessionContatiner);
            dictionary.Add(sessionContatiner.Session.sessionid, sessionContatiner);
        }

        foreach (var activity in activityList)
        {
            if (!dictionary.ContainsKey(activity.sessionid))
            {
                LearningExperienceEngine.SessionContainer sessionContainer = new LearningExperienceEngine.SessionContainer { Session = activity };

                if (sessionContainer.userIsOwner)
                {
                    dictionary.Add(activity.sessionid, sessionContainer);
                }
            }
        }

        foreach (var activity in activityList)
        {
            if (!dictionary.ContainsKey(activity.sessionid))
            {
                dictionary.Add(activity.sessionid, new LearningExperienceEngine.SessionContainer { Session = activity });
            }
        }

        return dictionary;
    }
}
