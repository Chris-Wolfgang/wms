// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using System.Reflection;
using Microsoft.AspNetCore.Components;
using Wolfgang.Wms.Web;
using Wolfgang.Wms.Web.Configure;
using Wolfgang.Wms.Web.Shared.Components;

namespace Wolfgang.Wms.UnitTests.Architecture;

/// <summary>
/// The workspace entry gate (license and permission, checked by <see cref="WorkspaceLayout"/>) is not opt-in per
/// page: every routable component in a workspace assembly renders under a <see cref="WorkspaceLayout"/>, which
/// each workspace's <c>Pages/_Imports.razor</c> provides. A page that named another layout, or none, would be
/// reachable by an unlicensed or unpermitted user, so the gate must fail closed.
/// </summary>
public sealed class WorkspacePageGateTests
{
    [Fact]
    public void Every_routable_workspace_component_renders_under_a_WorkspaceLayout()
    {
        var types = WorkspaceAssemblies.All.SelectMany(TypesOf).ToArray();

        Assert.NotEmpty(RoutableComponentsIn(types));
        Assert.Empty(UngatedPagesIn(types));
    }



    [Fact]
    public void A_workspace_assembly_whose_types_cannot_be_loaded_fails_the_scan_naming_the_loader_errors()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => TypesOf(new UnloadableAssembly()).ToArray());

        Assert.Equal("Types of 'Unloadable' could not be loaded, so its pages cannot be checked: the handler is missing", exception.Message);
        Assert.IsType<ReflectionTypeLoadException>(exception.InnerException);
    }



    /// <summary>
    /// Every type of the assembly. A <see cref="ReflectionTypeLoadException"/> is not swallowed into the loadable
    /// subset (a page that failed to load would then escape the scan) but reported with the loader errors, so the
    /// failure says which assembly and why instead of surfacing as an unexplained exception.
    /// </summary>
    /// <exception cref="InvalidOperationException">The assembly's types could not be loaded; the message names the
    /// assembly and the loader errors.</exception>
    private static IEnumerable<Type> TypesOf(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            var reasons = string.Join("; ", exception.LoaderExceptions.Select(e => e?.Message).Where(m => m is not null));
            throw new InvalidOperationException($"Types of '{assembly.GetName().Name}' could not be loaded, so its pages cannot be checked: {reasons}", exception);
        }
    }



    [Fact]
    public void Ungated_scan_reports_a_page_without_a_layout_or_under_a_layout_that_is_not_its_own_workspace_layout()
    {
        var ungated = UngatedPagesIn([typeof(GatedSample), typeof(OpenSample), typeof(BorrowedLayoutSample), typeof(NoLayoutSample), typeof(NotAPage), typeof(RoutedButNotAComponent)]);

        Assert.Equal([typeof(BorrowedLayoutSample).FullName!, typeof(NoLayoutSample).FullName!, typeof(OpenSample).FullName!], ungated);
    }



    private static Type[] RoutableComponentsIn(IEnumerable<Type> types)
    {
        // A component with a route; a [Route] on a type that is not a component is not a page and is not scanned.
        return types.Where(t => typeof(IComponent).IsAssignableFrom(t) && t.GetCustomAttributes<RouteAttribute>(inherit: true).Any()).ToArray();
    }



    private static string[] UngatedPagesIn(IEnumerable<Type> types)
    {
        return RoutableComponentsIn(types)
            .Where(t => !IsGatedByItsOwnWorkspace(t, t.GetCustomAttribute<LayoutAttribute>(inherit: true)?.LayoutType))   // a [Layout] on a page's base class counts
            .Select(t => t.FullName!)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }



    /// <summary>
    /// The layout names the workspace whose license and permission are checked, and each workspace is one assembly: a
    /// page under another workspace's layout would be opened by the wrong ones.
    /// </summary>
    private static bool IsGatedByItsOwnWorkspace(Type page, Type? layout)
    {
        return typeof(WorkspaceLayout).IsAssignableFrom(layout) && layout.Assembly == page.Assembly;
    }



    [Route("/sample/borrowed")]
    [Layout(typeof(ConfigureLayout))]
    private sealed class BorrowedLayoutSample : ComponentBase
    {
    }



    private abstract class SampleWorkspaceLayout : WorkspaceLayout
    {
    }



    [Route("/sample/gated")]
    [Layout(typeof(SampleWorkspaceLayout))]
    private sealed class GatedSample : ComponentBase
    {
    }



    [Route("/sample/open")]
    [Layout(typeof(OpenLayout))]
    private sealed class OpenSample : ComponentBase
    {
    }



    [Route("/sample/none")]
    private sealed class NoLayoutSample : ComponentBase
    {
    }



    private sealed class NotAPage : ComponentBase
    {
    }



    [Route("/sample/not-a-component")]
    private sealed class RoutedButNotAComponent
    {
    }



    private sealed class OpenLayout : LayoutComponentBase
    {
    }



    private sealed class UnloadableAssembly : Assembly
    {
        public override AssemblyName GetName()
        {
            return new AssemblyName("Unloadable");
        }

        public override Type[] GetTypes()
        {
            throw new ReflectionTypeLoadException([typeof(GatedSample), null], [new FileNotFoundException("the handler is missing")]);
        }
    }
}
