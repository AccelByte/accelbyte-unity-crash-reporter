package com.accelbyte.crashreporter;

import android.util.Log;

public class AccelByteCrashReporterAndroidHandler implements Thread.UncaughtExceptionHandler
{
	// exception type
	public static final int EC_CRASH = 0;
	public static final int EC_EXCEPTION = EC_CRASH + 1;
	public static final int EC_ASSERT = EC_EXCEPTION + 1;
	
	private static final String LOG_TAG = "AccelByteCrashReporter-Java";

	private Thread.UncaughtExceptionHandler DefaultHandler;
	private static AccelByteCrashReporterAndroidHandler sInstance;
	private AccelByteCrashReporterAndroidHandler()
	{
		this.DefaultHandler = Thread.getDefaultUncaughtExceptionHandler();
	}
	
	public static AccelByteCrashReporterAndroidHandler GetInstance()
	{
		if(sInstance == null)
		{
			sInstance = new AccelByteCrashReporterAndroidHandler();
		}
		return sInstance;
	}
	
	// Own library name, so this package and the ADT v1 Unity SDK can be in one APK.
	public static final String PLUGIN_NAME_CORE = "accelbyte-crash-core";
	
	static
	{
		System.loadLibrary(PLUGIN_NAME_CORE);
	}
	
	public static void InitializeJavaExceptionHandler()
	{
		AccelByteCrashReporterAndroidHandler handler = GetInstance();
		if (Thread.getDefaultUncaughtExceptionHandler() == handler)
		{
			return;
		}
		Log.e(LOG_TAG, "Initalize java exception handler, passing crashes on to "
			+ (handler.DefaultHandler == null ? "none" : handler.DefaultHandler.getClass().getName()));
		Thread.setDefaultUncaughtExceptionHandler(handler);
	}

	// The ADT v1 Unity SDK's handler. It never passes crashes on, so ours must be installed after it (on top).
	private static final String ADT_V1_HANDLER = "com.accelbyte.blackbox.AndroidHandler";
	public static final int ADT_V1_NOT_IN_APP = 0;
	public static final int ADT_V1_UNDER_OURS = 1;
	public static final int ADT_V1_NOT_YET = 2;
	public static final int ADT_V1_PUT_UNDER_OURS = 3;

	// Called a few times after start-up. When ADT v1 installed its handlers after ours, puts ours back on top
	// (Java and native), passing crashes on to ADT v1. Leaves any other crash reporter where it is.
	public static int KeepOnTopOfAdtV1()
	{
		if (!IsAdtV1InApp())
		{
			return ADT_V1_NOT_IN_APP;
		}
		if (sInstance == null)
		{
			return ADT_V1_NOT_YET;
		}
		Thread.UncaughtExceptionHandler current = Thread.getDefaultUncaughtExceptionHandler();
		if (current == sInstance)
		{
			return IsAdtV1(sInstance.DefaultHandler) ? ADT_V1_UNDER_OURS : ADT_V1_NOT_YET;
		}
		if (!IsAdtV1(current))
		{
			return ADT_V1_NOT_YET;
		}
		// ADT v1 installs its native and Java handlers in one call, so its signal handlers are in place too.
		Log.e(LOG_TAG, "ADT v1 installed its crash handlers after ours; putting ours back on top of them");
		sInstance.DefaultHandler = current;
		Thread.setDefaultUncaughtExceptionHandler(sInstance);
		reinstallSignalHandlers();
		return ADT_V1_PUT_UNDER_OURS;
	}

	private static Boolean sAdtV1InApp;

	private static boolean IsAdtV1InApp()
	{
		if (sAdtV1InApp == null)
		{
			try
			{
				// Look the class up without initializing it (its static block loads ADT v1's core library).
				Class.forName(ADT_V1_HANDLER, false, AccelByteCrashReporterAndroidHandler.class.getClassLoader());
				sAdtV1InApp = true;
			}
			catch (ClassNotFoundException e)
			{
				sAdtV1InApp = false;
			}
		}
		return sAdtV1InApp;
	}

	private static boolean IsAdtV1(Thread.UncaughtExceptionHandler handler)
	{
		return handler != null && handler.getClass().getName().equals(ADT_V1_HANDLER);
	}

	private static native void reinstallSignalHandlers();

	@Override
	public void uncaughtException(Thread thread, Throwable throwable)
	{
		try
		{
			Log.e(LOG_TAG, "Processing java exception");
			int exceptionType = (throwable instanceof AssertionError) ? EC_ASSERT : EC_EXCEPTION;
			String stackTrace = GetStackTrace(throwable);
			processStackTrace(stackTrace, exceptionType);
		}
		catch (Throwable error)
		{
			Log.e(LOG_TAG, "Could not send the java exception", error);
		}
		finally
		{
			// Pass the crash on to the handler that was there before: another crash reporter (such as the
			// ADT v1 Unity SDK) and, at the end of the chain, Android's own handler, which ends the app.
			if (DefaultHandler != null && DefaultHandler != this)
			{
				DefaultHandler.uncaughtException(thread, throwable);
			}
		}
	}
	
	private static String GetStackTrace(Throwable throwable)
	{
		StringBuilder result = new StringBuilder();
		for (StackTraceElement e : throwable.getStackTrace())
		{
			result.append(e.toString()).append("\n");
		}
		return result.toString();
	}
	
	private static native void processStackTrace(String stack_trace, int error);
}