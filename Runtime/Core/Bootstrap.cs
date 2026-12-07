#region Header

// Copyright (c) 2021-2022 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using AccelByte.CrashReporter.Utils;
using UnityEngine;

namespace AccelByte.CrashReporter
{
    public static class Bootstrap
    {
        private static PluginManager pluginManager_ = null;
        private static LogWriter logWriter_ = null;
        private static ScreenGrabber screenGrabber_ = null;
        private static PerformanceProfiler profiler_;
        private static EngineLogTailer engineLogTailer_ = null;

        // Counts Play Mode runs, so an answer from the crash reporting switch never starts a run that has ended.
        private static int run_ = 0;

        
        /// <summary>
        /// Runs first in every Play Mode run, before StartBlackBox. With "Reload Domain" off the previous
        /// run's objects would otherwise be reused after their native session was shut down.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForNewRun()
        {
            run_++;
            pluginManager_ = null;
            logWriter_ = null;
            screenGrabber_ = null;
            profiler_ = null;
            engineLogTailer_ = null;
            // Re-read the ini and the logging switch: either may have changed between runs.
            BlackBoxConfig.Instance = null;
            Logger.ResetCache();
            Helper.ResetForNewRun();
        }

#if DEVELOPMENT_BUILD && !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
        /// <summary>
        /// Mobile development builds keep their own Player.log for crash reports (Unity writes none there).
        /// Started as early as before, but only with ADT switched on.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void StartMobileLogWriter()
        {
            if (!AdtSwitch.IsOn())
            {
                return;
            }

#if UNITY_ANDROID
            AndroidLogWriter.Start(PluginManager.GetLogPath());
#else
            IosLogWriter.Start(PluginManager.GetLogPath());
#endif
        }
#endif

        /// <summary>
        /// The checks every start path runs first, automatic or manual: the ADT switch (which also needs the
        /// AccelByte Unity SDK) and, in the editor, batch mode. With ADT switched off an ini left from an
        /// earlier "on" must never start it.
        /// </summary>
        private static bool IsStartAllowed()
        {
            // Checked first and without native code: with ADT switched off nothing below runs, so no
            // ADT DLL loads, no file is written and nothing is logged.
            if (!AdtSwitch.IsOn())
            {
                return false;
            }

#if UNITY_EDITOR
            // A batch-mode editor (CI, Play Mode tests) never starts ADT.
            if (Application.isBatchMode)
            {
                Logger.Log("ADT does not start in a batch-mode editor");
                return false;
            }
#endif

            return true;
        }

        [RuntimeInitializeOnLoadMethod]
        private static void StartBlackBox()
        {
            if (!IsStartAllowed())
            {
                return;
            }

            var config = BlackBoxConfig.Instance;
            if (config == null)
            {
                Logger.LogWarning($"ADT is on but {CrashReporterNames.IniFileName} could not be read; ADT is not started");
                return;
            }

            // Asserts
            config.OnValidate();
            
            if (!config.AutoInitialize)
            {
                return;
            }

            if (Application.isEditor && config.SkipSessionInEditor)
            {
                Logger.Log("Skip Session in Editor is on: ADT is not started for this Play Mode run");
                return;
            }

            StartWhenAllowed(config);
        }

