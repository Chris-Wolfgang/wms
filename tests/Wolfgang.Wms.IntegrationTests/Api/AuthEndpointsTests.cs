// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Wolfgang.Wms.Core.Http;
using Wolfgang.Wms.Core.Identity;

namespace Wolfgang.Wms.IntegrationTests.Api;

/// <summary>
/// E9 on the real API host before a database is configured: sign-in answers <c>auth.unavailable</c>, the
/// signed-in-only endpoints answer <c>auth.not_signed_in</c> as problems (never redirects), sign-out works.
/// </summary>
public sealed class AuthEndpointsTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;



    public AuthEndpointsTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }



    [Fact]
    public async Task Without_a_database_sign_in_is_unavailable_and_protected_endpoints_answer_401_problems()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var login = await client.PostAsync(new Uri("/api/v0/auth/local/login", UriKind.Relative), Json("""{ "userName": "admin", "password": "x" }"""));
        using var me = await client.GetAsync(new Uri("/api/v0/auth/me", UriKind.Relative));
        using var password = await client.PostAsync(new Uri("/api/v0/auth/local/password", UriKind.Relative), Json("""{ "currentPassword": "x", "newPassword": "y" }"""));
        using var logout = await client.PostAsync(new Uri("/api/v0/auth/logout", UriKind.Relative), content: null);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, login.StatusCode);
        Assert.Equal("auth.unavailable", await CodeAsync(login));
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        Assert.Equal("auth.not_signed_in", await CodeAsync(me));
        Assert.Equal(HttpStatusCode.Unauthorized, password.StatusCode);
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
    }



    [Theory]
    [InlineData("""{ "userName": null, "password": null }""")]
    [InlineData("{}")]
    public async Task A_sign_in_without_a_name_or_password_is_answered_like_any_other(string body)
    {
        using var client = _factory.CreateClient();

        using var login = await client.PostAsync(new Uri("/api/v0/auth/local/login", UriKind.Relative), Json(body));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, login.StatusCode);   // no database here; never a 500
        Assert.Equal("auth.unavailable", await CodeAsync(login));
    }



    [Fact]
    public void Both_endpoints_that_check_a_password_share_the_sign_in_rate_limit()
    {
        var limited = _factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .Where(endpoint => string.Equals(endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName, AuthModule.LoginRateLimit, StringComparison.Ordinal))
            .Select(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["ChangeLocalPassword", "LocalLogin"], limited);
    }



    [Theory]
    [InlineData("/api/v0/auth/me")]
    [InlineData("/api/v0/auth/providers")]
    [InlineData("/api/v0/auth/permissions")]
    public async Task Authentication_answers_are_never_compressed(string path)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Accept-Encoding", "br, gzip");

        using var response = await client.SendAsync(request);

        Assert.Empty(response.Content.Headers.ContentEncoding);
    }



    [Fact]
    public async Task Too_many_sign_in_attempts_answer_a_coded_429_that_says_when_to_retry()
    {
        using var host = _factory.WithWebHostBuilder(_ => { });   // a host of its own, so the used-up limit reaches no other test
        using var client = host.CreateClient();

        HttpResponseMessage? last = null;
        for (var attempt = 0; attempt <= AuthModule.LoginAttemptsPerMinute; attempt++)
        {
            last?.Dispose();
            last = await client.PostAsync(new Uri("/api/v0/auth/local/login", UriKind.Relative), Json("""{ "userName": "admin", "password": "x" }"""));
        }

        using (last)
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
            Assert.Equal("auth.too_many_attempts", await CodeAsync(last));
            Assert.InRange(last.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);
        }
    }



    [Fact]
    public void Every_authentication_endpoint_opts_out_of_compression()
    {
        // The role endpoints share the prefix but belong to the roles module: they answer with names and permissions, no secrets.
        var authentication = _factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText is { } route
                && route.Contains("/auth/", StringComparison.Ordinal)
                && !route.Contains("role", StringComparison.Ordinal)
                && !route.Contains("assignments", StringComparison.Ordinal))
            .Distinct()
            .ToList();

        Assert.True(authentication.Count >= 8, "the authentication endpoints were found");
        Assert.All(authentication, endpoint => Assert.NotNull(endpoint.Metadata.GetMetadata<DisableResponseCompressionMetadata>()));
    }



    private static StringContent Json(string body)
    {
        return new StringContent(body, Encoding.UTF8, "application/json");
    }



    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return problem.RootElement.GetProperty("code").GetString();
    }
}
