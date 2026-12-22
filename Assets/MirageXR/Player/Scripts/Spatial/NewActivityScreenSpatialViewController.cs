using System;
using System.Linq;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;
using Activity = LearningExperienceEngine.DataModel.Activity;

namespace MirageXR
{
    public class NewActivityScreenSpatialViewController : ScreenViewController<NewActivityScreenSpatialViewController, NewActivityScreenSpatialView>
    {
        private Activity _activity;
        private Texture2D _texture;
        private System.Threading.CancellationTokenSource _updateInfoCts;
        private bool _hasStartedActivity;
        private float _lastTwinStyleClickTime;

        public override ScreenName ScreenName => ScreenName.NewActivityScreen;

        private static RoomTwinManager roomTwinManager => RootObject.Instance != null ? RootObject.Instance.RoomTwinManager : null;

        protected override void OnBind()
        {
            base.OnBind();
            View.SetActionOnButtonBackClick(OnButtonBackClicked);
            View.SetActionOnButtonCloseClick(OnButtonCloseClicked);
            View.SetActionOnButtonSettingsClick(OnButtonSettingsClicked);
            View.SetActionOnButtonCollaborativeSessionClick(OnButtonCollaborativeSessionClicked);
            View.SetActionOnButtonShareClick(OnButtonShareClicked);
            View.SetActionOnTrainingDateClick(OnButtonTrainingDateClicked);
            View.SetActionOnButtonAddNewStepClick(OnButtonAddNewStepClicked);
            View.SetActionOnButtonNextStepClick(OnButtonNextStepClicked);
            View.SetActionOnButtonPreviousStepClick(OnButtonPreviousStepClicked);
            View.SetActionOnToggleEditorValueChanged(OnToggleEditorValueChanged);
            View.SetActionOnButtonWireframeVignetteClick(OnButtonWireframeVignetteClicked);
            View.SetActionOnButtonAssignRoomModelClick(OnButtonAssignRoomModelClicked);
            View.SetActionOnButtonRepositionClick(OnButtonRepositionClicked);
            View.SetActionOnButtonDeleteRoomScanClick(OnButtonDeleteRoomScanClicked);
            View.SetActionOnToggleShowRoomScanValueChanged(OnToggleShowRoomScanValueChanged);
            View.SetActionOnButtonThumbnailClick(OnButtonThumbnailClicked);
            View.SetActionOnButtonDeleteThumbnailClick(OnButtonDeleteThumbnailClicked);

            View.SetActionOnInputFieldActivityNameEditEnd(OnInputFieldActivityNameEditEnd);
            View.SetActionOnInputFieldActivityDescriptionEditEnd(OnInputFieldActivityDescriptionEditEnd);
            View.SetActionOnButtonStartActivityClick(OnButtonStartActivityClicked);

            RootObject.Instance.LEE.ActivityManager.OnActivityLoaded += OnActivityLoaded;
            RootObject.Instance.LEE.ActivityManager.OnActivityUpdated += OnActivityUpdated;
            RootObject.Instance.LEE.ActivityManager.OnActivityClosed += OnActivityClosed;
            RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged += OnEditorModeChanged;
            RootObject.Instance.LEE.StepManager.OnStepChanged += StepManagerOnStepChanged;
            if (roomTwinManager != null)
            {
                roomTwinManager.OnRoomTwinStateChanged += UpdateRoomTwinToggle;
            }
        }

        protected override void OnUnbind()
        {
            base.OnUnbind();
            if (RootObject.Instance?.LEE != null)
            {
                if (RootObject.Instance.LEE.ActivityManager != null)
                {
                    RootObject.Instance.LEE.ActivityManager.OnActivityLoaded -= OnActivityLoaded;
                    RootObject.Instance.LEE.ActivityManager.OnActivityUpdated -= OnActivityUpdated;
                    RootObject.Instance.LEE.ActivityManager.OnActivityClosed -= OnActivityClosed;
                    RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged -= OnEditorModeChanged;
                }
                if (RootObject.Instance.LEE.StepManager != null)
                {
                    RootObject.Instance.LEE.StepManager.OnStepChanged -= StepManagerOnStepChanged;
                }
            }

            if (roomTwinManager != null)
            {
                roomTwinManager.OnRoomTwinStateChanged -= UpdateRoomTwinToggle;
            }

            _updateInfoCts?.Cancel();
            _updateInfoCts?.Dispose();
            _updateInfoCts = null;
        }

