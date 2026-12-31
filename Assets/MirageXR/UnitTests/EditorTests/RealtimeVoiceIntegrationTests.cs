using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using MirageXR;
using NUnit.Framework;
using UnityEngine;

namespace Tests
{
    public class RealtimeVoiceIntegrationTests
    {
        private sealed class FakeVirtualInstructor : IVirtualInstructor
        {
            public Vector3 Position { get; set; } = Vector3.zero;
            public bool SupportsRealtimeVoice { get; set; }
            public bool IsRealtimeSessionActive { get; set; }
            public bool IsRealtimeMuted { get; set; } = true;
            public RealtimeUiStatus RealtimeStatus { get; set; } = RealtimeUiStatus.Idle;
            public RealtimeBargeInMode BargeInMode { get; set; } = RealtimeBargeInMode.EchoProtectedBargeIn;

            public int StartCallCount { get; private set; }
            public bool LastStartUnmuted { get; private set; }
            public int StopCallCount { get; private set; }
            public int InterruptCallCount { get; private set; }
            public int StopAudioCallCount { get; private set; }
            public bool StartResult { get; set; } = true;

#pragma warning disable CS0067
            public event Action<AudioClip> OnInstructorResponseAvailable;
            public event Action<string, float> OnInstructorSpokenText;
#pragma warning restore CS0067
            public event Action<bool, bool> OnRealtimeStateChanged;
            public event Action<RealtimeUiStatus, string> OnRealtimeStatusChanged;

            public UniTask<AudioClip> AskVirtualInstructorAudio(AudioClip inputAudio) => UniTask.FromResult<AudioClip>(null);
            public UniTask<AudioClip> AskVirtualInstructorString(string question) => UniTask.FromResult<AudioClip>(null);
            public UniTask InjectPromptAsync(string prompt, CancellationToken ct = default) => UniTask.CompletedTask;
            public UniTask<AudioClip> AskInstructorWithStringQuestion(string message) => UniTask.FromResult<AudioClip>(null);
            public UniTask<AudioClip> ConvertTextToSpeech(string message) => UniTask.FromResult<AudioClip>(null);
            public void PlayAudio(AudioClip clip) { }
            public void StopAudio() { StopAudioCallCount++; }

            public UniTask<bool> StartRealtimeVoiceAsync(bool startUnmuted = true, CancellationToken cancellationToken = default)
            {
                StartCallCount++;
                LastStartUnmuted = startUnmuted;
                if (StartResult)
                {
                    IsRealtimeSessionActive = true;
                    IsRealtimeMuted = !startUnmuted;
                    RealtimeStatus = IsRealtimeMuted ? RealtimeUiStatus.Muted : RealtimeUiStatus.Listening;
                    OnRealtimeStateChanged?.Invoke(IsRealtimeSessionActive, IsRealtimeMuted);
                    OnRealtimeStatusChanged?.Invoke(RealtimeStatus, string.Empty);
                }
                else
                {
                    IsRealtimeSessionActive = false;
                    IsRealtimeMuted = true;
                    RealtimeStatus = RealtimeUiStatus.ErrorFallback;
                    OnRealtimeStateChanged?.Invoke(false, true);
                    OnRealtimeStatusChanged?.Invoke(RealtimeStatus, "connect failed");
                }
                return UniTask.FromResult(StartResult);
            }

            public void SetRealtimeMuted(bool muted)
            {
                IsRealtimeMuted = muted;
                if (IsRealtimeSessionActive)
                {
                    RealtimeStatus = muted ? RealtimeUiStatus.Muted : RealtimeUiStatus.Listening;
                    OnRealtimeStateChanged?.Invoke(true, muted);
                    OnRealtimeStatusChanged?.Invoke(RealtimeStatus, string.Empty);
                }
            }

