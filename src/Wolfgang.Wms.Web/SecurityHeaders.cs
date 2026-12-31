// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using System.Security.Cryptography;
using Microsoft.Extensions.Primitives;

namespace Wolfgang.Wms.Web;

/// <summary>
/// The console's security headers (E10.6): a content-security policy tuned for a Blazor Web App in Server
/// render mode (scripts and styles from this origin, the one inline script Blazor renders admitted by a nonce,
/// inline styles for component styling, connections to this origin only, no framing), plus <c>X-Content-Type-Options</c>, <c>Referrer-Policy</c> and a minimal
/// <c>Permissions-Policy</c>. Set on every response.
/// </summary>
public static class SecurityHeaders
{
    private static readonly object NonceKey = new();



    /// <summary>
    /// The content-security policy of one response. <paramref name="nonce"/> admits the import map, which Blazor renders
    /// as an inline script. <c>connect-src 'self'</c> covers the circuit's WebSocket.
    /// </summary>
    public static string ContentSecurityPolicy(string nonce) => $"default-src 'self'; script-src 'self' 'nonce-{nonce}'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'";   // DevSkim: ignore DS172412 - Blazor Server render mode styles components inline (E10.6); scripts stay self-only



    /// <summary>
    /// The nonce of the current response, for the inline script the page renders.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    public static string Nonce(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Items[NonceKey] is not string nonce)
        {
            nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
            context.Items[NonceKey] = nonce;
        }

        return nonce;
    }



    /// <summary>
    /// The headers that are the same on every response, and their values.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Headers { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["X-Content-Type-Options"] = "nosniff",
        ["Referrer-Policy"] = "strict-origin-when-cross-origin",
        ["X-Frame-Options"] = "DENY",
        ["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()",
    };



    /// <summary>
    /// Adds the headers to every response.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> is null.</exception>
    public static IApplicationBuilder UseWmsSecurityHeaders(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        return app.Use((context, next) =>
        {
            context.Response.OnStarting(static state =>
            {
                var response = ((HttpContext)state).Response;
                response.Headers["Content-Security-Policy"] = ContentSecurityPolicy(Nonce(response.HttpContext));
                foreach (var (name, value) in Headers)
                {
                    response.Headers[name] = new StringValues(value);
                }

                return Task.CompletedTask;
            }, context);
            return next(context);
        });
    }
}
