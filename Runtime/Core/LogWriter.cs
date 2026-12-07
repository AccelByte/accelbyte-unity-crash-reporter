#region Header

// Copyright (c) 2021-2022 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Windows;

namespace AccelByte.CrashReporter
{
    public class LogWriter
    {
        public const string DATE_FORMAT = "yyyy-MM-dd_HHmmss";
        public const string MANAGED_STACKTRACE_FILE = "managed.stacktrace";
        
        public string Output = string.Empty;
        public string Stack = string.Empty;

        private string logText_;
        private bool shouldCauseErrorSession_ = false;
        private bool hasWrittenOutLog_ = false;

        private string managedStacktracePath_;
        private Dictionary<string, bool> stacktraceMap_;
#if UNITY_ANDROID && !UNITY_EDITOR
        // Stacks already sent as crash reports in this run.
        private readonly HashSet<string> reportedStacks_ = new HashSet<string>();
#endif


        [ThreadStatic] private static bool isForwardingLogStream_;

        private bool isStreamingSubscribed_ = false;

        public void Start()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var userPath = Application.persistentDataPath;
#elif UNITY_IOS && !UNITY_EDITOR
            var userPath = Application.persistentDataPath;
#else
            var userPath           = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
#endif
            var unityFolder        = Path.Combine(userPath, CrashReporterNames.HomeFolder, "unity");
            managedStacktracePath_ = Path.Combine(unityFolder, MANAGED_STACKTRACE_FILE);
            stacktraceMap_         = new Dictionary<string, bool>();

            if(!System.IO.Directory.Exists(unityFolder))
            {
                System.IO.Directory.CreateDirectory(unityFolder);
            }
            
            Application.logMessageReceived += HandleLog;

            WriteBlackBoxConfigValuesToLog();
        }

        public void End()
        {
            stacktraceMap_.Clear();
            stacktraceMap_ = null;
            
            Application.logMessageReceived -= HandleLog;

            SetGameHasCrashed();
        }

        /// <summary>
        /// Begins forwarding logs to the Core log streamer. Deliberately separate from Start(): that is scoped
        /// to a play session, whereas streaming must begin as early as Core is initialized so startup logging
        /// is captured too. Unreal gets this for free by replaying GLog's backlog; Unity has no equivalent, so
        /// the subscription itself has to be early.
        /// </summary>
        public void StartLogStreaming()
        {
            if (isStreamingSubscribed_) return;

            Application.logMessageReceived += HandleLogStream;
            isStreamingSubscribed_ = true;
        }

        public void StopLogStreaming()
        {
            if (!isStreamingSubscribed_) return;

            Application.logMessageReceived -= HandleLogStream;
            isStreamingSubscribed_ = false;
        }

        private void HandleLogStream(string logString, string stackTrace, LogType type)
        {
            ForwardToLogStream(logString, stackTrace, type);
        }

        private void HandleLog(string logString, string stackTrace, LogType type)
        {
            Output = logString;
            Stack = stackTrace;

            var seriousIssue = type == LogType.Exception || type == LogType.Error || type == LogType.Assert;

            if (seriousIssue)
            {
                shouldCauseErrorSession_ =  true;
                logText_ += "\n" + Output;
                logText_ += "\n========== MANAGED STACK TRACE ==================\n";
                logText_ += Stack;
                logText_ += "\n========== END OF STACKTRACE ===========\n";
#if UNITY_ANDROID && !UNITY_EDITOR
				// Unity catches exceptions thrown by game code and only logs them, so a broken Update logs the
				// same exception every frame. Each distinct stack is reported once per run, so one bug cannot
				// fill the namespace's crash limit.
				if(type != LogType.Error && reportedStacks_.Add(string.IsNullOrEmpty(stackTrace) ? logString : stackTrace))
				{
					Debug.Log("Processing stack trace from logger");
					AndroidHandler.process_crash_stack_trace(stackTrace, type);
				}
#endif
            }
            else
            {
                logText_ += "\n" + Output;
            }
            
            // Test write stacktrace
            WriteManagedStacktrace(type, stackTrace);
        }

        /// <summary>
        /// Hands the line to the Core log streamer, which batches and uploads it for the playtest session log.
        /// Collection is gated natively on an active playtest, so this is a no-op outside one.
        /// </summary>
        private void ForwardToLogStream(string logString, string stackTrace, LogType type)
        {
            if (isForwardingLogStream_) return;

            if (Logger.IsNativeLine(logString)) return;

            isForwardingLogStream_ = true;
            try
            {
                PluginAPI.bbx_collect_log_streaming_data(FormatLogLine(logString, type));

                var seriousIssue = type == LogType.Exception || type == LogType.Error || type == LogType.Assert;
                if (seriousIssue && !string.IsNullOrEmpty(stackTrace))
                {
                    PluginAPI.bbx_collect_log_streaming_data(stackTrace);
                }
            }
            catch (DllNotFoundException)
            {
                // Core plugin not deployed -- nothing to stream to.
            }
            catch (EntryPointNotFoundException)
            {
                // Older Core without the log streaming export.
            }
            finally
            {
                isForwardingLogStream_ = false;
            }
        }

