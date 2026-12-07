using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace AccelByte.CrashReporter
{
    public static class AndroidHandler
    {
		public const string PLUGIN_NAME_CORE = "accelbyte-crash-core";
		
		public const int ERROR_TYPE_CRASH = 0;
		public const int ERROR_TYPE_EXCEPTION = 1;
		public const int ERROR_TYPE_ASSERT = 2;
		public const int ERROR_TYPE_UNKNOWN = 3;
		
		public const string SOURCE_CSHARP = "csharp";

        [DllImport(PLUGIN_NAME_CORE, CallingConvention = CallingConvention.Cdecl)]
        public static extern void bbx_process_crash_stack_trace(string content, int error, string source);

        public static int get_error_type(LogType type)
        {
	        switch (type)
	        {
		        case LogType.Exception:
			        return ERROR_TYPE_EXCEPTION;
		        case LogType.Assert:
			        return ERROR_TYPE_ASSERT;
		        default:
			        return ERROR_TYPE_UNKNOWN;
	        }
        }

        public static void process_crash_stack_trace(string content, LogType type)
        {
	        bbx_process_crash_stack_trace(content, get_error_type(type), SOURCE_CSHARP);
        }

        private const string JavaHandler = "com.accelbyte.crashreporter.AccelByteCrashReporterAndroidHandler";
        // ADT v1 installs its handlers once, at start-up, after it reads its ini (about a second in Byte Wars).
        private const float AdtV1WatchSeconds = 30f;
        private const float AdtV1CheckInterval = 0.5f;
        private static bool adtV1WatchDone_;
        private static float adtV1WatchUntil_ = -1f;
        private static float adtV1NextCheck_;

        /// <summary>
        /// Called every frame after start-up. The ADT v1 Unity SDK never passes crashes on to the handler it
        /// replaced, so this package's crash handlers must sit on top of ADT v1's. When ADT v1 installed its
        /// handlers after ours, the Java side puts ours back on top. Stops once that is settled, or after
        /// <see cref="AdtV1WatchSeconds"/>.
        /// </summary>
        public static void KeepOnTopOfAdtV1()
        {
            if (adtV1WatchDone_)
            {
                return;
            }

            float now = Time.realtimeSinceStartup;
            if (adtV1WatchUntil_ < 0f)
            {
                adtV1WatchUntil_ = now + AdtV1WatchSeconds;
            }
            if (now < adtV1NextCheck_)
            {
                return;
            }
            adtV1NextCheck_ = now + AdtV1CheckInterval;

            int state;
            try
            {
                using (var handler = new AndroidJavaClass(JavaHandler))
                {
                    state = handler.CallStatic<int>("KeepOnTopOfAdtV1");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not check the crash handler order: {e.Message}");
                adtV1WatchDone_ = true;
                return;
            }

            // 0: no ADT v1 in the app, 1: ADT v1 already under ours, 2: not yet, 3: ours put back on top.
            if (state == 2 && now < adtV1WatchUntil_)
            {
                return;
            }
            adtV1WatchDone_ = true;
            if (state != 0)
            {
                Debug.Log(state == 2
                    ? "ADT v1 is in the app but did not install its crash handlers in time; ours stay as they are"
                    : "Crash handlers sit on top of ADT v1's, so crashes reach both");
            }
        }

        public static void Initialize()
        {
			Debug.Log("Init c# unhandled exception");
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        }
        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
			Debug.Log("An unhandled exception appear from c#");
            string message;
            int error_type = ERROR_TYPE_UNKNOWN;
            if (e.ExceptionObject is Exception ex)
            {
                 message = $"Unhandled exception:\n{ex.Message}";
                 error_type = ERROR_TYPE_EXCEPTION;
            }
            else
            {
                message = $"Unknown error:\n{e.ExceptionObject}";
            }
			Debug.Log($"Message is {message}");
            bbx_process_crash_stack_trace(message, error_type, SOURCE_CSHARP);
        }
    }
}