            public UniTask StopRealtimeVoiceAsync(bool immediateFlush = true)
            {
                StopCallCount++;
                IsRealtimeSessionActive = false;
                IsRealtimeMuted = true;
                RealtimeStatus = RealtimeUiStatus.Idle;
                OnRealtimeStateChanged?.Invoke(false, true);
                OnRealtimeStatusChanged?.Invoke(RealtimeStatus, string.Empty);
                return UniTask.CompletedTask;
            }

            public UniTask InterruptRealtimeAssistantAsync()
            {
                InterruptCallCount++;
                return UniTask.CompletedTask;
            }

            public void EmitStatus(RealtimeUiStatus status, string detail)
            {
                RealtimeStatus = status;
                OnRealtimeStatusChanged?.Invoke(status, detail);
            }
        }

        [Test]
        public void SupportsRealtimeVoice_ChecksLiveVoiceFlagAndModelProvider()
        {
            Assert.IsFalse(InstructorRealtimeVoiceController.SupportsRealtimeVoice(null));

            var legacyData = new InstructorContentData
            {
                LiveVoice = false,
                LanguageModel = new AIModel { ApiName = "gpt-4o" }
            };
            Assert.IsFalse(InstructorRealtimeVoiceController.SupportsRealtimeVoice(legacyData));

            var liveOpenAi = new InstructorContentData
            {
                LiveVoice = true,
                LanguageModel = new AIModel { ApiName = "gpt-4o-mini" }
            };
            Assert.IsTrue(InstructorRealtimeVoiceController.SupportsRealtimeVoice(liveOpenAi));

            var liveOpenAiLocal = new InstructorContentData
            {
                LiveVoice = true,
                LanguageModel = new AIModel { ApiName = "openailocal" }
            };
            Assert.IsFalse(InstructorRealtimeVoiceController.SupportsRealtimeVoice(liveOpenAiLocal));

            var liveGreekTts = new InstructorContentData
            {
                LiveVoice = true,
                LanguageModel = new AIModel { ApiName = "gpt-4o" },
                TextToSpeechModel = new AIModel { ApiName = "Greek" }
            };
            Assert.IsFalse(InstructorRealtimeVoiceController.SupportsRealtimeVoice(liveGreekTts));

            var liveNorwegianStt = new InstructorContentData
            {
                LiveVoice = true,
                LanguageModel = new AIModel { ApiName = "gpt-4o" },
                SpeechToTextModel = new AIModel { ApiName = "Norwegian" }
            };
            Assert.IsFalse(InstructorRealtimeVoiceController.SupportsRealtimeVoice(liveNorwegianStt));
        }

        [Test]
        public void SelectPreferredTtsModel_ResolvesAliasesAndPrefersCanonicalDefault()
        {
            var models = new List<AIModel>
            {
                new AIModel { Name = "Onyx", ApiName = "onyx" },
                new AIModel { Name = "Coral", ApiName = "coral" },
                new AIModel { Name = "Alloy", ApiName = "alloy" },
                new AIModel { Name = "Sage", ApiName = "sage" }
            };

            Assert.AreEqual("alloy", InstructorRealtimeVoiceController.SelectPreferredTtsModel(models)?.ApiName);
            Assert.AreEqual("coral", InstructorRealtimeVoiceController.SelectPreferredTtsModel(models, "nova")?.ApiName);
            Assert.AreEqual("sage", InstructorRealtimeVoiceController.SelectPreferredTtsModel(models, "fable")?.ApiName);
            Assert.AreEqual("onyx", InstructorRealtimeVoiceController.SelectPreferredTtsModel(models, "onyx")?.ApiName);

            var canonicalOnly = new List<AIModel>
            {
                new AIModel { Name = "Ash", ApiName = "ash" },
                new AIModel { Name = "Marin", ApiName = "marin" }
            };
            Assert.AreEqual("ash", InstructorRealtimeVoiceController.SelectPreferredTtsModel(canonicalOnly, "onyx")?.ApiName);
        }

