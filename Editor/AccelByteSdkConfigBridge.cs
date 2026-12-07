#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace AccelByte.CrashReporter
{
    /// <summary>
    /// Reads the AccelByte SDK's generated configs so ADT can inherit the namespace and client
    /// credentials the developer already filled in, instead of asking for them a second time.
    /// </summary>
    /// <remarks>
    /// Deliberately plain file IO against the JSON the AccelByte Client Config window writes: this
    /// assembly must still compile and run in a project that has no AccelByte SDK installed, so it
    /// cannot reference that assembly.
    /// </remarks>
    public static class AccelByteSdkConfigBridge
    {
        /// <summary>Environment names in the order the AccelByte Client Config window lists them.</summary>
        public static readonly string[] Environments =
        {
            "Default", "Development", "Certification", "Production", "Sandbox", "Integration", "QA"
        };

        public const string DefaultEnvironment = "Default";

        private const string SdkConfigFileName = "AccelByteSDKConfig.json";
        private const string OAuthConfigFileName = "AccelByteSDKOAuthConfig.json";

        public struct Credentials
        {
            public string Namespace;
            public string ClientId;
            public string BaseUrl;
        }

        [Serializable]
        private class SdkConfig
        {
            public string Namespace = string.Empty;
            public string BaseUrl = string.Empty;
        }

        [Serializable]
        private class OAuthConfig
        {
            public string ClientId = string.Empty;
        }

        [Serializable]
        private class SdkConfigEnvelope
        {
            public SdkConfig Default;
            public SdkConfig Development;
            public SdkConfig Certification;
            public SdkConfig Production;
            public SdkConfig Sandbox;
            public SdkConfig Integration;
            public SdkConfig QA;
        }

        [Serializable]
        private class OAuthConfigEnvelope
        {
            public OAuthConfig Default;
            public OAuthConfig Development;
            public OAuthConfig Certification;
            public OAuthConfig Production;
            public OAuthConfig Sandbox;
            public OAuthConfig Integration;
            public OAuthConfig QA;
        }

        private static string GeneratedConfigsDirectory =>
            Path.Combine(Application.dataPath, "Resources");

        /// <summary>Whether an AccelByte SDK config has been generated in this project.</summary>
        public static bool IsPresent()
        {
            return File.Exists(Path.Combine(GeneratedConfigsDirectory, SdkConfigFileName))
                || File.Exists(Path.Combine(GeneratedConfigsDirectory, OAuthConfigFileName));
        }

        /// <summary>
        /// Credentials for <paramref name="environment"/>, falling back per field to the Default
        /// environment -- which is where a single-environment project keeps everything.
        /// </summary>
        public static Credentials Read(string environment)
        {
            var sdk = ReadEnvelope<SdkConfigEnvelope>(SdkConfigFileName);
            var oauth = ReadEnvelope<OAuthConfigEnvelope>(OAuthConfigFileName);

            var selectedSdk = SelectField<SdkConfig>(sdk, environment);
            var defaultSdk = SelectField<SdkConfig>(sdk, DefaultEnvironment);
            var selectedOAuth = SelectField<OAuthConfig>(oauth, environment);
            var defaultOAuth = SelectField<OAuthConfig>(oauth, DefaultEnvironment);

            return new Credentials
            {
                Namespace = FirstNonEmpty(selectedSdk?.Namespace, defaultSdk?.Namespace),
                ClientId = FirstNonEmpty(selectedOAuth?.ClientId, defaultOAuth?.ClientId),
                // The AccelByte SDK accepts "https://host/"; ADT appends "/adt-core/..." and a doubled slash 404s.
                BaseUrl = FirstNonEmpty(selectedSdk?.BaseUrl, defaultSdk?.BaseUrl)?.TrimEnd('/')
            };
        }

        private static T ReadEnvelope<T>(string fileName) where T : class
        {
            string path = Path.Combine(GeneratedConfigsDirectory, fileName);
            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                return JsonUtility.FromJson<T>(NormalizeKeys(File.ReadAllText(path)));
            }
            catch (Exception exception)
            {
                Logger.LogWarning($"Could not read {fileName}: {exception.Message}");
                return null;
            }
        }

        /// <summary>Key names the bridge reads, spelled as its serializable classes spell them.</summary>
        private static readonly string[] KnownKeys =
        {
            "Default", "Development", "Certification", "Production", "Sandbox", "Integration", "QA",
            "Namespace", "BaseUrl", "ClientId"
        };

        /// <summary>
        /// The AccelByte SDK reads its configs case-insensitively (a hand-written "ClientID" works for its
        /// login), but JsonUtility matches field names exactly. Respell the keys ADT reads so ADT gets the
        /// same values the SDK does.
        /// </summary>
        private static string NormalizeKeys(string json)
        {
            foreach (var key in KnownKeys)
            {
                json = Regex.Replace(
                    json, "\"" + key + "\"(\\s*:)", "\"" + key + "\"$1", RegexOptions.IgnoreCase);
            }

            return json;
        }

        private static TField SelectField<TField>(object envelope, string environment) where TField : class
        {
            if (envelope == null || string.IsNullOrEmpty(environment))
            {
                return null;
            }

            var field = envelope.GetType().GetField(environment);
            return field?.GetValue(envelope) as TField;
        }

        private static string FirstNonEmpty(string preferred, string fallback)
        {
            return string.IsNullOrEmpty(preferred) ? fallback ?? string.Empty : preferred;
        }
    }
}
