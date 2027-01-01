#if FUSION2
using Fusion;
#endif
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
	public class UserListItem : MonoBehaviour
	{
		[SerializeField] private TMP_Text _userNameLabel;
		[SerializeField] private Toggle _avatarToggle;

#if FUSION2
		public PlayerRef PlayerRef { get; private set; }
		public NetworkedUserData UserData { get; private set; }

		private NetworkedAvatarReferences _avatarRefs;

		private void Awake()
		{
			_avatarToggle.onValueChanged.AddListener(OnAvatarToggleChanged);
		}

		private void OnDestroy()
		{
			UnsubscribeFromVisibility();
		}

		private void UnsubscribeFromVisibility()
		{
			if (_avatarRefs != null &&
			    _avatarRefs.OfflineReferences != null &&
			    _avatarRefs.OfflineReferences.VisibilityController != null)
			{
				_avatarRefs.OfflineReferences.VisibilityController.VisibilityChanged -= OnVisibilityChanged;
			}
		}

		public void Initialize(PlayerRef playerRef, NetworkedUserData userData)
		{
			UnsubscribeFromVisibility();

			PlayerRef = playerRef;
			UserData = userData;
			_avatarRefs = UserData != null ? UserData.AvatarReferences : null;

			if (_avatarRefs != null &&
			    _avatarRefs.OfflineReferences != null &&
			    _avatarRefs.OfflineReferences.VisibilityController != null)
			{
				_avatarRefs.OfflineReferences.VisibilityController.VisibilityChanged += OnVisibilityChanged;
			}
			UpdateView();
		}

		private void UpdateView()
		{
			var text = UserData != null && !string.IsNullOrWhiteSpace(UserData.UserName)
				? UserData.UserName
				: $"User {PlayerRef.PlayerId}";
			if (RootObject.Instance?.CollaborationManager != null &&
			    PlayerRef == RootObject.Instance.CollaborationManager.LocalPlayer)
			{
				text += " (you)";
			}

			var visible = _avatarRefs != null &&
			              _avatarRefs.OfflineReferences != null &&
			              _avatarRefs.OfflineReferences.VisibilityController != null &&
			              _avatarRefs.OfflineReferences.VisibilityController.Visible;
			if (_avatarToggle != null)
			{
				_avatarToggle.SetIsOnWithoutNotify(visible);
			}
			if (_userNameLabel != null)
			{
				_userNameLabel.text = text;
			}
		}
#endif

		private void OnAvatarToggleChanged(bool value)
		{
#if FUSION2
			if (_avatarRefs != null &&
			    _avatarRefs.OfflineReferences != null &&
			    _avatarRefs.OfflineReferences.VisibilityController != null)
			{
				_avatarRefs.OfflineReferences.VisibilityController.Visible = value;
			}
#endif
		}

#if FUSION2
		private void OnVisibilityChanged(bool value)
		{
			_avatarToggle.SetIsOnWithoutNotify(value);
		}
#endif
	}
}