        protected override void OnViewDeactivated()
        {
            base.OnViewDeactivated();
            if (MenuManager.Instance != null)
            {
                MenuManager.Instance.CloseDigitalTwinPopups();
            }
        }

        private void OnInputFieldActivityNameEditEnd(string text)
        {
            RootObject.Instance.LEE.ActivityManager.SetActivityName(text);
        }

        private void OnInputFieldActivityDescriptionEditEnd(string text)
        {
            RootObject.Instance.LEE.ActivityManager.SetActivityDescription(text);
        }

        private bool CheckIsCreator()
        {
            if (_activity == null) return false;
            var auth = RootObject.Instance.LEE.AuthorizationManager;
            if (auth == null) return false;

            return (!string.IsNullOrEmpty(auth.UserSub) &&
                ((_activity.Creator != null && string.Equals(_activity.Creator.Id.ToString(), auth.UserSub, StringComparison.OrdinalIgnoreCase)) ||
                 (!string.IsNullOrEmpty(_activity.Owner) && string.Equals(_activity.Owner, auth.UserSub, StringComparison.OrdinalIgnoreCase)))) ||
                (!string.IsNullOrEmpty(auth.UserName) && !string.IsNullOrEmpty(_activity.Owner) && string.Equals(_activity.Owner, auth.UserName, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(auth.UserFullName) && _activity.Creator != null && string.Equals(_activity.Creator.Name, auth.UserFullName, StringComparison.OrdinalIgnoreCase));
        }

        private bool HasScopePrivilege(string privilege)
        {
            var auth = RootObject.Instance.LEE.AuthorizationManager;
            if (auth == null) return false;
            if (auth.HasScopePrivilege("*", privilege)) return true;
            if (auth.UserPrivileges != null && auth.UserPrivileges.Any(p => string.Equals(p, privilege, StringComparison.OrdinalIgnoreCase) || string.Equals(p, "admin", StringComparison.OrdinalIgnoreCase))) return true;
            string scope = string.IsNullOrWhiteSpace(_activity?.CustomerScope) ? "wekit" : _activity.CustomerScope;
            return auth.HasScopePrivilege(scope, privilege);
        }

        private bool CanUpdate() => CheckIsCreator() || HasScopePrivilege("update") || HasScopePrivilege("admin") || _activity?.EffectivePermissions == null || _activity.EffectivePermissions.Update;
        private bool CanShare() => CheckIsCreator() || HasScopePrivilege("share") || HasScopePrivilege("admin") || _activity?.EffectivePermissions == null || _activity.EffectivePermissions.Share;
        private bool CanDuplicate() => CheckIsCreator() || HasScopePrivilege("duplicate") || HasScopePrivilege("admin") || _activity?.EffectivePermissions == null || (_activity.EffectivePermissions.Duplicate && _activity.EffectivePermissions.Read);
        private bool CanDelete() => CheckIsCreator() || HasScopePrivilege("delete") || HasScopePrivilege("admin") || _activity?.EffectivePermissions == null || _activity.EffectivePermissions.Delete;

        private void OnButtonStartActivityClicked()
        {
            if (!_hasStartedActivity)
            {
                _hasStartedActivity = true;
                View.SetPlayStopButtonState(true, true);
                if (_activity?.Steps != null && _activity.Steps.Count > 0)
                {
                    RootObject.Instance.LEE.StepManager.GoToStep(_activity.Steps[0].Id);
                }
            }
            else
            {
                _hasStartedActivity = false;
                LearningExperienceEngine.EventManager.ClearAll();
                // Non-destructively emit empty content list so Play can re-render step content again.
                RootObject.Instance?.LEE?.ContentManager?.ShowContent(Guid.Empty);
                View.SetPlayStopButtonState(true, false);
            }
        }

        private void OnButtonDuplicateClicked()
        {
            OnButtonDuplicateClickedAsync().Forget();
        }

        private async UniTask OnButtonDuplicateClickedAsync()
        {
            if (_activity == null) return;
            var auth = RootObject.Instance.LEE.AuthorizationManager;
            var allowedDestinations = auth.DuplicationDestinationScopes;

            if (allowedDestinations == null || allowedDestinations.Count == 0)
            {
                if (DialogWindow.Instance != null)
                {
                    DialogWindow.Instance.Show("Duplication Not Allowed", "You do not have manager or creator privileges in any customer scope to duplicate activities.", new DialogButtonContent("OK"));
                }
                return;
            }

            bool isOriginalCreator = (_activity.Creator != null && string.Equals(_activity.Creator.Id.ToString(), auth.UserSub, StringComparison.OrdinalIgnoreCase))
                                  || (!string.IsNullOrEmpty(_activity.Owner) && string.Equals(_activity.Owner, auth.UserSub, StringComparison.OrdinalIgnoreCase));
            bool isSystemAdmin = auth.HasScopePrivilege("*", "duplicate");
            if (_activity.License != null && !_activity.License.ShareAlike && !isOriginalCreator && !isSystemAdmin)
            {
                if (DialogWindow.Instance != null)
                {
                    DialogWindow.Instance.Show("Duplication Restricted", "This activity has Share-Alike disabled and cannot be duplicated by non-creators.", new DialogButtonContent("OK"));
                }
                return;
            }

            string targetScope = (!string.IsNullOrEmpty(_activity.CustomerScope) && allowedDestinations.Any(s => string.Equals(s, _activity.CustomerScope, StringComparison.OrdinalIgnoreCase)))
                ? _activity.CustomerScope
                : allowedDestinations[0];

            try
            {
                var duplicateName = "Copy of " + _activity.Name;
                var duplicated = await RootObject.Instance.LEE.ActivityManager.DuplicateActivityAsync(_activity.Id, targetScope, duplicateName);
                if (duplicated != null && duplicated.Id != Guid.Empty)
                {
                    await RootObject.Instance.LEE.ActivityManager.LoadActivityAsync(duplicated.Id);
                    RootObject.Instance.LEE.ActivityManager.IsEditorMode = true;
                }
                else
                {
                    OnButtonCloseClicked();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Failed to duplicate activity '{_activity.Name}' ({_activity.Id})");
                Debug.LogException(ex);
                if (DialogWindow.Instance != null)
                {
                    DialogWindow.Instance.Show("Error", $"Duplication failed: {ex.Message}", new DialogButtonContent("OK"));
                }
            }
        }

        private void OnButtonDeleteActivityConfirmed()
        {
            OnButtonDeleteActivityConfirmedAsync().Forget();
        }

        private async UniTask OnButtonDeleteActivityConfirmedAsync()
        {
            if (_activity == null) return;
            try
            {
                var id = _activity.Id;
                await RootObject.Instance.LEE.ActivityManager.DeleteActivityAsync(id);
                OnButtonCloseClicked();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Failed to delete activity '{_activity?.Name}'");
                Debug.LogException(ex);
                if (DialogWindow.Instance != null)
                {
                    DialogWindow.Instance.Show("Error", $"Delete failed: {ex.Message}", new DialogButtonContent("OK"));
                }
            }
        }

        private void RefreshMetadataFromSettings()
        {
            if (_activity == null) return;
            View.SetLicenseSummaryText(ActivitySettingsSpatialView.FormatLicenseSummary(_activity.License));
            bool showBY = _activity.License == null || _activity.License.Attribution;
            string creatorName = _activity.Creator?.Name;
            View.SetCreatorAttributionText(creatorName, showBY && !string.IsNullOrEmpty(creatorName));
            UpdateEditToggleState();
        }

        private void OnButtonThumbnailClicked()
        {
            var prefab = MenuManager.Instance.GetImageSelectPopupViewPrefab();
            PopupsViewer.Instance.Show(prefab, (Action<Texture2D, string>)OnThumbnailSelected, _texture);
        }

        private void OnThumbnailSelected(Texture2D texture, string fileName)
        {
            SaveThumbnailAsync(texture, fileName).Forget();
        }

        private async UniTask SaveThumbnailAsync(Texture2D texture, string fileName = null)
        {
            if (texture == null || _activity == null)
            {
                return;
            }

            SetThumbnailView(texture, RootObject.Instance.LEE.ActivityManager.IsEditorMode);
            View.SetButtonDeleteThumbnailActive(RootObject.Instance.LEE.ActivityManager.IsEditorMode);

            try
            {
                var activityId = _activity.Id;
                var nextVersion = FileModel.GetNextVersion(_activity.Thumbnail);

                if (_activity.Thumbnail != null && _activity.Thumbnail.Id != Guid.Empty)
                {
                    await RootObject.Instance.LEE.MediaManager.DeleteMediaFileAsync(activityId, _activity.Thumbnail.Id);
                }

                var fileId = Guid.NewGuid();
                await RootObject.Instance.LEE.MediaManager.SaveToMediaFileAsync(texture, activityId, fileId);
                await RootObject.Instance.LEE.AssetsManager.UploadMediaFileAsync(activityId, fileId);

                var file = new FileModel
                {
                    Id = fileId,
                    CreationDate = DateTime.UtcNow,
                    Name = string.IsNullOrEmpty(fileName) ? "thumbnail.jpg" : fileName,
                    Version = nextVersion,
                    FileHash = string.Empty
                };
                await RootObject.Instance.LEE.ActivityManager.SetThumbnailAsync(file);
            }
            catch (Exception ex)
            {
                Debug.LogError($"Failed to save thumbnail: {ex}");
            }
        }

        private void OnButtonDeleteThumbnailClicked()
        {
            DeleteThumbnailAsync().Forget();
        }

        private async UniTask DeleteThumbnailAsync()
        {
            if (_activity == null)
            {
                return;
            }

            try
            {
                var activityId = _activity.Id;
                if (_activity.Thumbnail != null && _activity.Thumbnail.Id != Guid.Empty)
                {
                    await RootObject.Instance.LEE.MediaManager.DeleteMediaFileAsync(activityId, _activity.Thumbnail.Id);
                }

                await RootObject.Instance.LEE.ActivityManager.SetThumbnailAsync(null);

                View.SetImageThumbnailActive(false);
                View.SetViewThumbnail(null, false);
                View.SetButtonDeleteThumbnailActive(false);
                if (_texture != null)
                {
                    Destroy(_texture);
                    _texture = null;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"Failed to delete thumbnail: {ex}");
            }
        }

        private void OnToggleEditorValueChanged(bool value)
        {
            RootObject.Instance.LEE.ActivityManager.IsEditorMode = !value;
        }

        private void OnEditorModeChanged(bool value)
        {
            View.SetStepsTabVisible(value);
            if (value)
            {
                View.SwitchToStepsTab();
            }
            else
            {
                View.SwitchToInfoTab();
            }

            bool canUpdate = CanUpdate();

            View.SetAssignRoomModelInteractable(value && canUpdate);
            View.SetRepositionInteractable(value && canUpdate);

            View.SetInputFieldActivityNameTextInteractable(value && canUpdate);
            View.SetInputFieldActivityDescriptionInteractable(value && canUpdate);
            View.SetTrainingDateDisplay(CalendarDateHelper.FormatTrainingDateShort(_activity?.TrainingDate), value && canUpdate);
            View.SetPanelAddNewStepActive(value && canUpdate);

            bool hasThumbnail = _texture != null || (_activity?.Thumbnail != null && _activity.Thumbnail.Id != Guid.Empty);
            View.SetThumbnailContainerActive(value);
            View.SetButtonThumbnailActive(value);
            View.SetButtonDeleteThumbnailActive(value && hasThumbnail);
            if (_texture != null)
            {
                SetThumbnailView(_texture, value);
            }
            else
            {
                View.SetImageThumbnailActive(false);
                View.SetViewThumbnail(null, false);
            }
            View.SetCollapseButtonVisible(!value);
            if (value)
            {
                View.SetInfoCardCollapsed(false);
            }
            View.SetPlayStopButtonState(!value, _hasStartedActivity);

            RefreshMetadataFromSettings();
            UpdateStepsView();

            View.RemoveActionOnToggleEditorValueChanged(OnToggleEditorValueChanged);
            View.SetIsToggleEditorOn(!value);
            View.SetActionOnToggleEditorValueChanged(OnToggleEditorValueChanged);

            UpdateRoomTwinToggle();

            if (!value)
            {
                View.ResetInfoScrollPosition();
            }
        }

        private void OnButtonPreviousStepClicked()
        {
            RootObject.Instance.LEE.StepManager.GoToNextStep();
        }

        private void OnButtonNextStepClicked()
        {
            RootObject.Instance.LEE.StepManager.GoToPreviousStep();
        }

        private void OnToggleShowRoomScanValueChanged(bool value)
        {
            roomTwinManager.SetRoomTwinVisibility(value);
        }

        private void OnButtonRepositionClicked()
        {
            MenuManager.Instance.ShowRoomScanRepositionPanelView();
        }

        private void OnButtonDeleteRoomScanClicked()
        {
            roomTwinManager?.ClearDigitalTwin();
        }

        private void UpdateRoomTwinToggle()
        {
            if (View == null || roomTwinManager == null) return;

            bool hasDigitalTwin = !string.IsNullOrEmpty(_activity?.DigitalTwin) || !string.IsNullOrEmpty(roomTwinManager.CurrentDigitalTwinId);
            bool isShowing = roomTwinManager.IsRoomShowing();
            bool isEditorMode = RootObject.Instance?.LEE?.ActivityManager?.IsEditorMode ?? false;

            View.SetIsToggleShowRoomScanOnWithoutNotify(hasDigitalTwin && isShowing);
            View.SetShowRoomScanInteractable(hasDigitalTwin);
            View.SetWireframeVignetteInteractable(hasDigitalTwin);
            View.SetRepositionInteractable(isEditorMode && hasDigitalTwin);
            View.SetButtonDeleteRoomScanActive(isEditorMode && hasDigitalTwin);
        }

        private void OnButtonWireframeVignetteClicked()
        {
            if (Time.unscaledTime - _lastTwinStyleClickTime < 0.5f) return;
            _lastTwinStyleClickTime = Time.unscaledTime;
            MenuManager.Instance.ShowRoomScanSettingsPanelView();
        }

        private void OnButtonAssignRoomModelClicked()
        {
            MenuManager.Instance.ShowRoomScanGalleryView();
        }

        private void OnActivityLoaded(Activity activity)
        {
            _hasStartedActivity = false;
            _activity = activity;
            UpdateView();
        }

        private void OnActivityUpdated(Activity activity)
        {
            if (activity != null && (_activity == null || _activity.Id != activity.Id))
            {
                _hasStartedActivity = false;
            }
            _activity = activity;
            UpdateView();
        }

        private void UpdateView()
        {
            View.SetTitleText(_activity?.Name);
            var isEditorMode = RootObject.Instance.LEE.ActivityManager.IsEditorMode;
            View.SetStepsTabVisible(isEditorMode);
            UpdateStepsView();

            View.SetAssignRoomModelInteractable(isEditorMode);
            View.SetRepositionInteractable(isEditorMode);
            UpdateRoomTwinToggle();
            if (!isEditorMode)
            {
                View.SwitchToInfoTab();
            }

            _updateInfoCts?.Cancel();
            _updateInfoCts?.Dispose();
            _updateInfoCts = new System.Threading.CancellationTokenSource();
            UpdateInfoViewAsync(_updateInfoCts.Token).Forget();
        }

        private void UpdateStepsView()
        {
            if (_activity?.Steps == null)
            {
                return;
            }

            bool isEditor = RootObject.Instance.LEE.ActivityManager.IsEditorMode;
            var editContainer = View.GetStepsContainer();
            var viewContainer = View.GetViewModeStepsContainer();

            if (editContainer != null)
            {
                foreach (Transform child in editContainer)
                {
                    Destroy(child.gameObject);
                }
            }
            if (viewContainer != null)
            {
                foreach (Transform child in viewContainer)
                {
                    Destroy(child.gameObject);
                }
            }

            var targetContainer = View.GetActiveStepsContainer(isEditor);
            var prefab = View.GetStepsItemPrefab();
            if (targetContainer == null || prefab == null)
            {
                return;
            }

            foreach (var activityStep in _activity.Steps)
            {
                var obj = Instantiate(prefab, targetContainer);
                obj.Initialize(activityStep, OnStepItemClicked, OnStepItemMenuClicked);
                obj.OnStepSelected(activityStep == RootObject.Instance.LEE.StepManager.CurrentStep);
            }
        }

        private void StepManagerOnStepChanged(ActivityStep step)
        {
            if (_activity == null)
            {
                return;
            }
            UpdateView();
        }

        private async UniTask UpdateInfoViewAsync(System.Threading.CancellationToken cancellationToken = default)
        {
            if (_activity == null)
            {
                return;
            }

            bool canUpdate = CanUpdate();
            bool isEditor = RootObject.Instance.LEE.ActivityManager.IsEditorMode;

            View.SetInputFieldActivityNameText(_activity.Name);
            View.SetInputFieldActivityDescriptionText(_activity.Description);
            View.SetInputFieldActivityNameTextInteractable(isEditor && canUpdate);
            View.SetInputFieldActivityDescriptionInteractable(isEditor && canUpdate);
            View.SetTrainingDateDisplay(CalendarDateHelper.FormatTrainingDateShort(_activity.TrainingDate), isEditor && canUpdate);
            View.SetPanelAddNewStepActive(isEditor && canUpdate);

            RefreshMetadataFromSettings();

            View.SetThumbnailContainerActive(isEditor);
            View.SetImageThumbnailActive(false);
            View.SetButtonThumbnailActive(isEditor);
            View.SetButtonDeleteThumbnailActive(false);
            View.SetViewThumbnail(null, false);
            View.SetCollapseButtonVisible(!isEditor);
            View.SetInfoCardCollapsed(false);
            View.SetPlayStopButtonState(!isEditor, _hasStartedActivity);

            if (_texture != null)
            {
                Destroy(_texture);
                _texture = null;
            }

            if (_activity.Thumbnail != null && _activity.Thumbnail.Id != Guid.Empty)
            {
                var fileId = _activity.Thumbnail.Id;
                _texture = await RootObject.Instance.LEE.MediaManager.LoadMediaFileToTexture2D(_activity.Id, fileId);
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                if (_texture == null)
                {
                    await RootObject.Instance.LEE.MediaManager.DownloadMediaFileAsync(_activity.Id, fileId);
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }
                    _texture = await RootObject.Instance.LEE.MediaManager.LoadMediaFileToTexture2D(_activity.Id, fileId);
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                if (_texture != null)
                {
                    SetThumbnailView(_texture, isEditor);
                    View.SetButtonDeleteThumbnailActive(isEditor);
                    return;
                }
            }

            View.SetImageThumbnailActive(false);
            View.SetViewThumbnail(null, false);
            View.SetButtonDeleteThumbnailActive(false);
        }

        private void SetThumbnailView(Texture2D texture2D, bool isEditor)
        {
            var sprite = Utilities.TextureToSprite(texture2D);
            if (isEditor)
            {
                View.SetImageThumbnailTexture(sprite);
                View.SetImageThumbnailActive(true);
                var containerSize = View.GetImageThumbnailContainerSize();
                var size = LearningExperienceEngine.Utilities.FitRectToRect(containerSize, new Vector2(texture2D.width, texture2D.height));
                View.SetImageThumbnailSize(size);
                View.SetViewThumbnail(null, false);
            }
            else
            {
                View.SetImageThumbnailActive(false);
                View.SetViewThumbnail(sprite, true);
            }
        }

        private void OnStepItemClicked(ActivityStep step)
        {
            RootObject.Instance.LEE.StepManager.GoToStep(step.Id);
            MenuManager.Instance.ShowScreen(ScreenName.StepsScreen);
        }

        private void OnStepItemMenuClicked(ActivityStep step)
        {
            RootObject.Instance.LEE.StepManager.RemoveStep(step.Id);
        }

        private void OnButtonBackClicked()
        {
            MenuManager.Instance.ShowScreen(ScreenName.MainScreen);
        }

        private void OnButtonCloseClicked()
        {
            LearningExperienceEngine.EventManager.ClearAll();
            roomTwinManager?.SetRoomTwinVisibility(false);
            RootObject.Instance?.LEE?.ActivityManager?.CloseActivity();
            MenuManager.Instance?.ShowScreen(ScreenName.MainScreen);
        }

        private void OnActivityClosed()
        {
            _hasStartedActivity = false;
            _activity = null;
            if (_texture != null)
            {
                Destroy(_texture);
                _texture = null;
            }

            var container = View.GetStepsContainer();
            if (container != null)
            {
                foreach (Transform child in container)
                {
                    Destroy(child.gameObject);
                }
            }
            var viewContainer = View.GetViewModeStepsContainer();
            if (viewContainer != null)
            {
                foreach (Transform child in viewContainer)
                {
                    Destroy(child.gameObject);
                }
            }

            View.SetTitleText(string.Empty);
            View.SetInputFieldActivityNameText(string.Empty);
            View.SetInputFieldActivityDescriptionText(string.Empty);
            View.SetImageThumbnailActive(false);
            View.SetViewThumbnail(null, false);
            View.SetButtonDeleteThumbnailActive(false);
            View.SetPlayStopButtonState(false, false);

            _updateInfoCts?.Cancel();
            _updateInfoCts?.Dispose();
            _updateInfoCts = null;

            if (MenuManager.Instance != null)
            {
                MenuManager.Instance.CloseDigitalTwinPopups();
            }
            UpdateRoomTwinToggle();
        }

        private void OnButtonAddNewStepClicked()
        {
            var baseCamera = RootObject.Instance.BaseCamera;
            var worldPos = (baseCamera.transform.forward * 0.5f) + baseCamera.transform.position;
            var anchor = RootObject.Instance.CalibrationManager?.Anchor;
            var position = anchor != null ? anchor.InverseTransformPoint(worldPos) : worldPos;
            var stepManager = RootObject.Instance.LEE.StepManager;
            var step = stepManager.AddStep(new Location { Position = position, Rotation = Vector3.zero, Scale = Vector3.one });
            stepManager.GoToStep(step.Id);
        }

        private void OnButtonCollaborativeSessionClicked()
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

        private void OnButtonSettingsClicked()
        {
            if (_activity == null)
            {
                return;
            }

            bool isEditor = RootObject.Instance.LEE.ActivityManager.IsEditorMode;
            MenuManager.Instance.ShowActivitySettingsView(
                _activity,
                isEditor,
                CanUpdate(),
                CanShare(),
                CanDuplicate(),
                CanDelete(),
                OnButtonDuplicateClicked,
                OnButtonDeleteActivityConfirmed,
                RefreshMetadataFromSettings);
        }

        private void OnButtonTrainingDateClicked()
        {
            if (_activity == null)
            {
                return;
            }

            MenuManager.Instance.ShowDateTimePickerView(
                selectedUtc =>
                {
                    RootObject.Instance.LEE.ActivityManager.SetActivityTrainingDate(selectedUtc);
                    View.SetTrainingDateDisplay(CalendarDateHelper.FormatTrainingDateShort(selectedUtc), CanUpdate() && RootObject.Instance.LEE.ActivityManager.IsEditorMode);
                },
                _activity.TrainingDate,
                _activity.Id);
        }

        private void OnButtonShareClicked()
        {
            if (_activity == null)
            {
                return;
            }

            var code = RootObject.Instance.LEE.ActivityManager.EnsureInvitationCode();
            MenuManager.Instance.ShowActivitySharePopupView(
                _activity.Id,
                _activity.Name,
                _activity.Description,
                code,
                _activity.TrainingDate);
        }

        private void UpdateEditToggleState()
        {
            if (_activity == null) return;
            var auth = RootObject.Instance.LEE.AuthorizationManager;
            if (auth == null) return;

            bool isCreator = CheckIsCreator();
            bool isSystemAdmin = auth.HasScopePrivilege("*", "update");
            bool hasCustomerUpdate = HasScopePrivilege("update");

            bool blockedByND = (_activity.License != null && _activity.License.NoDerivatives) && !isCreator && !isSystemAdmin && !hasCustomerUpdate;

            bool canUpdate = CanUpdate();
            bool canShare = CanShare();
            bool canCreate = auth.CanCreateActivity || HasScopePrivilege("create") || _activity.EffectivePermissions == null || _activity.EffectivePermissions.Create;

            bool canEdit = (canUpdate || canShare || canCreate) && !blockedByND;

            View.SetToggleEditorModeActive(canEdit);
            if (!canEdit && RootObject.Instance.LEE.ActivityManager.IsEditorMode)
            {
                RootObject.Instance.LEE.ActivityManager.IsEditorMode = false;
            }
        }
    }
}
