#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using System;
using System.IO;
using UnityEngine;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Toggles for the AccelByte Development Toolkit, edited from the ADT Settings window and
    /// projected onto the generated ini by <see cref="AdtConfigSync"/>.
    /// </summary>
    [Serializable]
    public class AdtConfig
    {
        public bool EnableAdt = false;
        public bool EnableBasicProfiling = false;
        // No EnableCrashReporter: the namespace's switch in Admin Portal Settings replaced it. Files saved
        // earlier still load; the old value is ignored.
        public bool SkipSessionInEditor = false;
        // Optional free text since ADT v2; the names stay so configs saved earlier still load.
        public string GameVersionId = string.Empty;
        public string BuildId = string.Empty;
        public string BaseUrl = string.Empty;

        // Inherited from the AccelByte SDK config on save so ADT never asks for them twice.
        public string Namespace = string.Empty;
        public string ClientId = string.Empty;

        /// <summary>
        /// Which AccelByte Client Config environment ADT reads namespace, client ID and base URL from.
        /// Kept in this file, not in EditorPrefs, so a CI build uses the project's choice. Empty in files
        /// saved before this field existed; see <see cref="AdtSettings.ResolveEnvironment"/>.
        /// </summary>
        public string Environment = string.Empty;

        public AdtConfig ShallowCopy()
        {
            return (AdtConfig)MemberwiseClone();
        }

        public bool Matches(AdtConfig other)
        {
            return other != null
                && EnableAdt == other.EnableAdt
                && EnableBasicProfiling == other.EnableBasicProfiling
                && SkipSessionInEditor == other.SkipSessionInEditor
                && GameVersionId == other.GameVersionId
                && BuildId == other.BuildId
                && BaseUrl == other.BaseUrl
                && Namespace == other.Namespace
                && ClientId == other.ClientId
                && Environment == other.Environment;
        }
    }

    public static class AdtSettings
    {
        public const string ConfigFileName = CrashReporterNames.ConfigFileName;

        /// <summary>Where the ADT Settings window kept the environment before it moved into the JSON.</summary>
        public const string LegacyEnvironmentPrefKey = "BlackBox.AdtSettings.Environment";

        /// <summary>
        /// Written beside the AccelByte SDK's own generated configs, which is where the AccelByte
        /// Client Config window used to put it -- existing projects keep their settings.
        /// </summary>
        public static string ConfigFullPath()
        {
            return Path.Combine(Application.dataPath, "Resources", ConfigFileName);
        }

        public static AdtConfig Load()
        {
            string path = ConfigFullPath();
            if (!File.Exists(path))
            {
                return new AdtConfig();
            }

            try
            {
                return JsonUtility.FromJson<AdtConfig>(File.ReadAllText(path)) ?? new AdtConfig();
            }
            catch (Exception exception)
            {
                Logger.LogWarning($"Could not read {ConfigFileName}, falling back to defaults: {exception.Message}");
                return new AdtConfig();
            }
        }

        public static void Save(AdtConfig config)
        {
            if (config == null)
            {
                return;
            }

            string path = ConfigFullPath();
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, JsonUtility.ToJson(config, prettyPrint: true));
            AdtSwitch.Invalidate();
            UnityEditor.AssetDatabase.Refresh();
        }

        /// <summary>
        /// The environment name for <paramref name="config"/>. A file saved before the environment moved
        /// into it falls back once to the old per-machine EditorPrefs value, then to Default.
        /// </summary>
        public static string ResolveEnvironment(AdtConfig config)
        {
            var environments = AccelByteSdkConfigBridge.Environments;
            if (config != null && Array.IndexOf(environments, config.Environment) >= 0)
            {
                return config.Environment;
            }

            int legacyIndex = UnityEditor.EditorPrefs.GetInt(LegacyEnvironmentPrefKey, 0);
            return legacyIndex >= 0 && legacyIndex < environments.Length
                ? environments[legacyIndex]
                : AccelByteSdkConfigBridge.DefaultEnvironment;
        }
    }
}
