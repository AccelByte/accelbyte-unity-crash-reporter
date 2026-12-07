#region Header

// Copyright (c) 2021-2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using UnityEngine;
#if UNITY_EDITOR
    using UnityEditor;
#endif

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Tells the crash helper the game is alive, through the helper's named pipe. Started by Bootstrap once
    /// ADT has really started (the helper and its pipe exist only then); stopped when Play Mode ends.
    /// </summary>
    public static class HeartbeatManager
    {
        private const string PipeName = CrashReporterNames.HeartbeatPipe;
        private const int ConnectTimeoutMs = 1000;
        private const int BeatIntervalMs = 500;
        private const int RetryAfterErrorMs = 5000;

        // Each start gets a new number; a thread runs only while its number is current, so a stop or a new
        // start always ends the previous thread, and no two threads ever share a pipe.
        private static int generation_ = 0;
        private static bool is_heartbeat_running = false;

        // With "Reload Domain" off the previous Play Mode run's state would survive into this one.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForNewRun()
        {
            StopHeartbeat(log: false);
        }

#if UNITY_EDITOR
    [InitializeOnLoadMethod]
    private static void Init()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            // Settings may have been saved since the last Play Mode run, and with domain reload off
            // the cached answer would survive into this one.
            AdtSwitch.Invalidate();
        }
        else if (state == PlayModeStateChange.ExitingPlayMode)
        {
            StopHeartbeat(log: true);
        }
    }
#endif

        /// <summary>Called by Bootstrap after ADT started. Windows players and the Editor only.</summary>
        internal static void StartHeartbeat()
        {
            if (!Application.isEditor && Application.platform != RuntimePlatform.WindowsPlayer)
            {
                return;
            }

            if (is_heartbeat_running) return;
            is_heartbeat_running = true;
            int generation = Interlocked.Increment(ref generation_);
            Logger.Log("Starting Helper heartbeat...");

            var heartbeatThread = new Thread(() => RunHeartbeat(generation))
            {
                IsBackground = true,
                Name = "ADT heartbeat"
            };
            heartbeatThread.Start();
        }

        private static bool IsCurrent(int generation)
        {
            return Volatile.Read(ref generation_) == generation;
        }

        private static void RunHeartbeat(int generation)
        {
            NamedPipeClientStream pipeClient = null;
            StreamWriter writer = null;
            try
            {
                while (IsCurrent(generation))
                {
                    if (pipeClient == null || !pipeClient.IsConnected)
                    {
                        writer = null;
                        pipeClient?.Dispose();
                        pipeClient = null;

                        try
                        {
                            pipeClient = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                            // Bounded, so a stop is seen within a second even while the helper is not up yet.
                            pipeClient.Connect(ConnectTimeoutMs);
                            if (!IsCurrent(generation))
                            {
                                break; // stopped while connecting: never beat for a run that has ended
                            }
                            writer = new StreamWriter(pipeClient) { AutoFlush = true };
                        }
                        catch (TimeoutException)
                        {
                            continue; // the helper has not opened its pipe yet; try again
                        }
                        catch (Exception ex)
                        {
                            if (IsCurrent(generation))
                            {
                                Logger.LogWarning($"Failed to start Helper heartbeat: {ex.Message}. Crash video would not been created!");
                            }
                            Sleep(generation, RetryAfterErrorMs);
                            continue;
                        }
                    }

                    try
                    {
                        writer.WriteLine("alive\0");
                    }
                    catch (Exception ex)
                    {
                        if (IsCurrent(generation))
                        {
                            Logger.LogWarning($"Failed to send Helper heartbeat: {ex.Message}. Crash video would not been created!\nPlease Restart your Unity Editor");
                        }
                        pipeClient.Dispose();
                        pipeClient = null;
                    }

                    Sleep(generation, BeatIntervalMs);
                }
            }
            finally
            {
                try
                {
                    writer?.Dispose();
                }
                catch (Exception)
                {
                    // the helper may have closed the pipe already
                }
                pipeClient?.Dispose();
            }
        }

        /// <summary>Sleeps in short steps so a stop is noticed quickly.</summary>
        private static void Sleep(int generation, int milliseconds)
        {
            const int step = 100;
            for (int slept = 0; slept < milliseconds && IsCurrent(generation); slept += step)
            {
                Thread.Sleep(step);
            }
        }

        private static void StopHeartbeat(bool log)
        {
            if (!is_heartbeat_running) return;
            is_heartbeat_running = false;
            Interlocked.Increment(ref generation_); // the running thread sees this and closes its pipe
            if (log)
            {
                Logger.Log("Stopping Helper heartbeat...");
            }
        }
    }
}
