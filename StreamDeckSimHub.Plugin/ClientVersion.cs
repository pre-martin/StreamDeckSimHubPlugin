// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Reflection;

namespace StreamDeckSimHub.Plugin;

internal static class ClientVersion
{
    internal static string Current { get; }
    internal static Version Release { get; }

    static ClientVersion()
    {
        var assembly = typeof(ClientVersion).Assembly;
        Current = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "Unknown";

        // Release tags contain three components, whereas the assembly version contains four.
        var version = assembly.GetName().Version!;
        Release = new Version(version.Major, version.Minor, version.Build);
    }
}
