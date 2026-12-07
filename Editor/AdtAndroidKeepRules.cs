#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

#if UNITY_ANDROID
using System.IO;
using UnityEditor.Android;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Keeps the package's Java crash handler in release builds with minify (R8) on. Only the native core uses the
    /// class (by name, through JNI), so R8 would otherwise remove it and Java crashes would go unreported. A plain
    /// .java plugin cannot carry ProGuard rules, so the rule is added to the generated unityLibrary module, whose
    /// proguard-unity.txt Unity passes on to the app. Builds with the package off get nothing.
    /// </summary>
    public class AdtAndroidKeepRules : IPostGenerateGradleAndroidProject
    {
        private const string Marker = "# AccelByte Crash Reporter: Java crash handler, used by the native core through JNI";
        private const string Rule = "-keep class com.accelbyte.crashreporter.** { *; }";

        public int callbackOrder => 0;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            AdtConfig config = AdtConfigSync.ReadSavedConfig();
            if (config == null || !config.EnableAdt)
            {
                return;
            }

            // path is the Gradle project folder Unity passes to this build callback, not user input, and the file
            // name is a constant.
            string rules = Path.Combine(path, "proguard-unity.txt"); // nosemgrep: unsafe-path-combine
            if (!File.Exists(rules))
            {
                Logger.LogWarning($"'{rules}' is missing: a release build with minify on may drop the Java crash handler.");
                return;
            }

            // nosemgrep: unsafe-path-combine (rules is the Gradle project path above, not user input)
            if (File.ReadAllText(rules).Contains(Rule))
            {
                return;
            }

            // nosemgrep: unsafe-path-combine
            File.AppendAllText(rules, "\n" + Marker + "\n" + Rule + "\n");
        }
    }
}
#endif
