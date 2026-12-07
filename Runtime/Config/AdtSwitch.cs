#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using UnityEngine;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// The one switch every ADT hook checks before doing anything: the "Enable ADT" toggle the settings
    /// window saves to Assets/Resources/AccelByteCrashReporterConfig.json.
    /// </summary>
    /// <remarks>
    /// Read as a plain Resources text asset, never through native code, so a game with ADT off loads
    /// no ADT DLL, writes no file and logs nothing. Every game with the package compiles it, so this
    /// check is what keeps it free when switched off.
    /// </remarks>
    public static class AdtSwitch
    {
        public const string ConfigResourceName = CrashReporterNames.ConfigResourceName;

        public enum State
        {
            /// <summary>No settings file: the settings window was never saved in this project.</summary>
            Missing,
            Off,
            On
        }

        [System.Serializable]
        private class Payload
        {
            public bool EnableAdt = false;
        }

        private static State? state_;

        public static State Read()
        {
            if (state_ == null)
            {
                state_ = Resolve();
            }

            return state_.Value;
        }

        /// <summary>
        /// Whether ADT should run: only when the saved settings turn it on. No saved settings means off, and
        /// an ini left from an earlier run (or ADT v1's BlackBox.ini) does not count. Without the AccelByte
        /// Unity SDK (com.accelbyte.unitysdk) the package has no credentials or Flight ID, so it stays off.
        /// </summary>
        public static bool IsOn()
        {
#if ACCELBYTE_UNITYSDK_PRESENT
            return Read() == State.On;
#else
            return false;
#endif
        }

        private static State Resolve()
        {
            var asset = Resources.Load<TextAsset>(ConfigResourceName);
            if (asset == null)
            {
                return State.Missing;
            }

            try
            {
                var payload = JsonUtility.FromJson<Payload>(asset.text);
                return payload != null && payload.EnableAdt ? State.On : State.Off;
            }
            catch
            {
                // A settings file we cannot read is treated as off: ADT must never break a game.
                return State.Off;
            }
            finally
            {
                Resources.UnloadAsset(asset);
            }
        }

#if UNITY_EDITOR
        /// <summary>The editor saves the settings while the domain is alive; forget the cached answer.</summary>
        public static void Invalidate()
        {
            state_ = null;
        }
#endif
    }
}
