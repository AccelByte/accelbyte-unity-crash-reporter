#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Build steps for ADT on Android and iOS.
    /// A mobile player reads the ini (and on Android cacert.pem) from StreamingAssets/AccelByteCrashReporter/ inside the app,
    /// and a package cannot carry StreamingAssets, so the files are written into Assets/StreamingAssets for
    /// the length of the build and removed afterwards. Only files this step created are removed, also after
    /// a failed or cancelled build (on the next domain reload). Files already in the project are left alone.
    /// </summary>
    [InitializeOnLoad]
    public class AdtMobileBuildFiles : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private const string CertFile = "cacert.pem";
        private const string StreamingAssets = "Assets/StreamingAssets";

        /// <summary>Paths this step created, so they can be removed even when the build never finished.</summary>
        private const string RecordPath = "Library/" + CrashReporterNames.FolderName + "/AdtMobileBuildFiles.txt";

        public int callbackOrder => 0;

        static AdtMobileBuildFiles()
        {
            // A failed or cancelled build never reaches the post-process step.
            EditorApplication.delayCall += RemoveCreated;
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            RemoveCreated();

            if (!IsMobileTarget(report.summary.platform) || AdtIosAdtV1Guard.StopsBuild(report.summary.platform))
            {
                return;
            }

            AdtConfig config = AdtConfigSync.ReadSavedConfig();
            if (config == null || !config.EnableAdt)
            {
                return;
            }

            var created = new List<string>();
            string blackBoxFolder = Path.Combine(StreamingAssets, BlackBoxConfig.BLACKBOX_DIRECTORY);
            CreateFolder(StreamingAssets, created);
            CreateFolder(blackBoxFolder, created);

            string iniPath = Path.Combine(blackBoxFolder, BlackBoxConfig.BLACKBOX_CONFIG_FILE);
            if (File.Exists(iniPath))
            {
                Logger.LogWarning($"'{iniPath}' already exists in the project and is used as is for this build.");
            }
            else
            {
                created.Add(iniPath);
                Record(created);
                AdtConfigSync.WriteIni(config, iniPath);
            }

            if (report.summary.platform == BuildTarget.Android)
            {
                string certPath = Path.Combine(blackBoxFolder, CertFile);
                string certSource = Path.Combine(AdtPaths.BinariesPath, CertFile);
                if (File.Exists(certPath))
                {
                    Logger.LogWarning($"'{certPath}' already exists in the project and is used as is for this build.");
                }
                else if (!File.Exists(certSource))
                {
                    Logger.LogWarning($"ADT build file '{certSource}' is missing: this build may not reach ADT.");
                }
                else
                {
                    created.Add(certPath);
                    Record(created);
                    File.Copy(certSource, certPath);
                }
            }

            Record(created);
            Logger.Log($"Wrote ADT files into '{StreamingAssets}' for this {report.summary.platform} build");
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            RemoveCreated();
        }

        private static bool IsMobileTarget(BuildTarget target)
        {
            return target == BuildTarget.Android || target == BuildTarget.iOS;
        }

        private static void CreateFolder(string folder, List<string> created)
        {
            if (Directory.Exists(folder))
            {
                return;
            }

            created.Add(folder);
            Record(created);
            Directory.CreateDirectory(folder);
        }

        private static void Record(List<string> created)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RecordPath) ?? string.Empty);
            File.WriteAllLines(RecordPath, created);
        }

        /// <summary>Removes what an earlier pre-process step created (files first, then folders it made).</summary>
        private static void RemoveCreated()
        {
            if (!File.Exists(RecordPath))
            {
                return;
            }

            string[] created = File.ReadAllLines(RecordPath);
            bool removed = false;
            for (int i = created.Length - 1; i >= 0; i--)
            {
                string path = created[i];
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                try
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                        removed = true;
                    }
                    else if (Directory.Exists(path) && Directory.GetFileSystemEntries(path).Length == 0)
                    {
                        Directory.Delete(path);
                        removed = true;
                    }

                    // Unity may have imported the file during the build.
                    if (File.Exists(path + ".meta"))
                    {
                        File.Delete(path + ".meta");
                    }
                }
                catch (IOException e)
                {
                    Logger.LogWarning($"Could not remove ADT build file '{path}': {e.Message}");
                }
            }

            File.Delete(RecordPath);
            if (removed)
            {
                AssetDatabase.Refresh();
            }
        }
    }
}