        [Test]
        public void Orchestrator_StartUnmuteMuteInterruptAndStop_PropagatesEventsAndCleansUp()
        {
            var orchestrator = new VirtualInstructorOrchestrator();
            var instructor = new FakeVirtualInstructor { SupportsRealtimeVoice = true };

            var states = new List<(bool active, bool muted)>();
            var statuses = new List<(RealtimeUiStatus status, string detail)>();
            orchestrator.OnRealtimeVoiceStateChanged += (a, m) => states.Add((a, m));
            orchestrator.OnRealtimeVoiceStatusChanged += (s, d) => statuses.Add((s, d));

            Assert.IsFalse(orchestrator.IsRealtimeVoiceAvailable());
            orchestrator.AddInstructor(instructor);

            Assert.IsTrue(orchestrator.IsRealtimeVoiceAvailable());
            Assert.IsFalse(orchestrator.IsRealtimeSessionActive());
            Assert.IsTrue(orchestrator.IsRealtimeMuted());
            Assert.AreEqual(RealtimeBargeInMode.EchoProtectedBargeIn, orchestrator.GetBargeInMode());

            // 1. Start session (unmuted)
            bool started = orchestrator.StartOrUnmuteRealtimeAsync().GetAwaiter().GetResult();
            Assert.IsTrue(started);
            Assert.AreEqual(1, instructor.StartCallCount);
            Assert.IsTrue(instructor.LastStartUnmuted);
            Assert.IsTrue(orchestrator.IsRealtimeSessionActive());
            Assert.IsFalse(orchestrator.IsRealtimeMuted());
            Assert.AreEqual(RealtimeUiStatus.Listening, orchestrator.GetRealtimeStatus());

            // 2. Mute while active keeps session alive
            orchestrator.MuteRealtime();
            Assert.IsTrue(orchestrator.IsRealtimeSessionActive());
            Assert.IsTrue(orchestrator.IsRealtimeMuted());
            Assert.AreEqual(RealtimeUiStatus.Muted, orchestrator.GetRealtimeStatus());

            // 3. Unmuting an active session reuses existing session without restarting
            bool unmuted = orchestrator.StartOrUnmuteRealtimeAsync().GetAwaiter().GetResult();
            Assert.IsTrue(unmuted);
            Assert.AreEqual(1, instructor.StartCallCount);
            Assert.IsFalse(orchestrator.IsRealtimeMuted());

            // 4. Tool lookup & interrupt forwarding
            instructor.EmitStatus(RealtimeUiStatus.Searching, "RAG search");
            Assert.AreEqual(RealtimeUiStatus.Searching, orchestrator.GetRealtimeStatus());
            orchestrator.InterruptRealtimeAssistantAsync().GetAwaiter().GetResult();
            Assert.AreEqual(1, instructor.InterruptCallCount);

            // 5. Removing active instructor stops its realtime session automatically
            orchestrator.RemoveInstructor(instructor);
            Assert.AreEqual(1, instructor.StopCallCount);
            Assert.IsFalse(orchestrator.IsRealtimeVoiceAvailable());
            Assert.IsFalse(orchestrator.IsRealtimeSessionActive());
            Assert.IsTrue(states.Count >= 4);
            Assert.IsTrue(statuses.Exists(x => x.status == RealtimeUiStatus.Searching && x.detail == "RAG search"));
        }

        [Test]
        public void Orchestrator_NonRealtimeOrFailedConnect_ReturnsFalseCleanly()
        {
            var orchestrator = new VirtualInstructorOrchestrator();
            var legacyInstructor = new FakeVirtualInstructor { SupportsRealtimeVoice = false };
            orchestrator.AddInstructor(legacyInstructor);

            Assert.IsFalse(orchestrator.IsRealtimeVoiceAvailable());
            Assert.IsFalse(orchestrator.StartOrUnmuteRealtimeAsync().GetAwaiter().GetResult());
            Assert.AreEqual(0, legacyInstructor.StartCallCount);
            orchestrator.RemoveInstructor(legacyInstructor);

            var failingRealtime = new FakeVirtualInstructor { SupportsRealtimeVoice = true, StartResult = false };
            orchestrator.AddInstructor(failingRealtime);
            Assert.IsTrue(orchestrator.IsRealtimeVoiceAvailable());
            Assert.IsFalse(orchestrator.StartOrUnmuteRealtimeAsync().GetAwaiter().GetResult());
            Assert.AreEqual(1, failingRealtime.StartCallCount);
            Assert.AreEqual(RealtimeUiStatus.ErrorFallback, orchestrator.GetRealtimeStatus());
        }

