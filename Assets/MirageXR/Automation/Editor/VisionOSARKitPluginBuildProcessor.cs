using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
#if UNITY_VISIONOS
using UnityEditor.iOS.Xcode;
#endif

namespace MirageXR
{
    /// <summary>
    /// Workaround for an upstream packaging bug in com.unity.xr.arkit 6.7.1:
    /// Runtime/iOS/RoomCaptureSessionWrapper.swift unconditionally imports Apple's iOS-only
    /// RoomPlan framework, yet its .meta enables VisionOS and ARKitBuildProcessor omits it
    /// from runtimePluginNames. This processor excludes the Swift plugin on non-iOS builds
    /// and strips any stale reference from existing (Append) visionOS Xcode projects.
    /// </summary>
    public class VisionOSARKitPluginBuildProcessor : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private const string RoomCapturePluginFilename = "RoomCaptureSessionWrapper.swift";
        private const string RoomCaptureXcodeRelPath = "Libraries/com.unity.xr.arkit/Runtime/iOS/RoomCaptureSessionWrapper.swift";
        private const string VisionOSXcodeProjName = "Unity-VisionOS.xcodeproj";

        // Run after ARKitBuildProcessor (callbackOrder 0) so our delegate takes precedence.
        public int callbackOrder => 10;

        public void OnPreprocessBuild(BuildReport report)
        {
            var includeInBuild = report.summary.platform == BuildTarget.iOS;

            foreach (var plugin in PluginImporter.GetAllImporters())
            {
                if (plugin == null || string.IsNullOrEmpty(plugin.assetPath))
                    continue;

                if (plugin.assetPath.EndsWith(RoomCapturePluginFilename, StringComparison.OrdinalIgnoreCase) &&
                    plugin.assetPath.IndexOf("com.unity.xr.arkit", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    plugin.SetIncludeInBuildDelegate(_ => includeInBuild);
                    if (!includeInBuild)
                    {
                        Debug.Log($"[VisionOSARKitPluginBuildProcessor] Excluding iOS-only {plugin.assetPath} from {report.summary.platform} build.");
                    }
                }
            }
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.VisionOS)
                return;

#if UNITY_VISIONOS
            var outputPath = report.summary.outputPath;
            var pbxPath = Path.Combine(outputPath, VisionOSXcodeProjName, "project.pbxproj");
            if (File.Exists(pbxPath))
            {
                var pbx = new PBXProject();
                pbx.ReadFromFile(pbxPath);

                var fileGuid = pbx.FindFileGuidByRealPath(RoomCaptureXcodeRelPath);
                if (string.IsNullOrEmpty(fileGuid))
                {
                    fileGuid = pbx.FindFileGuidByProjectPath(RoomCaptureXcodeRelPath);
                }

                if (!string.IsNullOrEmpty(fileGuid))
                {
                    var frameworkTarget = pbx.GetUnityFrameworkTargetGuid();
                    var mainTarget = pbx.GetUnityMainTargetGuid();

                    if (!string.IsNullOrEmpty(frameworkTarget))
                        pbx.RemoveFileFromBuild(frameworkTarget, fileGuid);
                    if (!string.IsNullOrEmpty(mainTarget))
                        pbx.RemoveFileFromBuild(mainTarget, fileGuid);

                    pbx.RemoveFile(fileGuid);
                    pbx.WriteToFile(pbxPath);
                    Debug.Log($"[VisionOSARKitPluginBuildProcessor] Removed stale {RoomCaptureXcodeRelPath} from {pbxPath}.");
                }
            }

            var exportedSwiftPath = Path.Combine(outputPath, RoomCaptureXcodeRelPath);
            if (File.Exists(exportedSwiftPath))
            {
                File.Delete(exportedSwiftPath);
                Debug.Log($"[VisionOSARKitPluginBuildProcessor] Deleted stale {exportedSwiftPath}.");
            }
#endif
        }
    }
}
