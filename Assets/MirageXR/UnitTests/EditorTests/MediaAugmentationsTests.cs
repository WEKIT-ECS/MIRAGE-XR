using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using LearningExperienceEngine.DataModel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MirageXR.UnitTests
{
    public class MediaAugmentationsTests
    {
        [Test]
        public void PerspectivePlacementUtility_Landscape60Fov_ComputesExactPlaneDimensions()
        {
            var pose = new PerspectivePlacementUtility.CapturePose(
                new Vector3(0f, 1.5f, 0f),
                Quaternion.identity,
                60f,
                isValid: true);

            var loc = PerspectivePlacementUtility.ComputeLocalLocation(pose, 16f / 9f, null, planeDistance: 2f);

            var expectedHeight = 2f * 2f * Mathf.Tan(30f * Mathf.Deg2Rad);
            var expectedWidth = expectedHeight * (16f / 9f);

            Assert.AreEqual(0f, loc.Position.x, 1e-4f);
            Assert.AreEqual(1.5f, loc.Position.y, 1e-4f);
            Assert.AreEqual(2f, loc.Position.z, 1e-4f);
            Assert.AreEqual(expectedWidth, loc.Scale.x, 1e-4f);
            Assert.AreEqual(expectedHeight, loc.Scale.y, 1e-4f);
            Assert.AreEqual(PerspectivePlacementUtility.ContentDepthScale, loc.Scale.z, 1e-4f);
        }

        [Test]
        public void PerspectivePlacementUtility_RotatedScaledParentStep_TransformsCorrectly()
        {
            var parentGo = new GameObject("StepParent");
            try
            {
                parentGo.transform.position = new Vector3(1f, 0f, 0f);
                parentGo.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                parentGo.transform.localScale = new Vector3(2f, 2f, 2f);

                var pose = new PerspectivePlacementUtility.CapturePose(
                    new Vector3(1f, 0f, 0f),
                    Quaternion.Euler(0f, 90f, 0f),
                    90f,
                    isValid: true);

                var loc = PerspectivePlacementUtility.ComputeLocalLocation(pose, 1f, parentGo.transform, planeDistance: 1f);

                // In parent local space (scale 2), 1m forward becomes 0.5 local Z
                Assert.AreEqual(0f, loc.Position.x, 1e-4f);
                Assert.AreEqual(0f, loc.Position.y, 1e-4f);
                Assert.AreEqual(0.5f, loc.Position.z, 1e-4f);
                // 90 deg vFov at d=1m => world height=2m, divided by parent scale 2 => local scale 1
                Assert.AreEqual(1f, loc.Scale.x, 1e-4f);
                Assert.AreEqual(1f, loc.Scale.y, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(parentGo);
            }
        }

        [Test]
        public void VideoCaptionScheduler_SplitsLongTextAndMapsTime()
        {
            var text = "First sentence is short. Second sentence explains the calibration procedure clearly. Third sentence wraps up the demonstration step.";
            var scheduler = new VideoCaptionScheduler(text, totalDurationSeconds: 12.0, maxCharsPerChunk: 60);

            Assert.GreaterOrEqual(scheduler.Cues.Count, 2);
            Assert.AreEqual(0, scheduler.GetCueIndexAtTime(0.0));
            Assert.AreEqual(scheduler.Cues.Count - 1, scheduler.GetCueIndexAtTime(11.9));
        }

        [Test]
        public void VideoCaptionScheduler_EmptyText_ProducesNoCues()
        {
            var scheduler = new VideoCaptionScheduler("   ", totalDurationSeconds: 10.0);
            Assert.AreEqual(0, scheduler.Cues.Count);
            Assert.AreEqual(-1, scheduler.GetCueIndexAtTime(2.0));
        }

        [Test]
        public void Registries_ContainVideoAndPostIt_AndNoDuplicateViewOverride()
        {
            var bundleText = File.ReadAllText("Assets/MirageXR/Resources/MirageXRAssetsBundle.asset");
            Assert.IsTrue(bundleText.Contains("ContentType: 2"), "MirageXRAssetsBundle missing Video (2)");
            Assert.IsTrue(bundleText.Contains("ContentType: 13"), "MirageXRAssetsBundle missing PostIt (13)");

            var viewText = File.ReadAllText("Assets/MirageXR/Design/MobileUI/Prefabs/View.prefab");
            Assert.IsFalse(viewText.Contains("'_editors.Array.data[4]'"), "View.prefab still overrides AudioEditor at _editors[4]");
            Assert.IsTrue(viewText.Contains("value: Post-It"), "View.prefab missing Post-It icon entry");

            var viewSpatialText = File.ReadAllText("Assets/MirageXR/Prefabs/ViewSpatial.prefab");
            Assert.IsTrue(viewSpatialText.Contains("ContentType: 13"), "ViewSpatial.prefab missing PostIt (13)");
            Assert.IsTrue(viewSpatialText.Contains("ContentType: 2"), "ViewSpatial.prefab missing Video (2)");
        }

        [Test]
        public void SpatialEditorTitles_MatchExpectedNames()
        {
            var imagePrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Image/Editors/Spatial/ImageEditorSpatial_v2.prefab");
            Assert.IsTrue(imagePrefab.Contains("value: Image"), "ImageEditorSpatial_v2.prefab missing 'Image' title");
            Assert.IsFalse(imagePrefab.Contains("propertyPath: m_text\n      value: Label"), "ImageEditorSpatial_v2.prefab still has 'Label' m_text");

            var labelPrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Label/Editors/Spatial/LabelEditor.prefab");
            Assert.IsTrue(labelPrefab.Contains("value: Label"), "LabelEditor.prefab missing 'Label' title");
        }

        [Test]
        public void DeadLegacyFiles_AreDeleted()
        {
            Assert.IsFalse(Directory.Exists("Assets/MirageXR/Common/Models"));
            Assert.IsFalse(Directory.Exists("Assets/MirageXR/ContentTypes/Video/Editors/HoloLens"));
            Assert.IsFalse(Directory.Exists("Assets/MirageXR/ContentTypes/Image/Editors/HoloLens"));
            Assert.IsFalse(Directory.Exists("Assets/MirageXR/ContentTypes/Label/Editors/HoloLens"));
            Assert.IsFalse(File.Exists("Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditor.prefab"));
            Assert.IsFalse(File.Exists("Assets/MirageXR/ContentTypes/Image/CropHandeler.cs"));
            Assert.IsFalse(File.Exists("Assets/MirageXR/ContentTypes/Image/StaticImageViewer.cs"));
            Assert.IsFalse(File.Exists("Assets/MirageXR/ContentTypes/Label/Label.cs"));
        }

        [Test]
        public void VideoEditorSpatial_HasNoFloatingVideoViewer()
        {
            var text = File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatial.prefab");
            Assert.IsFalse(text.Contains("bc49b07160881264a89ead13174eace6"), "VideoEditorSpatial.prefab still references FloatingVideoViewer");
        }

        [Test]
        public void PostItEditorView_TryToGetArguments_SetsContentAndUpdateFlag()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var contentField = typeof(PopupEditorBase).GetField("Content", flags);
            var isUpdateField = typeof(PopupEditorBase).GetField("IsContentUpdate", flags);
            Assert.NotNull(contentField);
            Assert.NotNull(isUpdateField);

            var postIt = new Content<PostItContentData>
            {
                Id = Guid.NewGuid(),
                Type = ContentType.PostIt,
                ContentData = new PostItContentData { Text = "Existing note" }
            };

            (Content content, bool isUpdate) InvokeTryToGetArguments(params object[] args)
            {
                var go = new GameObject("PostItEditorTest");
                try
                {
                    var editor = go.AddComponent<PostItEditorView>();
                    var method = editor.GetType().GetMethod("TryToGetArguments", flags);
                    Assert.NotNull(method);
                    var result = (bool)method.Invoke(editor, new object[] { args });
                    Assert.IsTrue(result);
                    return ((Content)contentField.GetValue(editor), (bool)isUpdateField.GetValue(editor));
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }

            var oneArg = InvokeTryToGetArguments(postIt);
            Assert.AreSame(postIt, oneArg.content);
            Assert.IsTrue(oneArg.isUpdate);

            // Matches ContentListItem_v2.EditContent(): PopupsViewer.Instance.Show(editor, _parentView.currentStep, _content)
            var twoArgs = InvokeTryToGetArguments(null, postIt);
            Assert.AreSame(postIt, twoArgs.content);
            Assert.IsTrue(twoArgs.isUpdate);

            var noArgs = InvokeTryToGetArguments();
            Assert.IsNull(noArgs.content);
            Assert.IsFalse(noArgs.isUpdate);

            var noContentArg = InvokeTryToGetArguments((object)null);
            Assert.IsNull(noContentArg.content);
            Assert.IsFalse(noContentArg.isUpdate);
        }

        private class TestPopupBottom : PopupBase
        {
            protected override bool TryToGetArguments(params object[] args) => true;
        }

        private class TestPopupTop : PopupBase
        {
            protected override bool TryToGetArguments(params object[] args) => true;
        }

        [Test]
        public void PopupsViewer_ClosingMarkedPopupUnderTopPopup_DoesNotRecurseInfinitely()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var bgField = typeof(PopupsViewer).GetField("_btnBackground", flags);
            var stackField = typeof(PopupsViewer).GetField("_stack", flags);
            Assert.NotNull(bgField);
            Assert.NotNull(stackField);

            var viewerGo = new GameObject("PopupsViewerTest", typeof(RectTransform));
            var bgGo = new GameObject("Background", typeof(RectTransform), typeof(Button));
            bgGo.transform.SetParent(viewerGo.transform, false);
            var bottomPrefabGo = new GameObject("BottomPrefab", typeof(RectTransform));
            var topPrefabGo = new GameObject("TopPrefab", typeof(RectTransform));

            try
            {
                var viewer = viewerGo.AddComponent<PopupsViewer>();
                bgField.SetValue(viewer, bgGo.GetComponent<Button>());

                var bottomPrefab = bottomPrefabGo.AddComponent<TestPopupBottom>();
                var topPrefab = topPrefabGo.AddComponent<TestPopupTop>();

                var bottom = viewer.Show(bottomPrefab);
                var top = viewer.Show(topPrefab);

                // Simulate VideoEditorView/ImageEditorView calling Show(hint) before Close()
                bottom.Close();
                top.Close();

                var stack = (Stack<PopupBase>)stackField.GetValue(viewer);
                Assert.AreEqual(0, stack.Count);
                Assert.IsFalse(bgGo.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(topPrefabGo);
                Object.DestroyImmediate(bottomPrefabGo);
                Object.DestroyImmediate(viewerGo);
            }
        }

        [Test]
        public void ImageEditorMobilePrefab_PlacesTogglesAndUsesSharedCaptionSubdialogue()
        {
            var imageText = File.ReadAllText("Assets/MirageXR/ContentTypes/Image/Editors/Mobile/ImageEditor.prefab");
            var bottomPanelIdx = imageText.IndexOf("--- !u!224 &1796892249489803945", StringComparison.Ordinal);
            Assert.GreaterOrEqual(bottomPanelIdx, 0, "Missing BottomPanel RectTransform");
            var bottomBlock = imageText.Substring(bottomPanelIdx, Math.Min(600, imageText.Length - bottomPanelIdx));
            var buttonsPos = bottomBlock.IndexOf("2796484796343167491", StringComparison.Ordinal);
            var settingsPos = bottomBlock.IndexOf("4164359900107568456", StringComparison.Ordinal);
            var applyPos = bottomBlock.IndexOf("8540899456047693324", StringComparison.Ordinal);
            Assert.Greater(settingsPos, buttonsPos, "ImageSettingsGroup must appear after Gallery/Camera Buttons");
            Assert.Less(settingsPos, applyPos, "ImageSettingsGroup must appear before ApplyButton");

            var settingsIdx = imageText.IndexOf("--- !u!224 &4164359900107568456", StringComparison.Ordinal);
            Assert.GreaterOrEqual(settingsIdx, 0, "Missing ImageSettingsGroup RectTransform");
            var settingsBlock = imageText.Substring(settingsIdx, Math.Min(500, imageText.Length - settingsIdx));
            Assert.IsTrue(settingsBlock.Contains("m_Father: {fileID: 1796892249489803945}"), "ImageSettingsGroup m_Father must be BottomPanel");
            Assert.IsFalse(settingsBlock.Contains("3755888453489142029"), "Btn_GenerateCaption must not remain under ImageSettingsGroup");
            Assert.IsTrue(imageText.Contains("m_CorrespondingSourceObject: {fileID: 900100005, guid: 020172682f826d24bb56676e30e8ab04,"), "ImageEditor must reference shared Btn_GenerateCaption on CaptionEditor_v2");

            // Shared CaptionEditor_v2.prefab must contain Btn_GenerateCaption between CaptionText and Donebtn
            var capText = File.ReadAllText("Assets/MirageXR/ContentTypes/Image/Editors/Mobile/NewUI/CaptionEditor_v2.prefab");
            Assert.IsTrue(capText.Contains("m_text: Add caption"), "CaptionEditor_v2 title should be 'Add caption'");
            Assert.IsFalse(capText.Contains("m_text: Add image caption"), "CaptionEditor_v2 title should not say 'Add image caption'");
            var capBottomIdx = capText.IndexOf("--- !u!224 &1796892249489803945", StringComparison.Ordinal);
            Assert.GreaterOrEqual(capBottomIdx, 0, "Missing CaptionEditor_v2 BottomPanel");
            var capBottomBlock = capText.Substring(capBottomIdx, Math.Min(600, capText.Length - capBottomIdx));
            var inputPos = capBottomBlock.IndexOf("4165650929622821193", StringComparison.Ordinal);
            var genPos = capBottomBlock.IndexOf("900100002", StringComparison.Ordinal);
            var donePos = capBottomBlock.IndexOf("8582555509946800585", StringComparison.Ordinal);
            Assert.Greater(genPos, inputPos, "Btn_GenerateCaption must appear below CaptionText");
            Assert.Less(genPos, donePos, "Btn_GenerateCaption must appear above Donebtn");
        }

        [Test]
        public void AudioAndVideoMobilePrefabs_UseSharedCaptionSubdialogue()
        {
            var imageText = File.ReadAllText("Assets/MirageXR/ContentTypes/Image/Editors/Mobile/ImageEditor.prefab");
            AssertCaptionEditorOnly(imageText, "ImageEditor");
            Assert.IsFalse(imageText.Contains("ImageCaptionPreviewPrefab:"), "ImageEditor must not reference obsolete ImageCaptionPreviewPrefab");
            AssertCaptionButtonOnFullRow(imageText, "ImageEditor", "5000137840234394487", "2200142305539871707", "9054819547240711604");

            var audioText = File.ReadAllText("Assets/MirageXR/ContentTypes/Audio/Editors/Mobile/AudioEditor.prefab");
            Assert.IsTrue(audioText.Contains("m_text: Add captions"), "AudioEditor Captions label should be 'Add captions'");
            Assert.IsTrue(audioText.Contains("_btnAddCaption: {fileID: 5933973329233031665}"), "AudioEditor missing _btnAddCaption wiring");
            AssertNestedCaptionSubdialogues(audioText, "AudioEditor");
            AssertCaptionButtonOnFullRow(audioText, "AudioEditor", "5933973329233031665", "8468007350703876384", "1542523305443262907");

            var videoText = File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Mobile/VideoEditor.prefab");
            Assert.IsFalse(videoText.Contains("m_Name: CaptionInputField"), "VideoEditor should not keep inline CaptionInputField");
            Assert.IsFalse(videoText.Contains("m_Name: Btn_GenerateCaption"), "VideoEditor should not keep inline Btn_GenerateCaption");
            Assert.IsTrue(videoText.Contains("m_Father: {fileID: 1796892249489803945}"), "VideoSettingsGroup must be parented under BottomPanel");
            Assert.IsTrue(videoText.Contains("m_text: Add captions"), "VideoEditor missing 'Add captions' row");
            Assert.IsTrue(videoText.Contains("_btnAddCaption: {fileID: 900200008}"), "VideoEditor missing _btnAddCaption wiring");
            AssertNestedCaptionSubdialogues(videoText, "VideoEditor");
            AssertCaptionButtonOnFullRow(videoText, "VideoEditor", "900200008", "900200003", "900200016");

            var controllerText = File.ReadAllText("Assets/MirageXR/Player/Scripts/Mobile/ContentEditors/MobileCaptionSubdialogue.cs");
            Assert.IsFalse(controllerText.Contains("Instantiate("), "MobileCaptionSubdialogue must not instantiate prefabs at runtime");
        }

        private static void AssertCaptionButtonOnFullRow(string prefabText, string label, string buttonId, string labelGoId, string chevronGoId)
        {
            var btnIdx = prefabText.IndexOf($"--- !u!114 &{buttonId}\n", StringComparison.Ordinal);
            Assert.GreaterOrEqual(btnIdx, 0, $"{label} missing caption Button {buttonId}");
            var btnBlock = prefabText.Substring(btnIdx, Math.Min(600, prefabText.Length - btnIdx));
            Assert.IsTrue(btnBlock.Contains($"m_GameObject: {{fileID: {labelGoId}}}"), $"{label} caption Button must live on full-width label row {labelGoId}");
            Assert.IsFalse(btnBlock.Contains($"m_GameObject: {{fileID: {chevronGoId}}}"), $"{label} caption Button must not remain only on chevron child {chevronGoId}");
        }

        private static void AssertCaptionEditorOnly(string prefabText, string label)
        {
            Assert.IsTrue(prefabText.Contains("m_SourcePrefab: {fileID: 100100000, guid: 020172682f826d24bb56676e30e8ab04, type: 3}"), $"{label} must embed CaptionEditor_v2 prefab instance");
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(prefabText, @"target: \{fileID: 8371701705238998898, guid: 020172682f826d24bb56676e30e8ab04,\s*type: 3\}\s*propertyPath: m_IsActive\s*value: 0\b"), $"{label} CaptionEditor_v2 must start inactive");
            Assert.IsFalse(prefabText.Contains("1ee4ff6d62bc0b24c9193c7dca14ab4b"), $"{label} must not embed obsolete caption preview prefab");
        }

        private static void AssertNestedCaptionSubdialogues(string prefabText, string label)
        {
            AssertCaptionEditorOnly(prefabText, label);
            Assert.IsFalse(prefabText.Contains("_captionEditorPrefab:"), $"{label} must not reference _captionEditorPrefab");
            Assert.IsFalse(prefabText.Contains("_captionPreviewPrefab:"), $"{label} must not reference _captionPreviewPrefab");

            foreach (var removed in new[]
            {
                "_captionPreviewPanel",
                "_captionPreviewText",
                "_btnCaptionPreviewDone",
                "_btnCaptionPreviewBack",
            })
            {
                Assert.IsFalse(prefabText.Contains($"{removed}:"), $"{label} must not reference obsolete {removed}");
            }

            foreach (var field in new[]
            {
                "_captionEditorPanel",
                "_captionInputField",
                "_btnGenerateCaption",
                "_btnCaptionEditorDone",
                "_btnCaptionEditorBack",
            })
            {
                Assert.IsTrue(prefabText.Contains($"{field}: {{fileID: "), $"{label} missing {field}");
                Assert.IsFalse(prefabText.Contains($"{field}: {{fileID: 0}}"), $"{label} {field} must be wired to a non-zero fileID");
            }
        }

        [Test]
        public void MobileMediaEditorPrefabs_UseCompactToggleSizes()
        {
            foreach (var (label, path, expectedCount, expectedHeight) in new[]
            {
                ("VideoEditor", "Assets/MirageXR/ContentTypes/Video/Editors/Mobile/VideoEditor.prefab", 5, 60),
                ("ImageEditor", "Assets/MirageXR/ContentTypes/Image/Editors/Mobile/ImageEditor.prefab", 2, 75),
            })
            {
                var text = File.ReadAllText(path);
                Assert.IsFalse(text.Contains("133.37"), $"{label} must not keep oversized 133.37 Toggle Item height");
                Assert.AreEqual(expectedCount, System.Text.RegularExpressions.Regex.Matches(text, $@"target: \{{fileID: 541465792810129621, guid: 7cb11a5296227c243a8b34c4c8f0763a,\s*type: 3\}}\s*propertyPath: m_SizeDelta\.y\s*value: {expectedHeight}\b").Count, $"{label} Toggle Item height must be {expectedHeight}");
                Assert.AreEqual(expectedCount, System.Text.RegularExpressions.Regex.Matches(text, @"target: \{fileID: 8137587164883784159, guid: 7cb11a5296227c243a8b34c4c8f0763a,\s*type: 3\}\s*propertyPath: m_LocalScale\.x\s*value: 0\.7\b").Count, $"{label} Toggle switch scale X must be 0.7");
                Assert.AreEqual(expectedCount, System.Text.RegularExpressions.Regex.Matches(text, @"target: \{fileID: 8393846244850560768, guid: 7cb11a5296227c243a8b34c4c8f0763a,\s*type: 3\}\s*propertyPath: m_fontSize\s*value: 32\b").Count, $"{label} Toggle label fontSize must be 32");
            }

            var videoText = File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Mobile/VideoEditor.prefab");
            var bottomMatch = System.Text.RegularExpressions.Regex.Match(videoText, @"--- !u!224 &1796892249489803945\b.*?m_SizeDelta: \{x: [^,]+, y: (\d+)\}", System.Text.RegularExpressions.RegexOptions.Singleline);
            Assert.IsTrue(bottomMatch.Success, "Missing VideoEditor BottomPanel RectTransform");
            Assert.LessOrEqual(int.Parse(bottomMatch.Groups[1].Value), 740, "VideoEditor BottomPanel must stay <= 740 so TopPanel/Header remains on-screen");
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(videoText, @"--- !u!1 &1572383921361792843\b.*?m_IsActive: 1\b", System.Text.RegularExpressions.RegexOptions.Singleline), "VideoEditor TopPanel must be active");

            var controllerText = File.ReadAllText("Assets/MirageXR/Player/Scripts/Mobile/ContentEditors/MobileCaptionSubdialogue.cs");
            Assert.IsTrue(controllerText.Contains("LayoutRebuilder.ForceRebuildLayoutImmediate"), "MobileCaptionSubdialogue must force bottom-up layout rebuild on panel transitions");

            var audioText = File.ReadAllText("Assets/MirageXR/ContentTypes/Audio/Editors/Mobile/AudioEditor.prefab");
            Assert.AreEqual(3, System.Text.RegularExpressions.Regex.Matches(audioText, @"target: \{fileID: 2627964235497976040, guid: 2d5259a1589303e46990babb5e689f37,\s*type: 3\}\s*propertyPath: m_SizeDelta\.x\s*value: 80\b").Count, "AudioEditor toggles width must be 80");
            Assert.AreEqual(3, System.Text.RegularExpressions.Regex.Matches(audioText, @"target: \{fileID: 2627964235497976040, guid: 2d5259a1589303e46990babb5e689f37,\s*type: 3\}\s*propertyPath: m_SizeDelta\.y\s*value: 50\b").Count, "AudioEditor toggles height must be 50");
            Assert.AreEqual(3, System.Text.RegularExpressions.Regex.Matches(audioText, @"target: \{fileID: 8778144367825007800, guid: 2d5259a1589303e46990babb5e689f37,\s*type: 3\}\s*propertyPath: m_SizeDelta\.x\s*value: 46\b").Count, "AudioEditor toggle handle width must be 46");
            Assert.AreEqual(3, System.Text.RegularExpressions.Regex.Matches(audioText, @"target: \{fileID: 8778144367825007800, guid: 2d5259a1589303e46990babb5e689f37,\s*type: 3\}\s*propertyPath: m_AnchoredPosition\.x\s*value: -14\b").Count, "AudioEditor toggle handle X offset must be -14");
        }

        [Test]
        public void VideoContentView_UsesRoundIconControlsAndPlayModeFullscreen()
        {
            var prefabText = File.ReadAllText("Assets/MirageXR/Resources/ContentView/VideoContentView.prefab");
            Assert.IsFalse(prefabText.Contains("f4688fdb7df04437aeb418b961361dc5"), "VideoContentView controls should use icon buttons instead of TMP_Text labels");
            foreach (var field in new[]
            {
                "iconPlayPause",
                "iconMute",
                "iconFullscreen",
                "spritePlay",
                "spritePause",
                "spriteUnmute",
                "spriteMute",
                "spriteFullscreen",
                "spriteExitFullscreen",
                "spriteCircleBackground",
            })
            {
                Assert.IsTrue(prefabText.Contains($"{field}: {{fileID: "), $"VideoContentView.prefab missing {field}");
            }

            Assert.IsTrue(prefabText.Contains("m_FlexibleWidth: 1"), "ProgressSlider must flex between left Play/Mute and right Fullscreen controls");

            var viewCode = File.ReadAllText("Assets/MirageXR/View/Content/VideoContentView.cs");
            Assert.IsTrue(viewCode.Contains("IsEditModeActive()"), "VideoContentView must gate fullscreen on Edit Mode");
            Assert.IsTrue(viewCode.Contains("videoWorldWidth / pxScale"), "VideoContentView must size controls bar width to match video width");

            foreach (var iconName in new[]
            {
                "icon_video_play.png",
                "icon_video_pause.png",
                "icon_video_unmute.png",
                "icon_video_mute.png",
                "icon_video_fullscreen.png",
                "icon_video_exit_fullscreen.png",
            })
            {
                var p = $"Assets/MirageXR/ContentTypes/Video/Icons/{iconName}";
                Assert.IsTrue(File.Exists(p), $"Missing icon {p}");
                Assert.IsTrue(File.Exists(p + ".meta"), $"Missing icon meta {p}.meta");
            }
        }

        [Test]
        public void AugmentationTutorials_VideoAndPostIt_ExistAndMatchPrefabTutorialItems()
        {
            Assert.AreEqual("Video", TutorialManager.GetAugmentationTutorialName(ContentType.Video));
            Assert.AreEqual("PostIt", TutorialManager.GetAugmentationTutorialName(ContentType.PostIt));

            var videoEditorText = File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Mobile/VideoEditor.prefab");
            var captionEditorText = File.ReadAllText("Assets/MirageXR/ContentTypes/Image/Editors/Mobile/NewUI/CaptionEditor_v2.prefab");
            var postItEditorText = File.ReadAllText("Assets/MirageXR/ContentTypes/Legacy/PostIt/Editors/Mobile/PostItEditor.prefab");

            void ValidateTutorialJson(string path, string combinedPrefabText)
            {
                Assert.IsTrue(File.Exists(path), $"Missing tutorial JSON: {path}");
                Assert.IsTrue(File.Exists(path + ".meta"), $"Missing tutorial meta: {path}.meta");

                var json = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path));
                Assert.IsFalse(string.IsNullOrWhiteSpace(json["Name"]?.ToString()), $"{path} missing Name");
                Assert.AreEqual("Mobile", json["IntendedPlatform"]?.ToString(), $"{path} IntendedPlatform must be Mobile");

                var steps = json["Steps"] as Newtonsoft.Json.Linq.JArray;
                Assert.NotNull(steps, $"{path} missing Steps array");
                Assert.Greater(steps.Count, 0, $"{path} Steps array is empty");

                foreach (var step in steps)
                {
                    if (step["StepType"]?.ToString() == "UI")
                    {
                        var id = step["Id"]?.ToString();
                        Assert.IsFalse(string.IsNullOrWhiteSpace(id), $"{path} UI step missing Id");
                        if (id == "ui_toggle")
                        {
                            continue;
                        }

                        Assert.IsTrue(
                            combinedPrefabText.Contains($"_id: {id}"),
                            $"{path} references TutorialItem id '{id}' not found in corresponding prefab(s)");
                    }
                }
            }

            ValidateTutorialJson(
                "Assets/MirageXR/Tutorial/Resources/AugmentationTutorials/tutorialAugmentation_Video.json",
                videoEditorText + "\n" + captionEditorText);
            ValidateTutorialJson(
                "Assets/MirageXR/Tutorial/Resources/AugmentationTutorials/tutorialAugmentation_PostIt.json",
                postItEditorText);

            var imageEditorText = File.ReadAllText("Assets/MirageXR/ContentTypes/Image/Editors/Mobile/ImageEditor.prefab");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(
                    imageEditorText,
                    @"_id:\s*augmentation_image_caption\s*_interactableObject:\s*\{fileID:\s*2200142305539871707\}"),
                "ImageEditor.prefab augmentation_image_caption _interactableObject must point to Label (2200142305539871707)");
            Assert.IsFalse(
                System.Text.RegularExpressions.Regex.IsMatch(
                    imageEditorText,
                    @"_id:\s*augmentation_image_caption\s*_interactableObject:\s*\{fileID:\s*9054819547240711604\}"),
                "ImageEditor.prefab augmentation_image_caption must not point to button-less AddCaptionsBtn (9054819547240711604)");
        }

        [Test]
        public void VideoContentView_ControlsBar_CompensatesNonUniformScaleAndMatchesVideoWidth()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var rootGo = new GameObject("VideoContentViewTest");
            var surfaceGo = new GameObject("VideoSurface");
            var controlsGo = new GameObject("ControlsBar", typeof(RectTransform));
            try
            {
                surfaceGo.transform.SetParent(rootGo.transform, false);
                controlsGo.transform.SetParent(rootGo.transform, false);
                var controlsRect = controlsGo.GetComponent<RectTransform>();
                controlsRect.sizeDelta = new Vector2(889f, 76f);

                var view = rootGo.AddComponent<global::MirageXR.View.VideoContentView>();
                var viewType = view.GetType();
                viewType.GetField("videoDisplayTransform", flags)?.SetValue(view, surfaceGo.transform);
                viewType.GetField("controlsCanvas", flags)?.SetValue(view, controlsRect);
                var naturalAspectField = viewType.GetField("_naturalAspect", flags);
                var updateLayoutMethod = viewType.GetMethod("UpdateColliderAndControlsLayout", flags);
                Assert.NotNull(naturalAspectField);
                Assert.NotNull(updateLayoutMethod);

                void AssertLayout(Vector3 rootScale, float naturalAspect, float? expectedWorldHeight = null)
                {
                    rootGo.transform.localScale = rootScale;
                    naturalAspectField.SetValue(view, naturalAspect);
                    updateLayoutMethod.Invoke(view, null);

                    // ControlsBar lossyScale must remain 1:1 on X/Y so circular buttons/icons are never distorted.
                    Assert.AreEqual(
                        controlsRect.lossyScale.x,
                        controlsRect.lossyScale.y,
                        1e-4f,
                        $"ControlsBar scale X/Y mismatch for rootScale={rootScale}, aspect={naturalAspect}");

                    // ControlsBar world width must match video surface world width.
                    var barWorldWidth = controlsRect.sizeDelta.x * controlsRect.lossyScale.x;
                    Assert.AreEqual(
                        surfaceGo.transform.lossyScale.x,
                        barWorldWidth,
                        1e-4f,
                        $"ControlsBar world width mismatch for rootScale={rootScale}, aspect={naturalAspect}");

                    // Video surface world aspect must match natural aspect without double-scaling.
                    var videoWorldAspect = surfaceGo.transform.lossyScale.x / surfaceGo.transform.lossyScale.y;
                    Assert.AreEqual(
                        naturalAspect,
                        videoWorldAspect,
                        1e-3f,
                        $"Video surface world aspect mismatch for rootScale={rootScale}, aspect={naturalAspect}");

                    if (expectedWorldHeight.HasValue)
                    {
                        Assert.AreEqual(expectedWorldHeight.Value, surfaceGo.transform.lossyScale.y, 1e-4f);
                    }
                }

                // 1. Landscape 16:9
                AssertLayout(new Vector3(0.8888889f, 0.5f, 1f), 16f / 9f);
                // 2. Portrait 9:16
                AssertLayout(new Vector3(0.5f, 0.8888889f, 1f), 9f / 16f);
                // 3. Legacy identity scale
                AssertLayout(Vector3.one, 16f / 9f, expectedWorldHeight: 0.5f);
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void PostItEditors_FontAndColorWired_AndTriggersSubsectionDisabled()
        {
            Assert.IsTrue(typeof(IFontSettingsHost).IsAssignableFrom(typeof(PostItEditorView)), "PostItEditorView must implement IFontSettingsHost");
            Assert.IsTrue(typeof(IFontSettingsHost).IsAssignableFrom(typeof(LabelEditorView)), "LabelEditorView must implement IFontSettingsHost");
            Assert.IsTrue(File.Exists("Assets/MirageXR/ContentTypes/Label/Editors/Mobile/FontSettings.cs"));
            Assert.IsTrue(File.Exists("Assets/MirageXR/ContentTypes/Label/Editors/Mobile/FontSettings.prefab"));
            Assert.IsFalse(File.Exists("Assets/MirageXR/ContentTypes/Label/Editors/Mobile/LabelSettings.cs"));
            Assert.IsFalse(File.Exists("Assets/MirageXR/ContentTypes/Label/Editors/Mobile/LabelSettings.prefab"));

            var go = new GameObject("PostItEditorSettingsTest");
            try
            {
                var view = go.AddComponent<PostItEditorView>();
                view.OnFontSettingsChanged(Color.blue, Color.green, 28f);

                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                Assert.AreEqual(Color.blue, (Color)typeof(PostItEditorView).GetField("_colorFont", flags).GetValue(view));
                Assert.AreEqual(Color.green, (Color)typeof(PostItEditorView).GetField("_colorBackground", flags).GetValue(view));
                Assert.AreEqual(28, (int)typeof(PostItEditorView).GetField("_fontSize", flags).GetValue(view));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }

            var mobilePrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Legacy/PostIt/Editors/Mobile/PostItEditor.prefab");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(mobilePrefab, @"--- !u!1 &4363100580381762010\b[\s\S]*?m_Name: GazeSettings[\s\S]*?m_IsActive: 0"),
                "Mobile PostItEditor GazeSettings must be deactivated");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(mobilePrefab, @"--- !u!1 &6285220687139025686\b[\s\S]*?m_Name: Underline[\s\S]*?m_IsActive: 0"),
                "Mobile PostItEditor divider Underline above GazeSettings must be deactivated");
            foreach (var field in new[] { "_fontSizeButton", "_fontColorButton", "_backgroundColorButton", "_fontSettings" })
            {
                Assert.IsTrue(mobilePrefab.Contains($"{field}: {{fileID: "), $"Mobile PostItEditor missing {field}");
            }

            var spatialPrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Legacy/PostIt/Editors/Spatial/PostItEditor.prefab");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(
                    spatialPrefab,
                    @"value: Container_InteractionSettings\s*objectReference: \{fileID: 0\}\s*- target: \{fileID: 285393855623176859, guid: 6c89658018cb6b54cb9c4c9c38d167c2,\s*type: 3\}\s*propertyPath: m_IsActive\s*value: 0"),
                "Spatial PostItEditor Container_InteractionSettings must be deactivated");
            foreach (var field in new[] { "_fontSizeButton", "_fontColorButton", "_backgroundColorButton", "settingsPanel" })
            {
                Assert.IsTrue(spatialPrefab.Contains($"{field}: {{fileID: "), $"Spatial PostItEditor missing {field}");
            }
        }

        [Test]
        public void EditorSpatialView_TryToGetArguments_FindsContentInSingleOrMultiArgs()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var contentField = typeof(EditorSpatialView).GetField("Content", flags);
            var isUpdateField = typeof(EditorSpatialView).GetField("IsContentUpdate", flags);
            Assert.NotNull(contentField);
            Assert.NotNull(isUpdateField);

            var postIt = new Content<PostItContentData>
            {
                Id = Guid.NewGuid(),
                Type = ContentType.PostIt,
                ContentData = new PostItContentData { Text = "Spatial note" }
            };

            var go = new GameObject("SpatialEditorArgsTest");
            try
            {
                var editor = go.AddComponent<PostItEditorSpatialView>();
                var method = typeof(EditorSpatialView).GetMethod("TryToGetArguments", flags);
                Assert.NotNull(method);

                // Single Content arg
                Assert.IsTrue((bool)method.Invoke(editor, new object[] { new object[] { postIt } }));
                Assert.AreSame(postIt, contentField.GetValue(editor));
                Assert.IsTrue((bool)isUpdateField.GetValue(editor));

                // Multi-arg with extra leading object (e.g. step + content)
                Assert.IsTrue((bool)method.Invoke(editor, new object[] { new object[] { "extra", postIt } }));
                Assert.AreSame(postIt, contentField.GetValue(editor));
                Assert.IsTrue((bool)isUpdateField.GetValue(editor));

                // No Content resets state to create mode
                Assert.IsTrue((bool)method.Invoke(editor, new object[] { new object[] { } }));
                Assert.IsNull(contentField.GetValue(editor));
                Assert.IsFalse((bool)isUpdateField.GetValue(editor));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SpatialEditors_AudioAndVideo_PreserveSettingsTrimCaptionsAndWirePrefabs()
        {
            var audioCode = File.ReadAllText("Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditorSpatialView.cs");
            Assert.IsTrue(audioCode.Contains("Mathf.Clamp(_currentRangeValue, MIN_RANGE, MAX_RANGE)"), "AudioEditorSpatialView must save _currentRangeValue, not _sliderPlayer.value");
            Assert.IsFalse(audioCode.Contains("SoundRange = _sliderPlayer.value"), "AudioEditorSpatialView must not save _sliderPlayer.value to SoundRange");
            Assert.IsTrue(audioCode.Contains("string.IsNullOrWhiteSpace(caption) ? null : caption.Trim()"), "AudioEditorSpatialView must trim/null whitespace-only captions");
            Assert.IsTrue(audioCode.Contains("shouldUploadNewFile"), "AudioEditorSpatialView must avoid re-uploading unchanged audio files");

            var audioPrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditor_Spatial.prefab");
            Assert.IsTrue(audioPrefab.Contains("_captionInputField: {fileID: "), "AudioEditor_Spatial.prefab missing _captionInputField");
            Assert.IsTrue(audioPrefab.Contains("_btnGenerateCaption: {fileID: "), "AudioEditor_Spatial.prefab missing _btnGenerateCaption");
            Assert.IsTrue(audioPrefab.Contains("_btnAddCaption: {fileID: "), "AudioEditor_Spatial.prefab missing _btnAddCaption");
            Assert.IsTrue(audioPrefab.Contains("_captionSubdialogue: {fileID: "), "AudioEditor_Spatial.prefab missing _captionSubdialogue");
            Assert.IsTrue(audioPrefab.Contains("_AugmentationSettingsPanel: {fileID: "), "AudioEditor_Spatial.prefab missing _AugmentationSettingsPanel");

            var videoCode = File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatialView.cs");
            Assert.IsTrue(videoCode.Contains("IsFullscreen = _isFullscreen;"), "VideoEditorSpatialView must preserve _isFullscreen");
            Assert.IsFalse(videoCode.Contains("IsFullscreen = false;"), "VideoEditorSpatialView must not hardcode IsFullscreen = false");
            Assert.IsTrue(videoCode.Contains("string.IsNullOrWhiteSpace(caption) ? null : caption.Trim()"), "VideoEditorSpatialView must trim/null whitespace-only captions");

            var videoPrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatial.prefab");
            Assert.IsTrue(videoPrefab.Contains("_toggleFullscreen: {fileID: "), "VideoEditorSpatial.prefab missing _toggleFullscreen");
            Assert.IsTrue(videoPrefab.Contains("_btnAddCaption: {fileID: "), "VideoEditorSpatial.prefab missing _btnAddCaption");
            Assert.IsTrue(videoPrefab.Contains("_captionSubdialogue: {fileID: "), "VideoEditorSpatial.prefab missing _captionSubdialogue");

            var imagePrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Image/Editors/Spatial/ImageEditorSpatial_v2.prefab");
            Assert.IsTrue(imagePrefab.Contains("_btnAddCaption: {fileID: "), "ImageEditorSpatial_v2.prefab missing _btnAddCaption");
            Assert.IsTrue(imagePrefab.Contains("_captionSubdialogue: {fileID: "), "ImageEditorSpatial_v2.prefab missing _captionSubdialogue");

            var videoViewCode = File.ReadAllText("Assets/MirageXR/View/Content/VideoContentView.cs");
            Assert.IsTrue(videoViewCode.Contains("UpdateSpatialFullscreenPose"), "VideoContentView must position Spatial fullscreen in front of camera");
            Assert.IsTrue(videoViewCode.Contains("RenderMode.WorldSpace"), "VideoContentView must use WorldSpace canvas for Spatial fullscreen");
            Assert.IsTrue(videoViewCode.Contains("TrackedDeviceGraphicRaycaster"), "VideoContentView Spatial fullscreen must include TrackedDeviceGraphicRaycaster");
        }

        [Test]
        public void RoomTwinManager_CancelsInFlightLoadsOnUnload_AndDoesNotPreloadDefaultOnStartup()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var go = new GameObject("RoomTwinManagerTest");
            try
            {
                var manager = go.AddComponent<RoomTwinManager>();
                var beginLoad = typeof(RoomTwinManager).GetMethod("BeginLoadOperation", flags);
                var generationField = typeof(RoomTwinManager).GetField("_loadGeneration", flags);
                Assert.NotNull(beginLoad);
                Assert.NotNull(generationField);

                var op = ((int generation, CancellationToken token))beginLoad.Invoke(manager, null);
                Assert.IsFalse(op.token.IsCancellationRequested, "Newly started load token must not be cancelled");

                manager.UnloadDigitalTwin();

                Assert.IsTrue(op.token.IsCancellationRequested, "UnloadDigitalTwin must cancel active load token");
                Assert.Greater((int)generationField.GetValue(manager), op.generation, "UnloadDigitalTwin must increment _loadGeneration");
                Assert.IsNull(manager.CurrentDigitalTwinId);
                Assert.IsFalse(manager.IsRoomShowing());

                manager.ApplyActivityDigitalTwinAsync(new Activity { Id = Guid.NewGuid(), DigitalTwin = null }).GetAwaiter().GetResult();
                Assert.IsNull(manager.CurrentDigitalTwinId);
                Assert.IsFalse(manager.IsRoomShowing());
            }
            finally
            {
                Object.DestroyImmediate(go);
            }

            var roomTwinCode = File.ReadAllText("Assets/MirageXR/Managers/RoomTwinManager/RoomTwinManager.cs");
            Assert.IsFalse(
                roomTwinCode.Contains("// load a local model first as the default"),
                "RoomTwinManager.InitializationAsync must not unconditionally preload defaultScanName");

            var rootViewCode = File.ReadAllText("Assets/MirageXR/Scripts/UI/NewUI/RootView_v2.cs");
            Assert.IsTrue(
                rootViewCode.Contains("RoomTwinManager?.UnloadDigitalTwin()"),
                "RootView_v2.CreateNewActivity must unload any active/in-flight digital twin");
        }

        [Test]
        public void Mp4RotationUtility_ParsesTkhdV0AndV1_AndIgnoresAudioTrack()
        {
            static byte[] BigEndianU32(uint v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
            static byte[] Box(string type, params byte[][] parts)
            {
                var payloadLen = 0;
                foreach (var p in parts) payloadLen += p.Length;
                var ms = new MemoryStream();
                ms.Write(BigEndianU32((uint)(8 + payloadLen)));
                foreach (var ch in type) ms.WriteByte((byte)ch);
                foreach (var p in parts) ms.Write(p);
                return ms.ToArray();
            }
            static byte[] Tkhd(byte version, double a, double b)
            {
                var payload = new byte[(version == 1 ? 52 : 40) + 36];
                payload[0] = version;
                var off = version == 1 ? 52 : 40;
                Array.Copy(BigEndianU32(unchecked((uint)(int)Math.Round(a * 65536.0))), 0, payload, off, 4);
                Array.Copy(BigEndianU32(unchecked((uint)(int)Math.Round(b * 65536.0))), 0, payload, off + 4, 4);
                return Box("tkhd", payload);
            }
            static byte[] Hdlr(string handler)
            {
                var payload = new byte[12];
                for (int i = 0; i < 4; i++) payload[8 + i] = (byte)handler[i];
                return Box("hdlr", payload);
            }
            static byte[] Trak(string handler, byte version, double a, double b)
                => Box("trak", Tkhd(version, a, b), Box("mdia", Hdlr(handler)));

            // Audio track rotated 90° should be ignored in favor of video track
            var cases = new (int expected, byte version, double a, double b)[]
            {
                (0, 0, 1, 0),
                (90, 0, 0, 1),
                (180, 0, -1, 0),
                (270, 0, 0, -1),
                (90, 1, 0, 1)
            };

            foreach (var c in cases)
            {
                var mp4 = Box("moov", Trak("soun", 0, 0, 1), Trak("vide", c.version, c.a, c.b));
                using var ms = new MemoryStream(mp4);
                Assert.AreEqual(c.expected, Mp4RotationUtility.GetVideoRotationDegrees(ms),
                    $"Failed for expected={c.expected}, v={c.version}");
            }
        }

        [Test]
        public void VideoContentView_RotationLayout_DefaultBillboardFalse_AndPurpleBorder()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var rootGo = new GameObject("VideoRotationTest");
            var surfaceGo = new GameObject("VideoSurface");
            var controlsGo = new GameObject("ControlsBar", typeof(RectTransform));
            try
            {
                surfaceGo.transform.SetParent(rootGo.transform, false);
                controlsGo.transform.SetParent(rootGo.transform, false);
                var controlsRect = controlsGo.GetComponent<RectTransform>();
                controlsRect.sizeDelta = new Vector2(500f, 76f);

                var view = rootGo.AddComponent<global::MirageXR.View.VideoContentView>();
                var type = view.GetType();
                Assert.IsFalse((bool)type.GetField("_isBillboarded", flags).GetValue(view), "Default _isBillboarded must be false");

                type.GetField("videoDisplayTransform", flags).SetValue(view, surfaceGo.transform);
                type.GetField("controlsCanvas", flags).SetValue(view, controlsRect);
                type.GetField("_naturalAspect", flags).SetValue(view, 9f / 16f);
                type.GetField("_videoRotationDegrees", flags).SetValue(view, 90);

                rootGo.transform.localScale = new Vector3(0.5f, 0.8888889f, 1f);
                type.GetMethod("UpdateColliderAndControlsLayout", flags).Invoke(view, null);

                Assert.AreEqual(270f, surfaceGo.transform.localEulerAngles.z, 1e-3f, "90° CW metadata must rotate display -90° around Z");
                Assert.AreEqual(controlsRect.lossyScale.x, controlsRect.lossyScale.y, 1e-4f, "ControlsBar must remain 1:1");
                Assert.NotNull(rootGo.transform.Find("VideoBorder"), "In-scene purple border LineRenderer must be created");
                Assert.NotNull(controlsGo.transform.Find("BorderTop"), "ControlsBar purple border must be created");
            }
            finally
            {
                Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void SwitchToggle_AndMediaEditors_AndUiFixes_AreWired()
        {
            var switchCode = File.ReadAllText("Assets/MirageXR/Utility.UiKit/Prefabs/UI_KIT_Mobile/Toggles/EditToggle/SwitchToggle.cs");
            Assert.IsTrue(switchCode.Contains("SetIsOnWithoutNotify(value);\n        UpdateView();") || switchCode.Contains("SetIsOnWithoutNotify(value);\r\n        UpdateView();"),
                "SwitchToggle.SetIsOnWithoutNotify must call UpdateView()");

            foreach (var editorPath in new[]
            {
                "Assets/MirageXR/ContentTypes/Video/Editors/Mobile/VideoEditorView.cs",
                "Assets/MirageXR/ContentTypes/Image/Editors/Mobile/ImageEditorView.cs",
                "Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatialView.cs",
                "Assets/MirageXR/ContentTypes/Image/Editors/Spatial/ImageEditorSpatialView.cs"
            })
            {
                var text = File.ReadAllText(editorPath);
                Assert.IsTrue(text.Contains("SetToggleWithoutNotify"), $"{editorPath} must use SetToggleWithoutNotify");
                Assert.IsTrue(text.Contains("LoadView.Instance?.Show()"), $"{editorPath} must show LoadView during caption generation");
                Assert.IsTrue(text.Contains("CaptionGenerationUiHelper.ShowError"), $"{editorPath} must show error modal on caption failure");
            }

            foreach (var audioPath in new[]
            {
                "Assets/MirageXR/ContentTypes/Audio/Editors/Mobile/AudioEditorView.cs",
                "Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditorSpatialView.cs"
            })
            {
                var text = File.ReadAllText(audioPath);
                Assert.IsTrue(text.Contains("LoadView.Instance?.Show()"), $"{audioPath} must show LoadView during caption generation");
                Assert.IsTrue(text.Contains("CaptionGenerationUiHelper.ShowError"), $"{audioPath} must show error modal on caption failure");
            }

            var audioMobilePrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Audio/Editors/Mobile/AudioEditor.prefab");
            Assert.IsTrue(audioMobilePrefab.Contains("m_Name: TriggerToggle") && audioMobilePrefab.Contains("value: PanelJumpToStep"));
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(audioMobilePrefab, @"m_Name: TriggerToggle[\s\S]*?m_IsActive: 0"));
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(audioMobilePrefab, @"value: PanelJumpToStep\s*objectReference: \{fileID: 0\}\s*- target: \{fileID: 3292675939213960065,[\s\S]*?propertyPath: m_IsActive\s*value: 0"));

            var audioSpatialPrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditor_Spatial.prefab");
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(audioSpatialPrefab, @"value: Container_InteractionSettings\s*objectReference: \{fileID: 0\}\s*- target: \{fileID: 285393855623176859,[\s\S]*?propertyPath: m_IsActive\s*value: 0"));

            var viewSpatialPrefab = File.ReadAllText("Assets/MirageXR/Prefabs/ViewSpatial.prefab");
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(viewSpatialPrefab, @"target: \{fileID: 7562853081956172699, guid: f5243cce730cf7c47988b88b2fa0b20e,[\s\S]*?propertyPath: m_IsActive\s*value: 1"),
                "ViewSpatial.prefab Waiter root must be active so LoadView.Instance exists in Spatial");

            var onboardingPrefab = File.ReadAllText("Assets/MirageXR/Design/MobileUI/Prefabs/OnboardingTutorialView.prefab");
            Assert.IsTrue(onboardingPrefab.Contains("m_Name: DontShowAgainContainer"));
            Assert.IsTrue(onboardingPrefab.Contains("m_text: Skip and never show again"));
            Assert.IsTrue(onboardingPrefab.Contains("_toggleDontShowAgain: {fileID: 950010012}"));

            var rootViewCode = File.ReadAllText("Assets/MirageXR/Scripts/UI/NewUI/RootView_v2.cs");
            Assert.IsTrue(rootViewCode.Contains("!LearningExperienceEngine.UserSettings.dontShowOnboarding"));

            var activityListPrefab = File.ReadAllText("Assets/MirageXR/Design/MobileUI/Prefabs/ActiviryList_v2.prefab");
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(activityListPrefab, @"m_GameObject: \{fileID: 3970506559000000001\}[\s\S]*?m_SizeDelta: \{x: 120, y: 120\}"));

            var stepsPrefab = File.ReadAllText("Assets/MirageXR/Design/MobileUI/Prefabs/Steps.prefab");
            Assert.IsTrue(stepsPrefab.Contains("_thumbnailPanel: {fileID: 3020080103028493981}"));
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(stepsPrefab, @"m_GameObject: \{fileID: 679401821584040352\}[\s\S]*?m_SizeDelta: \{x: 120, y: 120\}"));
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(stepsPrefab, @"m_GameObject: \{fileID: 679401821584040352\}[\s\S]*?m_Color: \{r: 0\.56078434, g: 0\.6117647, b: 1, a: 1\}"));

            var stepsCode = File.ReadAllText("Assets/MirageXR/Scripts/UI/NewUI/StepsListView_v2.cs");
            Assert.IsTrue(stepsCode.Contains("OnActivityUpdated += OnActivityDataUpdated"));
            Assert.IsTrue(stepsCode.Contains("SetThumbnailPanelVisible(false);"));
        }

        [Test]
        public void SpatialSubdialogues_Settings_AndCalibrationRename_AreWired()
        {
            var captionSubdialoguePath = "Assets/MirageXR/Utility.UiKit/Prefabs/UI_KIT_Spatial/SpatialCaptionSubdialogue.prefab";
            Assert.IsTrue(File.Exists(captionSubdialoguePath), "SpatialCaptionSubdialogue.prefab must exist");
            var captionSubdialogue = File.ReadAllText(captionSubdialoguePath);
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(captionSubdialogue, @"propertyPath: m_text\s*value: Edit Captions"),
                "SpatialCaptionSubdialogue.prefab must have title 'Edit Captions'");
            var generateIdx = captionSubdialogue.IndexOf("value: Generate", System.StringComparison.Ordinal);
            var doneIdx = captionSubdialogue.IndexOf("value: Done", System.StringComparison.Ordinal);
            Assert.IsTrue(generateIdx >= 0 && doneIdx > generateIdx,
                "SpatialCaptionSubdialogue.prefab must include 'Generate' before 'Done'");
            Assert.IsTrue(captionSubdialogue.Contains("_captionInputField: {fileID: "), "SpatialCaptionSubdialogue.prefab missing _captionInputField");
            Assert.IsTrue(captionSubdialogue.Contains("_btnGenerate: {fileID: "), "SpatialCaptionSubdialogue.prefab missing _btnGenerate");
            Assert.IsTrue(captionSubdialogue.Contains("_btnDone: {fileID: "), "SpatialCaptionSubdialogue.prefab missing _btnDone");
            Assert.IsTrue(captionSubdialogue.Contains("_btnClose: {fileID: "), "SpatialCaptionSubdialogue.prefab missing _btnClose");

            var augSettings = File.ReadAllText("Assets/MirageXR/ContentTypes/Image/Editors/Spatial/AugmentationSettings.prefab");
            Assert.IsTrue(augSettings.Contains("m_Target: {fileID: 4302617976571928481}"),
                "AugmentationSettings.prefab close handlers must target root AugmentationSettings");
            Assert.IsFalse(augSettings.Contains("m_Target: {fileID: 819955810906312850}"),
                "AugmentationSettings.prefab close handlers must not target inner Screen");

            foreach (var entry in new[]
            {
                ("Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatial.prefab", "x: 420, y: 340"),
                ("Assets/MirageXR/ContentTypes/Image/Editors/Spatial/ImageEditorSpatial_v2.prefab", "x: 420, y: 130"),
                ("Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditor_Spatial.prefab", "x: 420, y: 200")
            })
            {
                var prefab = File.ReadAllText(entry.Item1);
                Assert.IsTrue(prefab.Contains(entry.Item2), $"{entry.Item1} settings group size must be {entry.Item2}");
                foreach (var legacyId in new[] { "6363539413214543638", "2959797599853068149", "8525868802292756825" })
                {
                    Assert.IsTrue(
                        System.Text.RegularExpressions.Regex.IsMatch(prefab, $@"target: \{{fileID: {legacyId},[\s\S]*?propertyPath: m_IsActive\s*value: 0"),
                        $"{entry.Item1} must deactivate legacy group {legacyId}");
                }
                Assert.IsTrue(
                    System.Text.RegularExpressions.Regex.IsMatch(prefab, @"propertyPath: m_ChildAlignment\s*value: 1"),
                    $"{entry.Item1} Content VLG must be top-aligned");
                Assert.IsTrue(prefab.Contains("_btnAddCaption: {fileID: "), $"{entry.Item1} missing _btnAddCaption");
                Assert.IsTrue(prefab.Contains("_captionSubdialogue: {fileID: "), $"{entry.Item1} missing _captionSubdialogue");
            }

            var audioPrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditor_Spatial.prefab");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(
                    audioPrefab,
                    @"m_GameObject: \{fileID: 960020001\}[\s\S]*?m_Children:\s*- \{fileID: 7434586699603565472\}\s*- \{fileID: 4540079233908033062\}\s*- \{fileID: 5748926808597404022\}"),
                "AudioEditor_Spatial.prefab must place Loop, 3D Sound, and Radius in order inside AudioSettingsGroup");
            Assert.IsTrue(audioPrefab.Contains("value: Captions"), "AudioEditor_Spatial.prefab must rename Container_Settings header to Captions");

            var stepsPrefab = File.ReadAllText("Assets/MirageXR/Design/MobileUI/Prefabs/Steps.prefab");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(stepsPrefab, @"target: \{fileID: 7995084948633102639,[\s\S]*?propertyPath: m_text\s*value: Settings"),
                "Steps.prefab must rename Calibration tab to Settings");

            var toggleGroupPrefab = File.ReadAllText("Assets/MirageXR/Utility.UiKit/Prefabs/UI_KIT_Spatial/Toggles/ToggleGroup_Spatial.prefab");
            Assert.IsTrue(System.Text.RegularExpressions.Regex.Matches(toggleGroupPrefab, @"m_text: Settings").Count >= 2,
                "ToggleGroup_Spatial.prefab must rename both on/off Calibration labels to Settings");
            Assert.IsFalse(toggleGroupPrefab.Contains("m_text: Calibration"),
                "ToggleGroup_Spatial.prefab must not retain Calibration label");

            var stepsCode = File.ReadAllText("Assets/MirageXR/Scripts/UI/NewUI/StepsListView_v2.cs");
            Assert.IsTrue(stepsCode.Contains("\"Digital Twin\""));
            Assert.IsTrue(stepsCode.Contains("\"Reposition\""));
            Assert.IsTrue(stepsCode.Contains("\"Add...\""));
            Assert.IsTrue(stepsCode.Contains("\"Change...\""));
            Assert.IsFalse(stepsCode.Contains("repoHeaderTxt.text = \"Reposition Digital Twin\""));
            Assert.IsFalse(stepsCode.Contains("_txtAssignRoomModelLink.text = \"Add Digital Twin...\""));

            var newActivityScreen = File.ReadAllText("Assets/MirageXR/Utility.UiKit/Prefabs/UI_KIT_Spatial/Screens/NewActivityScreen_Spatial.prefab");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(newActivityScreen, @"--- !u!224 &6914038684162396860[\s\S]*?m_LocalRotation: \{x: 0, y: 0, z: 0, w: 1\}"),
                "NewActivityScreen_Spatial.prefab Reposition Icon must be upright");

            var newActivityScreenView = File.ReadAllText("Assets/MirageXR/Prefabs/SpatialScreens/NewActivityScreenView.prefab");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(newActivityScreenView, @"--- !u!224 &3979733266548939574[\s\S]*?m_LocalRotation: \{x: 0, y: 0, z: 0, w: 1\}"),
                "NewActivityScreenView.prefab Icon_lock must be upright");

            var videoEditorPrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatial.prefab");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(videoEditorPrefab, @"--- !u!114 &8923174735468305354[\s\S]*?m_Color: \{r: 0\.25490198, g: 0\.89411765, b: 0\.99607843, a: 1\}"),
                "VideoEditorSpatial.prefab Slider_landscape Fill must be cyan");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(videoEditorPrefab, @"--- !u!114 &5330350034853672596[\s\S]*?m_Color: \{r: 1, g: 1, b: 1, a: 0\.5\}"),
                "VideoEditorSpatial.prefab Slider_landscape Background must be translucent white");
            foreach (var inactiveId in new[] { "2733474800563608229", "6112470799425911202", "345379209481323960" })
            {
                Assert.IsTrue(
                    System.Text.RegularExpressions.Regex.IsMatch(videoEditorPrefab, $@"--- !u!1 &{inactiveId}[\s\S]*?m_IsActive: 0"),
                    $"VideoEditorSpatial.prefab GO {inactiveId} must be inactive");
            }
        }

        [Test]
        public void EditorWebcamVideoRecorder_UsesTexture2DPreviewForPolySpatialCompatibility()
        {
            var code = File.ReadAllText("Assets/MirageXR/Scripts/EditorWebcamVideoRecorder.cs");
            Assert.IsFalse(code.Contains("_previewImage.texture = _webcam"),
                "EditorWebcamVideoRecorder must not assign WebCamTexture directly to RawImage");
            Assert.IsTrue(code.Contains("_previewImage.texture = _readbackTexture"),
                "EditorWebcamVideoRecorder must bind the Texture2D readback texture to _previewImage");
            Assert.IsTrue(code.Contains("_readbackTexture.Apply(false)"),
                "EditorWebcamVideoRecorder must upload readback frames to GPU for preview display");
            Assert.IsTrue(code.Contains("_webcam.didUpdateThisFrame"),
                "EditorWebcamVideoRecorder must wait for a live webcam frame before starting encoding");
            Assert.IsTrue(code.Contains("-colorspace bt709 -color_primaries bt709 -color_trc bt709"),
                "EditorWebcamVideoRecorder must tag BT.709 color metadata for AVFoundation");
            Assert.IsTrue(code.Contains("PolySpatialObjectUtils.SetStreaming(_readbackTexture, true)"),
                "EditorWebcamVideoRecorder must mark readback Texture2D as streaming for PolySpatial");
            Assert.IsTrue(code.Contains("PolySpatialObjectUtils.MarkDirty(_readbackTexture)"),
                "EditorWebcamVideoRecorder must mark readback Texture2D dirty per frame for PolySpatial");
        }

        [Test]
        public void VisionOSEditorInputDeduplicator_SuppressesDuplicateTouchBindingsInLocalSim()
        {
            var viewManagerCode = File.ReadAllText("Assets/MirageXR/Managers/ViewManager/ViewManager.cs");
            Assert.IsTrue(viewManagerCode.Contains("class VisionOSEditorInputDeduplicator"),
                "ViewManager must define VisionOSEditorInputDeduplicator for Editor local simulation");
            Assert.IsTrue(viewManagerCode.Contains("Unity.PolySpatial.InputDevices.UnityPlayModeInput"),
                "VisionOSEditorInputDeduplicator must detect PolySpatial UnityPlayModeInput");
            Assert.IsTrue(viewManagerCode.Contains("m_IsMetalMode"),
                "VisionOSEditorInputDeduplicator must only suppress touch bindings when !m_IsMetalMode");
            Assert.IsTrue(viewManagerCode.Contains("\"UI/Click\", \"UI/Point\""),
                "VisionOSEditorInputDeduplicator must target UI/Click and UI/Point");
            Assert.IsTrue(viewManagerCode.Contains("ApplyBindingOverride(i, string.Empty)"),
                "VisionOSEditorInputDeduplicator must clear duplicate Touchscreen bindings");
            Assert.IsTrue(viewManagerCode.Contains("RemoveBindingOverride(bindingIndex)"),
                "VisionOSEditorInputDeduplicator must restore bindings when disabling or switching modes");
        }

        [Test]
        public void SpatialEditors_GuardToggleSyncAndAudioUsesWithoutNotify()
        {
            var videoCode = File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatialView.cs");
            var imageCode = File.ReadAllText("Assets/MirageXR/ContentTypes/Image/Editors/Spatial/ImageEditorSpatialView.cs");
            Assert.IsTrue(videoCode.Contains("private bool _isSyncingToggles;"),
                "VideoEditorSpatialView must guard mutually exclusive toggle sync");
            Assert.IsTrue(imageCode.Contains("private bool _isSyncingToggles;"),
                "ImageEditorSpatialView must guard mutually exclusive toggle sync");

            var audioCode = File.ReadAllText("Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditorSpatialView.cs");
            Assert.IsTrue(audioCode.Contains("SetToggleWithoutNotify(_toggle3D, false);"));
            Assert.IsTrue(audioCode.Contains("SetToggleWithoutNotify(_toggleLoop, false);"));
            Assert.IsTrue(audioCode.Contains("SetToggleWithoutNotify(_toggle3D, _audioContent.ContentData.Is3dSound);"));
            Assert.IsTrue(audioCode.Contains("SetToggleWithoutNotify(_toggleLoop, _audioContent.ContentData.IsLooped);"));
        }

        [Test]
        public void VideoEditorSpatial_CreatesRuntimePreviewRenderTextureAndClearsMissingAssetGuid()
        {
            var videoPrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatial.prefab");
            Assert.IsFalse(videoPrefab.Contains("fc29f01f1aa634b49a295fdb0831701a"),
                "VideoEditorSpatial.prefab must not reference missing RenderTexture asset GUID");

            var videoCode = File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatialView.cs");
            Assert.IsTrue(videoCode.Contains("EnsurePreviewRenderTexture("),
                "VideoEditorSpatialView must create a runtime RenderTexture when renderTex is null");
            Assert.IsTrue(videoCode.Contains("ReleaseRuntimeRenderTexture();"),
                "VideoEditorSpatialView must release its runtime RenderTexture on cleanup");
            Assert.IsTrue(videoCode.Contains("vp.prepareCompleted") || videoCode.Contains("_videoPlayer.prepareCompleted"),
                "VideoEditorSpatialView must resize and bind preview RenderTexture in prepareCompleted");
            Assert.IsTrue(videoCode.Contains("vp.StepForward();"),
                "VideoEditorSpatialView must display the first video frame before play is pressed");
            Assert.IsTrue(videoCode.Contains("_videoPlayer.sendFrameReadyEvents = true;"),
                "VideoEditorSpatialView must enable sendFrameReadyEvents for PolySpatial frame syncing");
            Assert.IsTrue(videoCode.Contains("_videoPlayer.frameReady += OnPreviewFrameReady;"),
                "VideoEditorSpatialView must subscribe to frameReady");
            Assert.IsTrue(videoCode.Contains("PolySpatialObjectUtils.SetStreaming("),
                "VideoEditorSpatialView must mark preview RenderTexture as streaming for PolySpatial");
            Assert.IsTrue(videoCode.Contains("PolySpatialObjectUtils.MarkDirty("),
                "VideoEditorSpatialView must mark preview RenderTexture dirty for PolySpatial");
            var sliderActiveIdx = videoCode.IndexOf("_slider.gameObject.SetActive(true);", System.StringComparison.Ordinal);
            var prepareIdx = videoCode.IndexOf("_videoPlayer.Prepare();", sliderActiveIdx > 0 ? sliderActiveIdx : 0, System.StringComparison.Ordinal);
            Assert.IsTrue(sliderActiveIdx >= 0 && prepareIdx > sliderActiveIdx,
                "VideoEditorSpatialView must activate _slider GameObject before calling _videoPlayer.Prepare()");

            var viewCode = File.ReadAllText("Assets/MirageXR/View/Content/VideoContentView.cs");
            Assert.IsTrue(viewCode.Contains("videoPlayer.sendFrameReadyEvents = true;"),
                "VideoContentView must enable sendFrameReadyEvents for PolySpatial frame syncing");
            Assert.IsTrue(viewCode.Contains("videoPlayer.frameReady += OnVideoFrameReady;"),
                "VideoContentView must subscribe to frameReady");
            Assert.IsTrue(viewCode.Contains("PolySpatialObjectUtils.SetStreaming(_renderTexture, true);"),
                "VideoContentView must mark RenderTexture as streaming for PolySpatial");
            Assert.IsTrue(viewCode.Contains("PolySpatialObjectUtils.MarkDirty(_renderTexture);"),
                "VideoContentView must mark RenderTexture dirty for PolySpatial");
        }

        [Test]
        public void AudioEditorSpatial_SettingsLayoutControlsRowHeightsAndToggleOffsets()
        {
            var audioPrefab = File.ReadAllText("Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditor_Spatial.prefab");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(audioPrefab, @"--- !u!114 &960020003[\s\S]*?m_ChildControlHeight: 1"),
                "AudioSettingsGroup VerticalLayoutGroup must control child heights");
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(audioPrefab, @"--- !u!114 &960020005[\s\S]*?guid: 3245ec927659c4140ac4f8d17403cc18[\s\S]*?m_VerticalFit: 2"),
                "AudioSettingsGroup must have a ContentSizeFitter with vertical PreferredSize");
            foreach (var rtId in new[] { "7434586699603565472", "4540079233908033062", "5748926808597404022" })
            {
                Assert.IsTrue(
                    System.Text.RegularExpressions.Regex.IsMatch(audioPrefab, $@"--- !u!224 &{rtId}[\s\S]*?m_SizeDelta: \{{x: 420, y: 60\}}"),
                    $"AudioEditor_Spatial.prefab row {rtId} must have non-zero SizeDelta");
            }
            foreach (var piId in new[] { "3560453226605680261", "4636055251208387178" })
            {
                Assert.IsTrue(
                    System.Text.RegularExpressions.Regex.IsMatch(
                        audioPrefab,
                        $@"--- !u!1001 &{piId}[\s\S]*?target: \{{fileID: 4034244179049069174,[\s\S]*?propertyPath: m_AnchoredPosition\.x\s*value: -55"),
                    $"AudioEditor_Spatial.prefab toggle {piId} must use -55 X offset");
            }
        }

        [Test]
        public void SpatialCaptionSubdialogue_HasBlockingSpinnerOverlayAndSkipsGlobalLoadViewWhenOpen()
        {
            var subPrefab = File.ReadAllText("Assets/MirageXR/Utility.UiKit/Prefabs/UI_KIT_Spatial/SpatialCaptionSubdialogue.prefab");
            Assert.IsTrue(subPrefab.Contains("_loadingOverlay: {fileID: 100111}"),
                "SpatialCaptionSubdialogue.prefab must wire _loadingOverlay");
            Assert.IsTrue(subPrefab.Contains("m_Name: LoadingOverlay"),
                "SpatialCaptionSubdialogue.prefab must contain LoadingOverlay");
            Assert.IsTrue(subPrefab.Contains("guid: 06406f4a766de1c4a9c655ab194fb594"),
                "SpatialCaptionSubdialogue.prefab spinner must use WaitSpinner");
            Assert.IsTrue(subPrefab.Contains("guid: 18b9ac9b3148aa749afbfffce85773cf"),
                "SpatialCaptionSubdialogue.prefab spinner must use Waiter sprite");

            var subCode = File.ReadAllText("Assets/MirageXR/Player/Scripts/Spatial/SpatialCaptionSubdialogue.cs");
            Assert.IsTrue(subCode.Contains("SetLoading(true);"));
            Assert.IsTrue(subCode.Contains("SetLoading(false);"));
            Assert.IsTrue(subCode.Contains("_captionInputField.interactable = !isLoading;"));

            foreach (var editorPath in new[]
            {
                "Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatialView.cs",
                "Assets/MirageXR/ContentTypes/Image/Editors/Spatial/ImageEditorSpatialView.cs",
                "Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditorSpatialView.cs",
            })
            {
                var text = File.ReadAllText(editorPath);
                Assert.IsTrue(text.Contains("var useGlobalLoadView = _captionSubdialogue == null || !_captionSubdialogue.gameObject.activeInHierarchy;"),
                    $"{editorPath} must suppress global LoadView while SpatialCaptionSubdialogue is open");
            }
        }

        [Test]
        public void VideoContentView_SpatialFullscreen_UsesDoubleArmsLengthWorldLockedWithScrubberAndCaptionStrip()
        {
            var code = File.ReadAllText("Assets/MirageXR/View/Content/VideoContentView.cs");
            Assert.IsTrue(code.Contains("SpatialFullscreenDistance = 1.3f;"));
            Assert.IsTrue(code.Contains("SpatialFullscreenScale = 0.00075f;"));
            Assert.IsTrue(code.Contains("SpatialFullscreenWidth = 1440f;"));
            Assert.IsTrue(code.Contains("SpatialFullscreenHeight = 900f;"));
            Assert.IsTrue(code.Contains("CaptionStrip"));
            Assert.IsTrue(code.Contains("_fullscreenSlider.fillRect = fillRect;"));
            Assert.IsTrue(code.Contains("_fullscreenSlider.handleRect = handleRect;"));
            Assert.IsTrue(code.Contains("RecenterBtn"));

            var lateUpdateIdx = code.IndexOf("private void LateUpdate()", System.StringComparison.Ordinal);
            var lateUpdateEnd = code.IndexOf("private void UpdatePlaybackProgressAndCaptions()", lateUpdateIdx, System.StringComparison.Ordinal);
            var lateUpdateBody = code.Substring(lateUpdateIdx, lateUpdateEnd - lateUpdateIdx);
            Assert.IsFalse(lateUpdateBody.Contains("UpdateSpatialFullscreenPose()"),
                "Spatial fullscreen must be world-locked on open rather than head-locked every frame in LateUpdate");
        }

        [Test]
        public void SpatialMediaPicker_AndVisionOSNativeBridge_AreWiredAcrossAllSpatialEditors()
        {
            var swiftPath = "Assets/MirageXR/Plugins/VisionOS/VisionOSMediaPicker.swift";
            Assert.IsTrue(File.Exists(swiftPath), "VisionOSMediaPicker.swift must exist");
            Assert.IsTrue(File.Exists(swiftPath + ".meta"), "VisionOSMediaPicker.swift.meta must exist");
            var swift = File.ReadAllText(swiftPath);
            Assert.IsTrue(swift.Contains("@_cdecl(\"VisionOS_PickImage\")"));
            Assert.IsTrue(swift.Contains("@_cdecl(\"VisionOS_PickVideo\")"));
            Assert.IsTrue(swift.Contains("@_cdecl(\"VisionOS_PickAudio\")"));
            Assert.IsTrue(swift.Contains("openWindow"));
            Assert.IsTrue(swift.Contains("\"MirageXRMediaPicker\""));

            var scenePath = "Assets/MirageXR/Plugins/VisionOS/SwiftAppSupport/MirageXRMediaPickerInjectedScene.swift";
            Assert.IsTrue(File.Exists(scenePath), "MirageXRMediaPickerInjectedScene.swift must exist");
            Assert.IsTrue(File.Exists(scenePath + ".meta"), "MirageXRMediaPickerInjectedScene.swift.meta must exist");
            var sceneSwift = File.ReadAllText(scenePath);
            Assert.IsTrue(sceneSwift.Contains("struct MirageXRMediaPickerInjectedScene"));
            Assert.IsTrue(sceneSwift.Contains("WindowGroup(id: \"MirageXRMediaPicker\""));
            Assert.IsTrue(sceneSwift.Contains(".photosPicker("));
            Assert.IsTrue(sceneSwift.Contains(".fileImporter("));
            Assert.IsTrue(sceneSwift.Contains("dismissWindow"));

            var pickerCode = File.ReadAllText("Assets/MirageXR/Scripts/SpatialMediaPicker.cs");
            Assert.IsTrue(pickerCode.Contains("public static void PickImage("));
            Assert.IsTrue(pickerCode.Contains("public static void PickVideo("));
            Assert.IsTrue(pickerCode.Contains("public static void PickAudio("));
            Assert.IsTrue(pickerCode.Contains("public static Texture2D LoadImageTexture("));

            Assert.IsTrue(File.ReadAllText("Assets/MirageXR/ContentTypes/Image/Editors/Spatial/ImageEditorSpatialView.cs").Contains("SpatialMediaPicker.PickImage"));
            var imageSelectCode = File.ReadAllText("Assets/MirageXR/ContentTypes/ImageMarker/Editors/Spatial/ImageSelectPopupView.cs");
            Assert.IsTrue(imageSelectCode.Contains("SpatialMediaPicker.PickImage"));
            Assert.IsTrue(imageSelectCode.Contains("SpatialMediaPicker.LoadImageTexture"));
            Assert.IsFalse(imageSelectCode.Contains("NativeGallery.GetImageFromGallery"));
            Assert.IsTrue(File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatialView.cs").Contains("SpatialMediaPicker.PickVideo"));
            var audioCode = File.ReadAllText("Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditorSpatialView.cs");
            Assert.IsTrue(audioCode.Contains("SpatialMediaPicker.PickAudio"));
            Assert.IsTrue(audioCode.Contains("new Uri(path).AbsoluteUri"));
        }

        [Test]
        public void SpatialRecordingSubdialogue_IsSharedAcrossVideoAndAudioAndSupportsHeadlessAndVisionOSRecording()
        {
            var prefabPath = "Assets/MirageXR/Utility.UiKit/Prefabs/UI_KIT_Spatial/SpatialRecordingSubdialogue.prefab";
            Assert.IsTrue(File.Exists(prefabPath), "SpatialRecordingSubdialogue.prefab must exist");
            Assert.IsTrue(File.Exists(prefabPath + ".meta"), "SpatialRecordingSubdialogue.prefab.meta must exist");
            var subPrefab = File.ReadAllText(prefabPath);
            Assert.IsTrue(subPrefab.Contains("_txtTitle: {fileID: "));
            Assert.IsTrue(subPrefab.Contains("_txtTimer: {fileID: "));
            Assert.IsTrue(subPrefab.Contains("_txtHint: {fileID: "));
            Assert.IsTrue(subPrefab.Contains("_btnRecord: {fileID: "));
            Assert.IsTrue(subPrefab.Contains("_btnStop: {fileID: "));
            Assert.IsTrue(subPrefab.Contains("_btnBack: {fileID: "));

            Assert.IsTrue(File.ReadAllText("Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatial.prefab").Contains("_recordingSubdialogue: {fileID: "));
            Assert.IsTrue(File.ReadAllText("Assets/MirageXR/ContentTypes/Audio/Editors/Spatial/AudioEditor_Spatial.prefab").Contains("_recordingSubdialogue: {fileID: "));

            var recorder = File.ReadAllText("Assets/MirageXR/Scripts/EditorWebcamVideoRecorder.cs");
            Assert.IsTrue(recorder.Contains("StartHeadlessRecording("));
            Assert.IsTrue(recorder.Contains("RequestStopAndSave()"));
            Assert.IsTrue(recorder.Contains("RequestCancel()"));

            var swift = File.ReadAllText("Assets/MirageXR/Plugins/VisionOS/CameraAccess.swift");
            Assert.IsTrue(swift.Contains("@_cdecl(\"startVideoRecording\")"));
            Assert.IsTrue(swift.Contains("@_cdecl(\"stopVideoRecording\")"));
            Assert.IsTrue(swift.Contains("@_cdecl(\"cancelVideoRecording\")"));
            Assert.IsTrue(swift.Contains("AVAssetWriter"));

            var camCtrl = File.ReadAllText("Assets/MirageXR/Scripts/NativeCameraController.cs");
            Assert.IsTrue(camCtrl.Contains("StartVisionOSVideoRecording("));
            Assert.IsTrue(camCtrl.Contains("StopVisionOSVideoRecording("));
            Assert.IsTrue(camCtrl.Contains("CancelVisionOSVideoRecording()"));
        }
    }
}
