using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LearningExperienceEngine;
using MirageXR;
using NUnit.Framework;
using ActivityDto = LearningExperienceEngine.DTOs.Activity;

namespace Tests
{
    public class TrainingDateInviteAndShareTests
    {
        [Test]
        public void CalendarDateHelper_GetMonthGridDays_Returns42DaysStartingMonday()
        {
            var days = CalendarDateHelper.GetMonthGridDays(2026, 12);
            Assert.AreEqual(42, days.Length);
            Assert.AreEqual(DayOfWeek.Monday, days[0].DayOfWeek);
            for (var i = 1; i < days.Length; i++)
            {
                Assert.AreEqual(days[i - 1].AddDays(1), days[i]);
            }
            Assert.IsTrue(days.Any(d => d.Year == 2026 && d.Month == 12 && d.Day == 1));
            Assert.IsTrue(days.Any(d => d.Year == 2026 && d.Month == 12 && d.Day == 31));
        }

        [Test]
        public void CalendarDateHelper_FindOverlappingActivities_DetectsWithinWindowAndExcludesSelf()
        {
            var targetId = Guid.NewGuid();
            var conflictId = Guid.NewGuid();
            var farId = Guid.NewGuid();
            var proposed = new DateTime(2026, 12, 22, 14, 0, 0, DateTimeKind.Utc);

            var list = new List<ActivityDto>
            {
                new ActivityDto { Id = targetId, Name = "Self", TrainingDate = proposed },
                new ActivityDto { Id = conflictId, Name = "Overlap", TrainingDate = proposed.AddMinutes(45) },
                new ActivityDto { Id = farId, Name = "Later", TrainingDate = proposed.AddMinutes(120) },
                new ActivityDto { Id = Guid.NewGuid(), Name = "Unscheduled", TrainingDate = null }
            };

            var overlaps = CalendarDateHelper.FindOverlappingActivities(proposed, targetId, list);
            Assert.AreEqual(1, overlaps.Count);
            Assert.AreEqual(conflictId, overlaps[0].Id);
        }

