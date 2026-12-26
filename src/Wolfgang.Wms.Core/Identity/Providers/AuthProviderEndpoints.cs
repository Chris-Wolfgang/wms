// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Wolfgang.Wms.Core.Api;
using Wolfgang.Wms.Core.Authorization;
using Wolfgang.Wms.Core.Http;
using Wolfgang.Wms.Domain.Keys;

namespace Wolfgang.Wms.Core.Identity.Providers;

/// <summary>
/// The provider endpoints of the <c>auth</c> module (E11.0): the active provider for the login page, the
/// challenge that starts a redirect provider's sign-in, and the health check for administrators.
/// </summary>
public static class AuthProviderEndpoints
{
    /// <summary>Route of the active provider, for the login page.</summary>
    public const string ProvidersRoute = "/auth/providers";

    /// <summary>Route of one provider's health check.</summary>
    public const string CheckRoute = "/auth/providers/{name}/check";

    /// <summary>Route that starts a challenge provider's sign-in.</summary>
    public const string ChallengeRoute = "/auth/{provider}/challenge";



    /// <summary>
    /// Configure identity providers: run health checks (the settings themselves need <c>settings.write</c>).
    /// </summary>
    public static readonly Permission Manage = new("auth.providers.manage", "Configure identity providers and test their connections");



    /// <summary>
    /// Maps the endpoints.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> is null.</exception>
    public static void Map(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet(ProvidersRoute, (AuthProviderState state) => TypedResults.Ok(state.Enabled))
            .AllowAnonymous()   // the login page asks before anyone is signed in
            .DisableResponseCompression()
            .WithName("GetAuthProviders")
            .WithSummary("The active identity provider, as a list of at most one (E11.0).");
        app.MapGet(ChallengeRoute, Challenge)
            .AllowAnonymous()   // the way in for a redirect provider
            .DisableResponseCompression()
            .WithName("ChallengeAuthProvider")
            .Produces(StatusCodes.Status302Found)
            .WithSummary("Sends the browser to a challenge provider; 404 when the provider is not enabled.");
        app.MapPost(CheckRoute, CheckAsync)
            .RequirePermission(Manage)
            .DisableResponseCompression()
            .WithName("CheckAuthProvider")
            .WithSummary("Runs a provider's health check (discovery for OIDC); 404 for an unknown provider.")
            .Produces<AuthProviderHealth>(StatusCodes.Status200OK);
    }



    private static IResult Challenge(string provider, string? returnUrl, AuthProviderState state)
    {
        if (state.FindEnabledChallenge(provider) is null)
        {
            return ApiProblems.Problem(AuthErrorCodes.ProviderNotEnabled, detail: null, provider);
        }

        var redirect = IsLocalReturnUrl(returnUrl) ? returnUrl : "/";
        return TypedResults.Challenge(new AuthenticationProperties { RedirectUri = redirect }, [provider]);
    }



    /// <summary>
    /// True for a path on this site only: it starts with one '/' that is not followed by another '/' or by '\\'.
    /// Browsers treat <c>//host</c> and <c>/\host</c> alike as another origin, and drop tabs and line breaks before
    /// reading a URL (<c>/&#9;/host</c> becomes <c>//host</c>), so all of them are refused, as ASP.NET's own local-URL
    /// check does.
    /// </summary>
    internal static bool IsLocalReturnUrl([NotNullWhen(true)] string? returnUrl)
    {
        return returnUrl is { Length: > 0 }
            && returnUrl[0] == '/'
            && (returnUrl.Length == 1 || (returnUrl[1] != '/' && returnUrl[1] != '\\'))
            && !returnUrl.Any(char.IsControl);
    }



    private static async Task<IResult> CheckAsync(string name, AuthProviderCatalog catalog, IServiceProvider services, CancellationToken cancellationToken)
    {
        var provider = catalog.Find(name);
        if (provider is null)
        {
            return ApiProblems.Problem(AuthErrorCodes.ProviderNotEnabled, detail: null, name);
        }

        return TypedResults.Ok(await provider.CheckAsync(services, cancellationToken).ConfigureAwait(false));
    }
}
