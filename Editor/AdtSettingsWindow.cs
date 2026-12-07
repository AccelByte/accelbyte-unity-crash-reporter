#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using UnityEditor;
using UnityEngine;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// The ADT half of the merged AccelByte setup: which ADT features are on, and which build they
    /// report against. Credentials are inherited from the AccelByte SDK config rather than re-entered.
    /// </summary>
    public sealed class AdtSettingsWindow : EditorWindow
    {
        private const string WindowTitle = "Crash Reporter Settings";

        private static readonly GUIContent VersionLabel = new GUIContent(
            "Version ID", "Optional UUID String. Generated using ADT CLI and attached to your game namespace.");

        private static readonly GUIContent BuildLabel = new GUIContent(
            "Build ID", "Optional UUID String. Generated using ADT CLI and attached to your Version ID of game namespace.");

        private AdtConfig savedConfig;
        private AdtConfig editedConfig;
        private int environmentIndex;
        private bool accelByteSdkPresent;
        private Vector2 scrollPosition;

        [MenuItem(CrashReporterNames.MenuRoot)]
        public static void Open()
        {
            GetWindow<AdtSettingsWindow>(
                WindowTitle, true, System.Type.GetType("UnityEditor.ConsoleWindow,UnityEditor.dll")).Show();
        }

        private void OnEnable()
        {
            Reload();
        }

        private void Reload()
        {
            savedConfig = AdtSettings.Load();
            editedConfig = savedConfig.ShallowCopy();
            environmentIndex = Mathf.Max(0, System.Array.IndexOf(
                AccelByteSdkConfigBridge.Environments, AdtSettings.ResolveEnvironment(savedConfig)));
            // An older file has no environment yet; showing the resolved one is not an unsaved change.
            savedConfig.Environment = AccelByteSdkConfigBridge.Environments[environmentIndex];
            editedConfig.Environment = savedConfig.Environment;
            accelByteSdkPresent = AccelByteSdkConfigBridge.IsPresent();
            InheritCredentials();
        }

        /// <summary>
        /// Pulls namespace, client credentials and base url across on every reload and environment
        /// change, so the window always shows what a save would actually write.
        /// </summary>
        private void InheritCredentials()
        {
            if (!accelByteSdkPresent)
            {
                return;
            }

            var credentials = AccelByteSdkConfigBridge.Read(AccelByteSdkConfigBridge.Environments[environmentIndex]);
            editedConfig.Namespace = credentials.Namespace;
            editedConfig.ClientId = credentials.ClientId;

            if (!string.IsNullOrEmpty(credentials.BaseUrl))
            {
                editedConfig.BaseUrl = credentials.BaseUrl;
            }
        }

        private void OnGUI()
        {
#if !ACCELBYTE_UNITYSDK_PRESENT
            EditorGUILayout.HelpBox(
                "Install the AccelByte Unity SDK (com.accelbyte.unitysdk) first. "
                + "The AccelByte Crash Reporter stays off without it.",
                MessageType.Warning,
                wide: true);
            return;
#else
            if (editedConfig == null)
            {
                Reload();
            }

            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

            EditorGUILayout.LabelField("AccelByte Development Toolkit (ADT)", EditorStyles.boldLabel);
            EditorGUILayout.Space();

            DrawCredentials();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Features", EditorStyles.boldLabel);

            editedConfig.EnableAdt = EditorGUILayout.Toggle("Enable ADT", editedConfig.EnableAdt);
            editedConfig.EnableBasicProfiling = false;

            EditorGUI.indentLevel++;
            EditorGUI.BeginDisabledGroup(!editedConfig.EnableAdt);
            // Crash reporting itself is switched per namespace in Admin Portal Settings; ADT reads that switch
            // at every game start (CrashReportingSwitch).
            editedConfig.SkipSessionInEditor = EditorGUILayout.Toggle(
                new GUIContent(
                    "Skip Session in Editor",
                    "Play Mode runs create no ADT session, so nothing from the editor, crashes included, "
                    + "reaches ADT. Builds are not affected."),
                editedConfig.SkipSessionInEditor);
            EditorGUI.EndDisabledGroup();
            EditorGUI.indentLevel--;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Version ID and Build ID (optional)", EditorStyles.boldLabel);
            EditorGUI.BeginDisabledGroup(!editedConfig.EnableAdt);
            editedConfig.GameVersionId = EditorGUILayout.TextField(VersionLabel, editedConfig.GameVersionId);
            editedConfig.BuildId = EditorGUILayout.TextField(BuildLabel, editedConfig.BuildId);
            EditorGUILayout.LabelField(
                "UUID that helps you tell sessions and crashes apart. Leave empty if you do not need it; "
                + "sessions are created either way.",
                EditorStyles.wordWrappedMiniLabel);
            EditorGUI.EndDisabledGroup();

            EditorGUILayout.Space();

            if (!editedConfig.Matches(savedConfig))
            {
                EditorGUILayout.HelpBox("Unsaved changes", MessageType.Warning, wide: true);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Revert"))
            {
                Reload();
                GUI.FocusControl(null);
            }
            if (GUILayout.Button("Save"))
            {
                SaveAndSync();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndScrollView();
#endif
        }

        private void DrawCredentials()
        {
            if (!accelByteSdkPresent)
            {
                EditorGUILayout.HelpBox(
                    "No AccelByte SDK config found in this project. Please integrate AccelByte SDK first!",
                    MessageType.Info,
                    wide: true);

                editedConfig.Namespace = EditorGUILayout.TextField("Namespace", editedConfig.Namespace);
                editedConfig.ClientId = EditorGUILayout.TextField("Client Id", editedConfig.ClientId);
                editedConfig.BaseUrl = EditorGUILayout.TextField("Base Url", editedConfig.BaseUrl);
                return;
            }

            EditorGUILayout.LabelField("From AccelByte Client Config", EditorStyles.boldLabel);

            int selected = EditorGUILayout.Popup("Environment", environmentIndex, AccelByteSdkConfigBridge.Environments);
            if (selected != environmentIndex)
            {
                environmentIndex = selected;
                editedConfig.Environment = AccelByteSdkConfigBridge.Environments[environmentIndex];
                InheritCredentials();
            }

            EditorGUI.BeginDisabledGroup(true);
            EditorGUILayout.TextField("Namespace", editedConfig.Namespace);
            EditorGUILayout.TextField("Client Id", editedConfig.ClientId);
            EditorGUILayout.TextField("Base Url", editedConfig.BaseUrl);
            EditorGUI.EndDisabledGroup();

            if (string.IsNullOrEmpty(editedConfig.Namespace) || string.IsNullOrEmpty(editedConfig.ClientId)
                || string.IsNullOrEmpty(editedConfig.BaseUrl))
            {
                EditorGUILayout.HelpBox(
                    "Namespace, Client Id or Base Url is empty for this environment. Fill them in via "
                    + "AccelByte/Edit Client Settings, then reopen this window.",
                    MessageType.Warning,
                    wide: true);
            }
        }

        private static string Mask(string secret)
        {
            return string.IsNullOrEmpty(secret) ? string.Empty : new string('*', Mathf.Min(secret.Length, 24));
        }

        private void SaveAndSync()
        {
            InheritCredentials();
            editedConfig.GameVersionId = (editedConfig.GameVersionId ?? string.Empty).Trim();
            editedConfig.BuildId = (editedConfig.BuildId ?? string.Empty).Trim();
            AdtSettings.Save(editedConfig);
            savedConfig = editedConfig.ShallowCopy();
            AdtConfigSync.Sync();
            GUI.FocusControl(null);
        }
    }
}
