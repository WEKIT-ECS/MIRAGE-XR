using System;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Utility.UiKit.Runtime.Extensions;

namespace MirageXR
{
    public class CollaborativeSessionPanelView : PopupBase
    {
        [SerializeField] private Button _btnClose;
        [SerializeField] private Button _btnStart;
        [SerializeField] private TMP_InputField _sessionNameField;

        private GameObject _panelNewSession;
        private GameObject _panelExistingSession;
        private Toggle _toggleNewSession;
        private Toggle _toggleExistingSession;
        private TMP_InputField _existingInviteCodeField;
        private Button _btnJoinExisting;
        private bool _isActivityMode;

        protected override bool TryToGetArguments(params object[] args)
        {
            return true;
        }

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);

            CacheOptionalPanelReferences();

            _btnClose.SafeSetListener(Close);
            _btnStart.SafeSetListener(OnStartNewClicked);
            _btnJoinExisting?.SafeSetListener(OnJoinExistingClicked);

            var activityManager = RootObject.Instance?.LEE?.ActivityManager;
            _isActivityMode = activityManager?.Activity != null;

            if (_sessionNameField != null)
            {
                if (_isActivityMode)
                {
                    var code = activityManager.EnsureInvitationCode();
                    _sessionNameField.characterLimit = 6;
                    _sessionNameField.SetTextWithoutNotify(code);
                    _sessionNameField.onEndEdit.RemoveListener(OnActivityInviteCodeEdited);
                    _sessionNameField.onEndEdit.AddListener(OnActivityInviteCodeEdited);
                }
                else
                {
                    _sessionNameField.characterLimit = 0;
                    _sessionNameField.onEndEdit.RemoveListener(OnActivityInviteCodeEdited);
                    var lobbyCode = CollaborationManager.GetEffectiveLobbyInviteCode(RootObject.Instance?.LEE?.AuthorizationManager);
                    _sessionNameField.SetTextWithoutNotify(lobbyCode);
                    _sessionNameField.onEndEdit.RemoveListener(OnLobbyInviteCodeEdited);
                    _sessionNameField.onEndEdit.AddListener(OnLobbyInviteCodeEdited);
                }
            }

            if (_existingInviteCodeField != null)
            {
                _existingInviteCodeField.characterLimit = 6;
                _existingInviteCodeField.SetTextWithoutNotify(string.Empty);
            }

            if (_toggleNewSession != null && _toggleExistingSession != null)
            {
                _toggleNewSession.onValueChanged.RemoveListener(OnNewTabToggled);
                _toggleExistingSession.onValueChanged.RemoveListener(OnExistingTabToggled);
                _toggleNewSession.SetIsOnWithoutNotify(true);
                _toggleExistingSession.SetIsOnWithoutNotify(false);
                _toggleNewSession.onValueChanged.AddListener(OnNewTabToggled);
                _toggleExistingSession.onValueChanged.AddListener(OnExistingTabToggled);
                SetActivePanel(showNewSession: true);
            }
        }

        private void CacheOptionalPanelReferences()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                switch (t.name)
                {
                    case "Panel_NewSession":
                        _panelNewSession = t.gameObject;
                        break;
                    case "Panel_ExistingSession":
                        _panelExistingSession = t.gameObject;
                        break;
                    case "NewSession":
                        _toggleNewSession = t.GetComponentInChildren<Toggle>(true);
                        break;
                    case "ExistingSession":
                        _toggleExistingSession = t.GetComponentInChildren<Toggle>(true);
                        break;
                    case "InputField_InvitationCode":
                        _existingInviteCodeField = t.GetComponentInChildren<TMP_InputField>(true);
                        break;
                }
            }

            if (_panelExistingSession != null)
            {
                var buttons = _panelExistingSession.GetComponentsInChildren<Button>(true);
                foreach (var b in buttons)
                {
                    if (b.name == "ButtonStart")
                    {
                        _btnJoinExisting = b;
                        break;
                    }
                }
            }
        }

        private void OnNewTabToggled(bool isOn)
        {
            if (isOn) SetActivePanel(true);
        }

        private void OnExistingTabToggled(bool isOn)
        {
            if (isOn) SetActivePanel(false);
        }

        private void SetActivePanel(bool showNewSession)
        {
            if (_panelNewSession != null) _panelNewSession.SetActive(showNewSession);
            if (_panelExistingSession != null) _panelExistingSession.SetActive(!showNewSession);
        }

        private void OnActivityInviteCodeEdited(string rawCode)
        {
            if (!_isActivityMode)
            {
                return;
            }

            var normalized = string.IsNullOrWhiteSpace(rawCode) ? string.Empty : rawCode.Trim().ToUpperInvariant();
            _sessionNameField?.SetTextWithoutNotify(normalized);
            RootObject.Instance?.LEE?.ActivityManager?.SetActivityInvitationCode(normalized);
        }

        private void OnLobbyInviteCodeEdited(string rawCode)
        {
            if (_isActivityMode)
            {
                return;
            }

            var normalized = string.IsNullOrWhiteSpace(rawCode) ? string.Empty : rawCode.Trim().ToUpperInvariant();
            LearningExperienceEngine.UserSettings.lobbyInviteCode = normalized;
            _sessionNameField?.SetTextWithoutNotify(CollaborationManager.GetEffectiveLobbyInviteCode(RootObject.Instance?.LEE?.AuthorizationManager));
        }

        private void OnStartNewClicked()
        {
            var rawName = _sessionNameField != null ? _sessionNameField.text : string.Empty;
            if (_isActivityMode)
            {
                var code = string.IsNullOrWhiteSpace(rawName)
                    ? RootObject.Instance.LEE.ActivityManager.EnsureInvitationCode()
                    : rawName.Trim().ToUpperInvariant();
                RootObject.Instance.LEE.ActivityManager.SetActivityInvitationCode(code);
                StartSessionAsync(code, code).Forget();
            }
            else
            {
                var roomName = string.IsNullOrWhiteSpace(rawName)
                    ? CollaborationManager.GetEffectiveLobbyInviteCode(RootObject.Instance?.LEE?.AuthorizationManager)
                    : rawName.Trim().ToUpperInvariant();
                LearningExperienceEngine.UserSettings.lobbyInviteCode = roomName;
                StartSessionAsync(roomName, roomName).Forget();
            }
        }

        private void OnJoinExistingClicked()
        {
            var rawCode = _existingInviteCodeField != null ? _existingInviteCodeField.text : string.Empty;
            var normalized = string.IsNullOrWhiteSpace(rawCode) ? string.Empty : rawCode.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(normalized))
            {
                return;
            }

            StartSessionAsync(normalized, normalized).Forget();
        }

        private async UniTask StartSessionAsync(string roomName, string inviteCode)
        {
#if FUSION2
            var collab = RootObject.Instance.CollaborationManager;
            if (!collab.IsConnectedToServer)
            {
                collab.SessionName = roomName;
                collab.SetInvitationCode(inviteCode);
                var successful = await collab.StartNewSession();
                if (!successful)
                {
                    return;
                }
            }
#endif
            Close();
            MenuManager.Instance.ShowCollaborativeSessionSettingsPanelView();
        }
    }
}