        [Test]
        public void CalendarDateHelper_SortActivities_TrainingDateDescendingWithUnscheduledLast()
        {
            var olderScheduled = new ActivityDto
            {
                Id = Guid.NewGuid(),
                Name = "OlderScheduled",
                TrainingDate = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc),
                CreationDate = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc)
            };
            var newerScheduled = new ActivityDto
            {
                Id = Guid.NewGuid(),
                Name = "NewerScheduled",
                TrainingDate = new DateTime(2026, 12, 25, 14, 0, 0, DateTimeKind.Utc),
                CreationDate = new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc)
            };
            var unscheduledNew = new ActivityDto
            {
                Id = Guid.NewGuid(),
                Name = "UnscheduledNew",
                TrainingDate = null,
                CreationDate = new DateTime(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc)
            };
            var unscheduledOld = new ActivityDto
            {
                Id = Guid.NewGuid(),
                Name = "UnscheduledOld",
                TrainingDate = null,
                CreationDate = new DateTime(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc)
            };

            var sorted = CalendarDateHelper.SortActivities(
                new[] { unscheduledOld, olderScheduled, unscheduledNew, newerScheduled },
                UserSettings.SortBy.TRAINING_DATE,
                _ => false,
                _ => false).ToList();

            Assert.AreEqual("NewerScheduled", sorted[0].Name);
            Assert.AreEqual("OlderScheduled", sorted[1].Name);
            Assert.AreEqual("UnscheduledNew", sorted[2].Name);
            Assert.AreEqual("UnscheduledOld", sorted[3].Name);
        }

        [Test]
        public void ActivityInviteFormatter_BuildsFolioLinkMessageIcsAndParseableQrPayload()
        {
            var activityId = Guid.NewGuid();
            var dt = new DateTime(2026, 12, 24, 15, 30, 0, DateTimeKind.Utc);
            var link = ActivityInviteFormatter.BuildFolioDeepLink(activityId);

            Assert.AreEqual("https://folio.wekit-ecs.com/proxy.html?activity=" + activityId, link);
            StringAssert.DoesNotContain("title=", link);
            StringAssert.DoesNotContain("description=", link);

            Assert.IsTrue(QRCodeActivityParser.TryParseActivityId(link, out var parsedId));
            Assert.AreEqual(activityId, parsedId);

            var msg = ActivityInviteFormatter.BuildInviteMessage(activityId, "Pump Repair", "Check seals & valves", "AB2C3D", dt);
            StringAssert.Contains("Activity: Pump Repair", msg);
            StringAssert.Contains("You are invited to an XR-embedded training about:", msg);
            StringAssert.Contains("Join link:", msg);
            StringAssert.Contains(link, msg);
            StringAssert.Contains("Invite code: AB2C3D", msg);
            StringAssert.Contains("quicklaunch QR code:", msg);
            StringAssert.DoesNotContain("(see attached PNG)", msg);

            var msgWithoutQr = ActivityInviteFormatter.BuildInviteMessage(activityId, "Pump Repair", "Check seals & valves", "AB2C3D", dt, includeQrCodeLine: false);
            StringAssert.DoesNotContain("quicklaunch QR code", msgWithoutQr);
            Assert.IsFalse(msgWithoutQr.EndsWith("\n") || msgWithoutQr.EndsWith("\r"));

            var ics = ActivityInviteFormatter.BuildIcsCalendarContent(activityId, "Pump Repair", "Check seals & valves", "AB2C3D", dt);
            StringAssert.Contains("BEGIN:VCALENDAR", ics);
            StringAssert.Contains("BEGIN:VEVENT", ics);
            StringAssert.Contains("SUMMARY:Activity: Pump Repair", ics);
            StringAssert.Contains("DTSTART:20261224T153000Z", ics);
            StringAssert.Contains("DTEND:20261224T163000Z", ics);
            StringAssert.Contains("Invite code: AB2C3D", ics);
            StringAssert.DoesNotContain("quicklaunch QR code", ics);
            StringAssert.DoesNotContain("PNG", ics);
            StringAssert.Contains($"URL:{link}", ics);
            StringAssert.Contains("END:VEVENT", ics);
            StringAssert.Contains("END:VCALENDAR", ics);
        }

        [Test]
        public void SharingManager_NativeShareBackendsExist_AndNativeSharePackageRemoved()
        {
            Assert.IsTrue(File.Exists("Packages/com.wekit-ecs.lib-lee/Runtime/Managers/SharingManager/SharingManager.cs"));
            Assert.IsTrue(File.Exists("Packages/com.wekit-ecs.lib-lee/Runtime/Utilities/Plugin/iOS/Share.mm"));
            Assert.IsTrue(File.Exists("Packages/com.wekit-ecs.lib-lee/Runtime/Utilities/Plugin/Android/Share.androidlib/src/com/wekit/liblee/share/Share.java"));
            Assert.IsTrue(File.Exists("Packages/com.wekit-ecs.lib-lee/Runtime/Utilities/Plugin/Android/Share.androidlib/src/com/wekit/liblee/share/ShareContentProvider.java"));
            Assert.IsTrue(File.Exists("Packages/com.wekit-ecs.lib-lee/Runtime/Utilities/Plugin/VisionOS/ShareBridge.swift"));
            Assert.IsTrue(File.Exists("Packages/com.wekit-ecs.lib-lee/Runtime/Utilities/Plugin/VisionOS/SwiftAppSupport/ShareInjectedScene.swift"));

            Assert.IsFalse(File.ReadAllText("Packages/manifest.json").Contains("com.yasirkula.nativeshare"));
            Assert.IsFalse(File.ReadAllText("Assets/MirageXR/MirageXR.asmdef").Contains("NativeShare.Runtime"));
        }

        [Test]
        public void PopupPrefabs_ExistAndReferenceExpectedScripts()
        {
            var expected = new (string Path, string ScriptGuid, string[] RequiredFields)[]
            {
                (
                    "Assets/MirageXR/Design/MobileUI/Prefabs/DateTimePicker_v2.prefab",
                    "389122ccb11245af8e3f296cef7d85b6",
                    new[] { "_btnClose", "_dayGridContainer", "_dayButtonTemplate", "_btnApply", "_btnClear" }
                ),
                (
                    "Assets/MirageXR/Design/MobileUI/Prefabs/ActivitySharePopup_v2.prefab",
                    "bb3723b55c2540a6828902842a4292cf",
                    new[] { "_btnClose", "_imgQrCode", "_inputRecipientEmail", "_btnShareWhatsApp", "_btnSendEmailInvite", "_btnCopyInviteCode" }
                ),
                (
                    "Assets/MirageXR/Prefabs/SpatialScreens/Popups/DateTimePicker_Spatial.prefab",
                    "852a2b4b832f4aaa9ee1b2e352575447",
                    new[] { "_btnClose", "_dayGridContainer", "_dayButtonTemplate", "_btnApply", "_btnClear" }
                ),
                (
                    "Assets/MirageXR/Prefabs/SpatialScreens/Popups/ActivitySharePopup_Spatial.prefab",
                    "6b6eba83837f4236b7eb1fd2d7ff5e0b",
                    new[] { "_btnClose", "_imgQrCode", "_inputRecipientEmail", "_btnShareWhatsApp", "_btnSendEmailInvite", "_btnCopyInviteCode" }
                ),
            };

            foreach (var (path, scriptGuid, requiredFields) in expected)
            {
                Assert.IsTrue(File.Exists(path), $"Missing prefab: {path}");
                Assert.IsTrue(File.Exists(path + ".meta"), $"Missing prefab meta: {path}.meta");
                var content = File.ReadAllText(path);
                StringAssert.Contains(scriptGuid, content, $"Prefab {path} does not reference expected script GUID {scriptGuid}");
                foreach (var field in requiredFields)
                {
                    StringAssert.DoesNotContain($"{field}: {{fileID: 0}}", content, $"Prefab {path} has unassigned field {field}");
                }
            }

            // Verify Icon_share.png is used on both Spatial and Mobile share header buttons.
            StringAssert.Contains("65e93fedf2bfab8429c72d5cdb57d7c7", File.ReadAllText("Assets/MirageXR/Utility.UiKit/Prefabs/UI_KIT_Spatial/Screens/NewActivityScreen_Spatial.prefab"));
            StringAssert.Contains("65e93fedf2bfab8429c72d5cdb57d7c7", File.ReadAllText("Assets/MirageXR/Design/MobileUI/Prefabs/Steps.prefab"));

            // Verify host prefabs wire the 4 real popup prefabs.
            var viewSpatial = File.ReadAllText("Assets/MirageXR/Prefabs/ViewSpatial.prefab");
            StringAssert.Contains("a055387268b9465bb9e172c3ddac99f4", viewSpatial);
            StringAssert.Contains("28d717cff03842b1b90e78e8b004e693", viewSpatial);
            var stepsPrefab = File.ReadAllText("Assets/MirageXR/Design/MobileUI/Prefabs/Steps.prefab");
            StringAssert.Contains("4e67e348ae08481597ce249941552b3e", stepsPrefab);
            StringAssert.Contains("1b6a54a2eb9c43a2a54fc14f4ab62d10", stepsPrefab);

            // Verify procedural fallback UI builders were removed.
            StringAssert.DoesNotContain("EnsureUiBuilt", File.ReadAllText("Assets/MirageXR/Scripts/UI/NewUI/ActivitySharePopupView.cs"));
            StringAssert.DoesNotContain("EnsureUiBuilt", File.ReadAllText("Assets/MirageXR/Scripts/UI/NewUI/DateTimePickerView.cs"));
        }
    }
}
