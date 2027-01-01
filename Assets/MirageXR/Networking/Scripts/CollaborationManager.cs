#if FUSION2
using Fusion;
using Photon.Voice.Fusion;
using Photon.Voice.Unity;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine;
using LearningExperienceEngine.NewDataModel;
using Fusion.Sockets;
using MirageXR.View;
using Random = UnityEngine.Random;
#endif

using System;
using UnityEngine;

namespace MirageXR
{
	[RequireComponent(typeof(NetworkedUserManager), typeof(ConnectionManager))]
	public class CollaborationManager : MonoBehaviour, IDisposable, INetworkRunnerCallbacks
	{
		[SerializeField] private bool _useInvitationCode = false;
		[SerializeField] private bool _useSessionPassword = false;
		[SerializeField] private HandTrackingManager _handTrackingManager;
		[SerializeField] private GameObject _sessionDataPrefab;
		[SerializeField] private GameObject _speakerPrefab;

#if FUSION2
		private ConnectionManager _connectionManager;
		private NetworkRunner _networkRunner;
		private NetworkEvents _networkEvents;
		private FusionVoiceClient _fusionVoiceClient;
		private NetworkedUserManager _networkedUserManager;
		private IAssetBundleManager _assetBundleManager;
		private NetworkActivityView _networkActivityView;
		private Recorder _recorder;
		private PhotonRecorderMicSource _photonMicSource;

		private readonly List<AudioSource> _voiceSources = new();
		private bool _muteVoiceChat;
		private bool _isSwitchingSession;
		private bool _isHandlingRemoteSessionSwitch;

		public const string DefaultLobbySessionName = "Default Session";

		public int PlayerId => _networkRunner != null ? _networkRunner.LocalPlayer.PlayerId : -1;
		public PlayerRef LocalPlayer => _networkRunner != null ? _networkRunner.LocalPlayer : default;
		public bool IsConnectedToServer => _networkRunner != null && _networkRunner.IsConnectedToServer;
		public bool IsSharedModeMasterClient => _networkRunner != null && _networkRunner.IsSharedModeMasterClient;
		public string InvitationCode { get; private set; }
		public string SessionPassword { get; private set; }

		public void SetInvitationCode(string code)
		{
			InvitationCode = string.IsNullOrWhiteSpace(code) ? string.Empty : code.Trim().ToUpperInvariant();
		}

		public string SessionName { get => ConnectionManager.RoomName; set => ConnectionManager.RoomName = value; }

		public bool VoiceMicrophoneEnabled { get => _recorder.TransmitEnabled; set => _recorder.TransmitEnabled = value; }

		public bool MuteVoiceChat
		{
			get => _muteVoiceChat;
			set
			{
				foreach (var audioSource in _voiceSources)
				{
					audioSource.mute = value;
				}
				_muteVoiceChat = value;
			}
		}

		public NetworkedUserManager UserManager => _networkedUserManager;
		public ConnectionManager ConnectionManager => _connectionManager;
		public NetworkRunner NetworkRunner => _networkRunner;
		public FusionVoiceClient FusionVoiceClient => _fusionVoiceClient;

		public NetworkEvents.PlayerEvent OnPlayerJoinEvent => _onPlayerJoin;
		public NetworkEvents.PlayerEvent OnPlayerLeftEvent => _onPlayerLeft;
		public NetworkEvents.RunnerEvent OnConnectedToServerEvent => _onConnectedToServer;
		public NetworkEvents.DisconnectFromServerEvent OnDisconnectedFromServerEvent => _onDisconnectedFromServer;
		public NetworkEvents.ReliableDataEvent OnReliableDataEvent => _onReliableData;

		private readonly NetworkEvents.PlayerEvent _onPlayerJoin = new();
		private readonly NetworkEvents.PlayerEvent _onPlayerLeft = new();
		private readonly NetworkEvents.RunnerEvent _onConnectedToServer = new();
		private readonly NetworkEvents.DisconnectFromServerEvent _onDisconnectedFromServer = new();
		private readonly NetworkEvents.ReliableDataEvent _onReliableData = new();

