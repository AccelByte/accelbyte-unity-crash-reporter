#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using System;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Streams the engine's own log file into the Core log streamer.
    ///
    /// Unity exposes only Application.logMessageReceived to managed code, and that carries nothing but
    /// Debug.* calls and unhandled exceptions. Engine-native output -- graphics device, physics, subsystem
    /// discovery, asset loading -- is written straight to the log file and never reaches any callback, so a
    /// session log built from the callback alone is nearly empty: measured at 14 lines captured out of 16,170
    /// present. Unreal has no equivalent problem because FOutputDevice is the engine's single sink, which is
    /// why its logs look complete by comparison. Reading the file is the only way to reach parity.
    ///
    /// Starting at offset 0 also closes a gap the callback structurally cannot: everything logged before the
    /// SDK finished initialising -- SDK version, config paths, device id, helper-heartbeat failures -- is
    /// already in the file by the time this starts, whereas a subscription only ever sees what follows it.
    /// </summary>
    public class EngineLogTailer
    {
        //! Native lines are echoed into the Unity console and therefore land back in this same file.
        //! Forwarding them would feed the stream with its own output.

        private const int POLL_INTERVAL_MS = 500;
        private const int READ_BUFFER_BYTES = 64 * 1024;

        //! Keeps a pathological unterminated line from growing without bound while waiting for a newline that
        //! may never arrive. The native collector truncates per line as well.
        private const int MAX_LINE_CHARS = 16 * 1024;

        private static readonly TimeSpan STOP_TIMEOUT = TimeSpan.FromSeconds(2);

        private FileStream stream_;
        private Decoder decoder_;
        private Thread thread_;
        private byte[] byteBuffer_;
        private char[] charBuffer_;
        private readonly StringBuilder pending_ = new StringBuilder();

        private volatile bool isRunning_;

        public bool IsRunning => isRunning_;

        /// <summary>
        /// Opens the engine log and begins forwarding. Returns false when there is no file to read -- mobile
        /// platforms, or a player launched with -nolog -- so the caller can fall back to the managed callback.
        /// Must be called after Core is initialised: forwarded lines go straight into the native collector.
        /// </summary>
        public bool TryStart()
        {
            if (isRunning_) return true;

            string path;
            try
            {
                path = Application.consoleLogPath;
            }
            catch (Exception e)
            {
                Logger.Log($"Engine log tailer unavailable: {e.Message}");
                return false;
            }

            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
            {
                Logger.Log("Engine log tailer disabled: no engine log file for this platform or launch mode");
                return false;
            }

            try
            {
                // Unity holds the file open for writing for the whole session. Without both share flags the
                // open fails outright -- this is the part a naive implementation gets wrong.
                stream_ = new FileStream(
                    path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, READ_BUFFER_BYTES);
            }
            catch (Exception e)
            {
                Logger.Log($"Engine log tailer could not open [{path}]: {e.Message}");
                return false;
            }

#if UNITY_EDITOR
            // A player log belongs to this run alone, so offset 0 is exactly the backlog we want. The Editor
            // reuses one Editor.log across the whole editor lifetime, so starting at 0 there would upload
            // unrelated history from earlier play sessions -- begin at the current end instead.
            try { stream_.Seek(0, SeekOrigin.End); } catch (Exception) { }
#endif

            decoder_ = new UTF8Encoding(false).GetDecoder();
            byteBuffer_ = new byte[READ_BUFFER_BYTES];
            charBuffer_ = new char[READ_BUFFER_BYTES];
            pending_.Length = 0;

            isRunning_ = true;
            thread_ = new Thread(Run) { IsBackground = true, Name = "BlackBoxEngineLogTailer" };
            thread_.Start();

            Logger.Log($"Engine log tailer started: {path}");
            return true;
        }

        /// <summary>
        /// Stops forwarding and drains what is left. Call this before Core shuts down -- lines handed over
        /// after that have nowhere to go, and the end of the log is the part worth having.
        /// </summary>
        public void Stop()
        {
            if (!isRunning_) return;

            isRunning_ = false;

            // Bounded on purpose: teardown must not hang on a stuck read.
            bool joined;
            try
            {
                joined = thread_ == null || thread_.Join(STOP_TIMEOUT);
            }
            catch (Exception)
            {
                joined = false;
            }
            thread_ = null;

            // Only drain once the reader has actually stopped. If the join timed out it may still be inside
            // Drain(), and stream_ and pending_ are not guarded for concurrent use -- losing the last lines is
            // the lesser harm.
            if (joined)
            {
                try
                {
                    Drain();
                    FlushPending();
                }
                catch (Exception e)
                {
                    Logger.Log($"Engine log tailer final drain failed: {e.Message}");
                }
            }

            try { stream_?.Dispose(); } catch (Exception) { }
            stream_ = null;
        }

        private void Run()
        {
            while (isRunning_)
            {
                try
                {
                    Drain();
                }
                catch (Exception)
                {
                    // A transient read failure must not kill the thread; the next poll retries.
                }

                Thread.Sleep(POLL_INTERVAL_MS);
            }
        }

        /// <summary>
        /// Reads everything appended since the last pass. The decoder is stateful across calls so a multi-byte
        /// character split across a read boundary is not corrupted, and a trailing partial line is held in
        /// pending_ until its newline arrives.
        /// </summary>
        private void Drain()
        {
            if (stream_ == null) return;

            int read;
            while ((read = stream_.Read(byteBuffer_, 0, byteBuffer_.Length)) > 0)
            {
                int chars = decoder_.GetChars(byteBuffer_, 0, read, charBuffer_, 0);
                for (int i = 0; i < chars; i++)
                {
                    char c = charBuffer_[i];

                    if (c == '\n')
                    {
                        FlushPending();
                    }
                    else if (c != '\r')
                    {
                        if (pending_.Length < MAX_LINE_CHARS) pending_.Append(c);
                    }
                }
            }
        }

        private void FlushPending()
        {
            if (pending_.Length == 0) return;

            var line = pending_.ToString();
            pending_.Length = 0;

            // Engine logs are liberally blank-padded; dropping empties roughly halves the volume and costs a
            // reader nothing.
            if (line.Length == 0) return;
            if (Logger.IsNativeLine(line)) return;

            try
            {
                PluginAPI.bbx_collect_log_streaming_data(line);
            }
            catch (DllNotFoundException)
            {
                // Core plugin not deployed -- nothing to stream to.
            }
            catch (EntryPointNotFoundException)
            {
                // Older Core without the log streaming export.
            }
        }
    }
}