        /// <summary>
        /// Asks adt-core for the namespace's crash reporting switch, then starts ADT only when it is on (or cannot
        /// be read). Nothing native is touched before the answer, so with the switch off no ADT DLL loads.
        /// </summary>
        private static void StartWhenAllowed(BlackBoxConfig config)
        {
            int run = run_;
            CrashReportingSwitch.Read(config, (enabled, problem) =>
            {
                // The answer may arrive after the Play Mode run that asked has ended.
                if (run != run_ || !Application.isPlaying)
                {
                    return;
                }

                if (problem != null)
                {
                    Logger.LogWarning($"Cannot read the crash reporting switch ({problem}). ADT runs as if it were on.");
                }

                if (!enabled)
                {
                    Logger.Log("Crash reporting is turned off for this namespace in the Admin Portal (ADT Settings); ADT is not started");
                    return;
                }

#if UNITY_EDITOR || UNITY_STANDALONE_WIN || UNITY_ANDROID || UNITY_IOS
                // Without its native library every frame would throw DllNotFoundException from Update. This
                // happens when the DLLs are missing from the package, in a macOS or Linux editor, or on Android
                // when the APK has no .so for the device's ABI (such as an armeabi-v7a build).
                if (!IsNativeLibraryLoadable())
                {
                    Logger.LogWarning(
                        $"ADT is on but its native library '{PluginAPI.PLUGIN_NAME}' could not be loaded; ADT is not started");
                    return;
                }
#endif

                Initialize();
            });
        }

#if UNITY_EDITOR || UNITY_STANDALONE_WIN || UNITY_ANDROID || UNITY_IOS
        /// <summary>Calls a native function with no side effects to see whether the ADT native libraries load.</summary>
        private static bool IsNativeLibraryLoadable()
        {
            try
            {
                PluginAPI.blackbox_info_get_version();
                return true;
            }
            catch (System.DllNotFoundException)
            {
                return false;
            }
            catch (System.EntryPointNotFoundException)
            {
                return false;
            }
            catch (System.BadImageFormatException)
            {
                // A DLL built for the wrong architecture.
                return false;
            }
        }
#endif

#if DEBUG || DEVELOPMENT_BUILD
        public static void ManualInitialize()
        {
            if (!IsStartAllowed())
            {
                return;
            }

            var config = BlackBoxConfig.Instance;
            if (config == null)
            {
                Logger.LogWarning($"{CrashReporterNames.IniFileName} could not be read; ADT is not started");
                return;
            }

            StartWhenAllowed(config);
        }
#else
        public static void ManualInitialize()
        {
            // do nothing
        }        
#endif
        
        private static void Initialize()
        {
            Logger.Log("Initialize");
            
            var cycle  = Cycle.Instance;
            cycle.OnInitialize   += OnInitialize;
            cycle.OnStartSession += OnStartSession;
            cycle.OnEndSession   += OnEndSession;
            cycle.OnUpdate       += OnUpdate;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            cycle.OnPreInitialize       += OnPreInitialize;
#endif
            cycle.Initialize();
        }

        private static void OnInitialize()
        {
            logWriter_     = new LogWriter();
            screenGrabber_ = new ScreenGrabber();
            profiler_      = PerformanceProfiler.ResolveProfiler();
#if UNITY_STANDALONE || UNITY_EDITOR
            // Mobile players make it in OnPreInitialize. The editor always takes the desktop path,
            // whatever the build target.
            pluginManager_ = new PluginManager();
#endif
            pluginManager_.OnValidateBlackBox();
            pluginManager_.Initialize();
#if UNITY_STANDALONE_WIN || UNITY_EDITOR
            // Only now does the helper (and its heartbeat pipe) exist.
            HeartbeatManager.StartHeartbeat();
#endif

            // Prefer the engine log file: Application.logMessageReceived only ever carries Debug.* and
            // exceptions, so engine-native output never reaches it, and a subscription cannot see anything
            // logged before this point either. Reading the file gets both. Falls back to the callback where
            // there is no such file -- mobile, or a player launched with -nolog.
            engineLogTailer_ = new EngineLogTailer();
            if (!engineLogTailer_.TryStart())
            {
                logWriter_.StartLogStreaming();
            }
        }
        
        private static void OnStartSession()
        {
            Logger.Log("OnStartSession");
            
            pluginManager_.StartSession();
            logWriter_.Start();
        }
        
        private static void OnEndSession()
        {
            Logger.Log("OnEndSession");
            
            // Drain before Core shuts down: pluginManager_.EndSession() calls blackbox_shutdown(), after
            // which forwarded lines have nowhere to go -- and the end of the log is the part worth having.
            engineLogTailer_?.Stop();

            pluginManager_.EndSession();
            logWriter_.End();
            logWriter_.StopLogStreaming();
        }
        
        private static void OnUpdate()
        {
            profiler_.Capture();
            pluginManager_.Update(Time.deltaTime, profiler_.GetCpuTime(), profiler_.GetGpuTime(), true);
            screenGrabber_.Update();
#if UNITY_ANDROID && !UNITY_EDITOR
            AndroidHandler.KeepOnTopOfAdtV1();
#endif
        }

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        private static void OnPreInitialize()
        {
            pluginManager_ = new PluginManager();
            pluginManager_.PreInitialize();
        }
#endif
    }
}
