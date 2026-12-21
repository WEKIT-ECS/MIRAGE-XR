using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;

namespace Tests
{
    public class PunSceneSettingsPackagePathFixTests
    {
        private const string PunSceneSettingsTypeName = "Photon.Pun.PunSceneSettings, PhotonUnityNetworking.Editor";
        private const string FixTypeName = "MirageXR.Editor.PunSceneSettingsPackagePathFix, LocalBuildPipeline";

        [Test]
        public void PunSceneSettingsCsPath_ResolvesExistingAssetInPackage()
        {
            var punType = Type.GetType(PunSceneSettingsTypeName);
            Assert.NotNull(punType, "Expected Photon.Pun.PunSceneSettings type to be loaded.");

            var pathProperty = punType.GetProperty("PunSceneSettingsCsPath", BindingFlags.Static | BindingFlags.Public);
            Assert.NotNull(pathProperty, "Expected PunSceneSettingsCsPath property.");

            var path = pathProperty.GetValue(null) as string;
            Assert.IsFalse(string.IsNullOrEmpty(path), "PunSceneSettingsCsPath should not be empty.");
            Assert.IsTrue(
                path.StartsWith("Packages/", StringComparison.Ordinal) || path.StartsWith("Assets/", StringComparison.Ordinal),
                $"Expected Unity asset path starting with Packages/ or Assets/, got: {path}");
            Assert.IsTrue(
                path.EndsWith("/PunSceneSettingsFile.asset", StringComparison.Ordinal),
                $"Expected path ending with /PunSceneSettingsFile.asset, got: {path}");

            var asset = AssetDatabase.LoadAssetAtPath(path, punType);
            Assert.NotNull(asset, $"Expected PunSceneSettings asset to load at path: {path}");

            var instanceProperty = punType.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public);
            Assert.NotNull(instanceProperty, "Expected Instance property.");
            Assert.NotNull(instanceProperty.GetValue(null), "Expected PunSceneSettings.Instance to be non-null.");
        }

        [Test]
        public void EnsurePathResolved_RepopulatesEmptyCachedPath()
        {
            var punType = Type.GetType(PunSceneSettingsTypeName);
            Assert.NotNull(punType, "Expected Photon.Pun.PunSceneSettings type to be loaded.");

            var fixType = Type.GetType(FixTypeName);
            Assert.NotNull(fixType, "Expected MirageXR.Editor.PunSceneSettingsPackagePathFix type to be loaded.");

            var pathField = punType.GetField("punSceneSettingsCsPath", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(pathField, "Expected private static field punSceneSettingsCsPath.");

            var ensureMethod = fixType.GetMethod("EnsurePathResolved", BindingFlags.Static | BindingFlags.Public);
            Assert.NotNull(ensureMethod, "Expected public static method EnsurePathResolved.");

            var originalPath = pathField.GetValue(null) as string;
            try
            {
                pathField.SetValue(null, null);
                ensureMethod.Invoke(null, null);

                var resolvedPath = pathField.GetValue(null) as string;
                Assert.IsFalse(string.IsNullOrEmpty(resolvedPath), "EnsurePathResolved should repopulate punSceneSettingsCsPath.");
                Assert.NotNull(
                    AssetDatabase.LoadAssetAtPath(resolvedPath, punType),
                    $"Expected resolved PunSceneSettings asset to exist at: {resolvedPath}");
            }
            finally
            {
                if (!string.IsNullOrEmpty(originalPath))
                {
                    pathField.SetValue(null, originalPath);
                }
                else
                {
                    ensureMethod.Invoke(null, null);
                }
            }
        }
    }
}
