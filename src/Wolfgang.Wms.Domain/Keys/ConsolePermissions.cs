// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

namespace Wolfgang.Wms.Domain.Keys;

/// <summary>
/// The permissions that gate the console workspaces (E82.4, E10.1): one <c>workspace.&lt;name&gt;.enter</c>
/// per workspace, defined here so the console (which checks them) and the API (which lists and grants them)
/// share one spelling. Each names the built-in roles that enter the workspace by default (E10.2).
/// </summary>
public static class ConsolePermissions
{
    /// <summary>Enter the Configure workspace.</summary>
    public static readonly Permission EnterConfigure = Create("configure", "Configure", []);

    /// <summary>Enter the Supervise workspace.</summary>
    public static readonly Permission EnterSupervise = Create("supervise", "Supervise", [BuiltInRole.Supervisor]);

    /// <summary>Enter the Resolve workspace.</summary>
    public static readonly Permission EnterResolve = Create("resolve", "Resolve", [BuiltInRole.Supervisor, BuiltInRole.Resolver]);

    /// <summary>Enter the Report workspace.</summary>
    public static readonly Permission EnterReport = Create("report", "Report", [BuiltInRole.Supervisor, BuiltInRole.Support, BuiltInRole.Viewer]);

    /// <summary>Enter the Insights workspace.</summary>
    public static readonly Permission EnterInsights = Create("insights", "Insights", [BuiltInRole.Supervisor, BuiltInRole.Viewer]);



    /// <summary>
    /// Every workspace permission.
    /// </summary>
    public static IReadOnlyList<Permission> All { get; } = [EnterConfigure, EnterSupervise, EnterResolve, EnterReport, EnterInsights];



    /// <summary>
    /// The entry permission of the workspace named <paramref name="name"/> (the registered instance when
    /// there is one).
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="name"/> or <paramref name="title"/> is null or blank.</exception>
    public static Permission For(string name, string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var permission = Create(name, title, []);
        return All.FirstOrDefault(p => string.Equals(p.Name, permission.Name, StringComparison.Ordinal)) ?? permission;
    }



    private static Permission Create(string name, string title, IReadOnlyList<BuiltInRole> defaultRoles)
    {
        return new Permission("workspace." + name + ".enter", $"Enter the {title} workspace") { DefaultRoles = defaultRoles };
    }
}
