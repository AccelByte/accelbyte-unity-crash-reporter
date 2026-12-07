#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using System;
using System.IO;
using AccelByte.CrashReporter.IniParser;
using AccelByte.CrashReporter.IniParser.Model;
using UnityEditor;
using UnityEngine;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Projects the toggles saved by the settings window onto the generated ini (CrashReporterNames.IniFileName).
    /// The native core is handed an ini path at init and parses the file itself, so the file has to
    /// exist on disk; treating it as generated output keeps it out of the developer's hands while
    /// leaving the core untouched.
    /// </summary>
    public static class AdtConfigSync
    {
        private static string ConfigResourceFileName => AdtSettings.ConfigFileName;

        private static string ConfigJsonPath => AdtSettings.ConfigFullPath();

        /// <summary>
        /// The ini Play Mode reads, generated in Library so the project's Assets stay untouched. Builds get
        /// their own copy from AdtWindowsBuildFiles.
        /// </summary>
        private static string EditorIniPath => AdtPaths.EditorIniPath;

        /// <summary>
        /// Re-sync whenever the ADT Settings window saves the JSON, so the ini follows the settings
        /// without the developer having to know the ini exists.
        /// </summary>
        private class SyncOnConfigSaved : AssetPostprocessor
        {
            private static void OnPostprocessAllAssets(
                string[] importedAssets,
                string[] deletedAssets,
                string[] movedAssets,
                string[] movedFromAssetPaths)
            {
                foreach (string path in importedAssets)
                {
                    if (path.EndsWith(ConfigResourceFileName, System.StringComparison.OrdinalIgnoreCase))
                    {
                        Sync();
                        return;
                    }
                }
            }
        }

        /// <summary>
        /// The Library ini is refreshed before each Play Mode run, so changes made in the AccelByte Client
        /// Config window reach ADT too. Does nothing while ADT is off.
        /// </summary>
        [InitializeOnLoadMethod]
        private static void RegisterPlayModeSync()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode)
                {
                    Sync();
                }
            };
        }

        /// <returns>true when the ini was written</returns>
        public static bool Sync()
        {
            AdtConfig config = ReadSavedConfig();
            if (config == null || !config.EnableAdt)
            {
                // Nothing saved yet, or ADT off: write nothing at all. The ADT switch is read from the
                // JSON, so a leftover Library ini from an earlier "on" is never used.
                return false;
            }

            string iniPath = EditorIniPath;
            if (WriteIni(config, iniPath))
            {
                Logger.Log($"Synced ADT settings into '{iniPath}' (ADT enabled: {config.EnableAdt})");
                return true;
            }

            return false;
        }

        /// <summary>The saved ADT settings, or null when there are none or they cannot be read.</summary>
        public static AdtConfig ReadSavedConfig()
        {
            string jsonPath = ConfigJsonPath;
            if (!File.Exists(jsonPath))
            {
                return null;
            }

            try
            {
                return JsonUtility.FromJson<AdtConfig>(File.ReadAllText(jsonPath));
            }
            catch (Exception exception)
            {
                Logger.LogError($"Failed to read {ConfigResourceFileName}: {exception.Message}");
                return null;
            }
        }

        /// <summary>
        /// Writes the ini at <paramref name="iniPath"/> from the ADT settings plus the namespace,
        /// client ID and base URL of the AccelByte Client Config environment the settings name. An
        /// existing ini keeps any keys the settings do not own; a missing one starts from the template.
        /// </summary>
        public static bool WriteIni(AdtConfig config, string iniPath)
        {
            try
            {
                if (!File.Exists(iniPath))
                {
                    new ConfigIniTemplate().WriteTo(iniPath);
                }

                var parser = new FileIniDataParser();
                IniData data = parser.ReadFile(iniPath);

                if (!data.Sections.ContainsSection(ConfigIniTemplate.BLACKBOX_SETTINGS))
                {
                    data.Sections.AddSection(ConfigIniTemplate.BLACKBOX_SETTINGS);
                }

                ApplyCredentials(config);

                var settings = data.Sections[ConfigIniTemplate.BLACKBOX_SETTINGS];
                settings[ConfigIniTemplate.IS_AUTO_INITIALIZE] = config.EnableAdt.ToString();
                settings[ConfigIniTemplate.ENABLE_BASIC_PROFILING] = false.ToString();
                // Crash capture is on whenever ADT runs; whether ADT runs is decided at game start by the
                // namespace's crash reporting switch in Admin Portal Settings (CrashReportingSwitch).
                settings[ConfigIniTemplate.ENABLE_CRASH_REPORTER] = config.EnableAdt.ToString();
                settings[ConfigIniTemplate.SKIP_SESSION_IN_EDITOR] = config.SkipSessionInEditor.ToString();

                WriteIfSet(settings, ConfigIniTemplate.NAMESPACE_FIELD, config.Namespace);
                WriteIfSet(settings, ConfigIniTemplate.CLIENT_ID_FIELD, config.ClientId);
                // adt-core authenticates with the client ID only; the ini ships in StreamingAssets, so drop any old secret.
                settings.RemoveKey(ConfigIniTemplate.CLIENT_SECRET_FIELD);
                WriteIfSet(settings, ConfigIniTemplate.GAME_VERSION_ID_FIELD, config.GameVersionId);
                WriteIfSet(settings, ConfigIniTemplate.BUILD_ID_FIELD, config.BuildId);
                WriteIfSet(settings, ConfigIniTemplate.BASE_URL_FIELD, config.BaseUrl);
                settings[ConfigIniTemplate.ADT_CORE_FIELD] = "True";

                // The package does not ship the issue reporter.
                settings[ConfigIniTemplate.ENABLE_ISSUE_REPORTER_FIELD] = false.ToString();

                parser.WriteFile(iniPath, data);
                return true;
            }
            catch (Exception exception)
            {
                Logger.LogError($"Failed to write ADT settings into '{iniPath}': {exception.Message}");
                return false;
            }
        }

        /// <summary>
        /// Namespace, client ID and base URL always come from the AccelByte Client Config, read now rather
        /// than when the ADT settings were last saved, so a changed AccelByte config is never stale.
        /// </summary>
        private static void ApplyCredentials(AdtConfig config)
        {
            if (!AccelByteSdkConfigBridge.IsPresent())
            {
                return;
            }

            var credentials = AccelByteSdkConfigBridge.Read(AdtSettings.ResolveEnvironment(config));
            config.Namespace = credentials.Namespace;
            config.ClientId = credentials.ClientId;
            if (!string.IsNullOrEmpty(credentials.BaseUrl))
            {
                config.BaseUrl = credentials.BaseUrl;
            }
        }

        /// <summary>
        /// A public IAM client has no secret, so an empty value is legitimate and must still be
        /// written; only values the developer never filled in are left as the template had them.
        /// </summary>
        private static void WriteIfSet(IniParser.Model.KeyDataCollection settings, string key, string value)
        {
            if (value == null)
            {
                return;
            }

            settings[key] = value;
        }
    }
}
