# AGS Crash Reporter for Unity

AGS Crash Reporter is a Unity package (`com.accelbyte.crashreporter`) that sends your game's crashes to AccelByte Gaming Services (AGS).

## Supported platforms

Windows (x86_64), Android (arm64-v8a), iOS.

## Supported Unity

Unity 2021.3 or later.

## Installation

Install it with the Unity Package Manager, using one of these:

- **Git URL:** in **Window › Package Manager**, click **+ › Add package from git URL...** and enter `https://github.com/AccelByte/accelbyte-unity-crash-reporter.git#<version>`, for example `#3.1.0`.
- **Zip:** download `AccelByteCrashReporter-Unity-<version>.zip` from the [release](../../releases) you want and extract it. In **Window › Package Manager**, click **+ › Add package from disk...** and pick `com.accelbyte.crashreporter/package.json`.

Then open **AccelByte › Edit Crash Reporter Settings** in the editor and fill in your settings.

The package works on its own or next to the [AccelByte Unity SDK](https://github.com/AccelByte/accelbyte-unity-sdk).

## Documentation

The setup and implementation guidelines are available in [our portal](https://docs.accelbyte.io/).

## Third-party notices

- [ini-parser](https://github.com/rickyah/ini-parser) (MIT), bundled in `Runtime/Utils/IniFileParser`.