        [Test]
        public void IsRealtimeIds_ClassifiesRealtimeVsRestVsEmpty()
        {
            Assert.IsTrue(InstructorRealtimeVoiceController.IsRealtimeThreadId("rt_abc123"));
            Assert.IsTrue(InstructorRealtimeVoiceController.IsRealtimeThreadId("  RT_999 "));
            Assert.IsFalse(InstructorRealtimeVoiceController.IsRealtimeThreadId("conv_abc123"));
            Assert.IsFalse(InstructorRealtimeVoiceController.IsRealtimeThreadId("thread_123"));
            Assert.IsFalse(InstructorRealtimeVoiceController.IsRealtimeThreadId(string.Empty));
            Assert.IsFalse(InstructorRealtimeVoiceController.IsRealtimeThreadId(null));

            Assert.IsTrue(InstructorRealtimeVoiceController.IsRealtimeAssistantId("asst_rt_abc123"));
            Assert.IsTrue(InstructorRealtimeVoiceController.IsRealtimeAssistantId(" ASST_RT_1 "));
            Assert.IsFalse(InstructorRealtimeVoiceController.IsRealtimeAssistantId("asst_abc123"));
            Assert.IsFalse(InstructorRealtimeVoiceController.IsRealtimeAssistantId(string.Empty));
            Assert.IsFalse(InstructorRealtimeVoiceController.IsRealtimeAssistantId(null));
        }

        [Test]
        public void DeterminePersistentThreadSaveAction_HandlesAllModeSwitchingCases()
        {
            // Non-persistent always clears IDs in both modes.
            Assert.AreEqual(
                PersistentThreadSaveAction.ClearIds,
                InstructorRealtimeVoiceController.DeterminePersistentThreadSaveAction(false, false, false, false, "conv_1", "asst_1"));
            Assert.AreEqual(
                PersistentThreadSaveAction.ClearIds,
                InstructorRealtimeVoiceController.DeterminePersistentThreadSaveAction(false, true, false, false, "rt_1", "asst_rt_1"));

            // Persistent + Record->Send with unchanged REST IDs keeps them without calling /llm/init.
            Assert.AreEqual(
                PersistentThreadSaveAction.KeepExisting,
                InstructorRealtimeVoiceController.DeterminePersistentThreadSaveAction(true, false, false, false, "conv_1", "asst_1"));

            // Persistent + Record->Send with missing IDs initializes REST.
            Assert.AreEqual(
                PersistentThreadSaveAction.InitializeRestThread,
                InstructorRealtimeVoiceController.DeterminePersistentThreadSaveAction(true, false, false, false, null, null));

            // Switching Live Voice ON -> OFF with rt_... IDs (even when prompt/model didn't change) must initialize REST.
            Assert.AreEqual(
                PersistentThreadSaveAction.InitializeRestThread,
                InstructorRealtimeVoiceController.DeterminePersistentThreadSaveAction(true, false, false, true, "rt_abc", "asst_rt_abc"));

            // Persistent + Record->Send with lingering rt_... IDs must initialize REST even if liveVoiceChanged is false.
            Assert.AreEqual(
                PersistentThreadSaveAction.InitializeRestThread,
                InstructorRealtimeVoiceController.DeterminePersistentThreadSaveAction(true, false, false, false, "rt_abc", "asst_rt_abc"));

            // Switching Live Voice OFF -> ON with REST conv_... IDs clears IDs and does NOT call REST /llm/init.
            Assert.AreEqual(
                PersistentThreadSaveAction.ClearIds,
                InstructorRealtimeVoiceController.DeterminePersistentThreadSaveAction(true, true, false, true, "conv_1", "asst_1"));

            // Editing prompt/model/name while Live Voice ON clears IDs instead of calling REST /llm/init.
            Assert.AreEqual(
                PersistentThreadSaveAction.ClearIds,
                InstructorRealtimeVoiceController.DeterminePersistentThreadSaveAction(true, true, true, false, "rt_1", "asst_rt_1"));

            // Persistent + Live Voice ON with unchanged settings keeps existing rt_... IDs.
            Assert.AreEqual(
                PersistentThreadSaveAction.KeepExisting,
                InstructorRealtimeVoiceController.DeterminePersistentThreadSaveAction(true, true, false, false, "rt_1", "asst_rt_1"));
        }