		public void Initialize(IAuthorizationManager authorizationManager, IAssetBundleManager assetBundleManager)
		{
			UnityEngine.Debug.Log("Initializing [CollaborationManager] <--");
			_assetBundleManager = assetBundleManager;
			_networkedUserManager = GetComponent<NetworkedUserManager>();
			_connectionManager = GetComponent<ConnectionManager>();

			var recorderObj = new GameObject("Recorder");
			recorderObj.transform.SetParent(transform);
			_recorder = recorderObj.AddComponent<Recorder>();
			_recorder.SamplingRate = POpusCodec.Enums.SamplingRate.Sampling48000;
			_photonMicSource = recorderObj.AddComponent<PhotonRecorderMicSource>();
			_photonMicSource.Initialize(_recorder);
			RootObject.Instance.LEE.MicrophoneManager.RegisterExternalSource(_photonMicSource);

			_networkedUserManager.Initialize(this, authorizationManager);
			_connectionManager.Initialize(this);
			if (RootObject.Instance?.LEE?.ActivityEventManager != null)
			{
				RootObject.Instance.LEE.ActivityEventManager.OnSessionActivityChanged += OnRemoteSessionActivityChanged;
			}
			UnityEngine.Debug.Log("Initializing [CollaborationManager] -->");
		}

		public void Dispose()
		{
#if FUSION2
			if (RootObject.Instance?.LEE?.ActivityEventManager != null)
			{
				RootObject.Instance.LEE.ActivityEventManager.OnSessionActivityChanged -= OnRemoteSessionActivityChanged;
			}
			if (_photonMicSource != null && RootObject.Instance?.LEE?.MicrophoneManager != null)
			{
				RootObject.Instance.LEE.MicrophoneManager.UnregisterExternalSource(_photonMicSource);
			}
			_networkedUserManager.Dispose();
			DisconnectAndDisableVoiceClient();
			if (_networkRunner != null)
			{
				_networkRunner.RemoveCallbacks(this);
				if (_networkRunner.gameObject != null)
				{
					Destroy(_networkRunner.gameObject);
				}
				_networkRunner = null;
			}
#endif
		}

		private void DisconnectAndDisableVoiceClient()
		{
			if (_fusionVoiceClient == null)
			{
				return;
			}

			var voiceClient = _fusionVoiceClient;
			_fusionVoiceClient = null;
			try
			{
				voiceClient.enabled = false;
				voiceClient.Disconnect();
			}
			catch (Exception ex)
			{
				Debug.LogWarning($"[CollaborationManager] Voice disconnect warning: {ex.Message}");
			}
		}

		public void Disconnect()
		{
			DisconnectAsync(notifyEndSession: true).Forget();
		}

