using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;
using Activity = LearningExperienceEngine.DataModel.Activity;

namespace MirageXR  //TODO: add Spatial namespace
{
    public class NewActivityScreenSpatialViewController : ScreenViewController<NewActivityScreenSpatialViewController, NewActivityScreenSpatialView>
    {   //TODO: rename to ActivityScreenViewController
        private Activity _activity;
        private Texture2D _texture;
        private System.Threading.CancellationTokenSource _updateInfoCts;
        private bool _hasStartedActivity;

        public override ScreenName ScreenName => ScreenName.NewActivityScreen;

        private static RoomTwinManager roomTwinManager => RootObject.Instance != null ? RootObject.Instance.RoomTwinManager : null;

        protected override void OnBind()
        {
            base.OnBind();
            View.InitializeDropdowns();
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
            View.SetActionOnInputFieldActivityTagsEditEnd(OnInputFieldActivityTagsEditEnd);
            View.SetActionOnInputFieldActivityDescriptionEditEnd(OnInputFieldActivityDescriptionEditEnd);
            View.SetActionOnDropdownVisibilityChanged(OnDropdownVisibilityChanged);
            View.SetActionOnDropdownPublicationStatusChanged(OnDropdownPublicationStatusChanged);
            View.SetActionOnInputFieldCustomerScopeEditEnd(OnInputFieldCustomerScopeEditEnd);
            View.SetActionOnButtonAddGrantClick(OnButtonAddGrantClicked);
            View.SetActionOnButtonDuplicateClick(OnButtonDuplicateClicked);
            View.SetActionOnButtonStartActivityClick(OnButtonStartActivityClicked);
            View.SetActionOnToggleLicenseBY(OnToggleLicenseBYChanged);
            View.SetActionOnToggleLicenseSA(OnToggleLicenseSAChanged);
            View.SetActionOnToggleLicenseND(OnToggleLicenseNDChanged);
            View.SetActionOnToggleLicenseNC(OnToggleLicenseNCChanged);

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

        private void OnInputFieldActivityTagsEditEnd(string text)
        {
            var tags = text?.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                           .Select(t => t.Trim())
                           .Where(t => !string.IsNullOrEmpty(t))
                           .ToList() ?? new List<string>();
            RootObject.Instance.LEE.ActivityManager.SetActivityTags(tags);
        }

        private void OnInputFieldActivityDescriptionEditEnd(string text)
        {
            RootObject.Instance.LEE.ActivityManager.SetActivityDescription(text);
        }

        private void OnDropdownVisibilityChanged(int index)
        {
            string[] options = { "private", "protected", "unlisted", "public" };
            if (index >= 0 && index < options.Length)
            {
                RootObject.Instance.LEE.ActivityManager.SetActivityVisibility(options[index]);
            }
        }

        private void OnDropdownPublicationStatusChanged(int index)
        {
            string[] options = { "draft", "published" };
            if (index >= 0 && index < options.Length && _activity != null)
            {
                RootObject.Instance.LEE.ActivityManager.SetActivityPublicationStatus(options[index]);
            }
        }

        private void OnInputFieldCustomerScopeEditEnd(string text)
        {
            if (_activity == null || string.IsNullOrWhiteSpace(text)) return;
            var trimmedScope = text.Trim();
            var auth = RootObject.Instance.LEE.AuthorizationManager;
            if (!auth.HasScopePrivilege(trimmedScope, "create"))
            {
                if (DialogWindow.Instance != null)
                {
                    DialogWindow.Instance.Show("Permission Denied", $"You do not have creator privileges for customer scope '{trimmedScope}'.", new DialogButtonContent("OK"));
                }
                View.SetInputFieldCustomerScopeText(string.IsNullOrWhiteSpace(_activity.CustomerScope) ? "wekit" : _activity.CustomerScope);
                return;
            }
            RootObject.Instance.LEE.ActivityManager.SetActivityCustomerScope(trimmedScope);
        }

        private void OnToggleLicenseBYChanged(bool value)
        {
            if (_activity == null) return;
            _activity.License ??= new ActivityLicense();
            _activity.License.Attribution = value;
            RootObject.Instance.LEE.ActivityManager.SetActivityLicense(_activity.License);
            View.SetCreatorAttributionText(value && !string.IsNullOrEmpty(_activity.Creator?.Name) ? $"Created by: {_activity.Creator.Name}" : string.Empty, value && !string.IsNullOrEmpty(_activity.Creator?.Name));
        }

        private void OnToggleLicenseSAChanged(bool value)
        {
            if (_activity == null) return;
            _activity.License ??= new ActivityLicense();
            _activity.License.ShareAlike = value;
            RootObject.Instance.LEE.ActivityManager.SetActivityLicense(_activity.License);
        }

        private void OnToggleLicenseNDChanged(bool value)
        {
            if (_activity == null) return;
            _activity.License ??= new ActivityLicense();
            _activity.License.NoDerivatives = value;
            RootObject.Instance.LEE.ActivityManager.SetActivityLicense(_activity.License);
            UpdateEditToggleState();
        }

        private void OnToggleLicenseNCChanged(bool value)
        {
            if (_activity == null) return;
            _activity.License ??= new ActivityLicense();
            _activity.License.NonCommercial = value;
            RootObject.Instance.LEE.ActivityManager.SetActivityLicense(_activity.License);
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

        private void OnButtonAddGrantClicked()
        {
            if (!View.IsAddGrantPanelActive())
            {
                View.SetAddGrantPanelActive(true);
                View.HighlightGranteeInputError();
                return;
            }

            if (View.TryGetNewGrantData(out var grant))
            {
                RootObject.Instance.LEE.ActivityManager.AddActivityGrant(grant);
                View.ClearNewGrantInputs();
                bool isEditor = RootObject.Instance.LEE.ActivityManager.IsEditorMode;
                View.SetGrantsList(_activity?.Grants, isEditor, CanShare(), OnRemoveGrant);
            }
            else
            {
                View.HighlightGranteeInputError();
                if (DialogWindow.Instance != null)
                {
                    DialogWindow.Instance.Show("Grantee Required", "Please enter a valid user or group ID to add a grant.", new DialogButtonContent("OK"));
                }
            }
        }

        private void OnRemoveGrant(int index)
        {
            RootObject.Instance.LEE.ActivityManager.RemoveActivityGrant(index);
            bool isEditor = RootObject.Instance.LEE.ActivityManager.IsEditorMode;
            View.SetGrantsList(_activity?.Grants, isEditor, CanShare(), OnRemoveGrant);
        }

        private void OnButtonStartActivityClicked()
        {
            _hasStartedActivity = true;
            View.SetButtonStartActivityActive(false);

            if (_activity?.Steps != null && _activity.Steps.Count > 0)
            {
                RootObject.Instance.LEE.StepManager.GoToStep(_activity.Steps[0].Id);
            }
            View.SwitchToStepsTab();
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

            string targetScope;
            if (!string.IsNullOrEmpty(_activity.CustomerScope) && allowedDestinations.Any(s => string.Equals(s, _activity.CustomerScope, StringComparison.OrdinalIgnoreCase)))
            {
                targetScope = _activity.CustomerScope;
            }
            else
            {
                targetScope = allowedDestinations[0];
            }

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

            SetThumbnailView(texture);
            View.SetButtonDeleteThumbnailActive(true);

            try
            {
                var activityId = _activity.Id;
                var nextVersion = FileModel.GetNextVersion(_activity.Thumbnail);

                // Delete existing server and local thumbnail if one exists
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

                // Delete server asset and local file
                if (_activity.Thumbnail != null && _activity.Thumbnail.Id != Guid.Empty)
                {
                    await RootObject.Instance.LEE.MediaManager.DeleteMediaFileAsync(activityId, _activity.Thumbnail.Id);
                }

                // Clear thumbnail on server activity model
                await RootObject.Instance.LEE.ActivityManager.SetThumbnailAsync(null);

                // Reset UI
                View.SetImageThumbnailActive(false);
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
            if (value)
            {
                View.SwitchToStepsTab();
            }
            else
            {
                View.SwitchToInfoTab();
            }

            bool canUpdate = CanUpdate();
            bool canShare = CanShare();
            bool canDuplicate = CanDuplicate();

            View.SetAssignRoomModelInteractable(value && canUpdate);
            View.SetRepositionInteractable(value && canUpdate);

            View.SetInputFieldActivityNameTextInteractable(value && canUpdate);
            View.SetInputFieldActivityTagsInteractable(value && canUpdate);
            View.SetInputFieldActivityDescriptionInteractable(value && canUpdate);
            View.SetTrainingDateDisplay(CalendarDateHelper.FormatTrainingDateShort(_activity?.TrainingDate), value && canUpdate);
            View.SetPanelAddNewStepActive(value && canUpdate);
            View.SetDropdownVisibilityInteractable(value && canShare);

            View.SetDropdownPublicationStatusInteractable(value && canShare);
            View.SetInputFieldCustomerScopeInteractable(value && canUpdate);
            View.SetAddGrantPanelActive(canShare);
            View.SetGrantsList(_activity?.Grants, value, canShare, OnRemoveGrant);

            bool hasThumbnail = _texture != null || (_activity?.Thumbnail != null && _activity.Thumbnail.Id != Guid.Empty);
            View.SetImageThumbnailActive(hasThumbnail);
            View.SetButtonThumbnailActive(value);
            View.SetButtonDeleteThumbnailActive(value && hasThumbnail);
            View.SetThumbnailContainerActive(value || hasThumbnail);
            View.SetButtonStartActivityActive(!value && !_hasStartedActivity);
            View.SetButtonDuplicateActive(value && canDuplicate);

            bool licBy = _activity?.License == null || _activity.License.Attribution;
            bool licSa = _activity?.License == null || _activity.License.ShareAlike;
            bool licNd = _activity?.License != null && _activity.License.NoDerivatives;
            bool licNc = _activity?.License != null && _activity.License.NonCommercial;
            View.SetLicenseToggles(licBy, licSa, licNd, licNc, value && canUpdate);
            string creator = _activity?.Creator?.Name;
            View.SetCreatorAttributionText(licBy && !string.IsNullOrEmpty(creator) ? $"Created by: {creator}" : string.Empty, licBy && !string.IsNullOrEmpty(creator));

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

        private float _lastTwinStyleClickTime;

        private void OnButtonWireframeVignetteClicked()
        {
            if (Time.unscaledTime - _lastTwinStyleClickTime < 0.5f) return;
            _lastTwinStyleClickTime = Time.unscaledTime;
            MenuManager.Instance.ShowRoomScanSettingsPanelView();
        }

        private void OnButtonAssignRoomModelClicked()
        {
            //var url = @"https://www.google.com";  // TODO: use correct url
            //roomTwinManager.LoadRoomTwinModelAsync(url).Forget();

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
            UpdateStepsView();

            var isEditorMode = RootObject.Instance.LEE.ActivityManager.IsEditorMode;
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
            var container = View.GetStepsContainer();
            var prefab = View.GetStepsItemPrefab();

            foreach (Transform child in container.transform)
            {
                Destroy(child.gameObject);
            }

            foreach (var activityStep in _activity.Steps)
            {
                var obj = Instantiate(prefab, container);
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

            View.SetInputFieldActivityNameText(_activity.Name);
            View.SetInputFieldActivityDescriptionText(_activity.Description);
            View.SetInputFieldActivityTagsText(string.Join(", ", _activity.Tags ?? new System.Collections.Generic.List<string>()));
            View.InitializeDropdowns();

            int visIndex = _activity.Visibility?.ToLower() switch
            {
                "protected" => 1,
                "unlisted" => 2,
                "public" => 3,
                _ => 0
            };
            View.SetDropdownVisibilityValue(visIndex);

            bool canUpdate = CanUpdate();
            bool canShare = CanShare();
            bool canDuplicate = CanDuplicate();
            View.SetDropdownVisibilityActive(canShare);

            bool isEditor = RootObject.Instance.LEE.ActivityManager.IsEditorMode;
            View.SetDropdownVisibilityInteractable(isEditor && canShare);
            View.SetInputFieldActivityNameTextInteractable(isEditor && canUpdate);
            View.SetInputFieldActivityTagsInteractable(isEditor && canUpdate);
            View.SetInputFieldActivityDescriptionInteractable(isEditor && canUpdate);
            View.SetTrainingDateDisplay(CalendarDateHelper.FormatTrainingDateShort(_activity?.TrainingDate), isEditor && canUpdate);
            View.SetPanelAddNewStepActive(isEditor && canUpdate);

            int pubIndex = string.Equals(_activity.PublicationStatus, "published", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            View.SetDropdownPublicationStatusValue(pubIndex);
            View.SetDropdownPublicationStatusInteractable(isEditor && canShare);

            View.SetInputFieldCustomerScopeText(string.IsNullOrWhiteSpace(_activity.CustomerScope) ? "wekit" : _activity.CustomerScope);
            View.SetInputFieldCustomerScopeInteractable(isEditor && canUpdate);

            bool showBY = _activity.License == null || _activity.License.Attribution;
            string creatorName = _activity.Creator?.Name;
            View.SetCreatorAttributionText(showBY && !string.IsNullOrEmpty(creatorName) ? $"Created by: {creatorName}" : string.Empty, showBY && !string.IsNullOrEmpty(creatorName));

            bool by = _activity.License == null || _activity.License.Attribution;
            bool sa = _activity.License == null || _activity.License.ShareAlike;
            bool nd = _activity.License != null && _activity.License.NoDerivatives;
            bool nc = _activity.License != null && _activity.License.NonCommercial;
            View.SetLicenseToggles(by, sa, nd, nc, isEditor && canUpdate);

            UpdateEditToggleState();

            View.SetAddGrantPanelActive(canShare);
            View.SetGrantsList(_activity.Grants, isEditor, canShare, OnRemoveGrant);

            View.SetImageThumbnailActive(isEditor);
            View.SetButtonThumbnailActive(isEditor);
            View.SetThumbnailContainerActive(isEditor || (_activity.Thumbnail != null && _activity.Thumbnail.Id != Guid.Empty));
            View.SetButtonStartActivityActive(!isEditor && !_hasStartedActivity);

            View.SetButtonDuplicateActive(isEditor && canDuplicate);

            if (_texture is not null)
            {
                Destroy(_texture);
                _texture = null;
            }

            if (!isEditor)
            {
                View.SetButtonThumbnailActive(false);
                View.SetButtonDeleteThumbnailActive(false);
                if (_activity.Thumbnail != null && _activity.Thumbnail.Id != Guid.Empty)
                {
                    var fileId = _activity.Thumbnail.Id;
                    _texture = await RootObject.Instance.LEE.MediaManager.LoadMediaFileToTexture2D(_activity.Id, fileId);
                    if (_texture != null && !cancellationToken.IsCancellationRequested)
                    {
                        SetThumbnailView(_texture);
                        View.SetThumbnailContainerActive(true);
                    }
                    else
                    {
                        View.SetImageThumbnailActive(false);
                        View.SetThumbnailContainerActive(false);
                    }
                }
                else
                {
                    View.SetImageThumbnailActive(false);
                    View.SetThumbnailContainerActive(false);
                }
                return;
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

                if (_texture is not null)
                {
                    SetThumbnailView(_texture);
                    View.SetButtonDeleteThumbnailActive(true);
                    return;
                }
            }

            View.SetImageThumbnailActive(false);
            View.SetButtonDeleteThumbnailActive(false);
        }

        private void SetThumbnailView(Texture2D texture2D)
        {
            var sprite = Utilities.TextureToSprite(texture2D);  //TODO: temp
            View.SetImageThumbnailActive(true);
            View.SetImageThumbnailTexture(sprite);
            var containerSize = View.GetImageThumbnailContainerSize();
            var size = LearningExperienceEngine.Utilities.FitRectToRect(containerSize, new Vector2(texture2D.width, texture2D.height));
            View.SetImageThumbnailSize(size);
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
                foreach (Transform child in container.transform)
                {
                    Destroy(child.gameObject);
                }
            }

            View.SetTitleText(string.Empty);
            View.SetInputFieldActivityNameText(string.Empty);
            View.SetInputFieldActivityDescriptionText(string.Empty);
            View.SetImageThumbnailActive(false);
            View.SetButtonDeleteThumbnailActive(false);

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

            // ND restriction: If NoDerivatives is true, only creator, system admin, or users with scope update privilege can edit.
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