        [Test]
        public void DetermineAutoStartConversationMode_HandlesLiveVoiceAndUpdateGuards()
        {
            Assert.AreEqual(
                AutoStartConversationMode.None,
                InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(null, false, false, false, false));

            var startOff = new InstructorContentData
            {
                StartConversation = false,
                LiveVoice = true,
                LanguageModel = new AIModel { ApiName = "gpt-4o" }
            };
            Assert.AreEqual(
                AutoStartConversationMode.None,
                InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(startOff, false, false, false, false));

            var liveStart = new InstructorContentData
            {
                StartConversation = true,
                LiveVoice = true,
                LanguageModel = new AIModel { ApiName = "gpt-4o" }
            };
            Assert.AreEqual(
                AutoStartConversationMode.RealtimeLiveVoice,
                InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(liveStart, isUpdate: false, false, false, false));
            Assert.AreEqual(
                AutoStartConversationMode.None,
                InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(liveStart, isUpdate: false, false, false, isRealtimeActiveOrConnecting: true));

            var legacyStart = new InstructorContentData
            {
                StartConversation = true,
                LiveVoice = false,
                LanguageModel = new AIModel { ApiName = "gpt-4o" }
            };
            Assert.AreEqual(
                AutoStartConversationMode.LegacyRest,
                InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(legacyStart, isUpdate: false, false, false, false));

            var incompatibleLiveStart = new InstructorContentData
            {
                StartConversation = true,
                LiveVoice = true,
                LanguageModel = new AIModel { ApiName = "openailocal" }
            };
            Assert.AreEqual(
                AutoStartConversationMode.LegacyRest,
                InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(incompatibleLiveStart, isUpdate: false, false, false, false));

            // Metadata-only UpdateContent (e.g. ThreadId saved during active session) must NOT re-trigger auto-start.
            Assert.AreEqual(
                AutoStartConversationMode.None,
                InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(liveStart, isUpdate: true, prevStartConversation: true, prevLiveVoice: true, isRealtimeActiveOrConnecting: false));

            // Toggling StartConversation OFF -> ON with Live Voice enabled starts Live Voice auto-start.
            Assert.AreEqual(
                AutoStartConversationMode.RealtimeLiveVoice,
                InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(liveStart, isUpdate: true, prevStartConversation: false, prevLiveVoice: true, isRealtimeActiveOrConnecting: false));

            // Toggling Live Voice OFF -> ON when StartConversation is already ON starts Live Voice auto-start.
            Assert.AreEqual(
                AutoStartConversationMode.RealtimeLiveVoice,
                InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(liveStart, isUpdate: true, prevStartConversation: true, prevLiveVoice: false, isRealtimeActiveOrConnecting: false));

            // Toggling Live Voice ON -> OFF when StartConversation is ON falls back to Legacy REST.
            Assert.AreEqual(
                AutoStartConversationMode.LegacyRest,
                InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(legacyStart, isUpdate: true, prevStartConversation: true, prevLiveVoice: true, isRealtimeActiveOrConnecting: false));

            // Toggling StartConversation OFF -> ON when Live Voice is already active/connecting skips duplicate start.
            Assert.AreEqual(
                AutoStartConversationMode.None,
                InstructorRealtimeVoiceController.DetermineAutoStartConversationMode(liveStart, isUpdate: true, prevStartConversation: false, prevLiveVoice: true, isRealtimeActiveOrConnecting: true));
        }

