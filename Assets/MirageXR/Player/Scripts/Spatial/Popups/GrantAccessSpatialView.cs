using System;
using System.Collections.Generic;
using LearningExperienceEngine.DataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    public class GrantAccessSpatialView : PopupBase
    {
        [Header("Header")]
        [SerializeField] private Button _btnClose;

        [Header("Grantee Type")]
        [SerializeField] private Toggle _toggleUsers;
        [SerializeField] private Toggle _toggleUserGroups;

        [Header("Grantee Input")]
        [SerializeField] private TMP_InputField _inputGranteeId;
        [SerializeField] private Button _btnClearInput;

        [Header("Privileges")]
        [SerializeField] private Toggle _toggleRead;
        [SerializeField] private Toggle _toggleUpdate;
        [SerializeField] private Toggle _toggleDuplicate;
        [SerializeField] private Toggle _toggleDelete;

        [Header("Actions")]
        [SerializeField] private Button _btnGrantAccess;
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
            _btnClearInput?.onClick.AddListener(OnClearClicked);
            _btnGrantAccess?.onClick.AddListener(OnGrantClicked);

            if (_toggleUsers != null) _toggleUsers.SetIsOnWithoutNotify(true);
            if (_toggleUserGroups != null) _toggleUserGroups.SetIsOnWithoutNotify(false);
            if (_inputGranteeId != null) _inputGranteeId.text = string.Empty;

            if (_toggleRead != null) _toggleRead.SetIsOnWithoutNotify(true);
            if (_toggleUpdate != null) _toggleUpdate.SetIsOnWithoutNotify(false);
            if (_toggleDuplicate != null) _toggleDuplicate.SetIsOnWithoutNotify(false);
            if (_toggleDelete != null) _toggleDelete.SetIsOnWithoutNotify(false);

            if (_txtError != null)
            {
                _txtError.text = string.Empty;
                _txtError.gameObject.SetActive(false);
            }
        }

        private void OnClearClicked()
        {
            if (_inputGranteeId != null)
            {
                _inputGranteeId.text = string.Empty;
                _inputGranteeId.ActivateInputField();
            }
            HideError();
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

            var privileges = new List<string>();
            if (_toggleRead != null && _toggleRead.isOn) privileges.Add("read");
            if (_toggleUpdate != null && _toggleUpdate.isOn) privileges.Add("update");
            if (_toggleDuplicate != null && _toggleDuplicate.isOn) privileges.Add("duplicate");
            if (_toggleDelete != null && _toggleDelete.isOn) privileges.Add("delete");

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
