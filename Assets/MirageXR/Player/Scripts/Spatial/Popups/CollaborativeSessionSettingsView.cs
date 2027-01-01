#if FUSION2
using Fusion;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Utility.UiKit.Runtime.Extensions;

namespace MirageXR
{
	public class CollaborativeSessionSettingsView : PopupBase
	{
		[Header("References")]
		[SerializeField] private Button _btnClose;
		[SerializeField] private Button _btnExit;
		[SerializeField] private TMP_Text _invitationCodeLabel;
		[SerializeField] private TMP_Text _passwordLabel;
		[SerializeField] private TMP_Text _userNameLabel;
		[SerializeField] private Toggle _micToggle;
		[SerializeField] private Toggle _audioToggle;
		[SerializeField] private Transform _userListContainer;
		[Header("Prefabs")]
		[SerializeField] private GameObject _userListItemPrefab;

		private List<UserListItem> _userListItems = new List<UserListItem>();

		protected override bool TryToGetArguments(params object[] args)
		{
			return true;
		}

		public override async void Initialization(Action<PopupBase> onClose, params object[] args)
		{
			base.Initialization(onClose, args);

			_btnClose.SafeSetListener(Close);

#if FUSION2
			var collaborationManager = RootObject.Instance.CollaborationManager;
			var displayCode = !string.IsNullOrWhiteSpace(collaborationManager.InvitationCode)
				? collaborationManager.InvitationCode
				: collaborationManager.SessionName;
			if (_invitationCodeLabel != null)
			{
				_invitationCodeLabel.text = displayCode;
			}
			_passwordLabel.text = collaborationManager.SessionPassword;
			_userNameLabel.text = collaborationManager.UserManager.LocalUserData.UserName;
			_micToggle.isOn = collaborationManager.VoiceMicrophoneEnabled;
			_micToggle.SafeAddListener(OnMicToggleChanged);
			_audioToggle.isOn = !collaborationManager.MuteVoiceChat;
			_audioToggle.SafeAddListener(OnAudioToggleChanged);
			_btnExit.SafeSetListener(Disconnect);

			WireCopyAndInviteButtons(displayCode);

			collaborationManager.UserManager.LocalUserData.UserNameChanged += OnUserNameChanged;
			collaborationManager.UserManager.UserListChanged += OnNetworkedUserDataListChanged;
			collaborationManager.UserManager.AnyUserNameChanged += OnAnyUserNameChanged;
			_userListItems = _userListContainer.GetComponentsInChildren<UserListItem>(true).ToList();
			UpdatePlayerList();
#endif
		}

		private void WireCopyAndInviteButtons(string displayCode)
		{
			if (_invitationCodeLabel != null && _invitationCodeLabel.transform.parent != null)
			{
				var copyBtn = _invitationCodeLabel.transform.parent.GetComponentInChildren<Button>(true);
				if (copyBtn != null)
				{
					copyBtn.SafeSetListener(() =>
					{
						GUIUtility.systemCopyBuffer = displayCode ?? string.Empty;
					});
				}
			}

			var buttons = GetComponentsInChildren<Button>(true);
			foreach (var btn in buttons)
			{
				var tmp = btn.GetComponentInChildren<TMP_Text>(true);
				if (tmp != null && tmp.text != null && tmp.text.IndexOf("Invite participants", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					btn.onClick.RemoveAllListeners();
					btn.onClick.AddListener(OnInviteParticipantsClicked);
					break;
				}
			}
		}

		private void OnInviteParticipantsClicked()
		{
			var activityManager = RootObject.Instance?.LEE?.ActivityManager;
			var activity = activityManager?.Activity;
			if (activity != null)
			{
				var code = activityManager.EnsureInvitationCode();
				MenuManager.Instance.ShowActivitySharePopupView(
					activity.Id,
					activity.Name,
					activity.Description,
					code,
					activity.TrainingDate);
			}
			else
			{
#if FUSION2
				var collab = RootObject.Instance?.CollaborationManager;
				var code = !string.IsNullOrWhiteSpace(collab?.InvitationCode) ? collab.InvitationCode : collab?.SessionName;
				GUIUtility.systemCopyBuffer = code ?? string.Empty;
#endif
			}
		}

#if FUSION2
		private void OnDestroy()
		{
			if (RootObject.Instance is null)
			{
				return;
			}

			var collaborationManager = RootObject.Instance.CollaborationManager;
			if (collaborationManager != null && collaborationManager.UserManager != null)
			{
				collaborationManager.UserManager.LocalUserData.UserNameChanged -= OnUserNameChanged;
				collaborationManager.UserManager.UserListChanged -= OnNetworkedUserDataListChanged;
				collaborationManager.UserManager.AnyUserNameChanged -= OnAnyUserNameChanged;
			}
		}

		private void OnAnyUserNameChanged()
		{
			UpdatePlayerList();
		}

		private void Disconnect()
		{
			var collaborationManager = RootObject.Instance.CollaborationManager;
			collaborationManager.Disconnect();
			Close();
		}

		private void OnUserNameChanged(string newUserName)
		{
			_userNameLabel.text = RootObject.Instance.CollaborationManager.UserManager.LocalUserData.UserName;
		}

		private void OnNetworkedUserDataListChanged()
		{
			UpdatePlayerList();
		}

		private void UpdatePlayerList()
		{
			var userManager = RootObject.Instance?.CollaborationManager?.UserManager;
			if (userManager == null || _userListContainer == null)
			{
				return;
			}

			var localPlayer = RootObject.Instance.CollaborationManager.LocalPlayer;
			var users = userManager.UserList
				.Select(player => (Player: player, Data: userManager.GetNetworkedUserDataOrDefault(player)))
				.Where(entry => entry.Data != null)
				.OrderBy(entry => entry.Player == localPlayer ? 0 : 1)
				.ThenBy(entry => entry.Player.PlayerId)
				.ToList();

			// fill every list view item with content
			for (int i = 0; i < users.Count; i++)
			{
				UserListItem userListItem;
				if (i < _userListItems.Count)
				{
					userListItem = _userListItems[i];
				}
				else
				{
					GameObject newItem = Instantiate(_userListItemPrefab, _userListContainer);
					userListItem = newItem.GetComponent<UserListItem>();
					_userListItems.Add(userListItem);
				}
				userListItem.gameObject.SetActive(true);
				userListItem.Initialize(users[i].Player, users[i].Data);
			}

			// disable unneeded list items
			for (int i = users.Count; i < _userListItems.Count; i++)
			{
				if (_userListItems[i] != null)
				{
					_userListItems[i].gameObject.SetActive(false);
				}
			}

			if (_userListContainer is RectTransform containerRect)
			{
				LayoutRebuilder.ForceRebuildLayoutImmediate(containerRect);
			}
		}
#endif

		private void OnMicToggleChanged(bool micEnabled)
		{
#if FUSION2
			RootObject.Instance.CollaborationManager.VoiceMicrophoneEnabled = micEnabled;
#endif
		}

		private void OnAudioToggleChanged(bool voicesEnabled)
		{
#if FUSION2
			RootObject.Instance.CollaborationManager.MuteVoiceChat = !voicesEnabled;
#endif
		}
	}
}
