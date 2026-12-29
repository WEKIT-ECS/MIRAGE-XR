using System;
using System.Reflection;
using LearningExperienceEngine;
using MirageXR;
using NUnit.Framework;
using UnityEngine;
using EventManager = MirageXR.EventManager;

namespace Tests
{
    public class CaptionTests
    {
        private bool _originalCaptionSetting;

        [SetUp]
        public void SetUp()
        {
            _originalCaptionSetting = UserSettings.showCaptions;
        }

        [TearDown]
        public void TearDown()
        {
            UserSettings.showCaptions = _originalCaptionSetting;

            if (CaptionManager.Instance != null)
            {
                UnityEngine.Object.DestroyImmediate(CaptionManager.Instance.gameObject);
            }
        }

        [Test]
        public void UserSettings_ShowCaptions_CanSetAndGet()
        {
            UserSettings.showCaptions = true;
            Assert.IsTrue(UserSettings.showCaptions);

            UserSettings.showCaptions = false;
            Assert.IsFalse(UserSettings.showCaptions);
        }

        [Test]
        public void UserSettings_CaptionsSettingChanged_EventFiresOnValueChange()
        {
            bool eventFired = false;
            bool eventValue = false;

            Action<bool> handler = val =>
            {
                eventFired = true;
                eventValue = val;
            };

            UserSettings.CaptionsSettingChanged += handler;
            try
            {
                UserSettings.showCaptions = true;
                Assert.IsTrue(eventFired);
                Assert.IsTrue(eventValue);

                eventFired = false;
                UserSettings.showCaptions = false;
                Assert.IsTrue(eventFired);
                Assert.IsFalse(eventValue);
            }
            finally
            {
                UserSettings.CaptionsSettingChanged -= handler;
            }
        }

        [Test]
        public void EventManager_CaptionEvents_FireCorrectly()
        {
            bool showFired = false;
            string receivedText = null;
            float receivedDuration = 0f;
            string receivedSpeaker = null;

            EventManager.ShowCaptionDelegate showHandler = (text, duration, speaker) =>
            {
                showFired = true;
                receivedText = text;
                receivedDuration = duration;
                receivedSpeaker = speaker;
            };

            bool hideFired = false;
            EventManager.HideCaptionDelegate hideHandler = () =>
            {
                hideFired = true;
            };

            EventManager.OnShowCaption += showHandler;
            EventManager.OnHideCaption += hideHandler;

            try
            {
                EventManager.ShowCaption("Test message", 4.5f, "Instructor");
                Assert.IsTrue(showFired);
                Assert.AreEqual("Test message", receivedText);
                Assert.AreEqual(4.5f, receivedDuration);
                Assert.AreEqual("Instructor", receivedSpeaker);

                EventManager.HideCaption();
                Assert.IsTrue(hideFired);
            }
            finally
            {
                EventManager.OnShowCaption -= showHandler;
                EventManager.OnHideCaption -= hideHandler;
            }
        }

        [Test]
        public void CaptionManager_Instantiates_AndHandlesShowCaption()
        {
            UserSettings.showCaptions = true;

            var manager = CaptionManager.Initialize();
            Assert.IsNotNull(manager);
            Assert.AreEqual(manager, CaptionManager.Instance);

            // Trigger ShowCaption
            manager.ShowCaption("Welcome to the procedure.", 3f, "Virtual Instructor");

            // Verify clean hide
            manager.HideCaption();
            manager.Clear();
        }

        [Test]
        public void CaptionManager_WhenDisabledInSettings_DoesNotShow()
        {
            UserSettings.showCaptions = false;

            var manager = CaptionManager.Initialize();
            Assert.IsNotNull(manager);

            // Show caption when disabled should be a no-op
            manager.ShowCaption("This should not show", 3f, "Instructor");
        }

