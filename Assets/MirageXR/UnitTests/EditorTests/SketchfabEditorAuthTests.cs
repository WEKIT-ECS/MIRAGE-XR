using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Tests
{
    public class SketchfabEditorAuthTests
    {
        private const string MobileEditorPrefabPath = "Assets/MirageXR/ContentTypes/3DModel/Editors/Mobile/3DModelEditor.prefab";
        private const string SpatialEditorPrefabPath = "Assets/MirageXR/ContentTypes/3DModel/Editors/SpatialUI/3DModelEditor_Spatial.prefab";
        private const string MobileEditorScriptPath = "Assets/MirageXR/ContentTypes/3DModel/Editors/Mobile/ModelEditorView.cs";
        private const string SpatialEditorScriptPath = "Assets/MirageXR/ContentTypes/3DModel/Editors/SpatialUI/ModelEditorSpatialView.cs";

        [Test]
        public void ModelEditorPrefabs_HaveNoDuplicateFileIdsOrMissingInternalRefs()
        {
            foreach (var path in new[] { MobileEditorPrefabPath, SpatialEditorPrefabPath })
            {
                Assert.IsTrue(File.Exists(path), $"Missing prefab: {path}");
                var text = File.ReadAllText(path);
                var ids = Regex.Matches(text, @"^--- !u!\d+ &(\d+)", RegexOptions.Multiline)
                    .Cast<Match>()
                    .Select(m => m.Groups[1].Value)
                    .ToList();

                var duplicates = ids.GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                Assert.IsEmpty(duplicates, $"Duplicate fileIDs in {path}: {string.Join(", ", duplicates)}");

                var idSet = new HashSet<string>(ids);
                var missing = Regex.Matches(text, @"\{fileID: (\d+)\}")
                    .Cast<Match>()
                    .Select(m => m.Groups[1].Value)
                    .Distinct()
                    .Where(r => r != "0" && !idSet.Contains(r))
                    .ToList();
                Assert.IsEmpty(missing, $"Missing internal fileID refs in {path}: {string.Join(", ", missing)}");
            }
        }

        [Test]
        public void ModelEditorPrefabs_WireSketchfabLoginPopups()
        {
            var mobilePrefab = File.ReadAllText(MobileEditorPrefabPath);
            StringAssert.Contains(
                "_sketchfabLoginViewPrefab: {fileID: 3536220433926564289, guid: c882e7064d8cdf94fad3f1ad32318540,\n    type: 3}",
                mobilePrefab);

            var spatialPrefab = File.ReadAllText(SpatialEditorPrefabPath);
            StringAssert.Contains(
                "_sketchfabSignInPopupViewPrefab: {fileID: 8244413142056351247, guid: d8365dd3603e94d4ca069d12fd798b71,\n    type: 3}",
                spatialPrefab);
        }

        [Test]
        public void ModelEditors_RestoreInteractableInFinallyAndPromptLoginOnUnauthorized()
        {
            var mobileCode = File.ReadAllText(MobileEditorScriptPath);
            StringAssert.Contains("finally", mobileCode);
            StringAssert.Contains("sketchfabListItem.Interactable = true;", mobileCode);
            StringAssert.Contains("PopupsViewer.Instance.Show(_sketchfabLoginViewPrefab);", mobileCode);
            StringAssert.Contains("SketchfabListItemStatus.Cloud", mobileCode);
            StringAssert.DoesNotContain("//TODO: show sketchfab auth screen", mobileCode);

            var spatialCode = File.ReadAllText(SpatialEditorScriptPath);
            StringAssert.Contains("finally", spatialCode);
            StringAssert.Contains("sketchfabListItem.Interactable = true;", spatialCode);
            StringAssert.Contains("PopupsViewer.Instance.Show(_sketchfabSignInPopupViewPrefab);", spatialCode);
            StringAssert.Contains("SketchfabListItemStatus.Cloud", spatialCode);
            StringAssert.DoesNotContain("//TODO: show sketchfab auth screen", spatialCode);
        }
    }
}
