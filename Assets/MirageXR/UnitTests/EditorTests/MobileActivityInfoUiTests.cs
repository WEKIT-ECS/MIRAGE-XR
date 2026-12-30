using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using MirageXR;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Tests
{
    public class MobileActivityInfoUiTests
    {
        private const string StepsPrefabPath = "Assets/MirageXR/Design/MobileUI/Prefabs/Steps.prefab";
        private const string ActivityViewPrefabPath = "Assets/MirageXR/Design/MobileUI/Prefabs/ActivityView.prefab";
        private const string SharePopupPrefabPath = "Assets/MirageXR/Design/MobileUI/Prefabs/ActivitySharePopup_v2.prefab";
        private const string GrantItemPrefabPath = "Assets/MirageXR/Design/MobileUI/Prefabs/GrantAccessItem_Mobile.prefab";
        private const string GrantPopupPrefabPath = "Assets/MirageXR/Design/MobileUI/Prefabs/GrantAccessPopup_v2.prefab";
        private const string SpatialSettingsCodePath = "Assets/MirageXR/Player/Scripts/Spatial/Popups/ActivitySettingsSpatialView.cs";

        [Test]
        public void Prefabs_HaveNoDuplicateFileIdsOrMissingInternalRefs()
        {
            foreach (var path in new[]
            {
                StepsPrefabPath,
                ActivityViewPrefabPath,
                SharePopupPrefabPath,
                GrantItemPrefabPath,
                GrantPopupPrefabPath,
            })
            {
                Assert.IsTrue(File.Exists(path), $"Missing prefab: {path}");
                Assert.IsTrue(File.Exists(path + ".meta"), $"Missing meta file: {path}.meta");

                var text = File.ReadAllText(path);
                var ids = Regex.Matches(text, @"^--- !u!\d+ &(\d+)", RegexOptions.Multiline)
                    .Cast<Match>()
                    .Select(m => m.Groups[1].Value)
                    .ToList();

                var duplicates = ids.GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                Assert.IsEmpty(duplicates, $"Duplicate fileIDs in {path}: {string.Join(", ", duplicates)}");

                var idSet = new HashSet<string>(ids);
                var refs = Regex.Matches(text, @"\{fileID: (\d+)\}")
                    .Cast<Match>()
                    .Select(m => m.Groups[1].Value)
                    .Distinct()
                    .Where(r => r != "0" && !idSet.Contains(r))
                    .ToList();
                Assert.IsEmpty(refs, $"Missing internal fileID references in {path}: {string.Join(", ", refs)}");
            }
        }

        [Test]
        public void StepsPrefab_HasTabOrderInfoStepsSettings_AndAllNewFieldsWired()
        {
            var steps = File.ReadAllText(StepsPrefabPath);

            Assert.IsTrue(Regex.IsMatch(steps, @"target: \{fileID: 3473563541690000338,[\s\S]*?propertyPath: m_text\s*value: Info"),
                "First tab must be labeled Info");
            Assert.IsTrue(Regex.IsMatch(steps, @"target: \{fileID: 5192944821794210635,[\s\S]*?propertyPath: m_text\s*value: Steps"),
                "Second tab must be labeled Steps");
            Assert.IsTrue(Regex.IsMatch(steps, @"target: \{fileID: 7995084948633102639,[\s\S]*?propertyPath: m_text\s*value: Settings"),
                "Third tab must be labeled Settings");

            var requiredFields = new[]
            {
                "_editModeInfoRoot",
                "_inputFieldActivityName",
                "_inputFieldActivityDescription",
                "_descriptionInputLayoutElement",
                "_btnToggleTitleDesc",
                "_chevronTitleDesc",
                "_bodyTitleDesc",
                "_txtEditTrainingDate",
                "_btnEditTrainingDate",
                "_cardPublication",
                "_txtPublicationStatus",
                "_switchPublished",
                "_togglePublished",
                "_btnToggleTags",
                "_bodyTags",
                "_inputFieldActivityTags",
                "_btnToggleLicense",
                "_bodyLicense",
                "_txtEditLicenseSummary",
                "_switchLicenseBY",
                "_switchLicenseSA",
                "_switchLicenseNC",
                "_switchLicenseND",
                "_cardVisibility",
                "_btnToggleVisibility",
                "_bodyVisibility",
                "_txtVisibilityValue",
                "_toggleVisPrivate",
                "_toggleVisProtected",
                "_toggleVisUnlisted",
                "_toggleVisPublic",
                "_btnToggleScope",
                "_bodyScope",
                "_inputFieldCustomerScope",
                "_cardAccessManagement",
                "_btnToggleAccess",
                "_bodyAccess",
                "_txtNoGrants",
                "_grantsListCard",
                "_grantsContainer",
                "_btnOpenGrantAccess",
                "_grantItemPrefab",
                "_grantAccessPopupPrefab",
                "_viewModeInfoRoot",
                "_txtViewActivityTitle",
                "_viewThumbnailContainer",
                "_imgViewThumbnail",
                "_btnCollapseViewInfo",
                "_viewInfoBody",
                "_txtViewActivityDescription",
                "_txtViewLicenseSummary",
                "_viewColCreator",
                "_txtViewCreator",
                "_txtViewTrainingDate",
                "_btnStartActivity",
                "_txtStartStopLabel",
                "_imgStartStopIcon",
                "_spritePlayIcon",
                "_spriteStopIcon",
                "_viewModeStepsContainer",
                "_cardActivityActions",
                "_rowDuplicateActivity",
                "_btnDuplicate",
                "_activityActionsDivider",
                "_rowDeleteActivity",
                "_btnDeleteActivity",
                "_btnThumbnail",
                "_imgThumbnail",
                "_defaultThumbnail",
            };

            foreach (var field in requiredFields)
            {
                StringAssert.Contains($"{field}: {{fileID: ", steps, $"Steps.prefab missing field {field}");
                StringAssert.DoesNotContain($"{field}: {{fileID: 0}}", steps, $"Steps.prefab has unassigned field {field}");
            }

            // Legacy inline controls must be removed from Steps.prefab.
            StringAssert.DoesNotContain("QRCodeContainer", steps);
            StringAssert.DoesNotContain("PanelAddGrant", steps);
            StringAssert.DoesNotContain("DropdownVisibility", steps);
            StringAssert.DoesNotContain("DropdownPublicationStatus", steps);
            StringAssert.DoesNotContain("DuplicateRow", steps);

            // Toggle references must match Info=First (7959459148325037110) and Steps=Second (4044832904004621217).
            StringAssert.Contains("_toggleInfo: {fileID: 7959459148325037110}", steps);
            StringAssert.Contains("_toggleSteps: {fileID: 4044832904004621217}", steps);

            // GrantAccess prefab references must point to the actual MonoBehaviour components, not VLG/Image.
            StringAssert.Contains("_grantItemPrefab: {fileID: 911000046, guid: 4d8f2a9c6e1b4d709a3c5e2f8b1d4001, type: 3}", steps);
            StringAssert.Contains("_grantAccessPopupPrefab: {fileID: 912000201, guid: 4d8f2a9c6e1b4d709a3c5e2f8b1d4002, type: 3}", steps);

            // Input fields must use the real TMP_InputField script GUID and activate immediately on select.
            StringAssert.DoesNotContain("2da0c512f12947e489f739169773d4ca", steps);
            Assert.AreEqual(4, Regex.Matches(steps, @"guid: 2da0c512f12947e489f739169773d7ca").Count);
            StringAssert.DoesNotContain("m_ShouldActivateOnSelect: 0", steps);
            var grantPopup = File.ReadAllText(GrantPopupPrefabPath);
            StringAssert.DoesNotContain("2da0c512f12947e489f739169773d4ca", grantPopup);
            Assert.AreEqual(1, Regex.Matches(grantPopup, @"guid: 2da0c512f12947e489f739169773d7ca").Count);
            StringAssert.DoesNotContain("m_ShouldActivateOnSelect: 0", grantPopup);
            StringAssert.Contains("--- !u!114 &911000046", File.ReadAllText(GrantItemPrefabPath));
            StringAssert.Contains("--- !u!114 &912000201", grantPopup);
        }

        [Test]
        public void ActivityViewPrefab_PointsToggleStepsToSecondTab()
        {
            var av = File.ReadAllText(ActivityViewPrefabPath);
            StringAssert.Contains("m_CorrespondingSourceObject: {fileID: 4044832904004621217, guid: 5b0ba590e1ce62f489258ada7b769e87", av);
            StringAssert.Contains("m_CorrespondingSourceObject: {fileID: 1707416028901310053, guid: 5b0ba590e1ce62f489258ada7b769e87", av);
        }

        [Test]
        public void SharePopupPrefab_WiresQrZoomOverlayAndBackToActivityButton()
        {
            var share = File.ReadAllText(SharePopupPrefabPath);
            foreach (var field in new[] { "_btnZoomQr", "_qrZoomOverlay", "_imgZoomedQrCode", "_btnCloseQrZoom", "_txtZoomTitle" })
            {
                StringAssert.Contains($"{field}: {{fileID: ", share, $"Missing {field} in ActivitySharePopup_v2.prefab");
                StringAssert.DoesNotContain($"{field}: {{fileID: 0}}", share, $"Unassigned {field} in ActivitySharePopup_v2.prefab");
            }
            StringAssert.Contains("m_text: Back to activity", share);
            StringAssert.Contains("QrZoomOverlay", share);
        }

        [Test]
        public void GrantAccessPopup_BackdropIsSiblingBehindSheetCard()
        {
            var grantPopup = File.ReadAllText(GrantPopupPrefabPath);
            // Root must only keep RectTransform + GrantAccessMobileView so clicks inside SheetCard cannot bubble to _btnBackdrop.
            Assert.IsTrue(Regex.IsMatch(grantPopup, @"--- !u!1 &912000000\s+GameObject:[\s\S]*?m_Component:\s+- component: \{fileID: 912000001\}\s+- component: \{fileID: 912000201\}\s+m_Layer: 5"),
                "GrantAccessPopup_v2 root should only hold RectTransform and GrantAccessMobileView");
            Assert.IsTrue(Regex.IsMatch(grantPopup, @"--- !u!224 &912000001\s+RectTransform:[\s\S]*?m_Children:\s+- \{fileID: 912000211\}\s+- \{fileID: 912000006\}"),
                "Backdrop RectTransform must be placed before SheetCard under root");
            Assert.IsTrue(Regex.IsMatch(grantPopup, @"--- !u!1 &912000210\s+GameObject:[\s\S]*?m_Component:\s+- component: \{fileID: 912000211\}\s+- component: \{fileID: 912000002\}\s+- component: \{fileID: 912000003\}\s+- component: \{fileID: 912000004\}\s+m_Layer: 5\s+m_Name: Backdrop"),
                "Sibling Backdrop GameObject must own CanvasRenderer, Image, and Button");
            foreach (var compId in new[] { "912000002", "912000003", "912000004" })
            {
                Assert.IsTrue(Regex.IsMatch(grantPopup, $@"--- !u!\d+ &{compId}\s+[\s\S]*?m_GameObject: \{{fileID: 912000210\}}"),
                    $"Component {compId} must belong to Backdrop (912000210)");
            }
            Assert.IsTrue(Regex.IsMatch(grantPopup, @"--- !u!114 &912000008\s+MonoBehaviour:[\s\S]*?m_RaycastTarget: 1"),
                "SheetCard background Image must block raycasts");
        }

        [Test]
        public void GrantAccessMobileView_ValidatesInputsAndBuildsPrivileges()
        {
            Assert.IsFalse(GrantAccessMobileView.CanSubmitGrant("", true, false, false, false));
            Assert.IsFalse(GrantAccessMobileView.CanSubmitGrant("   ", true, true, true, true));
            Assert.IsFalse(GrantAccessMobileView.CanSubmitGrant("alice@example.com", false, false, false, false));
            Assert.IsTrue(GrantAccessMobileView.CanSubmitGrant("alice@example.com", true, false, false, false));
            Assert.IsTrue(GrantAccessMobileView.CanSubmitGrant("EDARA-managers", false, true, false, true));

            CollectionAssert.AreEqual(
                new[] { "read", "update", "duplicate", "delete" },
                GrantAccessMobileView.BuildPrivilegesList(true, true, true, true));
            CollectionAssert.AreEqual(
                new[] { "read", "duplicate" },
                GrantAccessMobileView.BuildPrivilegesList(true, false, true, false));
        }

        [Test]
        public void SpatialSettings_EnforcesSaNdExclusivityAndDeleteAccessConfirmation()
        {
            var spatial = File.ReadAllText(SpatialSettingsCodePath);
            StringAssert.Contains("lic.NoDerivatives = false;", spatial);
            StringAssert.Contains("lic.ShareAlike = false;", spatial);
            StringAssert.Contains("_toggleLicND?.SetIsOnWithoutNotify(false);", spatial);
            StringAssert.Contains("_toggleLicSA?.SetIsOnWithoutNotify(false);", spatial);
            StringAssert.Contains("\"Delete access\"", spatial);
            StringAssert.Contains("RemoveGrantConfirmed(index)", spatial);
        }

        [Test]
        public void StepsListView_GatesActivityActionsCardToEditModeOnly()
        {
            var code = File.ReadAllText("Assets/MirageXR/Scripts/UI/NewUI/StepsListView_v2.cs");
            StringAssert.Contains("bool showDup = isEditor && _activity != null && CanDuplicate();", code);
            StringAssert.Contains("bool showDel = isEditor && _activity != null && CanDelete();", code);
            StringAssert.Contains("\"Delete access\"", code);
            StringAssert.Contains("\"Delete activity\"", code);
            StringAssert.Contains("UpdateDescriptionInputHeight()", code);
        }

        [Test]
        public void StepsListView_IsShowingStepsContext_StaysTrueWhenViewModeInfoIsHiddenDuringMinimize()
        {
            var rootGo = new GameObject("StepsListViewTestRoot");
            var infoGo = new GameObject("Info");
            var stepsGo = new GameObject("Steps");
            var calibrationGo = new GameObject("Calibration");
            var toggleInfoGo = new GameObject("ToggleInfo", typeof(Toggle));
            var toggleStepsGo = new GameObject("ToggleSteps", typeof(Toggle));
            var toggleCalibrationGo = new GameObject("ToggleCalibration", typeof(Toggle));

            try
            {
                var view = rootGo.AddComponent<StepsListView_v2>();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(StepsListView_v2);

                var toggleInfo = toggleInfoGo.GetComponent<Toggle>();
                var toggleSteps = toggleStepsGo.GetComponent<Toggle>();
                var toggleCalibration = toggleCalibrationGo.GetComponent<Toggle>();

                type.GetField("_info", flags)?.SetValue(view, infoGo);
                type.GetField("_steps", flags)?.SetValue(view, stepsGo);
                type.GetField("_calibration", flags)?.SetValue(view, calibrationGo);
                type.GetField("_toggleInfo", flags)?.SetValue(view, toggleInfo);
                type.GetField("_toggleSteps", flags)?.SetValue(view, toggleSteps);
                type.GetField("_toggleCalibration", flags)?.SetValue(view, toggleCalibration);

                // In EditMode tests RootObject.Instance is null, so _isEditorMode evaluates to false (View Mode).
                toggleInfo.SetIsOnWithoutNotify(true);
                toggleSteps.SetIsOnWithoutNotify(false);
                toggleCalibration.SetIsOnWithoutNotify(false);
                infoGo.SetActive(true);
                Assert.IsTrue(view.IsShowingStepsContext);

                view.SetVerticalStepsVisible(false);
                Assert.IsFalse(infoGo.activeSelf);
                Assert.IsTrue(view.IsShowingStepsContext, "IsShowingStepsContext must stay true while Info is temporarily hidden during minimize.");

                view.SetVerticalStepsVisible(true);
                Assert.IsTrue(infoGo.activeSelf);

                toggleInfo.SetIsOnWithoutNotify(false);
                toggleCalibration.SetIsOnWithoutNotify(true);
                Assert.IsFalse(view.IsShowingStepsContext, "IsShowingStepsContext must be false on Settings tab.");
            }
            finally
            {
                Object.DestroyImmediate(toggleCalibrationGo);
                Object.DestroyImmediate(toggleStepsGo);
                Object.DestroyImmediate(toggleInfoGo);
                Object.DestroyImmediate(calibrationGo);
                Object.DestroyImmediate(stepsGo);
                Object.DestroyImmediate(infoGo);
                Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void ActivityView_CancelsStaleScrollCoroutineAndRestoresFullUiOnMaximize()
        {
            var activityViewCode = File.ReadAllText("Assets/MirageXR/Scripts/UI/NewUI/ActivityView_v2.cs");
            StringAssert.Contains("_horizontalScrollCoroutine", activityViewCode);
            StringAssert.Contains("StopCoroutine(_horizontalScrollCoroutine);", activityViewCode);
            StringAssert.Contains("_panel.DOKill();", activityViewCode);
            StringAssert.Contains("needsRestore", activityViewCode);
            StringAssert.Contains("_stepsListView.SetVerticalStepsVisible(!value);", activityViewCode);

            var stepsViewCode = File.ReadAllText("Assets/MirageXR/Scripts/UI/NewUI/StepsListView_v2.cs");
            var moveVerticalStart = stepsViewCode.IndexOf("public void MoveStepsToVerticalScroll()");
            Assert.GreaterOrEqual(moveVerticalStart, 0, "MoveStepsToVerticalScroll method not found.");
            var moveVerticalBody = stepsViewCode.Substring(moveVerticalStart);
            StringAssert.Contains("RebuildInfoLayout();", moveVerticalBody);
        }

        [Test]
        public void GlobalSystemFontPrefabs_HaveAssignedSharedMaterial()
        {
            var prefabs = new[]
            {
                StepsPrefabPath,
                "Assets/MirageXR/Design/MobileUI/Prefabs/DateTimePicker_v2.prefab",
                SharePopupPrefabPath,
                GrantPopupPrefabPath,
                GrantItemPrefabPath,
                "Assets/MirageXR/Prefabs/SpatialScreens/Popups/DateTimePicker_Spatial.prefab",
                "Assets/MirageXR/Prefabs/SpatialScreens/Popups/ActivitySharePopup_Spatial.prefab",
            };

            const string nullSharedMatPattern = @"m_fontAsset: \{fileID: 11400000, guid: f0a1b2c3d4e567890123456789abcdef, type: 2\}\s*\n\s*m_sharedMaterial: \{fileID: 0\}";
            const string validSharedMat = "m_sharedMaterial: {fileID: -7513635526780209487, guid: f0a1b2c3d4e567890123456789abcdef, type: 2}";

            foreach (var path in prefabs)
            {
                Assert.IsTrue(File.Exists(path), $"Missing prefab: {path}");
                var text = File.ReadAllText(path);
                Assert.AreEqual(0, Regex.Matches(text, nullSharedMatPattern).Count,
                    $"Found GlobalSystemFont with null m_sharedMaterial in {path}");
                StringAssert.Contains(validSharedMat, text,
                    $"Expected GlobalSystemFont material sub-asset reference in {path}");
            }
        }

        [Test]
        public void StepsListView_UpdateDescriptionInputHeight_DoesNotThrowWhenInactiveOrMissingMaterial()
        {
            var rootGo = new GameObject("StepsListViewDescTestRoot");
            var containerGo = new GameObject("InactiveContainer");
            var inputGo = new GameObject("DescriptionInput", typeof(RectTransform), typeof(TMP_InputField), typeof(LayoutElement));
            var textGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));

            try
            {
                containerGo.SetActive(false);
                inputGo.transform.SetParent(containerGo.transform, false);
                textGo.transform.SetParent(inputGo.transform, false);

                var input = inputGo.GetComponent<TMP_InputField>();
                var text = textGo.GetComponent<TextMeshProUGUI>();
                var layout = inputGo.GetComponent<LayoutElement>();
                input.textComponent = text;
                text.font = null;
                text.fontSharedMaterial = null;
                input.SetTextWithoutNotify("Test description\nLine 2");

                var view = rootGo.AddComponent<StepsListView_v2>();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(StepsListView_v2);
                type.GetField("_inputFieldActivityDescription", flags)?.SetValue(view, input);
                type.GetField("_descriptionInputLayoutElement", flags)?.SetValue(view, layout);

                var updateHeight = type.GetMethod("UpdateDescriptionInputHeight", flags);
                Assert.NotNull(updateHeight, "UpdateDescriptionInputHeight method not found.");

                // Inactive container path
                Assert.DoesNotThrow(() => updateHeight.Invoke(view, null));

                // Active container with null font / shared material path
                containerGo.SetActive(true);
                Assert.DoesNotThrow(() => updateHeight.Invoke(view, null));
            }
            finally
            {
                Object.DestroyImmediate(textGo);
                Object.DestroyImmediate(inputGo);
                Object.DestroyImmediate(containerGo);
                Object.DestroyImmediate(rootGo);
            }
        }
    }
}
