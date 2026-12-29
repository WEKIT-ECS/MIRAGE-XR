using System;
using System.Collections.Generic;
using LearningExperienceEngine.DataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    public class GrantAccessMobileView : PopupBase
    {
        private static readonly Color ActiveTabBgColor = new Color(0.333f, 0.333f, 0.345f, 1f);
        private static readonly Color InactiveTabBgColor = new Color(0.333f, 0.333f, 0.345f, 0f);
        private static readonly Color ActiveTabTextColor = Color.white;
        private static readonly Color InactiveTabTextColor = new Color(0.74f, 0.74f, 0.76f, 1f);

        private static readonly Color EnabledButtonBgColor = new Color(0.361f, 0.427f, 0.941f, 1f);
        private static readonly Color DisabledButtonBgColor = new Color(0.196f, 0.196f, 0.212f, 1f);
        private static readonly Color EnabledButtonTextColor = Color.white;
        private static readonly Color DisabledButtonTextColor = new Color(0.55f, 0.55f, 0.58f, 1f);

        [Header("Header")]
        [SerializeField] private Button _btnClose;
        [SerializeField] private Button _btnBackdrop;

        [Header("Grantee Type")]
        [SerializeField] private Toggle _toggleUsers;
        [SerializeField] private Toggle _toggleUserGroups;
        [SerializeField] private Image _imgUsersBg;
        [SerializeField] private Image _imgUserGroupsBg;
        [SerializeField] private TMP_Text _txtUsersLabel;
        [SerializeField] private TMP_Text _txtUserGroupsLabel;

        [Header("Grantee Input")]
        [SerializeField] private TMP_InputField _inputGranteeId;

        [Header("Privileges")]
        [SerializeField] private SwitchToggle _switchRead;
        [SerializeField] private Toggle _toggleRead;
        [SerializeField] private SwitchToggle _switchUpdate;
        [SerializeField] private Toggle _toggleUpdate;
        [SerializeField] private SwitchToggle _switchDuplicate;
        [SerializeField] private Toggle _toggleDuplicate;
        [SerializeField] private SwitchToggle _switchDelete;
        [SerializeField] private Toggle _toggleDelete;

        [Header("Actions")]
        [SerializeField] private Button _btnGrantAccess;
        [SerializeField] private Image _imgGrantAccessBg;
        [SerializeField] private TMP_Text _txtGrantAccessLabel;
        [SerializeField] private TMP_Text _txtError;

        private Action<Grant> _onGrantSubmitted;

        protected override bool TryToGetArguments(params object[] args)
        {
            if (args != null && args.Length > 0 && args[0] is Action<Grant> callback)
            {
                _onGrantSubmitted = callback;
                return true;
            }
            return false;
        }

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);
            transform.localScale = Vector3.one;

            _btnClose?.onClick.AddListener(Close);
            _btnBackdrop?.onClick.AddListener(Close);
            _btnGrantAccess?.onClick.AddListener(OnGrantClicked);

            if (_toggleUsers != null)
            {
                _toggleUsers.onValueChanged.AddListener(on =>
                {
                    if (on) UpdateGranteeTypeVisuals(false);
                });
                _toggleUsers.SetIsOnWithoutNotify(true);
            }

            if (_toggleUserGroups != null)
            {
                _toggleUserGroups.onValueChanged.AddListener(on =>
                {
                    if (on) UpdateGranteeTypeVisuals(true);
                });
                _toggleUserGroups.SetIsOnWithoutNotify(false);
            }

            if (_inputGranteeId != null)
            {
                _inputGranteeId.shouldActivateOnSelect = true;
                _inputGranteeId.text = string.Empty;
                _inputGranteeId.onValueChanged.AddListener(_ =>
                {
                    HideError();
                    UpdateSubmitState();
                });
            }

            InitPrivilegeSwitch(_switchRead, _toggleRead, true);
            InitPrivilegeSwitch(_switchUpdate, _toggleUpdate, false);
            InitPrivilegeSwitch(_switchDuplicate, _toggleDuplicate, false);
            InitPrivilegeSwitch(_switchDelete, _toggleDelete, false);

            UpdateGranteeTypeVisuals(false);
            HideError();
            UpdateSubmitState();
        }

        private void InitPrivilegeSwitch(SwitchToggle sw, Toggle toggle, bool initialValue)
        {
            var t = toggle != null ? toggle : sw?.GetComponent<Toggle>();
            if (sw != null)
            {
                sw.EnsureInitialized();
                sw.SetIsOnWithoutNotify(initialValue);
                sw.ForceUpdateView();
            }
            else if (t != null)
            {
                t.SetIsOnWithoutNotify(initialValue);
            }

            if (t != null)
            {
                t.onValueChanged.AddListener(_ =>
                {
                    HideError();
                    UpdateSubmitState();
                });
            }
        }

        private void UpdateGranteeTypeVisuals(bool isGroup)
        {
            if (_imgUsersBg != null) _imgUsersBg.color = isGroup ? InactiveTabBgColor : ActiveTabBgColor;
            if (_imgUserGroupsBg != null) _imgUserGroupsBg.color = isGroup ? ActiveTabBgColor : InactiveTabBgColor;
            if (_txtUsersLabel != null)
            {
                _txtUsersLabel.color = isGroup ? InactiveTabTextColor : ActiveTabTextColor;
                _txtUsersLabel.fontStyle = isGroup ? FontStyles.Normal : FontStyles.Bold;
            }
            if (_txtUserGroupsLabel != null)
            {
                _txtUserGroupsLabel.color = isGroup ? ActiveTabTextColor : InactiveTabTextColor;
                _txtUserGroupsLabel.fontStyle = isGroup ? FontStyles.Bold : FontStyles.Normal;
            }
        }

        public static bool CanSubmitGrant(string granteeId, bool read, bool update, bool duplicate, bool delete)
        {
            return !string.IsNullOrWhiteSpace(granteeId) && (read || update || duplicate || delete);
        }

        public static List<string> BuildPrivilegesList(bool read, bool update, bool duplicate, bool delete)
        {
            var privileges = new List<string>(4);
            if (read) privileges.Add("read");
            if (update) privileges.Add("update");
            if (duplicate) privileges.Add("duplicate");
            if (delete) privileges.Add("delete");
            return privileges;
        }

        private bool IsPrivilegeOn(SwitchToggle sw, Toggle toggle)
        {
            var t = toggle != null ? toggle : sw?.GetComponent<Toggle>();
            return t != null && t.isOn;
        }

        private void UpdateSubmitState()
        {
            var id = _inputGranteeId != null ? _inputGranteeId.text : string.Empty;
            var canSubmit = CanSubmitGrant(
                id,
                IsPrivilegeOn(_switchRead, _toggleRead),
                IsPrivilegeOn(_switchUpdate, _toggleUpdate),
                IsPrivilegeOn(_switchDuplicate, _toggleDuplicate),
                IsPrivilegeOn(_switchDelete, _toggleDelete));

            if (_btnGrantAccess != null)
            {
                _btnGrantAccess.interactable = canSubmit;
            }
            if (_imgGrantAccessBg != null)
            {
                _imgGrantAccessBg.color = canSubmit ? EnabledButtonBgColor : DisabledButtonBgColor;
            }
            if (_txtGrantAccessLabel != null)
            {
                _txtGrantAccessLabel.color = canSubmit ? EnabledButtonTextColor : DisabledButtonTextColor;
            }
        }

        private void OnGrantClicked()
        {
            var id = _inputGranteeId != null ? _inputGranteeId.text.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(id))
            {
                ShowError("Please enter a user email or group ID.");
                _inputGranteeId?.ActivateInputField();
                return;
            }

            var privileges = BuildPrivilegesList(
                IsPrivilegeOn(_switchRead, _toggleRead),
                IsPrivilegeOn(_switchUpdate, _toggleUpdate),
                IsPrivilegeOn(_switchDuplicate, _toggleDuplicate),
                IsPrivilegeOn(_switchDelete, _toggleDelete));

            if (privileges.Count == 0)
            {
                ShowError("Select at least one privilege.");
                return;
            }

            var grant = new Grant
            {
                GranteeType = _toggleUserGroups != null && _toggleUserGroups.isOn ? "group" : "user",
                GranteeId = id,
                Privileges = privileges
            };

            _onGrantSubmitted?.Invoke(grant);
            Close();
        }

        private void ShowError(string message)
        {
            if (_txtError == null) return;
            _txtError.text = message;
            _txtError.gameObject.SetActive(true);
        }

        private void HideError()
        {
            if (_txtError == null) return;
            _txtError.text = string.Empty;
            _txtError.gameObject.SetActive(false);
        }
    }
}
