#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Stops an iOS build that has both this package and the ADT v1 Unity SDK.
    /// On iOS both are static libraries linked into the one app, and both hold the same C functions (called through
    /// __Internal) and the same third-party libraries. Xcode then either fails with duplicate symbols or, worse,
    /// links without an error and lets one SDK call the other's native code. Until the two can be told apart
    /// in the native code, the two cannot ship in the same iOS app. Windows and Android are not affected.
    /// The check runs whether this package is switched on or off, because its library is linked either way.
    /// Both parts of ADT v1 count: its iOS library, and its C# assembly. Without its own library, ADT v1's C# code
    /// still calls the same C functions through __Internal, and they would run this package's native code.
    /// </summary>
    public class AdtIosAdtV1Guard : IPreprocessBuildWithReport
    {
        /// <summary>File name of the ADT v1 Unity SDK's iOS library.</summary>
        private const string AdtV1IosLibrary = "libADT.a";

        /// <summary>Name of the ADT v1 Unity SDK's runtime assembly (its file is AccelByte.BlackBox.asmdef).</summary>
        private const string AdtV1Assembly = "com.accelbyte.blackbox";

        // Before the other build steps of this package, so nothing is written for a build that stops here.
        public int callbackOrder => -100;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.iOS)
            {
                return;
            }

            List<string> found = FindAdtV1InIosBuild();
            if (found.Count == 0)
            {
                return;
            }

            string message = "AccelByte Crash Reporter and the ADT v1 Unity SDK cannot be in the same iOS build yet: "
                + "both build native code with the same names into the app. "
                + $"Found ADT v1 in this iOS build: {string.Join(", ", found)}. "
                + "For iOS, leave out the whole ADT v1 Unity SDK (its assembly and its libADT.a), or remove the "
                + "AccelByte Crash Reporter. Leaving out only libADT.a is not enough. "
                + "Windows and Android builds can keep both.";
            Logger.LogError(message);
            throw new BuildFailedException(message);
        }

        /// <summary>
        /// True when this check stops the build. Unity still runs the other build steps after a step throws, so
        /// the package's other steps use this to write nothing for a build that is going to fail.
        /// </summary>
        internal static bool StopsBuild(BuildTarget target)
        {
            return target == BuildTarget.iOS && FindAdtV1InIosBuild().Count > 0;
        }

        /// <summary>Returns the parts of ADT v1 that would go into an iOS build (empty when there are none).</summary>
        private static List<string> FindAdtV1InIosBuild()
        {
            var found = new List<string>();

            string library = FindAdtV1IosLibrary();
            if (library != null)
            {
                found.Add($"library '{library}'");
            }

            string assemblyDefinition = FindAdtV1IosAssembly();
            if (assemblyDefinition != null)
            {
                found.Add($"assembly '{AdtV1Assembly}' ('{assemblyDefinition}')");
            }

            return found;
        }

        /// <summary>Returns the asset path of an ADT v1 iOS library that would go into this build, or null.</summary>
        private static string FindAdtV1IosLibrary()
        {
            foreach (PluginImporter importer in PluginImporter.GetAllImporters())
            {
                if (importer == null || string.IsNullOrEmpty(importer.assetPath))
                {
                    continue;
                }

                if (string.Equals(Path.GetFileName(importer.assetPath), AdtV1IosLibrary, StringComparison.OrdinalIgnoreCase)
                    && GoesIntoIosBuild(importer))
                {
                    return importer.assetPath;
                }
            }

            return null;
        }

        /// <summary>
        /// ADT v1 ships its iOS library marked for "Any Platform", not for iOS, so the iOS flag alone is not enough.
        /// </summary>
        private static bool GoesIntoIosBuild(PluginImporter importer)
        {
            return importer.GetCompatibleWithAnyPlatform()
                ? !importer.GetExcludeFromAnyPlatform(BuildTarget.iOS)
                : importer.GetCompatibleWithPlatform(BuildTarget.iOS);
        }

        /// <summary>
        /// Returns the path of ADT v1's assembly definition when its assembly would go into an iOS build, or null.
        /// Reads the platform lists of the assembly definition itself, so the result does not depend on the
        /// editor's active build target.
        /// </summary>
        private static string FindAdtV1IosAssembly()
        {
            string path = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(AdtV1Assembly);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

            AssemblyDefinitionPlatforms platforms;
            try
            {
                platforms = UnityEngine.JsonUtility.FromJson<AssemblyDefinitionPlatforms>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                // Unreadable: count it, as Unity would still compile it for every platform.
                Logger.LogWarning($"Could not read '{path}' ({e.Message}); counting it as part of the iOS build.");
                return path;
            }

            bool hasInclude = platforms?.includePlatforms != null && platforms.includePlatforms.Length > 0;
            bool inIos = hasInclude
                ? Array.IndexOf(platforms.includePlatforms, "iOS") >= 0
                : platforms?.excludePlatforms == null || Array.IndexOf(platforms.excludePlatforms, "iOS") < 0;
            return inIos ? path : null;
        }

        /// <summary>The platform lists of an assembly definition file.</summary>
        [Serializable]
        private class AssemblyDefinitionPlatforms
        {
            public string[] includePlatforms;
            public string[] excludePlatforms;
        }
    }
}
