#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

#if UNITY_EDITOR
using System.IO;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Where the package's own files sit in the editor. The package can be read-only (installed by Git URL,
    /// so it lives in Library/PackageCache), so nothing is written next to it: the helper is run from the
    /// package's Binaries~ folder and the generated ini lives in Library.
    /// </summary>
    public static class AdtPaths
    {
        public const string AgsPackageName = "com.accelbyte.unitysdk";

        private static string packageRoot_;

        /// <summary>Folder on disk of the package this code came from, or null when not known (yet).</summary>
        public static string PackageRoot
        {
            get
            {
                if (packageRoot_ == null)
                {
                    // Only a found answer is kept: the Package Manager may not be able to answer yet.
                    var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(AdtPaths).Assembly);
                    packageRoot_ = info?.resolvedPath;
                }

                return packageRoot_;
            }
        }

        /// <summary>
        /// Folder of the helper and its side files. When the package folder is not known the path does not
        /// exist, so callers report the files as missing instead of failing.
        /// </summary>
        public static string BinariesPath => Path.Combine(PackageRoot ?? string.Empty, CrashReporterNames.BinariesFolder);

        /// <summary>The generated ini Play Mode reads, in Library so the project's Assets stay untouched.</summary>
        public static string EditorIniPath =>
            Path.GetFullPath(Path.Combine("Library", CrashReporterNames.FolderName, CrashReporterNames.IniFileName));

    }
}
#endif