		public async UniTask DisconnectAsync(bool notifyEndSession = false, string nextActivityId = null, string nextSessionId = null)
		{
			var lee = RootObject.Instance?.LEE;
			var currentSessionId = !string.IsNullOrWhiteSpace(InvitationCode) ? InvitationCode : SessionName;
			var currentActivityId = lee?.ActivityManager?.ActivityId ?? Guid.Empty;

			if (lee?.ActivitySynchronizationManager != null)
			{
				await lee.ActivitySynchronizationManager.DisconnectAsync();
			}
			if (lee?.ActivityEventManager != null)
			{
				lee.ActivityEventManager.ActiveSessionId = null;
			}
			if (notifyEndSession && lee?.NetworkDataProvider != null && currentActivityId != Guid.Empty && !string.IsNullOrWhiteSpace(currentSessionId))
			{
				try
				{
					await lee.NetworkDataProvider.EndSessionAsync(currentActivityId, currentSessionId, nextActivityId, nextSessionId);
				}
				catch (Exception ex)
				{
					Debug.LogWarning($"[CollaborationManager] EndSessionAsync failed: {ex.Message}");
				}
			}

			DisconnectAndDisableVoiceClient();

			if (_networkRunner != null)
			{
				var runner = _networkRunner;
				var localPlayer = runner.LocalPlayer;
				_networkRunner = null;

				if (runner.IsConnectedToServer)
				{
					var netViews = FindObjectsByType<NetworkActivityView>(FindObjectsSortMode.None);
					foreach (var nv in netViews)
					{
						if (nv == null) continue;
						var netObj = nv.GetComponent<NetworkObject>();
						if (netObj != null && netObj.Runner == runner && netObj.HasStateAuthority)
						{
							try { runner.Despawn(netObj); } catch { }
						}
					}
				}

				_onPlayerLeft.Invoke(runner, localPlayer);
				_networkedUserManager?.ClearAllUsers();
				runner.RemoveCallbacks(this);
				try
				{
					await runner.Shutdown();
				}
				catch (Exception ex)
				{
					Debug.LogWarning($"[CollaborationManager] Runner shutdown warning: {ex.Message}");
				}
				if (runner != null && runner.gameObject != null)
				{
					Destroy(runner.gameObject);
				}
			}
			else
			{
				_networkedUserManager?.ClearAllUsers();
			}

			_voiceSources.Clear();
			_fusionVoiceClient = null;
			InvitationCode = null;
			ConnectionManager?.ClearAdditionalSessionProperties();
		}

		public async UniTask<bool> SwitchSessionAsync(string targetRoomName, string targetInviteCode, Guid? targetActivityId = null, bool notifyPeers = true)
		{
			if (_isSwitchingSession)
			{
				return false;
			}

			_isSwitchingSession = true;
			try
			{
				var lee = RootObject.Instance?.LEE;
				var prevSessionId = !string.IsNullOrWhiteSpace(InvitationCode) ? InvitationCode : SessionName;
				var prevActivityId = lee?.ActivityManager?.ActivityId ?? Guid.Empty;
				var targetIdString = targetActivityId.HasValue && targetActivityId.Value != Guid.Empty
					? targetActivityId.Value.ToString()
					: "lobby";

				if (notifyPeers && IsConnectedToServer)
				{
					if (lee?.ActivitySynchronizationManager != null && lee.ActivitySynchronizationManager.IsConnected)
					{
						await lee.ActivitySynchronizationManager.SwitchSessionActivityAsync(prevSessionId, targetIdString, targetInviteCode ?? targetRoomName, lee.ActivityEventManager?.LocalPeerId);
						await UniTask.Delay(150);
					}
					if (lee?.NetworkDataProvider != null && prevActivityId != Guid.Empty && !string.IsNullOrWhiteSpace(prevSessionId))
					{
						try
						{
							await lee.NetworkDataProvider.EndSessionAsync(prevActivityId, prevSessionId, targetIdString, targetInviteCode ?? targetRoomName);
						}
						catch (Exception ex)
						{
							Debug.LogWarning($"[CollaborationManager] EndSessionAsync during switch failed: {ex.Message}");
						}
					}
				}

				await DisconnectAsync(notifyEndSession: false);

				SessionName = targetRoomName;
				SetInvitationCode(targetInviteCode);
				return await StartNewSession();
			}
			finally
			{
				_isSwitchingSession = false;
			}
		}

		private void OnRemoteSessionActivityChanged(SessionActivityChangedPayload payload)
		{
			if (payload == null || _isSwitchingSession || _isHandlingRemoteSessionSwitch || !IsConnectedToServer)
			{
				return;
			}
			_isHandlingRemoteSessionSwitch = true;
			HandleRemoteSessionActivityChangedAsync(payload).Forget();
		}

