// Copyright (C) 2026 Martin Renner
// LGPL-3.0-or-later (see file COPYING and COPYING.LESSER)

using System.Reflection;

namespace StreamDeckSimHub.Installer
{
    internal static class ClientVersion
    {
        internal static string Current { get; } = typeof(ClientVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "Unknown";
    }
}
