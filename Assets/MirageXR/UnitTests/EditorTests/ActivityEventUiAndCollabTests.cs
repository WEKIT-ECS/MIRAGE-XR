using System;
using LearningExperienceEngine;
using MirageXR;
using NUnit.Framework;

namespace Tests
{
    public class ActivityEventUiAndCollabTests
    {
        [TearDown]
        public void TearDown()
        {
            StepVerificationController.ClearCompletedSteps();
        }

        [Test]
        public void StepVerificationController_SetCompletedSteps_RestoresAndClearsWithoutThrowing()
        {
            var id1 = Guid.NewGuid();
            var id2 = Guid.NewGuid();
            int resetCount = 0;
            void OnReset() => resetCount++;
            StepVerificationController.OnCompletedStepsReset += OnReset;

            try
            {
                StepVerificationController.SetCompletedSteps(new[] { id1, id2 });
                Assert.IsTrue(StepVerificationController.IsStepCompleted(id1.ToString()));
                Assert.IsTrue(StepVerificationController.IsStepCompleted(id2.ToString()));
                Assert.AreEqual(1, resetCount);

                StepVerificationController.ClearCompletedSteps();
                Assert.IsFalse(StepVerificationController.IsStepCompleted(id1.ToString()));
                Assert.IsFalse(StepVerificationController.IsStepCompleted(id2.ToString()));
                Assert.AreEqual(2, resetCount);
            }
            finally
            {
                StepVerificationController.OnCompletedStepsReset -= OnReset;
            }
        }

        [Test]
        public void StepVerificationController_SetStepCompleted_FiresOnStepCompletionChanged()
        {
            string changedId = null;
            bool changedValue = false;
            void OnChanged(string id, bool val)
            {
                changedId = id;
                changedValue = val;
            }

            StepVerificationController.OnStepCompletionChanged += OnChanged;
            try
            {
                var stepId = Guid.NewGuid().ToString();
                StepVerificationController.SetStepCompleted(stepId, true, emitEvent: false);
                Assert.AreEqual(stepId, changedId);
                Assert.IsTrue(changedValue);
                Assert.IsTrue(StepVerificationController.IsStepCompleted(stepId));

                StepVerificationController.SetStepCompleted(stepId, false, emitEvent: false);
                Assert.AreEqual(stepId, changedId);
                Assert.IsFalse(changedValue);
                Assert.IsFalse(StepVerificationController.IsStepCompleted(stepId));
            }
            finally
            {
                StepVerificationController.OnStepCompletionChanged -= OnChanged;
            }
        }

        [Test]
        public void PlayButtonLabel_ShowsPlayResumeAndStopCorrectly()
        {
            Assert.AreEqual("Play activity", NewActivityScreenSpatialView.GetPlayButtonLabel(isPlaying: false, isResumable: false));
            Assert.AreEqual("Resume activity", NewActivityScreenSpatialView.GetPlayButtonLabel(isPlaying: false, isResumable: true));
            Assert.AreEqual("Stop activity", NewActivityScreenSpatialView.GetPlayButtonLabel(isPlaying: true, isResumable: false));
            Assert.AreEqual("Stop activity", NewActivityScreenSpatialView.GetPlayButtonLabel(isPlaying: true, isResumable: true));
        }

        [Test]
        public void InstructorRealtimeVoiceController_ShouldSuppressLocalSessionForCollaborativeSlave()
        {
            Assert.IsFalse(InstructorRealtimeVoiceController.ShouldSuppressLocalSessionForCollaborativeSlave(false, false));
            Assert.IsFalse(InstructorRealtimeVoiceController.ShouldSuppressLocalSessionForCollaborativeSlave(false, true));
            Assert.IsFalse(InstructorRealtimeVoiceController.ShouldSuppressLocalSessionForCollaborativeSlave(true, true));
            Assert.IsTrue(InstructorRealtimeVoiceController.ShouldSuppressLocalSessionForCollaborativeSlave(true, false));
        }

        [Test]
        public void UserSettings_LobbyInviteCode_NormalizesTrimmedUppercase()
        {
            var prev = UserSettings.lobbyInviteCode;
            try
            {
                UserSettings.lobbyInviteCode = "  wekit-room  ";
                Assert.AreEqual("WEKIT-ROOM", UserSettings.lobbyInviteCode);
            }
            finally
            {
                UserSettings.lobbyInviteCode = prev;
            }
        }
    }
}