        /// <summary>
        /// Mirrors Unreal's FOutputDeviceHelper::FormatLogLine so a downloaded session log reads the same
        /// whichever engine produced it: "[timestamp]Category: Severity: message", with the severity token
        /// omitted at plain Log level exactly as Unreal does.
        /// </summary>
        private static string FormatLogLine(string logString, LogType type)
        {
            var timestamp = DateTime.UtcNow.ToString("yyyy.MM.dd-HH.mm.ss:fff", CultureInfo.InvariantCulture);
            var severity = SeverityLabel(type);

            return string.IsNullOrEmpty(severity)
                ? $"[{timestamp}]LogUnity: {logString}"
                : $"[{timestamp}]LogUnity: {severity}: {logString}";
        }

        private static string SeverityLabel(LogType type)
        {
            switch (type)
            {
                case LogType.Exception:
                case LogType.Assert:
                case LogType.Error:
                    return "Error";
                case LogType.Warning:
                    return "Warning";
                default:
                    return string.Empty;
            }
        }

        private static void WriteBlackBoxConfigValuesToLog()
        {
#if UNITY_EDITOR
            var iniPath = PluginManager.GetConfigPath(); 
            var reader = new StreamReader(iniPath);
            var blackBoxIniContents = reader.ReadToEnd();

            reader.Close();

            blackBoxIniContents = System.Text.RegularExpressions.Regex.Replace(
                blackBoxIniContents, @"(?im)^(\s*ClientSecret\s*=).*$", "$1********");

            Logger.Log($"\n<---BLACKBOX CONFIG START---> \n${blackBoxIniContents} \n<---BLACKBOX CONFIG END--->\n");
#endif
        }

        public void SetGameHasCrashed()
        {
            if (!hasWrittenOutLog_ && shouldCauseErrorSession_)
            {
                var crashDirectory = CreateAndGetCrashDirectory();
                Logger.Log($"CrashDirectory: {crashDirectory}");
                
                PluginAPI.blackbox_set_game_has_crashed();

                hasWrittenOutLog_ = true;
            }
        }

        public void WriteManagedStacktrace(LogType type, string stacktrace)
        {
            var seriousIssue = type == LogType.Exception || type == LogType.Error || type == LogType.Assert;
            if (!seriousIssue) return;
            
            // TODO: Filter duplicate exceptions
            if (stacktraceMap_.ContainsKey(stacktrace)) return;

            var writer = new StreamWriter(managedStacktracePath_, true);
            writer.WriteLine(stacktrace);
            writer.Close();
            
            // Save the stacktrace to the map to skip repetition
            stacktraceMap_.Add(stacktrace, true);
            
            Logger.Log(stacktrace);
        }

        private string CreateAndGetCrashDirectory()
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            var date = System.DateTime.Now.ToString(DATE_FORMAT);
            var crashDirectory = $"{Application.persistentDataPath}/Crash_{date}";
#else
            // Get the folder path where crash reports are stored
            string crashReportPath = UnityEngine.Windows.CrashReporting.crashReportFolder;            
            // Log the path to the console
            Debug.Log("Crash reports are stored in: " + crashReportPath);
            var directories = System.IO.Directory.GetDirectories(crashReportPath);

            if (directories.Length > 0)
            {
                Debug.Log("CreateAndGetCrashDirectory in: " + directories[directories.Length - 1]);
                return directories[directories.Length - 1];
            }

            var date = System.DateTime.Now.ToString(DATE_FORMAT);
            var crashDirectory = $"{CrashReporting.crashReportFolder}/Crash_{date}";
#endif

            if(!System.IO.Directory.Exists(crashDirectory))
            {
                System.IO.Directory.CreateDirectory(crashDirectory);
            }

            Debug.Log("CreateAndGetCrashDirectory in: " + crashDirectory);

            return crashDirectory;
        }

#if UNITY_EDITOR
        [ContextMenu("Print Directories")]
        private void PrintDirectories()
        {
            var crashDirectory = CreateAndGetCrashDirectory();
            Logger.Log($"{crashDirectory}");
        }
#endif
    }
}