		private async UniTaskVoid HandleRemoteSessionActivityChangedAsync(SessionActivityChangedPayload payload)
		{
			try
			{
				var initiator = string.IsNullOrWhiteSpace(payload.InitiatedBy) ? "A collaborator" : payload.InitiatedBy;
				var lee = RootObject.Instance?.LEE;
				var currentActivityId = lee?.ActivityManager?.ActivityId ?? Guid.Empty;
				var currentSessionCode = (!string.IsNullOrWhiteSpace(InvitationCode) ? InvitationCode : SessionName)?.Trim().ToUpperInvariant() ?? string.Empty;

				if (string.Equals(payload.TargetActivityId, "lobby", StringComparison.OrdinalIgnoreCase) ||
					string.IsNullOrWhiteSpace(payload.TargetActivityId))
				{
					var lobbyCode = (!string.IsNullOrWhiteSpace(payload.TargetSessionId)
						? payload.TargetSessionId
						: GetEffectiveLobbyInviteCode(lee?.AuthorizationManager))?.Trim().ToUpperInvariant() ?? string.Empty;
					if (currentActivityId == Guid.Empty && string.Equals(currentSessionCode, lobbyCode, StringComparison.OrdinalIgnoreCase))
					{
						return;
					}

					Toast.Instance?.Show($"{initiator} returned the session to the lobby.");
					lee?.ActivityManager?.CloseActivity();
					MenuManager.Instance?.ShowScreen(ScreenName.MainScreen);
					await SwitchSessionAsync(lobbyCode, lobbyCode, targetActivityId: null, notifyPeers: false);
					return;
				}

				if (Guid.TryParse(payload.TargetActivityId, out var nextActivityId) && nextActivityId != Guid.Empty)
				{
					var targetSessionCode = payload.TargetSessionId?.Trim().ToUpperInvariant();
					if (currentActivityId == nextActivityId &&
						(string.IsNullOrWhiteSpace(targetSessionCode) || string.Equals(currentSessionCode, targetSessionCode, StringComparison.OrdinalIgnoreCase)))
					{
						return;
					}

					Toast.Instance?.Show($"{initiator} switched the session to another activity.");
					try
					{
						await lee.ActivityManager.LoadActivityAsync(nextActivityId);
						var nextCode = !string.IsNullOrWhiteSpace(payload.TargetSessionId)
							? payload.TargetSessionId
							: lee.ActivityManager.EnsureInvitationCode();
						await SwitchSessionAsync(nextCode, nextCode, targetActivityId: nextActivityId, notifyPeers: false);
					}
					catch (Exception ex)
					{
						Debug.LogWarning($"[CollaborationManager] Failed following session switch to {nextActivityId}: {ex.Message}");
					}
				}
			}
			finally
			{
				_isHandlingRemoteSessionSwitch = false;
			}
		}

		public void AddVoiceSpeaker(Speaker speaker, object userData)
		{
			_fusionVoiceClient?.AddSpeaker(speaker, userData);
		}

		public void SendReliableDataToPlayer(PlayerRef player, ReliableKey key, byte[] data)
		{
			_networkRunner.SendReliableDataToPlayer(player, key, data);
		}

		public void SendReliableDataToAllPlayers(ReliableKey key, byte[] data)
		{
			var players = _networkRunner.ActivePlayers;
			foreach (var playerRef in players)
			{
				/*if (playerRef == LocalPlayer)
				{
					continue;
				}*/

				_networkRunner.SendReliableDataToPlayer(playerRef, key, data);
			}
		}

