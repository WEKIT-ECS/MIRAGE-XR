using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.DTOs;
using LearningExperienceEngine.NewDataModel;
using TMPro;
using UnityEngine;
using Activity = LearningExperienceEngine.DataModel.Activity;

namespace MirageXR
{
    public class MainScreenSpatialViewController : ScreenViewController<MainScreenSpatialViewController, MainScreenSpatialView>
    {
        public override ScreenName ScreenName => ScreenName.MainScreen;

        protected override void OnBind()
        {
            base.OnBind();
            View.SetActionOnButtonSortingClick(OnButtonSortingClick);
            View.SetActionOnButtonAddNewActivityClick(OnAddNewActivityClick);
            View.SetActionOnButtonCollaborativeSessionClick(OnCollaborativeSessionClick);
            View.SetActionOnButtonQRCodeClick(OnButtonQRCodeClick);
            View.SetActionOnToggleEditorValueChanged(OnToggleEditorValueChanged);
            View.SetActionOnButtonLoginClick(OnLoginButtonClick);
            View.SetActionOnButtonRegisterClick(OnRegisterButtonClick);
            View.SetActionOnButtonBackClick(OnBackButtonClick);
            View.SetBlurredBackgroundActive(false);
            View.SetMainScreenActive(false);
            View.SetSignInScreenActive(true);
            View.SetBackButtonActive(false);

            RootObject.Instance.LEE.ActivityManager.OnActivitiesFetched += OnActivitiesFetched;
            if (RootObject.Instance.LEE.ActivityEventManager != null)
            {
                RootObject.Instance.LEE.ActivityEventManager.OnSummariesUpdated += OnSummariesUpdated;
                RootObject.Instance.LEE.ActivityEventManager.OnActivityListInvalidated += OnActivityListInvalidated;
            }
            RootObject.Instance.LEE.ActivityManager.OnActivityLoaded += OnActivityLoaded;
            RootObject.Instance.LEE.ActivityManager.OnActivityClosed += OnActivityClosed;
            SortingScreenSpatialView.OnSortingSettingsChanged += OnSortingSettingsChanged;
            RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged += OnEditorModeChanged;
            RootObject.Instance.LEE.AuthorizationManager.OnLoginCompleted += OnLoginCompleted;
            RootObject.Instance.LEE.AuthorizationManager.OnPrivilegesChanged += UpdateAddNewActivityButtonState;
            UpdateAddNewActivityButtonState();
        }

        protected override void OnUnbind()
        {
            base.OnUnbind();
            if (RootObject.Instance?.LEE != null)
            {
                if (RootObject.Instance.LEE.ActivityEventManager != null)
                {
                    RootObject.Instance.LEE.ActivityEventManager.OnSummariesUpdated -= OnSummariesUpdated;
                    RootObject.Instance.LEE.ActivityEventManager.OnActivityListInvalidated -= OnActivityListInvalidated;
                }
                if (RootObject.Instance.LEE.ActivityManager != null)
                {
                    RootObject.Instance.LEE.ActivityManager.OnActivitiesFetched -= OnActivitiesFetched;
                    RootObject.Instance.LEE.ActivityManager.OnActivityLoaded -= OnActivityLoaded;
                    RootObject.Instance.LEE.ActivityManager.OnActivityClosed -= OnActivityClosed;
                    RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged -= OnEditorModeChanged;
                }
                SortingScreenSpatialView.OnSortingSettingsChanged -= OnSortingSettingsChanged;
                if (RootObject.Instance.LEE.AuthorizationManager != null)
                {
                    RootObject.Instance.LEE.AuthorizationManager.OnLoginCompleted -= OnLoginCompleted;
                    RootObject.Instance.LEE.AuthorizationManager.OnPrivilegesChanged -= UpdateAddNewActivityButtonState;
                }
            }
            _listRefreshDebounceCts?.Cancel();
            _listRefreshDebounceCts?.Dispose();
            _listRefreshDebounceCts = null;
        }

        private void OnBackButtonClick()
        {
            MenuManager.Instance.ShowScreen(ScreenName.NewActivityScreen );
        }

        private void OnLoginCompleted(string token)
        {
            RootObject.Instance.LEE.ActivityManager.FetchActivitiesAsync();
            View.SetBlurredBackgroundActive(true);
            View.SetMainScreenActive(true);
            View.SetSignInScreenActive(false);
        }

        protected override void OnViewActivated()
        {
            base.OnViewActivated();
            FetchActivitiesAsync().Forget();
        }

        private async UniTask FetchActivitiesAsync()
        {
            await RootObject.Instance.LEE.ActivityManager.FetchActivitiesAsync();
            if (View != null)
            {
                View.ActivityListScrollToTopSmooth();
            }
        } 

        private void OnRegisterButtonClick()
        {
            RootObject.Instance.LEE.AuthorizationManager.Login();
        }

        private void OnLoginButtonClick()
        {
            RootObject.Instance.LEE.AuthorizationManager.Login();
        }

        private void OnButtonSortingClick()
        {
            MenuManager.Instance.ShowSortingView();
        }

