#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Every file, folder, pipe and menu name this package uses, in one place. None of them may equal a name
    /// the ADT v1 Unity SDK uses, because both can be installed in one project and run in one game. The
    /// product name is not final: a rename changes these values and nothing else in C#.
    /// </summary>
    public static class CrashReporterNames
    {
        public const string PackageName = "com.accelbyte.crashreporter";

        /// <summary>Folder for this package's files in StreamingAssets, persistentDataPath and Library.</summary>
        public const string FolderName = "AccelByteCrashReporter";

        /// <summary>The ini the native core reads, generated from the settings.</summary>
        public const string IniFileName = "AccelByteCrashReporter.ini";

        /// <summary>The settings file, Assets/Resources/AccelByteCrashReporterConfig.json, loaded as a Resources text asset.</summary>
        public const string ConfigResourceName = "AccelByteCrashReporterConfig";

        public const string ConfigFileName = ConfigResourceName + ".json";

        /// <summary>Package folder for the helper and its side files. Unity never imports a folder ending in "~".</summary>
        public const string BinariesFolder = "Binaries~";

        public const string HelperExe = "accelbyte_crashreporter_helper.exe";

        public const string HelperIni = "accelbyte_crashreporter_helper.ini";

        public const string HeartbeatPipe = "AccelByteCrashReporterHeartbeat";

        /// <summary>Folder in the user's home folder shared with the native core and the helper.</summary>
        public const string HomeFolder = ".accelbyte-crashreporter";

        public const string MenuRoot = "AccelByte/Edit Crash Reporter Settings";

        /// <summary>Log tag for managed code; native lines get <see cref="NativeLogTag"/>.</summary>
        public const string LogTag = "AccelByteCrashReporter";

        public const string NativeLogTag = LogTag + "Core";
    }
}