        [Test]
        public void CaptionViewPrefabs_ExistInResources_WithCaptionManager()
        {
            var mobilePrefab = Resources.Load<GameObject>("Prefabs/UI/Mobile/CaptionMobileView");
            Assert.IsNotNull(mobilePrefab, "CaptionMobileView prefab should exist in Resources.");
            Assert.IsNotNull(mobilePrefab.GetComponent<CaptionManager>(), "CaptionMobileView should have a CaptionManager component.");

            var spatialPrefab = Resources.Load<GameObject>("Prefabs/UI/Spatial/CaptionSpatialView");
            Assert.IsNotNull(spatialPrefab, "CaptionSpatialView prefab should exist in Resources.");
            Assert.IsNotNull(spatialPrefab.GetComponent<CaptionManager>(), "CaptionSpatialView should have a CaptionManager component.");
        }

        [Test]
        public void CaptionSpatialViewPrefab_HasSubtitleDistanceAndScaleDefaults()
        {
            var spatialPrefab = Resources.Load<GameObject>("Prefabs/UI/Spatial/CaptionSpatialView");
            Assert.IsNotNull(spatialPrefab);

            var manager = spatialPrefab.GetComponent<CaptionManager>();
            Assert.IsNotNull(manager);

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Assert.AreEqual(0.8f, (float)typeof(CaptionManager).GetField("_spatialDistance", flags).GetValue(manager), 0.001f);
            Assert.AreEqual(0.12f, (float)typeof(CaptionManager).GetField("_spatialVerticalOffset", flags).GetValue(manager), 0.001f);
            Assert.AreEqual(0.00045f, (float)typeof(CaptionManager).GetField("_spatialBaseScale", flags).GetValue(manager), 0.00001f);
            Assert.AreEqual(0.4f, (float)typeof(CaptionManager).GetField("_spatialMinDistance", flags).GetValue(manager), 0.001f);
            Assert.AreEqual(0.06f, (float)typeof(CaptionManager).GetField("_spatialOcclusionClearance", flags).GetValue(manager), 0.001f);
            Assert.AreEqual(0.00045f, spatialPrefab.transform.localScale.x, 0.00001f);
        }

        [Test]
        public void ComputeOcclusionSafeDistance_PullsInFrontOfLayer2SpatialMapAndRespectsMinDistance()
        {
            var wall = new GameObject("TestSpatialMapWall");
            try
            {
                wall.layer = 2; // Ignore Raycast (ARMeshManager chunks)
                var collider = wall.AddComponent<BoxCollider>();
                collider.size = new Vector3(4f, 4f, 0.02f);

                // Wall front face at z = 0.60 m -> pulled back by 0.06 m clearance to 0.54 m.
                wall.transform.position = new Vector3(0f, 0f, 0.61f);
                Physics.SyncTransforms();

                float pulledDist = CaptionManager.ComputeOcclusionSafeDistance(
                    Vector3.zero,
                    Vector3.forward,
                    Vector3.right,
                    nominalDistance: 0.8f,
                    halfPanelWidthAtNominal: 0.18f,
                    minDistance: 0.4f,
                    clearance: 0.06f,
                    occlusionLayerMask: 1 << 2);
                Assert.AreEqual(0.54f, pulledDist, 0.02f);

                // Wall front face at z = 0.30 m -> clamped to minDistance (0.40 m).
                wall.transform.position = new Vector3(0f, 0f, 0.31f);
                Physics.SyncTransforms();

                float clampedDist = CaptionManager.ComputeOcclusionSafeDistance(
                    Vector3.zero,
                    Vector3.forward,
                    Vector3.right,
                    nominalDistance: 0.8f,
                    halfPanelWidthAtNominal: 0.18f,
                    minDistance: 0.4f,
                    clearance: 0.06f,
                    occlusionLayerMask: 1 << 2);
                Assert.AreEqual(0.4f, clampedDist, 0.001f);

                // Wall far behind nominal distance -> returns nominalDistance (0.80 m).
                wall.transform.position = new Vector3(0f, 0f, 2.0f);
                Physics.SyncTransforms();

                float clearDist = CaptionManager.ComputeOcclusionSafeDistance(
                    Vector3.zero,
                    Vector3.forward,
                    Vector3.right,
                    nominalDistance: 0.8f,
                    halfPanelWidthAtNominal: 0.18f,
                    minDistance: 0.4f,
                    clearance: 0.06f,
                    occlusionLayerMask: 1 << 2);
                Assert.AreEqual(0.8f, clearDist, 0.001f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
            }
        }
    }
}
