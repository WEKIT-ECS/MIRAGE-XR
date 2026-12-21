using System;
using System.IO;
using System.Reflection;
using UnityEditor;

namespace MirageXR.Editor
{
    public static class PunSceneSettingsPackagePathFix
    {
        private const string PunSceneSettingsTypeName = "Photon.Pun.PunSceneSettings, PhotonUnityNetworking.Editor";
        private const string PathFieldName = "punSceneSettingsCsPath";
        private const string SettingsFileName = "PunSceneSettingsFile.asset";
        private const string DefaultPackageAssetPath =
            "Packages/com.wekit-ecs.MirageXR-conciliator/Photon/PhotonUnityNetworking/Code/Editor/" + SettingsFileName;

        [InitializeOnLoadMethod]
        public static void EnsurePathResolved()
        {
            var punSceneSettingsType = Type.GetType(PunSceneSettingsTypeName);
            if (punSceneSettingsType == null)
            {
                return;
            }

            var pathField = punSceneSettingsType.GetField(PathFieldName, BindingFlags.Static | BindingFlags.NonPublic);
            if (pathField == null)
            {
                return;
            }

            var currentPath = pathField.GetValue(null) as string;
            if (!string.IsNullOrEmpty(currentPath))
            {
                return;
            }

            var resolvedPath = ResolveSettingsAssetPath();
            if (!string.IsNullOrEmpty(resolvedPath))
            {
                pathField.SetValue(null, resolvedPath);
            }
        }

        public static string ResolveSettingsAssetPath()
        {
            var assetGuids = AssetDatabase.FindAssets("t:PunSceneSettings");
            foreach (var guid in assetGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.IsNullOrEmpty(path))
                {
                    return path;
                }
            }

            var scriptGuids = AssetDatabase.FindAssets("PunSceneSettings t:MonoScript");
            foreach (var guid in scriptGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.IsNullOrEmpty(path) && Path.GetFileName(path) == "PunSceneSettings.cs")
                {
                    var directory = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(directory))
                    {
                        return directory.Replace('\\', '/') + "/" + SettingsFileName;
                    }
                }
            }

            if (File.Exists(Path.GetFullPath(DefaultPackageAssetPath)))
            {
                return DefaultPackageAssetPath;
            }

            return null;
        }
    }
}
