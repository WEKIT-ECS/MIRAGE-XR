using System;
using System.Collections.Generic;
using System.Linq;
using LearningExperienceEngine.DataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Activity = LearningExperienceEngine.DataModel.Activity;

namespace MirageXR
{
    public class ActivitySettingsSpatialView : PopupBase
    {
        private const float CompactActionsHeight = 206f;
        private const float FullSettingsHeight = 650f;

        [Header("Window")]
        [SerializeField] private RectTransform _windowRect;
        [SerializeField] private ScrollRect _scrollRect;
        [SerializeField] private Button _btnClose;
        [SerializeField] private TMP_Text _txtTitle;

        [Header("Actions Card")]
        [SerializeField] private GameObject _cardActions;
        [SerializeField] private GameObject _rowDuplicate;
        [SerializeField] private Button _btnDuplicate;
        [SerializeField] private GameObject _rowDelete;
        [SerializeField] private Button _btnDelete;
        [SerializeField] private GameObject _actionsDivider;

        [Header("Access Section Root (Edit Mode)")]
        [SerializeField] private GameObject _accessSectionRoot;

        [Header("0. Publication Status")]
        [SerializeField] private GameObject _cardPublication;
        [SerializeField] private TMP_Text _txtPublicationStatus;
        [SerializeField] private Toggle _togglePublished;

        [Header("1. Tags")]
        [SerializeField] private Button _btnToggleTags;
        [SerializeField] private Transform _chevronTags;
        [SerializeField] private GameObject _bodyTags;
        [SerializeField] private TMP_InputField _inputTags;

        [Header("2. Visibility")]
        [SerializeField] private GameObject _cardVisibility;
        [SerializeField] private Button _btnToggleVisibility;
        [SerializeField] private Transform _chevronVisibility;
        [SerializeField] private TMP_Text _txtVisibilityValue;
        [SerializeField] private GameObject _bodyVisibility;
        [SerializeField] private Toggle _toggleVisPrivate;
        [SerializeField] private Toggle _toggleVisProtected;
        [SerializeField] private Toggle _toggleVisUnlisted;
        [SerializeField] private Toggle _toggleVisPublic;

        [Header("3. License")]
        [SerializeField] private Button _btnToggleLicense;
        [SerializeField] private Transform _chevronLicense;
        [SerializeField] private TMP_Text _txtLicenseSummary;
        [SerializeField] private GameObject _bodyLicense;
        [SerializeField] private Toggle _toggleLicBY;
        [SerializeField] private Toggle _toggleLicSA;
        [SerializeField] private Toggle _toggleLicNC;
        [SerializeField] private Toggle _toggleLicND;

        [Header("4. Customer Scope")]
        [SerializeField] private Button _btnToggleScope;
        [SerializeField] private Transform _chevronScope;
        [SerializeField] private GameObject _bodyScope;
        [SerializeField] private TMP_InputField _inputCustomerScope;

        [Header("5. Access Management")]
        [SerializeField] private GameObject _cardAccessManagement;
        [SerializeField] private Button _btnToggleAccess;
        [SerializeField] private Transform _chevronAccess;
        [SerializeField] private GameObject _bodyAccess;
        [SerializeField] private Transform _grantsListContainer;
        [SerializeField] private GameObject _txtNoGrants;
        [SerializeField] private GrantAccessItemView _grantItemPrefab;
        [SerializeField] private Button _btnGrantAccess;

        private Activity _activity;
        private bool _isEditor;
        private bool _canUpdate;
        private bool _canShare;
        private bool _canDuplicate;
        private bool _canDelete;
        private Action _onDuplicate;
        private Action _onDelete;
        private Action _onMetadataChanged;

        public static string FormatLicenseSummary(ActivityLicense license)
        {
            if (license == null)
            {
                return "BY - SA";
            }

            var parts = new List<string>(4);
            if (license.Attribution) parts.Add("BY");
            if (license.ShareAlike) parts.Add("SA");
            if (license.NonCommercial) parts.Add("NC");
            if (license.NoDerivatives) parts.Add("ND");
            return parts.Count > 0 ? string.Join(" - ", parts) : "CC0";
        }

        protected override bool TryToGetArguments(params object[] args)
        {
            if (args == null || args.Length < 9)
            {
                return false;
            }

            _activity = args[0] as Activity;
            _isEditor = args[1] is bool b1 && b1;
            _canUpdate = args[2] is bool b2 && b2;
            _canShare = args[3] is bool b3 && b3;
            _canDuplicate = args[4] is bool b4 && b4;
            _canDelete = args[5] is bool b5 && b5;
            _onDuplicate = args[6] as Action;
            _onDelete = args[7] as Action;
            _onMetadataChanged = args[8] as Action;
            return _activity != null;
        }

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);
            transform.localScale = Vector3.one;

