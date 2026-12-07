#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using System;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// The namespace's crash reporting switch in Admin Portal Settings (adt-core, ADT v2 tech spec A6.16 and W8.11).
    /// Bootstrap reads it at every game start, before ADT starts. Off: ADT is not started at all, so no session,
    /// no profiler data and no crash helper. When the switch cannot be read ADT runs as if it were on; adt-core
    /// still refuses sessions and crashes while the switch is off.
    /// It replaces the "Enable Crash Reporter" setting. "Enable ADT" stays the project's own opt-in.
    /// </summary>
    internal static class CrashReportingSwitch
    {
        /// <summary>How long game start waits for the answer before it counts as on.</summary>
        internal const int TimeoutSeconds = 3;

        [Serializable]
        private class SettingsResponse
        {
            // Default on: a field missing from the answer must not turn ADT off.
            public bool crash_reporting_enabled = true;
        }

        /// <summary>
        /// Asks adt-core and calls <paramref name="onResult"/> once, on the main thread, with whether crash reporting
        /// is on and, when the switch could not be read, why (null otherwise). The caller logs, so nothing is logged
        /// for a Play Mode run that ended before the answer.
        /// </summary>
        internal static void Read(BlackBoxConfig config, Action<bool, string> onResult)
        {
            string url = SettingsUrl(config.BaseUrl, config.Namespace);
            if (url == null || string.IsNullOrEmpty(config.ClientId))
            {
                onResult(true, "namespace, client ID or base URL is missing");
                return;
            }

            UnityWebRequest request;
            try
            {
                request = UnityWebRequest.Get(url);
            }
            catch (Exception exception)
            {
                onResult(true, exception.Message);
                return;
            }

            request.timeout = TimeoutSeconds;
            // adt-core authenticates the client ID alone, with an empty secret (as the session and crash calls do).
            request.SetRequestHeader("Authorization", "Basic " + BasicAuth(config.ClientId));
            request.SetRequestHeader("Accept", "application/json");
            request.SendWebRequest().completed += _ =>
            {
                bool enabled = Interpret(request, out string problem);
                request.Dispose();
                onResult(enabled, problem);
            };
        }

        internal static string SettingsUrl(string baseUrl, string namespace_)
        {
            if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(namespace_))
            {
                return null;
            }

            return baseUrl.TrimEnd('/') + "/adt-core/v1/public/namespaces/" + Uri.EscapeDataString(namespace_) + "/settings";
        }

        internal static string BasicAuth(string clientId)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(clientId + ":"));
        }

        private static bool Interpret(UnityWebRequest request, out string problem)
        {
            problem = null;
            if (request.result != UnityWebRequest.Result.Success || request.responseCode != 200)
            {
                problem = $"HTTP {request.responseCode}{(string.IsNullOrEmpty(request.error) ? "" : ", " + request.error)}";
                return true;
            }

            try
            {
                var response = JsonUtility.FromJson<SettingsResponse>(request.downloadHandler.text);
                return response == null || response.crash_reporting_enabled;
            }
            catch (Exception exception)
            {
                problem = exception.Message;
                return true;
            }
        }
    }
}