        private void OnButtonQRCodeClick()
        {
            MenuManager.Instance.ToggleQRCodeScannerView();
        }

        private void OnCollaborativeSessionClick()
        {
#if FUSION2
            if (RootObject.Instance.CollaborationManager.IsConnectedToServer)
            {
                MenuManager.Instance.ShowCollaborativeSessionSettingsPanelView();
            }
            else
            {
                MenuManager.Instance.ShowCollaborativeSessionPanelView();
            }
#else
            MenuManager.Instance.ShowCollaborativeSessionPanelView();
#endif
        }

        private void OnToggleEditorValueChanged(bool value)
        {
            RootObject.Instance.LEE.ActivityManager.IsEditorMode = !value;
        }

        private void OnEditorModeChanged(bool value)
        {
            View.RemoveActionOnToggleEditorValueChanged(OnToggleEditorValueChanged);
            View.SetIsToggleEditorOn(!value);
            View.SetActionOnToggleEditorValueChanged(OnToggleEditorValueChanged);
        }

        private void OnActivityLoaded(Activity activity)
        {
            MenuManager.Instance.ShowScreen(ScreenName.NewActivityScreen);
            View.SetBackButtonActive(true);
        }

        private void OnActivityClosed()
        {
            View.SetBackButtonActive(false);
            FetchActivitiesAsync().Forget();
        }

        private string _activeTagFilter;
        private ActivityResponse _lastResponse;
        private readonly List<ActivitySpatialListItem> _spawnedItems = new();
        private System.Threading.CancellationTokenSource _listRefreshDebounceCts;

        private void OnSummariesUpdated(IReadOnlyDictionary<Guid, ActivityStateSummary> summaries)
        {
            if (summaries == null) return;
            foreach (var item in _spawnedItems)
            {
                if (item != null && item.Activity != null && summaries.TryGetValue(item.Activity.Id, out var summary))
                {
                    item.SetActivityStateSummary(summary);
                }
            }
        }

        private void OnActivityListInvalidated(ActivityListInvalidatedPayload payload)
        {
            if (View == null || !View.gameObject.activeInHierarchy)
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
                if (!ct.IsCancellationRequested && View != null && View.gameObject.activeInHierarchy)
                {
                    await RootObject.Instance.LEE.ActivityManager.FetchActivitiesAsync();
                }
            }
            catch (OperationCanceledException) { }
        }

        private void UpdateAddNewActivityButtonState()
        {
            View.SetAddNewActivityButtonActive(RootObject.Instance.LEE.AuthorizationManager.CanCreateActivity);
        }

        private void OnSortingSettingsChanged()
        {
            if (_lastResponse != null)
            {
                OnActivitiesFetched(_lastResponse);
            }
        }

        private void OnActivitiesFetched(ActivityResponse response)
        {
            if (response == null)
            {
                return;
            }

            _lastResponse = response;
            UpdateAddNewActivityButtonState();

            if (View == null)
            {
                return;
            }

            var container = View.GetActivityContainer();
            var prefab = View.GetActivityListItemPrefab();
            var selectedActivityId = RootObject.Instance.LEE.ActivityManager.ActivityId;
            
            _spawnedItems.Clear();
            foreach (Transform child in container.transform)
            {
                Destroy(child.gameObject);
            }

            IEnumerable<LearningExperienceEngine.DTOs.Activity> activities =
                response.Activities ?? Enumerable.Empty<LearningExperienceEngine.DTOs.Activity>();

            switch (LearningExperienceEngine.UserSettings.currentShowby)
            {
                case LearningExperienceEngine.UserSettings.ShowBy.MYASSIGNMENTS:
                    activities = activities.Where(ActivityListItem_v2.IsCurrentUserAssigned);
                    break;
                case LearningExperienceEngine.UserSettings.ShowBy.MYACTIVITIES:
                    activities = activities.Where(ActivityListItem_v2.IsCurrentUserAuthor);
                    break;
            }

            if (!string.IsNullOrEmpty(_activeTagFilter))
            {
                activities = activities.Where(a => a.Tags != null && a.Tags.Contains(_activeTagFilter));
            }

            var sorted = CalendarDateHelper.SortActivities(
                activities,
                LearningExperienceEngine.UserSettings.currentSortby,
                ActivityListItem_v2.IsCurrentUserAssigned,
                ActivityListItem_v2.IsCurrentUserAuthor).ToList();

            var evtMgr = RootObject.Instance?.LEE?.ActivityEventManager;
            if (LearningExperienceEngine.UserSettings.groupByTags)
            {
                var taggedActivities = sorted.SelectMany(a =>
                {
                    if (a.Tags == null || a.Tags.Count == 0)
                    {
                        return new[] { (Tag: "Untagged", Activity: a) };
                    }

                    var validTags = a.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToList();
                    if (validTags.Count == 0)
                    {
                        return new[] { (Tag: "Untagged", Activity: a) };
                    }

                    return validTags.Select(t => (Tag: t.Trim(), Activity: a)).ToArray();
                });

                var groups = taggedActivities
                    .GroupBy(pair => pair.Tag, pair => pair.Activity)
                    .OrderBy(g => IsUntaggedOrUntitled(g.Key) ? 1 : 0)
                    .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

                foreach (var group in groups)
                {
                    CreateGroupHeader(container, group.Key);

                    foreach (var activity in group)
                    {
                        var isSelected = activity.Id == selectedActivityId;
                        var item = Instantiate(prefab, container);
                        item.Initialize(activity, OnActivityListItemClicked, OnActivityListItemDeleteClicked, isSelected, OnTagClicked);
                        if (evtMgr != null && evtMgr.TryGetSummary(activity.Id, out var summary))
                        {
                            item.SetActivityStateSummary(summary);
                        }
                        _spawnedItems.Add(item);
                    }
                }
            }
            else
            {
                ActivitySpatialListItem selectedItem = null;
                foreach (var activity in sorted)
                {
                    var isSelected = activity.Id == selectedActivityId;
                    var item = Instantiate(prefab, container);
                    item.Initialize(activity, OnActivityListItemClicked, OnActivityListItemDeleteClicked, isSelected, OnTagClicked);
                    if (evtMgr != null && evtMgr.TryGetSummary(activity.Id, out var summary))
                    {
                        item.SetActivityStateSummary(summary);
                    }
                    _spawnedItems.Add(item);
                    if (isSelected)
                    {
                        selectedItem = item;
                    }
                }

                selectedItem?.transform.SetAsFirstSibling();
            }

            evtMgr?.RefreshSummariesAsync().Forget();
        }

