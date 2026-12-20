#if UNITY_EDITOR
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR.EditorTools
{
    /// <summary>
    /// Idempotent Unity Editor utility to add and wire VirtualInstructor-style settings toggles
    /// and caption inputs into the Mobile and Spatial Video/Image editor prefabs using PrefabUtility.
    /// Run via menu: MirageXR -> Setup Media Augmentation Prefabs.
    /// </summary>
    public static class MediaAugmentationsPrefabSetup
    {
        private const string MobileTogglePrefabPath = "Assets/MirageXR/ContentTypes/VirtualInstructor/Editors/Mobile/Prefabs/Toggle Item.prefab";
        private const string SpatialTogglePrefabPath = "Assets/MirageXR/Utility.UiKit/Prefabs/UI_KIT_Spatial/Toggles/ToggleText_Item.prefab";

        private const string MobileVideoEditorPath = "Assets/MirageXR/ContentTypes/Video/Editors/Mobile/VideoEditor.prefab";
        private const string SpatialVideoEditorPath = "Assets/MirageXR/ContentTypes/Video/Editors/Spatial/VideoEditorSpatial.prefab";
        private const string MobileImageEditorPath = "Assets/MirageXR/ContentTypes/Image/Editors/Mobile/ImageEditor.prefab";
        private const string SpatialImageEditorPath = "Assets/MirageXR/ContentTypes/Image/Editors/Spatial/ImageEditorSpatial_v2.prefab";

        [MenuItem("MirageXR/Setup Media Augmentation Prefabs")]
        public static void SetupAll()
        {
            var mobileTogglePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MobileTogglePrefabPath);
            var spatialTogglePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SpatialTogglePrefabPath);

            if (mobileTogglePrefab == null || spatialTogglePrefab == null)
            {
                Debug.LogError("[MediaAugmentationsPrefabSetup] Could not load VirtualInstructor toggle prefabs.");
                return;
            }

            SetupMobileVideoEditor(mobileTogglePrefab);
            SetupSpatialVideoEditor(spatialTogglePrefab);
            SetupMobileImageEditor(mobileTogglePrefab);
            SetupSpatialImageEditor(spatialTogglePrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[MediaAugmentationsPrefabSetup] Completed wiring all Video and Image editor prefabs.");
        }

        private static void SetupMobileVideoEditor(GameObject togglePrefab)
        {
            using var scope = new PrefabUtility.EditPrefabContentsScope(MobileVideoEditorPath);
            var root = scope.prefabContentsRoot;
            var view = root.GetComponent<VideoEditorView>();
            if (view == null)
            {
                Debug.LogError("[MediaAugmentationsPrefabSetup] VideoEditorView missing on Mobile VideoEditor.prefab");
                return;
            }

            var container = EnsureSettingsContainer(root.transform, "VideoSettingsGroup", isMobile: true);
            var so = new SerializedObject(view);

            so.FindProperty("_toggleAutoPlay").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_AutoPlay", "Play immediately", true);
            so.FindProperty("_toggleMute").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_Mute", "Mute video", false);
            so.FindProperty("_toggleFullscreen").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_Fullscreen", "Fullscreen", false);
            so.FindProperty("_toggleBillboard").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_Billboard", "Always turn towards user", true);
            so.FindProperty("_togglePerspectivePlacement").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_Perspective", "Place in capture perspective", false);

            so.FindProperty("_captionInputField").objectReferenceValue = EnsureCaptionInput(container, "CaptionInputField", "Video caption...", isMobile: true);
            so.FindProperty("_btnGenerateCaption").objectReferenceValue = EnsureButton(container, "Btn_GenerateCaption", "Generate captions", isMobile: true);

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetupSpatialVideoEditor(GameObject togglePrefab)
        {
            using var scope = new PrefabUtility.EditPrefabContentsScope(SpatialVideoEditorPath);
            var root = scope.prefabContentsRoot;
            var view = root.GetComponent<VideoEditorSpatialView>();
            if (view == null)
            {
                Debug.LogError("[MediaAugmentationsPrefabSetup] VideoEditorSpatialView missing on VideoEditorSpatial.prefab");
                return;
            }

            var container = EnsureSettingsContainer(root.transform, "VideoSettingsGroup", isMobile: false);
            var so = new SerializedObject(view);

            so.FindProperty("_toggleAutoPlay").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_AutoPlay", "Play immediately", true);
            so.FindProperty("_toggleMute").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_Mute", "Mute video", false);
            so.FindProperty("_toggleBillboard").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_Billboard", "Always turn towards user", true);
            so.FindProperty("_togglePerspectivePlacement").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_Perspective", "Place in capture perspective", false);

            so.FindProperty("_captionInputField").objectReferenceValue = EnsureCaptionInput(container, "CaptionInputField", "Video caption...", isMobile: false);
            if (so.FindProperty("_btnGenerateCaption").objectReferenceValue == null)
            {
                so.FindProperty("_btnGenerateCaption").objectReferenceValue = EnsureButton(container, "Btn_GenerateCaption", "Generate captions", isMobile: false);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetupMobileImageEditor(GameObject togglePrefab)
        {
            using var scope = new PrefabUtility.EditPrefabContentsScope(MobileImageEditorPath);
            var root = scope.prefabContentsRoot;
            var view = root.GetComponent<ImageEditorView>();
            if (view == null)
            {
                Debug.LogError("[MediaAugmentationsPrefabSetup] ImageEditorView missing on Mobile ImageEditor.prefab");
                return;
            }

            var container = EnsureSettingsContainer(root.transform, "ImageSettingsGroup", isMobile: true);
            var so = new SerializedObject(view);

            so.FindProperty("_toggleBillboard").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_Billboard", "Always turn towards user", true);
            so.FindProperty("_togglePerspectivePlacement").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_Perspective", "Place in capture perspective", false);
            if (so.FindProperty("_btnGenerateCaption").objectReferenceValue == null)
            {
                so.FindProperty("_btnGenerateCaption").objectReferenceValue = EnsureButton(container, "Btn_GenerateCaption", "Generate caption", isMobile: true);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetupSpatialImageEditor(GameObject togglePrefab)
        {
            using var scope = new PrefabUtility.EditPrefabContentsScope(SpatialImageEditorPath);
            var root = scope.prefabContentsRoot;
            var view = root.GetComponent<ImageEditorSpatialView>();
            if (view == null)
            {
                Debug.LogError("[MediaAugmentationsPrefabSetup] ImageEditorSpatialView missing on ImageEditorSpatial_v2.prefab");
                return;
            }

            var container = EnsureSettingsContainer(root.transform, "ImageSettingsGroup", isMobile: false);
            var so = new SerializedObject(view);

            so.FindProperty("_toggleBillboard").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_Billboard", "Always turn towards user", true);
            so.FindProperty("_togglePerspectivePlacement").objectReferenceValue = EnsureToggle(container, togglePrefab, "Toggle_Perspective", "Place in capture perspective", false);
            so.FindProperty("_captionInputField").objectReferenceValue = EnsureCaptionInput(container, "CaptionInputField", "Image caption...", isMobile: false);

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform EnsureSettingsContainer(Transform root, string name, bool isMobile)
        {
            var existing = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
            if (existing != null)
            {
                return existing;
            }

            // Prefer an existing Content or TopPanel VerticalLayoutGroup if available
            var parent = root.GetComponentsInChildren<VerticalLayoutGroup>(true)
                             .FirstOrDefault(v => v.name == "Content" || v.name == "TopPanel")?.transform ?? root;

            var go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            go.transform.SetParent(parent, false);

            var layout = go.GetComponent<VerticalLayoutGroup>();
            layout.spacing = isMobile ? 12f : 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = go.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            return go.transform;
        }

        private static Toggle EnsureToggle(Transform parent, GameObject prefab, string objectName, string label, bool defaultOn)
        {
            var existing = parent.Find(objectName);
            var go = existing != null ? existing.gameObject : (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = objectName;

            var tmp = go.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null)
            {
                tmp.text = label;
            }

            var toggle = go.GetComponentInChildren<Toggle>(true);
            if (toggle != null)
            {
                toggle.isOn = defaultOn;
            }

            return toggle;
        }

        private static TMP_InputField EnsureCaptionInput(Transform parent, string objectName, string placeholderText, bool isMobile)
        {
            var existing = parent.Find(objectName);
            if (existing != null)
            {
                return existing.GetComponent<TMP_InputField>();
            }

            var go = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(TMP_InputField), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.16f, 0.16f, 0.18f, 0.95f);

            var le = go.GetComponent<LayoutElement>();
            le.minHeight = isMobile ? 96f : 44f;

            var textArea = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(go.transform, false);
            var areaRt = textArea.GetComponent<RectTransform>();
            areaRt.anchorMin = Vector2.zero;
            areaRt.anchorMax = Vector2.one;
            areaRt.offsetMin = new Vector2(12, 8);
            areaRt.offsetMax = new Vector2(-12, -8);

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(textArea.transform, false);
            var textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;
            var tmpText = textGo.GetComponent<TextMeshProUGUI>();
            tmpText.color = Color.white;
            tmpText.fontSize = isMobile ? 28 : 16;

            var phGo = new GameObject("Placeholder", typeof(RectTransform), typeof(TextMeshProUGUI));
            phGo.transform.SetParent(textArea.transform, false);
            var phRt = phGo.GetComponent<RectTransform>();
            phRt.anchorMin = Vector2.zero;
            phRt.anchorMax = Vector2.one;
            phRt.offsetMin = Vector2.zero;
            phRt.offsetMax = Vector2.zero;
            var tmpPh = phGo.GetComponent<TextMeshProUGUI>();
            tmpPh.text = placeholderText;
            tmpPh.color = new Color(1f, 1f, 1f, 0.45f);
            tmpPh.fontSize = isMobile ? 28 : 16;
            tmpPh.fontStyle = FontStyles.Italic;

            var input = go.GetComponent<TMP_InputField>();
            input.textViewport = areaRt;
            input.textComponent = tmpText;
            input.placeholder = tmpPh;
            input.lineType = TMP_InputField.LineType.MultiLineNewline;
            return input;
        }

        private static Button EnsureButton(Transform parent, string objectName, string label, bool isMobile)
        {
            var existing = parent.Find(objectName);
            if (existing != null)
            {
                return existing.GetComponent<Button>();
            }

            var go = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.18f, 0.49f, 0.47f, 1f);
            go.GetComponent<LayoutElement>().minHeight = isMobile ? 76f : 38f;

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            var rt = textGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var tmp = textGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = isMobile ? 28 : 16;

            return go.GetComponent<Button>();
        }
    }
}
#endif
