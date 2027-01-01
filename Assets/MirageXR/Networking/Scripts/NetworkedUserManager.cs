#if FUSION2
using Fusion;
using System.Collections.Generic;
using LearningExperienceEngine;
#endif
using System;
using UnityEngine;

namespace MirageXR
{
	public class NetworkedUserManager : MonoBehaviour, IDisposable
	{
#if FUSION2
		private readonly Dictionary<PlayerRef, NetworkedUserData> _networkedUserData = new();
		public LocalUserData LocalUserData { get; private set; } = new();
		public IEnumerable<PlayerRef> UserList => _networkedUserData.Keys;
		public event System.Action UserListChanged;
		public event System.Action AnyUserNameChanged;

		private CollaborationManager _collaborationManager;

		public void Initialize(CollaborationManager collaborationManager, IAuthorizationManager authorizationManager)
		{
			_collaborationManager = collaborationManager;
			collaborationManager.OnPlayerLeftEvent.AddListener(OnPlayerLeft);
			LocalUserData.Initialize(authorizationManager);
		}

		public void RegisterNetworkedUserDataAsync(PlayerRef owner, NetworkedUserData networkedUserData)
		{
			if (networkedUserData == null)
			{
				return;
			}

			if (_networkedUserData.TryGetValue(owner, out var existing))
			{
				if (ReferenceEquals(existing, networkedUserData))
				{
					return;
				}

				if (existing != null)
				{
					existing.NetworkedUserNameChanged -= OnUserNameChanged;
				}
				_networkedUserData.Remove(owner);
			}

			if (owner == _collaborationManager.LocalPlayer)
			{
				Debug.Log($"{owner} is the local user, so it gets the prepared local user data");
				LocalUserData.UpdateAllData();
				networkedUserData.LocalUserDataSource = LocalUserData;
			}

			Debug.Log($"Adding user {owner} ({networkedUserData.UserName}) to the user data list");

			_networkedUserData[owner] = networkedUserData;
			networkedUserData.NetworkedUserNameChanged += OnUserNameChanged;
			UserListChanged?.Invoke();
		}

		public void UnregisterNetworkedUserData(PlayerRef owner, NetworkedUserData networkedUserData)
		{
			if (_networkedUserData.TryGetValue(owner, out var existing) &&
			    (existing == null || ReferenceEquals(existing, networkedUserData)))
			{
				if (existing != null)
				{
					existing.NetworkedUserNameChanged -= OnUserNameChanged;
				}
				_networkedUserData.Remove(owner);
				UserListChanged?.Invoke();
			}
		}

		public void ClearAllUsers()
		{
			if (_networkedUserData.Count == 0)
			{
				return;
			}

			foreach (var kvp in _networkedUserData)
			{
				if (kvp.Value != null)
				{
					kvp.Value.NetworkedUserNameChanged -= OnUserNameChanged;
				}
			}
			_networkedUserData.Clear();
			UserListChanged?.Invoke();
		}

		private void OnUserNameChanged(string userName)
		{
			AnyUserNameChanged?.Invoke();
		}

		private void OnPlayerLeft(NetworkRunner networkRunner, PlayerRef leftPlayer)
		{
			if (_networkedUserData.TryGetValue(leftPlayer, out var existing))
			{
				if (existing != null)
				{
					existing.NetworkedUserNameChanged -= OnUserNameChanged;
				}
				_networkedUserData.Remove(leftPlayer);
				UserListChanged?.Invoke();
			}

			if (leftPlayer == default ||
			    (networkRunner != null && leftPlayer == networkRunner.LocalPlayer) ||
			    leftPlayer == _collaborationManager.LocalPlayer)
			{
				ClearAllUsers();
			}
		}

		public NetworkedUserData GetNetworkedUserDataOrDefault(PlayerRef playerRef)
		{
			return _networkedUserData.GetValueOrDefault(playerRef);
		}
#endif
		public void Dispose()
		{
#if FUSION2
			LocalUserData.Dispose();
#endif
		}
	}
}