		public async UniTask<bool> StartNewSession()
		{
			// Never interrupt or switch rooms if a collaborative session is already running.
			if (IsConnectedToServer)
			{
				return true;
			}

			if (_networkRunner == null)
			{
				CreateRunner();
			}

			if (!string.IsNullOrWhiteSpace(InvitationCode))
			{
				ConnectionManager.SetSessionProperty("invitationCode", InvitationCode);
			}
			else if (_useInvitationCode)
			{
				InvitationCode = GenerateInvitationCode();
				ConnectionManager.SetSessionProperty("invitationCode", InvitationCode);
			}

			_handTrackingManager.StartTracking();

			var audioDevice = RootObject.Instance.LEE.MicrophoneManager.AudioDevice;
			if (!string.IsNullOrEmpty(audioDevice))
			{
				_recorder.MicrophoneDevice = new Photon.Voice.DeviceInfo(audioDevice);
			}
			else if (Microphone.devices.Length > 0)
			{
				_recorder.MicrophoneDevice = new Photon.Voice.DeviceInfo(Microphone.devices.First());
			}

			Debug.Log($"Photon Voice is now using the following microphone: {_recorder.MicrophoneDevice.Name}");

			var result = await ConnectionManager.ConnectAsync(_networkRunner);
			if (result && _networkRunner != null && _networkRunner.IsRunning && _fusionVoiceClient != null)
			{
				if (RootObject.Instance.LEE.MicrophoneManager.IsRecording)
				{
					WaitForRecordingToFinishAndJoinVoice().Forget();
				}
				else
				{
					_fusionVoiceClient.ConnectAndJoinRoom();
				}

				ConnectLxrSyncForCurrentContextAsync().Forget();
			}
			return result;
		}

		private async UniTaskVoid ConnectLxrSyncForCurrentContextAsync()
		{
			var lee = RootObject.Instance?.LEE;
			if (lee?.ActivitySynchronizationManager == null)
			{
				return;
			}

			var sessionId = !string.IsNullOrWhiteSpace(InvitationCode) ? InvitationCode : SessionName;
			if (lee.ActivityEventManager != null)
			{
				lee.ActivityEventManager.ActiveSessionId = sessionId;
			}

			var activity = lee.ActivityManager?.Activity;
			if (activity != null && activity.Id != Guid.Empty)
			{
				var mode = lee.ActivityManager.IsEditorMode ? "editmode" : "viewmode";
				if (lee.NetworkDataProvider != null && !string.IsNullOrWhiteSpace(sessionId))
				{
					try
					{
						await lee.NetworkDataProvider.StartSessionAsync(activity.Id, mode, sessionId);
					}
					catch (Exception ex)
					{
						Debug.LogWarning($"[CollaborationManager] StartSessionAsync warning: {ex.Message}");
					}
				}

				await lee.ActivitySynchronizationManager.ConnectToActivityAsync(activity.Id, sessionId, mode, lee.ActivityManager.LastSeq);

				if (!IsSharedModeMasterClient && lee.ActivityEventManager != null)
				{
					var state = await lee.ActivityEventManager.RefreshViewmodeStateAsync(activity.Id, sessionId);
					if (state != null)
					{
						StepVerificationController.SetCompletedSteps(state.CompletedStepIds);
						if (state.CurrentStepId.HasValue && state.CurrentStepId.Value != Guid.Empty)
						{
							lee.StepManager?.TryGoToStep(state.CurrentStepId.Value);
						}
					}
					await lee.ActivitySynchronizationManager.RequestCatchupAsync(mode, lee.ActivitySynchronizationManager.LastReceivedSeq, sessionId);
				}
			}
			else
			{
				await lee.ActivitySynchronizationManager.ConnectToLobbyAsync(sessionId);
			}
		}

		private async UniTaskVoid WaitForRecordingToFinishAndJoinVoice()
		{
			Debug.Log("[CollaborationManager] Recording is active, deferring voice start until recording finishes...");
			await UniTask.WaitWhile(() => RootObject.Instance.LEE.MicrophoneManager.IsRecording);
			if (_networkRunner != null && _networkRunner.IsConnectedToServer && _fusionVoiceClient != null)
			{
				Debug.Log("[CollaborationManager] Recording finished, joining voice room now.");
				_fusionVoiceClient.ConnectAndJoinRoom();
			}
		}

