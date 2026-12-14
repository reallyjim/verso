using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Verso.Api.Auth;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// CLAUDE.md security checklist: every endpoint requires authentication except login, accept-invite (and its
/// token check) and /healthz; admin endpoints require the Admin role. This test inspects every mapped
/// endpoint, so a new endpoint that forgets its authorization fails here.
/// </summary>
public class AuthorizationCoverageTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static readonly HashSet<string> Anonymous =
    [
        "api/auth/antiforgery",
        "api/auth/login",
        "api/auth/invitations/{token}",
        "api/auth/accept-invite",
    ];

    [Fact]
    public void Every_api_endpoint_requires_authorization_unless_explicitly_public()
    {
        var endpoints = ApiEndpoints();
        Assert.NotEmpty(endpoints);

        foreach (var endpoint in endpoints)
        {
            var route = endpoint.RoutePattern.RawText!.TrimStart('/');
            var allowsAnonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            var requiresAuth = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any();

            if (Anonymous.Contains(route))
            {
                Assert.True(allowsAnonymous, $"{route} should allow anonymous access.");
            }
            else
            {
                Assert.False(allowsAnonymous, $"{route} must not allow anonymous access.");
                Assert.True(requiresAuth, $"{route} has no authorization requirement.");
            }

            // Every request that changes data, and the ISBN lookup and export, is for Members and Admins only.
            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
            var changesData = methods.Any(m => m is "POST" or "PUT" or "PATCH" or "DELETE");
            var forEditors = (changesData && !route.StartsWith("api/auth/", StringComparison.Ordinal) && !route.StartsWith("api/admin/", StringComparison.Ordinal))
                || route is "api/export" or "api/lookup/isbn";
            if (forEditors)
            {
                Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), a => a.Policy == Policies.CanEdit);
            }

            if (route.StartsWith("api/admin/", StringComparison.Ordinal))
            {
                Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), a => a.Policy == Policies.CanAdmin);
            }
        }
    }

    [Fact]
    public async Task Protected_endpoints_answer_401_and_never_redirect()
    {
        var client = await AnonymousClientAsync();

        foreach (var path in new[] { "/api/auth/me", "/api/admin/invitations", "/api/copies", "/api/tags" })
        {
            var response = await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Null(response.Headers.Location);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    private List<RouteEndpoint> ApiEndpoints()
    {
        using var client = Factory.CreateClient(); // starts the app so its endpoints are built
        return Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.TrimStart('/').StartsWith("api/", StringComparison.Ordinal) == true)
            .ToList();
    }
}
