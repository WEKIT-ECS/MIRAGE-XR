using System.IO;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using MirageXR;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Tests
{
    public class RealtimeRecorderUiTests
    {
        private const string SpatialPrefabPath = "Assets/MirageXR/ContentTypes/VirtualInstructor/Resources/VI_Control_Panel.prefab";
        private const string MobilePrefabPath = "Assets/MirageXR/Design/MobileUI/Prefabs/ActivityView.prefab";
        private const string MobileInstructorEditorPrefabPath = "Assets/MirageXR/ContentTypes/VirtualInstructor/Editors/Mobile/VirtualInstructorEditor.prefab";
        private const string ViewSpatialPrefabPath = "Assets/MirageXR/Prefabs/ViewSpatial.prefab";
        private const string SidebarClosedPrefabPath = "Assets/MirageXR/Utility.UiKit/Prefabs/UI_KIT_Spatial/Sidebar/Sidebar_closed.prefab";

        [Test]
        public void FormatStatusText_CoversAllRealtimeStatusesAndMuting()
        {
            Assert.AreEqual("Connecting...", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.Idle, true, isConnecting: true, isSessionActive: false));
            Assert.AreEqual("Connecting...", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.Connecting, true, isConnecting: false, isSessionActive: false));
            Assert.AreEqual("Listening", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.Listening, isMuted: false, isConnecting: false, isSessionActive: true));
            Assert.AreEqual("Muted", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.Listening, isMuted: true, isConnecting: false, isSessionActive: true));
            Assert.AreEqual("Thinking...", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.Thinking, false, false, true));
            Assert.AreEqual("Searching KB...", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.Searching, false, false, true));
            Assert.AreEqual("Speaking", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.Speaking, false, false, true));
            Assert.AreEqual("Interrupted", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.Interrupted, false, false, true));
            Assert.AreEqual("Muted", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.Muted, true, false, true));
            Assert.AreEqual("Disconnected", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.Disconnected, true, false, false));
            Assert.AreEqual("Fallback to REST", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.ErrorFallback, true, false, false));
            Assert.AreEqual("Idle", RealtimeRecorderUiCoordinator.FormatStatusText(RealtimeUiStatus.Idle, true, false, false));
        }

        [Test]
        public void SpatialControlPanelPrefab_HasSeparateLiveVoiceAndLegacyRecorderPanelsWired()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SpatialPrefabPath);
            Assert.IsNotNull(prefab, $"Could not load {SpatialPrefabPath}");

            var recorder = prefab.GetComponent<VirtualInstructorRecorderSpatial>();
            Assert.IsNotNull(recorder);

            var so = new SerializedObject(recorder);
            var legacyPanel = so.FindProperty("_legacyRecorderPanel")?.objectReferenceValue as GameObject;
            var livePanel = so.FindProperty("_liveVoicePanel")?.objectReferenceValue as GameObject;
            var liveLoading = so.FindProperty("_liveVoiceLoading")?.objectReferenceValue as GameObject;
            var btnUnmute = so.FindProperty("_btnUnmute")?.objectReferenceValue as Button;
            var btnMute = so.FindProperty("_btnMute")?.objectReferenceValue as Button;
            var btnRecord = so.FindProperty("_btnRecord")?.objectReferenceValue as Button;
            var btnSend = so.FindProperty("_btnSendRecord")?.objectReferenceValue as Button;
            var statusLabel = so.FindProperty("_statusLabel")?.objectReferenceValue as Component;

            Assert.IsNotNull(legacyPanel, "_legacyRecorderPanel must be wired");
            Assert.IsNotNull(livePanel, "_liveVoicePanel must be wired");
            Assert.AreNotSame(legacyPanel, livePanel);
            Assert.IsNotNull(liveLoading, "_liveVoiceLoading must be wired");
            Assert.IsNotNull(btnUnmute, "_btnUnmute must be wired");
            Assert.IsNotNull(btnMute, "_btnMute must be wired");
            Assert.IsNotNull(statusLabel, "_statusLabel must be wired");

            Assert.IsTrue(btnUnmute.transform.IsChildOf(livePanel.transform));
            Assert.IsTrue(btnMute.transform.IsChildOf(livePanel.transform));
            Assert.IsTrue(liveLoading.transform.IsChildOf(livePanel.transform));
            Assert.IsTrue(statusLabel.transform.IsChildOf(livePanel.transform));
            Assert.AreNotSame(btnRecord, btnUnmute);
            Assert.AreNotSame(btnSend, btnMute);

            bool hasTrackedDeviceRaycaster = false;
            foreach (var comp in prefab.GetComponents<Component>())
            {
                if (comp != null && comp.GetType().Name == "TrackedDeviceGraphicRaycaster")
                {
                    hasTrackedDeviceRaycaster = true;
                    break;
                }
            }
            Assert.IsTrue(hasTrackedDeviceRaycaster, "VI_Control_Panel WorldSpace Canvas must have TrackedDeviceGraphicRaycaster for XR input.");
        }

        [Test]
        public void MobileActivityViewPrefab_HasDualPanelsWiredAndNoConflictingPersistentButtonCalls()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MobilePrefabPath);
            Assert.IsNotNull(prefab, $"Could not load {MobilePrefabPath}");

            var recorder = prefab.GetComponentInChildren<InstructorRecorderMobile>(true);
            Assert.IsNotNull(recorder);

            var so = new SerializedObject(recorder);
            var legacyPanel = so.FindProperty("_legacyRecorderPanel")?.objectReferenceValue as GameObject;
            var livePanel = so.FindProperty("_liveVoicePanel")?.objectReferenceValue as GameObject;
            var liveLoading = so.FindProperty("_liveVoiceLoading")?.objectReferenceValue as GameObject;
            var btnUnmute = so.FindProperty("_btnUnmute")?.objectReferenceValue as Button;
            var btnMute = so.FindProperty("_btnMute")?.objectReferenceValue as Button;
            var btnRecord = so.FindProperty("_btnRecord")?.objectReferenceValue as Button;
            var btnSend = so.FindProperty("_btnSendRecord")?.objectReferenceValue as Button;
            var statusLabel = so.FindProperty("_statusLabel")?.objectReferenceValue as Component;

            Assert.IsNotNull(legacyPanel, "_legacyRecorderPanel must be wired on Mobile ActivityView");
            Assert.IsNotNull(livePanel, "_liveVoicePanel must be wired on Mobile ActivityView");
            Assert.AreNotSame(legacyPanel, livePanel);
            Assert.IsNotNull(liveLoading, "_liveVoiceLoading must be wired on Mobile ActivityView");
            Assert.IsNotNull(btnUnmute, "_btnUnmute must be wired on Mobile ActivityView");
            Assert.IsNotNull(btnMute, "_btnMute must be wired on Mobile ActivityView");
            Assert.IsNotNull(statusLabel, "_statusLabel must be wired on Mobile ActivityView");

            Assert.IsTrue(btnRecord.transform.IsChildOf(legacyPanel.transform));
            Assert.IsTrue(btnSend.transform.IsChildOf(legacyPanel.transform));
            Assert.IsTrue(btnUnmute.transform.IsChildOf(livePanel.transform));
            Assert.IsTrue(btnMute.transform.IsChildOf(livePanel.transform));
            Assert.IsTrue(liveLoading.transform.IsChildOf(livePanel.transform));
            Assert.IsTrue(statusLabel.transform.IsChildOf(livePanel.transform));
            Assert.AreNotSame(btnRecord, btnUnmute);
            Assert.AreNotSame(btnSend, btnMute);

            // Legacy Record/Send/Cancel buttons must not have Inspector SetActive overrides fighting script UI state.
            Assert.AreEqual(0, btnRecord.onClick.GetPersistentEventCount(), "_btnRecord should have 0 persistent Inspector m_OnClick calls.");
            Assert.AreEqual(0, btnSend.onClick.GetPersistentEventCount(), "_btnSendRecord should have 0 persistent Inspector m_OnClick calls.");
            var btnCancel = so.FindProperty("_btnCancelRecording")?.objectReferenceValue as Button;
            Assert.IsNotNull(btnCancel, "_btnCancelRecording must be wired on Mobile ActivityView");
            Assert.AreEqual(0, btnCancel.onClick.GetPersistentEventCount(), "_btnCancelRecording (Loading) should have 0 persistent Inspector m_OnClick calls.");
            Assert.IsNull(so.FindProperty("_stateIdle")?.objectReferenceValue, "_stateIdle should not alias legacy Record when dual panels are wired.");
            Assert.IsNull(so.FindProperty("_stateRecording")?.objectReferenceValue, "_stateRecording should not alias legacy Send when dual panels are wired.");
        }

        [Test]
        public void SpatialPrefabs_HaveNoStrayMobileRecorders_AndSidebarRecordButtonInactive()
        {
            var viewSpatialText = File.ReadAllText(ViewSpatialPrefabPath);
            StringAssert.DoesNotContain(
                "c86a2582bb5a47438aad119f838bf6ad",
                viewSpatialText,
                "ViewSpatial.prefab must not contain stray InstructorRecorderMobile components.");

            var sidebarClosed = AssetDatabase.LoadAssetAtPath<GameObject>(SidebarClosedPrefabPath);
            Assert.IsNotNull(sidebarClosed, $"Could not load {SidebarClosedPrefabPath}");
            Transform recordBtn = null;
            foreach (var t in sidebarClosed.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "RecordButtonVITep")
                {
                    recordBtn = t;
                    break;
                }
            }
            Assert.IsNotNull(recordBtn, "Expected RecordButtonVITep inside Sidebar_closed.prefab");
            Assert.IsFalse(recordBtn.gameObject.activeSelf, "RecordButtonVITep must be inactive in Sidebar_closed.prefab.");
        }

        [Test]
        public void RealtimeRecorderUiCoordinator_MuteWhenSessionInactive_NeverInvokesLegacySend()
        {
            var root = new GameObject("RecorderCoordTest_Mute");
            var legacyPanel = new GameObject("LegacyPanel");
            var livePanel = new GameObject("LivePanel");
            var recordObj = new GameObject("Record");
            var sendObj = new GameObject("Send");
            var loadingObj = new GameObject("Loading");
            var liveLoadingObj = new GameObject("LiveLoading");
            var unmuteObj = new GameObject("MicOff");
            var muteObj = new GameObject("MicOn");
            try
            {
                bool legacySendCalled = false;
                bool muteCalled = false;
                using var coord = new RealtimeRecorderUiCoordinator(
                    recordObj,
                    sendObj,
                    loadingObj,
                    null,
                    null,
                    null,
                    unmuteObj,
                    muteObj,
                    null,
                    () => { },
                    () => legacySendCalled = true,
                    () => false,
                    legacyPanel,
                    livePanel,
                    liveLoadingObj)
                {
                    IsRealtimeAvailableOverrideForTesting = () => true,
                    IsRealtimeSessionActiveOverrideForTesting = () => false,
                    IsRealtimeMutedOverrideForTesting = () => true,
                    GetRealtimeStatusOverrideForTesting = () => RealtimeUiStatus.Disconnected,
                    MuteRealtimeOverrideForTesting = () => muteCalled = true
                };

                coord.HandleSecondaryAction();

                Assert.IsFalse(legacySendCalled, "Tapping Mute in Realtime mode when session is inactive must never invoke legacy Send.");
                Assert.IsFalse(muteCalled);
                Assert.IsTrue(livePanel.activeSelf);
                Assert.IsFalse(legacyPanel.activeSelf);
                Assert.IsTrue(unmuteObj.activeSelf);
                Assert.IsFalse(muteObj.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(legacyPanel);
                Object.DestroyImmediate(livePanel);
                Object.DestroyImmediate(recordObj);
                Object.DestroyImmediate(sendObj);
                Object.DestroyImmediate(loadingObj);
                Object.DestroyImmediate(liveLoadingObj);
                Object.DestroyImmediate(unmuteObj);
                Object.DestroyImmediate(muteObj);
            }
        }

        [Test]
        public async Task RealtimeRecorderUiCoordinator_FailedConnect_RetriesTwiceAndStaysInLiveVoicePanel()
        {
            var legacyPanel = new GameObject("LegacyPanel");
            var livePanel = new GameObject("LivePanel");
            var recordObj = new GameObject("Record");
            var sendObj = new GameObject("Send");
            var loadingObj = new GameObject("Loading");
            var liveLoadingObj = new GameObject("LiveLoading");
            var unmuteObj = new GameObject("MicOff");
            var muteObj = new GameObject("MicOn");
            try
            {
                int connectAttempts = 0;
                bool legacyStartCalled = false;
                using var coord = new RealtimeRecorderUiCoordinator(
                    recordObj,
                    sendObj,
                    loadingObj,
                    null,
                    null,
                    null,
                    unmuteObj,
                    muteObj,
                    null,
                    () => legacyStartCalled = true,
                    () => { },
                    () => false,
                    legacyPanel,
                    livePanel,
                    liveLoadingObj)
                {
                    IsRealtimeAvailableOverrideForTesting = () => true,
                    IsRealtimeSessionActiveOverrideForTesting = () => false,
                    IsRealtimeMutedOverrideForTesting = () => true,
                    GetRealtimeStatusOverrideForTesting = () => RealtimeUiStatus.Idle,
                    ReconnectDelayMsForTesting = 0,
                    StartRealtimeOverrideForTesting = _ =>
                    {
                        connectAttempts++;
                        return UniTask.FromResult(false);
                    }
                };

                bool started = await coord.StartOrUnmuteRealtimeAsync().AsTask();

                Assert.IsFalse(started);
                Assert.AreEqual(RealtimeRecorderUiCoordinator.MaxConnectAttempts, connectAttempts);
                Assert.IsFalse(legacyStartCalled, "Failed Live Voice connect must retry Live Voice rather than starting legacy recording.");
                Assert.IsTrue(livePanel.activeSelf);
                Assert.IsFalse(legacyPanel.activeSelf);
                Assert.IsTrue(unmuteObj.activeSelf);
                Assert.IsFalse(muteObj.activeSelf);
                Assert.IsFalse(liveLoadingObj.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(legacyPanel);
                Object.DestroyImmediate(livePanel);
                Object.DestroyImmediate(recordObj);
                Object.DestroyImmediate(sendObj);
                Object.DestroyImmediate(loadingObj);
                Object.DestroyImmediate(liveLoadingObj);
                Object.DestroyImmediate(unmuteObj);
                Object.DestroyImmediate(muteObj);
            }
        }

        [Test]
        public void MobileVirtualInstructorEditorPrefab_HasAllOptionTogglesExplicitlyWired()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MobileInstructorEditorPrefabPath);
            Assert.IsNotNull(prefab, $"Could not load {MobileInstructorEditorPrefabPath}");

            var editor = prefab.GetComponent<VirtualInstructorViewMobile>();
            Assert.IsNotNull(editor, "VirtualInstructorViewMobile component missing on Mobile editor prefab");

            var so = new SerializedObject(editor);
            string[] toggleProps =
            {
                "_togglePersistentThread",
                "_toggleLiveVoice",
                "_toggleStartConversation",
                "_toggleFollowUser",
                "_toggleEyesFollowUser",
                "_toggleStandOnFloorPlane"
            };

            var seen = new System.Collections.Generic.HashSet<Toggle>();
            foreach (string propName in toggleProps)
            {
                var toggle = so.FindProperty(propName)?.objectReferenceValue as Toggle;
                Assert.IsNotNull(toggle, $"{propName} must be explicitly wired on VirtualInstructorEditor.prefab");
                Assert.IsTrue(seen.Add(toggle), $"{propName} must reference a distinct Toggle component");
            }
        }
    }
}
