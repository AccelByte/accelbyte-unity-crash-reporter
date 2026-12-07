#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Build steps for Windows. A package cannot carry StreamingAssets, and the project's Assets must stay
    /// untouched, so the files the native core and the crash helper need are written straight into the
    /// built player instead: &lt;Game&gt;_Data/StreamingAssets/AccelByteCrashReporter/{the ini, helper/, cert/}.
    /// Only Windows 64-bit client builds with ADT switched on get them; every other build gets nothing.
    /// Dedicated server builds never reach this class (its assembly is left out under UNITY_SERVER);
    /// AdtServerBuildExclusion keeps the package's DLLs out of them.
    /// </summary>
    public class AdtWindowsBuildFiles : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private const string HelperExe = CrashReporterNames.HelperExe;
        private const string HelperIni = CrashReporterNames.HelperIni;
        private const string CertFile = "cacert.pem";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (!IsWindowsClientBuild(report) || !IsAdtOn())
            {
                return;
            }

            string helper = Path.Combine(AdtPaths.BinariesPath, HelperExe);
            if (!File.Exists(helper))
            {
                Logger.LogWarning($"ADT is on but '{helper}' is missing: this build will not upload crashes.");
            }
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (!IsWindowsClientBuild(report))
            {
                return;
            }

            AdtConfig config = AdtConfigSync.ReadSavedConfig();
            if (config == null || !config.EnableAdt)
            {
                return;
            }

            string outputExe = report.summary.outputPath;
            string dataFolder = Path.Combine(
                Path.GetDirectoryName(outputExe) ?? string.Empty,
                Path.GetFileNameWithoutExtension(outputExe) + "_Data");
            string target = Path.Combine(dataFolder, "StreamingAssets", BlackBoxConfig.BLACKBOX_DIRECTORY);
            string source = AdtPaths.BinariesPath;

            CopyIfPresent(Path.Combine(source, HelperExe), Path.Combine(target, "helper", HelperExe));
            CopyIfPresent(Path.Combine(source, HelperIni), Path.Combine(target, "helper", HelperIni));
            CopyIfPresent(Path.Combine(source, CertFile), Path.Combine(target, "cert", CertFile));

            string iniPath = Path.Combine(target, BlackBoxConfig.BLACKBOX_CONFIG_FILE);
            if (File.Exists(iniPath))
            {
                // Never carry settings over from an earlier build into the same folder.
                File.Delete(iniPath);
            }

            if (AdtConfigSync.WriteIni(config, iniPath))
            {
                Logger.Log($"Wrote ADT files into '{target}'");
            }

            CheckStartupRegistered(dataFolder);
        }

        /// <summary>
        /// Unity 2022+ builds the player's list of [RuntimeInitializeOnLoadMethod] methods from the scripts
        /// last compiled for the active build target. When that target does not include the ADT assembly
        /// (for example WebGL), a Windows build made without switching platform ships ADT but never starts it.
        /// </summary>
        private static void CheckStartupRegistered(string dataFolder)
        {
            string list = Path.Combine(dataFolder, "RuntimeInitializeOnLoads.json");
            if (!File.Exists(list))
            {
                return; // Unity 2021 keeps the list elsewhere and builds it from this build's own scripts.
            }

            if (!HasStartupEntry(File.ReadAllText(list)))
            {
                Logger.LogError(
                    "ADT is on but will not start in this build: Unity left ADT's startup methods out of " +
                    $"'{list}'. This happens when the active build target was not Windows. Switch the platform " +
                    "to Windows (or pass -buildTarget Win64 in batch mode) and build again.");
            }
        }

        /// <summary>
        /// True when one entry of the list is ADT's Bootstrap class in ADT's own assembly. Both names must sit
        /// in the same entry, so another assembly's Bootstrap class does not count. A list that cannot be read
        /// counts as present, so an unknown file format never blocks a build with a false error.
        /// </summary>
        private static bool HasStartupEntry(string json)
        {
            RuntimeInitializeList parsed;
            try
            {
                parsed = UnityEngine.JsonUtility.FromJson<RuntimeInitializeList>(json);
            }
            catch (System.ArgumentException)
            {
                return true;
            }

            if (parsed?.root == null)
            {
                return true;
            }

            foreach (RuntimeInitializeEntry entry in parsed.root)
            {
                if (entry != null &&
                    entry.className == nameof(Bootstrap) &&
                    entry.assemblyName == typeof(Bootstrap).Assembly.GetName().Name)
                {
                    return true;
                }
            }

            return false;
        }

        [System.Serializable]
        private class RuntimeInitializeList
        {
            public RuntimeInitializeEntry[] root;
        }

        [System.Serializable]
        private class RuntimeInitializeEntry
        {
            public string assemblyName;
            public string className;
        }

        private static bool IsAdtOn()
        {
            AdtConfig config = AdtConfigSync.ReadSavedConfig();
            return config != null && config.EnableAdt;
        }

        private static bool IsWindowsClientBuild(BuildReport report)
        {
            return report.summary.platform == BuildTarget.StandaloneWindows64
                && !AdtServerBuildExclusion.IsServerBuild(report);
        }

        private static void CopyIfPresent(string source, string destination)
        {
            if (!File.Exists(source))
            {
                Logger.LogWarning($"ADT build file '{source}' is missing and was not copied.");
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? string.Empty);
            File.Copy(source, destination, overwrite: true);
        }
    }
}
