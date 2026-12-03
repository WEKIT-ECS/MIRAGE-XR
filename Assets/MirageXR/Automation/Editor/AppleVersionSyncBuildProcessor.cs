using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
#if UNITY_IOS || UNITY_VISIONOS
using UnityEditor.iOS.Xcode;
#endif

namespace MirageXR
{
    /// <summary>
    /// Keeps Info.plist version keys in sync with Xcode build settings for iOS and visionOS builds.
    /// Unity exports literal strings for CFBundleShortVersionString and CFBundleVersion into Info.plist,
    /// which causes Xcode to ignore MARKETING_VERSION / CURRENT_PROJECT_VERSION edits in project.pbxproj.
    /// This processor copies the active Unity version/build number into project.pbxproj and switches
    /// Info.plist to reference $(MARKETING_VERSION) and $(CURRENT_PROJECT_VERSION).
    /// </summary>
    public class AppleVersionSyncBuildProcessor : IPostprocessBuildWithReport
    {
        private const string MarketingVersionVar = "$(MARKETING_VERSION)";
        private const string BuildNumberVar = "$(CURRENT_PROJECT_VERSION)";

        // Run after default Unity/package post-processors.
        public int callbackOrder => 20;

        public void OnPostprocessBuild(BuildReport report)
        {
            var platform = report.summary.platform;
            if (platform != BuildTarget.iOS && platform != BuildTarget.VisionOS)
                return;

#if UNITY_IOS || UNITY_VISIONOS
            var outputPath = report.summary.outputPath;
            var plistPath = Path.Combine(outputPath, "Info.plist");
            var xcodeProjName = platform == BuildTarget.VisionOS ? "Unity-VisionOS.xcodeproj" : "Unity-iPhone.xcodeproj";
            var pbxPath = Path.Combine(outputPath, xcodeProjName, "project.pbxproj");

            if (!File.Exists(plistPath) || !File.Exists(pbxPath))
                return;

            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);

            var plistVersion = plist.root["CFBundleShortVersionString"]?.AsString();
            var plistBuild = plist.root["CFBundleVersion"]?.AsString();

            var marketingVersion = ResolveValue(PlayerSettings.bundleVersion, plistVersion);
            var buildNumber = ResolveBuildNumber(platform, plistBuild);

            var pbx = new PBXProject();
            pbx.ReadFromFile(pbxPath);

            var mainTargetGuid = pbx.GetUnityMainTargetGuid();
            if (!string.IsNullOrEmpty(mainTargetGuid))
            {
                if (!string.IsNullOrEmpty(marketingVersion))
                {
                    pbx.SetBuildProperty(mainTargetGuid, "MARKETING_VERSION", marketingVersion);
                }

                if (!string.IsNullOrEmpty(buildNumber))
                {
                    pbx.SetBuildProperty(mainTargetGuid, "CURRENT_PROJECT_VERSION", buildNumber);
                }

                pbx.WriteToFile(pbxPath);
            }

            plist.root.SetString("CFBundleShortVersionString", MarketingVersionVar);
            plist.root.SetString("CFBundleVersion", BuildNumberVar);
            plist.WriteToFile(plistPath);

            Debug.Log($"[AppleVersionSyncBuildProcessor] Synced {platform} version {marketingVersion} ({buildNumber}) to project.pbxproj and switched Info.plist to build setting variables.");
#endif
        }

#if UNITY_IOS || UNITY_VISIONOS
        private static string ResolveBuildNumber(BuildTarget platform, string plistBuild)
        {
            if (platform == BuildTarget.iOS)
            {
                return ResolveValue(PlayerSettings.iOS.buildNumber, plistBuild);
            }

            return ResolveValue(null, plistBuild);
        }

        private static string ResolveValue(string preferred, string fallbackFromPlist)
        {
            if (!string.IsNullOrWhiteSpace(preferred))
                return preferred.Trim();

            if (!string.IsNullOrWhiteSpace(fallbackFromPlist) && !fallbackFromPlist.StartsWith("$("))
                return fallbackFromPlist.Trim();

            return null;
        }
#endif
    }
}