            _btnClose?.onClick.AddListener(Close);
            BindActionsCard();
            BindCollapsibleSections();
            BindAccessControls();
            RefreshUi();
        }

        private void BindActionsCard()
        {
            if (_rowDuplicate != null) _rowDuplicate.SetActive(_canDuplicate);
            if (_rowDelete != null) _rowDelete.SetActive(_canDelete);
            if (_actionsDivider != null) _actionsDivider.SetActive(_canDuplicate && _canDelete);
            if (_cardActions != null) _cardActions.SetActive(_canDuplicate || _canDelete);

            if (_btnDuplicate != null)
            {
                _btnDuplicate.onClick.RemoveAllListeners();
                _btnDuplicate.onClick.AddListener(() =>
                {
                    var cb = _onDuplicate;
                    Close();
                    cb?.Invoke();
                });
            }

            if (_btnDelete != null)
            {
                _btnDelete.onClick.RemoveAllListeners();
                _btnDelete.onClick.AddListener(ConfirmDelete);
            }
        }

        private void ConfirmDelete()
        {
            if (DialogWindow.Instance != null)
            {
                DialogWindow.Instance.Show(
                    "Delete Activity",
                    $"Are you sure you want to delete '{_activity?.Name}'?",
                    new DialogButtonContent("Cancel"),
                    new DialogButtonContent("Delete", () =>
                    {
                        var cb = _onDelete;
                        Close();
                        cb?.Invoke();
                    }));
            }
            else if (MenuManager.Instance?.Dialog != null)
            {
                MenuManager.Instance.Dialog.ShowMiddle(
                    "Delete Activity",
                    $"Are you sure you want to delete '{_activity?.Name}'?",
                    "Delete",
                    () =>
                    {
                        var cb = _onDelete;
                        Close();
                        cb?.Invoke();
                    },
                    "Cancel",
                    () => { });
            }
            else
            {
                var cb = _onDelete;
                Close();
                cb?.Invoke();
            }
        }

        private void BindCollapsibleSections()
        {
            BindSectionToggle(_btnToggleTags, _bodyTags, _chevronTags);
            BindSectionToggle(_btnToggleVisibility, _bodyVisibility, _chevronVisibility);
            BindSectionToggle(_btnToggleLicense, _bodyLicense, _chevronLicense);
            BindSectionToggle(_btnToggleScope, _bodyScope, _chevronScope);
            BindSectionToggle(_btnToggleAccess, _bodyAccess, _chevronAccess);
        }

        private void BindSectionToggle(Button btn, GameObject body, Transform chevron)
        {
            if (btn == null || body == null) return;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() =>
            {
                bool nextState = !body.activeSelf;
                body.SetActive(nextState);
                if (chevron != null)
                {
                    chevron.localRotation = Quaternion.Euler(0f, 0f, nextState ? 90f : -90f);
                }
                if (body.transform.parent is RectTransform cardRt)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(cardRt);
                }
                RebuildLayout();
            });
        }

        private void BindAccessControls()
        {
            _togglePublished?.onValueChanged.AddListener(OnPublicationToggled);
            _inputTags?.onEndEdit.AddListener(OnTagsEndEdit);

            _toggleVisPrivate?.onValueChanged.AddListener(on => { if (on) OnVisibilitySelected("private"); });
            _toggleVisProtected?.onValueChanged.AddListener(on => { if (on) OnVisibilitySelected("protected"); });
            _toggleVisUnlisted?.onValueChanged.AddListener(on => { if (on) OnVisibilitySelected("unlisted"); });
            _toggleVisPublic?.onValueChanged.AddListener(on => { if (on) OnVisibilitySelected("public"); });

            _toggleLicBY?.onValueChanged.AddListener(on => OnLicenseChanged(lic => lic.Attribution = on));
            _toggleLicSA?.onValueChanged.AddListener(on => OnLicenseChanged(lic =>
            {
                lic.ShareAlike = on;
                if (on && lic.NoDerivatives)
                {
                    lic.NoDerivatives = false;
                    _toggleLicND?.SetIsOnWithoutNotify(false);
                }
            }));
            _toggleLicNC?.onValueChanged.AddListener(on => OnLicenseChanged(lic => lic.NonCommercial = on));
            _toggleLicND?.onValueChanged.AddListener(on => OnLicenseChanged(lic =>
            {
                lic.NoDerivatives = on;
                if (on && lic.ShareAlike)
                {
                    lic.ShareAlike = false;
                    _toggleLicSA?.SetIsOnWithoutNotify(false);
                }
            }));

            _inputCustomerScope?.onEndEdit.AddListener(OnCustomerScopeEndEdit);
            _btnGrantAccess?.onClick.AddListener(OnGrantAccessClicked);
        }

        private void RefreshUi()
        {
            bool showAccess = _isEditor && (_canUpdate || _canShare);
            if (_accessSectionRoot != null)
            {
                _accessSectionRoot.SetActive(showAccess);
            }

            if (_txtTitle != null)
            {
                _txtTitle.text = showAccess ? "Activity settings" : "Activity actions";
            }

            if (_windowRect != null)
            {
                var sd = _windowRect.sizeDelta;
                _windowRect.sizeDelta = new Vector2(sd.x, showAccess ? FullSettingsHeight : CompactActionsHeight);
            }

            if (!showAccess || _activity == null)
            {
                RebuildLayout();
                return;
            }

            // 0. Publication status
            bool isPublished = string.Equals(_activity.PublicationStatus, "published", StringComparison.OrdinalIgnoreCase);
            if (_cardPublication != null) _cardPublication.SetActive(_canShare);
            if (_togglePublished != null)
            {
                _togglePublished.SetIsOnWithoutNotify(isPublished);
                _togglePublished.interactable = _canShare;
            }
            UpdatePublicationLabel(isPublished);

            // 1. Tags
            if (_inputTags != null)
            {
                _inputTags.text = string.Join(", ", _activity.Tags ?? new List<string>());
                _inputTags.interactable = _canUpdate;
            }

            // 2. Visibility
            if (_cardVisibility != null) _cardVisibility.SetActive(_canShare);
            var vis = (_activity.Visibility ?? "private").ToLowerInvariant();
            _toggleVisPrivate?.SetIsOnWithoutNotify(vis == "private");
            _toggleVisProtected?.SetIsOnWithoutNotify(vis == "protected");
            _toggleVisUnlisted?.SetIsOnWithoutNotify(vis == "unlisted");
            _toggleVisPublic?.SetIsOnWithoutNotify(vis == "public");
            if (_toggleVisPrivate != null) _toggleVisPrivate.interactable = _canShare;
            if (_toggleVisProtected != null) _toggleVisProtected.interactable = _canShare;
            if (_toggleVisUnlisted != null) _toggleVisUnlisted.interactable = _canShare;
            if (_toggleVisPublic != null) _toggleVisPublic.interactable = _canShare;
            UpdateVisibilityLabel(vis);

            // 3. License
            bool by = _activity.License == null || _activity.License.Attribution;
            bool sa = _activity.License == null || _activity.License.ShareAlike;
            bool nc = _activity.License != null && _activity.License.NonCommercial;
            bool nd = _activity.License != null && _activity.License.NoDerivatives;
            if (_toggleLicBY != null) { _toggleLicBY.SetIsOnWithoutNotify(by); _toggleLicBY.interactable = _canUpdate; }
            if (_toggleLicSA != null) { _toggleLicSA.SetIsOnWithoutNotify(sa); _toggleLicSA.interactable = _canUpdate; }
            if (_toggleLicNC != null) { _toggleLicNC.SetIsOnWithoutNotify(nc); _toggleLicNC.interactable = _canUpdate; }
            if (_toggleLicND != null) { _toggleLicND.SetIsOnWithoutNotify(nd); _toggleLicND.interactable = _canUpdate; }
            UpdateLicenseSummaryLabel();

            // 4. Customer scope
            if (_inputCustomerScope != null)
            {
                _inputCustomerScope.text = string.IsNullOrWhiteSpace(_activity.CustomerScope) ? "wekit" : _activity.CustomerScope;
                _inputCustomerScope.interactable = _canUpdate;
            }

            // 5. Access management (Grants)
            if (_cardAccessManagement != null) _cardAccessManagement.SetActive(_canShare);
            RebuildGrantsList();
            RebuildLayout();
        }

        private void UpdatePublicationLabel(bool isPublished)
        {
            if (_txtPublicationStatus != null)
            {
                _txtPublicationStatus.text = isPublished ? "Published" : "Draft";
            }
        }

        private void UpdateVisibilityLabel(string vis)
        {
            if (_txtVisibilityValue == null) return;
            _txtVisibilityValue.text = vis switch
            {
                "protected" => "Protected",
                "unlisted" => "Unlisted",
                "public" => "Public",
                _ => "Private"
            };
        }

        private void UpdateLicenseSummaryLabel()
        {
            if (_txtLicenseSummary != null)
            {
                _txtLicenseSummary.text = FormatLicenseSummary(_activity?.License);
            }
        }

        private void OnPublicationToggled(bool isPublished)
        {
            if (_activity == null) return;
            var status = isPublished ? "published" : "draft";
            RootObject.Instance.LEE.ActivityManager.SetActivityPublicationStatus(status);
            UpdatePublicationLabel(isPublished);
            _onMetadataChanged?.Invoke();
        }

        private void OnTagsEndEdit(string text)
        {
            if (_activity == null) return;
            var tags = text?.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim())
                .Where(t => !string.IsNullOrEmpty(t))
                .ToList() ?? new List<string>();
            RootObject.Instance.LEE.ActivityManager.SetActivityTags(tags);
            _onMetadataChanged?.Invoke();
        }

        private void OnVisibilitySelected(string visibility)
        {
            if (_activity == null) return;
            RootObject.Instance.LEE.ActivityManager.SetActivityVisibility(visibility);
            UpdateVisibilityLabel(visibility);
            _onMetadataChanged?.Invoke();
        }

        private void OnLicenseChanged(Action<ActivityLicense> mutate)
        {
            if (_activity == null) return;
            _activity.License ??= new ActivityLicense();
            mutate(_activity.License);
            RootObject.Instance.LEE.ActivityManager.SetActivityLicense(_activity.License);
            UpdateLicenseSummaryLabel();
            _onMetadataChanged?.Invoke();
        }

        private void OnCustomerScopeEndEdit(string text)
        {
            if (_activity == null || string.IsNullOrWhiteSpace(text)) return;
            var trimmed = text.Trim();
            var auth = RootObject.Instance.LEE.AuthorizationManager;
            if (auth != null && !auth.HasScopePrivilege(trimmed, "create"))
            {
                if (DialogWindow.Instance != null)
                {
                    DialogWindow.Instance.Show("Permission Denied", $"You do not have creator privileges for customer scope '{trimmed}'.", new DialogButtonContent("OK"));
                }
                if (_inputCustomerScope != null)
                {
                    _inputCustomerScope.text = string.IsNullOrWhiteSpace(_activity.CustomerScope) ? "wekit" : _activity.CustomerScope;
                }
                return;
            }
            RootObject.Instance.LEE.ActivityManager.SetActivityCustomerScope(trimmed);
            _onMetadataChanged?.Invoke();
        }

        private void OnGrantAccessClicked()
        {
            MenuManager.Instance.ShowGrantAccessView(OnGrantAdded);
        }

        private void OnGrantAdded(Grant grant)
        {
            if (grant == null) return;
            RootObject.Instance.LEE.ActivityManager.AddActivityGrant(grant);
            RebuildGrantsList();
            RebuildLayout();
            _onMetadataChanged?.Invoke();
        }

        private void OnRemoveGrant(int index)
        {
            if (DialogWindow.Instance != null)
            {
                DialogWindow.Instance.Show(
                    "Delete access",
                    "Remove this access grant?",
                    new DialogButtonContent("Cancel"),
                    new DialogButtonContent("Delete", () => RemoveGrantConfirmed(index)));
            }
            else if (MenuManager.Instance?.Dialog != null)
            {
                MenuManager.Instance.Dialog.ShowMiddle(
                    "Delete access",
                    "Remove this access grant?",
                    "Delete",
                    () => RemoveGrantConfirmed(index),
                    "Cancel",
                    () => { });
            }
            else
            {
                RemoveGrantConfirmed(index);
            }
        }

        private void RemoveGrantConfirmed(int index)
        {
            RootObject.Instance.LEE.ActivityManager.RemoveActivityGrant(index);
            RebuildGrantsList();
            RebuildLayout();
            _onMetadataChanged?.Invoke();
        }

        private void RebuildGrantsList()
        {
            if (_grantsListContainer == null) return;

            for (int i = _grantsListContainer.childCount - 1; i >= 0; i--)
            {
                var child = _grantsListContainer.GetChild(i).gameObject;
                if (_txtNoGrants != null && child == _txtNoGrants) continue;
                Destroy(child);
            }

            var grants = _activity?.Grants;
            bool hasGrants = grants != null && grants.Count > 0;
            if (_txtNoGrants != null)
            {
                _txtNoGrants.SetActive(!hasGrants);
            }

            if (!hasGrants || _grantItemPrefab == null) return;

            for (int i = 0; i < grants.Count; i++)
            {
                int index = i;
                var item = Instantiate(_grantItemPrefab, _grantsListContainer);
                item.gameObject.SetActive(true);
                item.Initialize(grants[i], _canShare, i < grants.Count - 1, () => OnRemoveGrant(index));
            }
        }

        private void RebuildLayout()
        {
            if (_accessSectionRoot != null)
            {
                foreach (Transform child in _accessSectionRoot.transform)
                {
                    if (child is RectTransform childRt)
                    {
                        LayoutRebuilder.ForceRebuildLayoutImmediate(childRt);
                    }
                }
                if (_accessSectionRoot.transform is RectTransform accRt)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(accRt);
                }
            }
            if (_cardActions != null && _cardActions.transform is RectTransform actRt)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(actRt);
            }
            if (_scrollRect != null && _scrollRect.content != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollRect.content);
            }
            if (_windowRect != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_windowRect);
            }
        }
    }
}
