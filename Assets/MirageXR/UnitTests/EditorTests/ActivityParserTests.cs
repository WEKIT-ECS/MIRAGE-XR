using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Tests
{
    public class ActivityParserTests
    {
        private string _tempDir;

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                try
                {
                    Directory.Delete(_tempDir, true);
                }
                catch (IOException)
                {
                    // best effort cleanup
                }
            }
            _tempDir = null;
        }

        [Test]
        public void BundledActivityJson_DeserializesNonEmptyRequiredFields()
        {
            var asset = Resources.Load<TextAsset>("calibrationTest-activity");
            Assert.IsNotNull(asset, "Expected bundled fixture calibrationTest-activity.json in Resources.");

            var activity = JsonUtility.FromJson<LearningExperienceEngine.Activity>(asset.text);
            Assert.IsNotNull(activity);
            Assert.IsNotEmpty(activity.id);
            Assert.IsNotEmpty(activity.name);
            Assert.IsNotEmpty(activity.start);
            Assert.IsNotEmpty(activity.workplace);
            Assert.IsNotNull(activity.actions);
            Assert.IsNotEmpty(activity.actions);
        }

        [Test]
        public void BundledWorkplaceJson_ExistsAndDeserializesPlaces()
        {
            var asset = Resources.Load<TextAsset>("calibrationTest-workplace");
            Assert.IsNotNull(asset, "Expected bundled fixture calibrationTest-workplace.json in Resources.");

            var workplace = JsonUtility.FromJson<LearningExperienceEngine.Workplace>(asset.text);
            Assert.IsNotNull(workplace);
            Assert.IsNotEmpty(workplace.id);
            Assert.IsNotNull(workplace.places);
            Assert.IsNotEmpty(workplace.places);
        }

        [Test]
        public void ActivityAndWorkplaceFiles_InTempDirectory_RoundTripAndPairCorrectly()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "MirageXR-ActivityParserTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            const string activityId = "test-activity-123";
            var activityJson = JsonUtility.ToJson(new LearningExperienceEngine.Activity
            {
                id = activityId,
                name = "Temp Test Activity",
                start = "TS-001",
                workplace = $"{activityId}_workplace.json"
            });
            var workplaceJson = JsonUtility.ToJson(new LearningExperienceEngine.Workplace
            {
                id = $"{activityId}_workplace.json",
                name = "Temp Test Workplace"
            });

            var activityPath = Path.Combine(_tempDir, $"{activityId}_activity.json");
            var workplacePath = Path.Combine(_tempDir, $"{activityId}_workplace.json");
            File.WriteAllText(activityPath, activityJson);
            File.WriteAllText(workplacePath, workplaceJson);

            var loadedActivity = JsonUtility.FromJson<LearningExperienceEngine.Activity>(File.ReadAllText(activityPath));
            Assert.IsNotNull(loadedActivity);
            Assert.AreEqual(activityId, loadedActivity.id);
            Assert.AreEqual("Temp Test Activity", loadedActivity.name);
            Assert.AreEqual("TS-001", loadedActivity.start);
            Assert.AreEqual($"{activityId}_workplace.json", loadedActivity.workplace);

            var pairedWorkplacePath = Path.Combine(_tempDir, $"{loadedActivity.id}_workplace.json");
            Assert.IsTrue(File.Exists(pairedWorkplacePath));

            var loadedWorkplace = JsonUtility.FromJson<LearningExperienceEngine.Workplace>(File.ReadAllText(pairedWorkplacePath));
            Assert.IsNotNull(loadedWorkplace);
            Assert.AreEqual($"{activityId}_workplace.json", loadedWorkplace.id);
            Assert.AreEqual("Temp Test Workplace", loadedWorkplace.name);
        }
    }
}