		public void AddVoiceSource(AudioSource voiceSource)
		{
			_voiceSources.Add(voiceSource);
		}

		public void RemoveVoiceSource(AudioSource voiceSource)
		{
			_voiceSources.Remove(voiceSource);
		}

		private void CreateRunner()
		{
			var networkRunnerObj = new GameObject("NetworkRunner");
			// Keep networkRunnerObj as a root GameObject so that FusionVoiceClient (via ConnectionHandler) can call DontDestroyOnLoad without Unity error
			_networkRunner = networkRunnerObj.AddComponent<NetworkRunner>();
			_fusionVoiceClient = networkRunnerObj.AddComponent<FusionVoiceClient>();
			_fusionVoiceClient.AutoConnectAndJoin = false;
			_fusionVoiceClient.UseFusionAppSettings = true;
			_fusionVoiceClient.PrimaryRecorder = _recorder;
			_fusionVoiceClient.SpeakerPrefab = _speakerPrefab;
			_networkRunner.AddCallbacks(this);
		}

		private string GenerateInvitationCode()
		{
			string code = LearningExperienceEngine.NewDataModel.ActivityManager.GenerateInvitationCode();
			Debug.Log("Generating new invitation code: " + code);
			return code;
		}

		private string GeneratePassword(int length)
		{
			// Random.Next is obviously not secure but enough for our purposes here and compatible with all devices
			string chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ,;.:-_<>#!?*+/1234567890";
			StringBuilder passwordBuilder = new StringBuilder(length);
			for (int i = 0; i < length; i++)
			{
				char randomChar = chars[Random.Range(0, chars.Length - 1)];
				passwordBuilder.Append(randomChar);
			}
			return passwordBuilder.ToString();
		}
#endif

#region INetworkRunnerCallbacks
		public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
		{
			Debug.Log("[CollaborationManager] OnPlayerJoined");
			_onPlayerJoin.Invoke(runner, player);
		}

		public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
		{
			Debug.Log("[CollaborationManager] OnPlayerLeft");
			_onPlayerLeft.Invoke(runner, player);
		}

		public void OnConnectedToServer(NetworkRunner runner)
		{
			_onConnectedToServer.Invoke(runner);
			Debug.Log("[CollaborationManager] OnConnectedToServer");
		}

		public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
		{
			Debug.Log("[CollaborationManager] Shutdown: " + shutdownReason);
		}

		public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
		{
			_onDisconnectedFromServer.Invoke(runner, reason);
			Debug.Log("[CollaborationManager] OnDisconnectedFromServer: " + reason);
		}

		public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
		{
			Debug.Log("[CollaborationManager] OnConnectFailed: " + reason);
		}

		public void OnInput(NetworkRunner runner, NetworkInput input) { }
		public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
		public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
		public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
		public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
		public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
		public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }

		public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey reliableKey, ArraySegment<byte> data)
		{
			_onReliableData.Invoke(runner, player, reliableKey, data);
		}

		public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey reliableKey, float progress) { }
		public void OnSceneLoadDone(NetworkRunner runner) { }
		public void OnSceneLoadStart(NetworkRunner runner) { }
		public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
		public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
#endregion

		public static string GetEffectiveLobbyInviteCode(LearningExperienceEngine.IAuthorizationManager auth)
		{
			var custom = LearningExperienceEngine.UserSettings.lobbyInviteCode;
			if (!string.IsNullOrWhiteSpace(custom))
			{
				return custom.Trim().ToUpperInvariant();
			}

			var scopes = auth?.AllowedCustomerScopes;
			if (scopes != null && scopes.Count > 0 && !string.IsNullOrWhiteSpace(scopes[0]))
			{
				return $"{scopes[0].Trim().ToUpperInvariant()}-LOBBY";
			}

			return "DEFAULT SESSION";
		}
	}
}
