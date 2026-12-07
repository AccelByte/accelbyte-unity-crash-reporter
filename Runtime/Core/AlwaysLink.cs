#region Header

// Copyright (c) 2026 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

#endregion

// ADT starts from [RuntimeInitializeOnLoadMethod] hooks, and a game usually never references an ADT type.
// Without this, IL2CPP managed code stripping drops the whole assembly and ADT never runs (seen on Android
// with Byte Wars). Runtime/link.xml says the same for builds that read package link.xml files.
[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]
