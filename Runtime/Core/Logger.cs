#region Header

// Copyright (c) 2021-2022 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

using UnityEngine;

namespace AccelByte.CrashReporter
{
	public static class Logger
	{
		private const string AdtConfigResourceName = CrashReporterNames.ConfigResourceName;

		private static bool? enabled_;

		/// <summary>
		/// Whether ADT may write to the console at all. A project with ADT switched off in the
		/// AccelByte Client Config stays silent, including while config is parsed, which happens
		/// before any SDK state exists - so the answer comes from the saved settings and is cached.
		/// Errors ignore this and always surface.
		/// </summary>
		public static bool Enabled
		{
			get
			{
				if (enabled_ == null)
				{
					enabled_ = ResolveEnabled();
				}

				return enabled_.Value;
			}
			set { enabled_ = value; }
		}

		/// <summary>Forget the cached answer, so the next use reads the saved settings again.</summary>
		internal static void ResetCache()
		{
			enabled_ = null;
		}

		[System.Serializable]
		private class AdtLoggingPayload
		{
			public bool EnableAdt = true;
		}

		private static bool ResolveEnabled()
		{
			var configAsset = Resources.Load<TextAsset>(AdtConfigResourceName);
			if (configAsset == null)
			{
				return true;
			}

			try
			{
				var payload = JsonUtility.FromJson<AdtLoggingPayload>(configAsset.text);
				return payload == null || payload.EnableAdt;
			}
			catch
			{
				return true;
			}
		}

		public const string ManagedComponent = CrashReporterNames.LogTag;
		public const string NativeComponent = CrashReporterNames.NativeLogTag;

		private static string Format(string severity, string component, string message)
		{
			string time = System.DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
			return $"[{severity}][AccelByteSDK][{time}][{component}] {message}\n";
		}

		/// <summary>True for a line that came from the native plugin, which the log forwarders must not echo back.</summary>
		public static bool IsNativeLine(string line)
		{
			return line != null && line.Contains("][" + NativeComponent + "] ");
		}

		public static void Log(string message)
		{
			Log(ManagedComponent, message);
		}

		public static void Log(string component, string message)
		{
			if (!Enabled)
			{
				return;
			}

			Debug.Log(Format("Log", component, message));
		}

		public static void LogVerbose(string component, string message)
		{
			if (!Enabled)
			{
				return;
			}

			Debug.Log(Format("Verbose", component, message));
		}

		public static void LogWarning(string message)
		{
			LogWarning(ManagedComponent, message);
		}

		public static void LogWarning(string component, string message)
		{
			if (!Enabled)
			{
				return;
			}

			Debug.LogWarning(Format("Warning", component, message));
		}

		public static void LogError(string message)
		{
			LogError(ManagedComponent, message);
		}

		public static void LogError(string component, string message)
		{
			Debug.LogError(Format("Error", component, message));
		}
	}
}
