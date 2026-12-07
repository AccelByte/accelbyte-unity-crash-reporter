#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Keeps this package's native DLLs out of dedicated server builds. ADT is for game clients only, and
    /// its C# assemblies are already left out of server builds by their UNITY_SERVER define constraint; this
    /// does the same for the DLLs.
    /// </summary>
    /// <remarks>
    /// In its own assembly with no references and no define constraint, because the other ADT assemblies
    /// do not compile while the Dedicated Server target is active. Uses an include-in-build delegate
    /// rather than changing import settings, since a package installed by Git URL is read-only.
    /// </remarks>
    public class AdtServerBuildExclusion : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        // CrashReporterNames.PackageName + "/Plugins/": spelled out because this assembly cannot reference the
        // runtime one. Change both when the package is renamed.
        private const string AdtNativeFolder = "Packages/com.accelbyte.crashreporter/Plugins/";

        private static bool excludeFromThisBuild_;

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            excludeFromThisBuild_ = IsServerBuild(report);

            foreach (var importer in PluginImporter.GetAllImporters())
            {
                if (importer.assetPath != null
                    && importer.assetPath.StartsWith(AdtNativeFolder, StringComparison.Ordinal))
                {
                    importer.SetIncludeInBuildDelegate(_ => !excludeFromThisBuild_);
                }
            }
        }

        /// <summary>
        /// A dedicated server build, however it was asked for: the Dedicated Server build subtarget, the
        /// older headless build option, or a UNITY_SERVER scripting define (how the AccelByte SDK CI does it).
        /// </summary>
        public static bool IsServerBuild(BuildReport report)
        {
            // EnableHeadlessMode is obsolete (a warning, not an error) in every supported editor, 2021.3 included.
#pragma warning disable CS0618
            if (report != null && (report.summary.options & BuildOptions.EnableHeadlessMode) != 0)
#pragma warning restore CS0618
            {
                return true;
            }

            // The subtarget of this build, which a script can set without changing the editor's own setting.
            StandaloneBuildSubtarget subtarget = report != null
                && BuildPipeline.GetBuildTargetGroup(report.summary.platform) == BuildTargetGroup.Standalone
                    ? report.summary.GetSubtarget<StandaloneBuildSubtarget>()
                    : EditorUserBuildSettings.standaloneBuildSubtarget;
            if (subtarget == StandaloneBuildSubtarget.Server)
            {
                return true;
            }

            var group = report != null
                ? BuildPipeline.GetBuildTargetGroup(report.summary.platform)
                : BuildTargetGroup.Standalone;
            string defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.FromBuildTargetGroup(group))
                ?? string.Empty;
            return Array.IndexOf(defines.Split(';'), "UNITY_SERVER") >= 0;
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            excludeFromThisBuild_ = false;
        }
    }
}