        private static bool IsUntaggedOrUntitled(string tag)
        {
            return string.IsNullOrWhiteSpace(tag) ||
                   string.Equals(tag, "Untagged", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(tag, "Untitled", StringComparison.OrdinalIgnoreCase);
        }

        private static string SplitCamelCase(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            return Regex.Replace(input, @"(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
        }

        private void CreateGroupHeader(Transform container, string title)
        {
            var headerGo = new GameObject($"GroupHeader_{title}", typeof(RectTransform));
            headerGo.transform.SetParent(container, false);
            var rt = headerGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(0, 36);

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(headerGo.transform, false);
            var textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = new Vector2(0, 0);
            textRt.anchorMax = new Vector2(1, 1);
            textRt.offsetMin = new Vector2(15, 0);
            textRt.offsetMax = new Vector2(-15, 0);

            var tmp = textGo.GetComponent<TextMeshProUGUI>();
            tmp.text = SplitCamelCase(title);
            tmp.fontSize = 17;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = new Color(0.85f, 0.85f, 0.85f, 1f);
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.raycastTarget = false;
        }

        private void OnTagClicked(string tag)
        {
            if (_activeTagFilter == tag)
            {
                _activeTagFilter = null; // Toggle off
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

        private void OnAddNewActivityClick()
        {
            var baseCamera = RootObject.Instance.BaseCamera;
            var worldPos = (baseCamera.transform.forward * 0.5f) + baseCamera.transform.position;   //TODO: move to Manager
            var anchor = RootObject.Instance.CalibrationManager?.Anchor;
            var position = anchor != null ? anchor.InverseTransformPoint(worldPos) : worldPos;
            RootObject.Instance.LEE.ActivityManager.CreateNewActivity(position);
        }

        private void OnActivityListItemClicked(LearningExperienceEngine.DTOs.Activity activity)
        {
            var selectedActivityId = RootObject.Instance.LEE.ActivityManager.ActivityId;
            if (selectedActivityId == activity.Id)
            {
                MenuManager.Instance.ShowScreen(ScreenName.NewActivityScreen);
            }
            else
            {
                LoadActivityAsync(activity).Forget();
            }
        }

        private async UniTask LoadActivityAsync(LearningExperienceEngine.DTOs.Activity activity)
        {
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
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Failed to load activity '{activity.Name}' ({activity.Id})");
                Debug.LogException(ex);
                if (DialogWindow.Instance != null)
                {
                    DialogWindow.Instance.Show("Error", $"Activity '{activity.Name}' could not be found or loaded.", new DialogButtonContent("OK"));
                }
                else if (MenuManager.Instance?.Dialog != null)
                {
                    MenuManager.Instance.Dialog.ShowMiddle("Error", $"Activity '{activity.Name}' could not be found or loaded.", "OK", () => { });
                }
            }
        }

        private void OnActivityListItemDeleteClicked(LearningExperienceEngine.DTOs.Activity activity)
        {
            DeleteActivityAsync(activity).Forget();
        }

        private async UniTask DeleteActivityAsync(LearningExperienceEngine.DTOs.Activity activity)
        {
            try
            {
                await RootObject.Instance.LEE.ActivityManager.DeleteActivityAsync(activity.Id);
                await RootObject.Instance.LEE.ActivityManager.FetchActivitiesAsync();
            }
            catch (Exception ex)
            {
                Debug.LogError($"Failed to delete activity '{activity.Name}': {ex.Message}");
                if (DialogWindow.Instance != null)
                {
                    DialogWindow.Instance.Show("Delete Failed", $"Failed to delete activity: {ex.Message}", new DialogButtonContent("OK"));
                }
            }
        }
    }
}