        [Test]
        public void Orchestrator_MultipleInstructorsOffFrustum_FallsBackToActiveRealtimeInstructor_AndStopsAudio()
        {
            var orchestrator = new VirtualInstructorOrchestrator();
            var inactive = new FakeVirtualInstructor
            {
                Position = new Vector3(0f, 0f, -50f),
                SupportsRealtimeVoice = true,
                IsRealtimeSessionActive = false
            };
            var activeRealtime = new FakeVirtualInstructor
            {
                Position = new Vector3(0f, 0f, -100f),
                SupportsRealtimeVoice = true,
                IsRealtimeSessionActive = true,
                IsRealtimeMuted = false
            };

            orchestrator.AddInstructor(inactive);
            orchestrator.AddInstructor(activeRealtime);

            // Even with multiple instructors and no main camera / off-frustum positions, active Realtime instructor is resolved.
            Assert.AreSame(activeRealtime, orchestrator.GetActiveInstructor());
            Assert.IsTrue(orchestrator.IsRealtimeSessionActive());

            orchestrator.StopInstructorAudio();
            Assert.AreEqual(1, inactive.StopAudioCallCount);
            Assert.AreEqual(1, activeRealtime.StopAudioCallCount);
        }

        [Test]
        public void CaptionEvents_ClearedOnRealtimeInterrupt_NotReShown()
        {
            var go = new GameObject("CaptionInterruptTestObj");
            var shownCaptions = new List<(string text, float duration, string speaker)>();
            int hideCount = 0;

            EventManager.ShowCaptionDelegate onShow = (text, duration, speaker) => shownCaptions.Add((text, duration, speaker));
            EventManager.HideCaptionDelegate onHide = () => hideCount++;

            EventManager.OnShowCaption += onShow;
            EventManager.OnHideCaption += onHide;

            var data = new InstructorContentData { CharacterName = "Hanna" };
            var controller = new InstructorRealtimeVoiceController(go.transform, () => data);
            try
            {
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var onDelta = typeof(InstructorRealtimeVoiceController).GetMethod("HandleAssistantTranscriptDelta", flags);
                var onInterrupted = typeof(InstructorRealtimeVoiceController).GetMethod("HandleAssistantInterrupted", flags);
                var onUserSpeechStarted = typeof(InstructorRealtimeVoiceController).GetMethod("HandleUserSpeechStarted", flags);

                Assert.IsNotNull(onDelta);
                Assert.IsNotNull(onInterrupted);
                Assert.IsNotNull(onUserSpeechStarted);

                // 1. Assistant streams caption, then gets interrupted -> HideCaption fires, caption is NOT re-shown.
                onDelta.Invoke(controller, new object[] { "Let me explain step one..." });
                Assert.AreEqual(1, shownCaptions.Count);

                shownCaptions.Clear();
                hideCount = 0;
                onInterrupted.Invoke(controller, new object[] { "item_1" });
                Assert.AreEqual(1, hideCount, "Interrupt must fire EventManager.OnHideCaption.");
                Assert.AreEqual(0, shownCaptions.Count, "Interrupt must NOT re-show interrupted assistant caption.");

                // 2. Assistant streams caption, then user.speech_started arrives -> HideCaption fires, caption is NOT re-shown.
                onDelta.Invoke(controller, new object[] { "Continuing with step two..." });
                Assert.AreEqual(1, shownCaptions.Count);

                shownCaptions.Clear();
                hideCount = 0;
                onUserSpeechStarted.Invoke(controller, null);
                Assert.AreEqual(1, hideCount, "user.speech_started must fire EventManager.OnHideCaption.");
                Assert.AreEqual(0, shownCaptions.Count, "user.speech_started must NOT re-show interrupted assistant caption.");
            }
            finally
            {
                EventManager.OnShowCaption -= onShow;
                EventManager.OnHideCaption -= onHide;
                controller.Dispose();
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
