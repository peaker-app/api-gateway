using System.Net;
using System.Net.Http.Headers;
using Common.Application.Abstractions;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace ApiGateway.IntegrationTests;

public sealed class RouteAuthorizationTests : IDisposable
{
    private const string SampleId = "11111111-1111-1111-1111-111111111111";

    private readonly IsolatedGateway _factory = new();
    private readonly TestTokenSigning _tokenSigning = new();
    private readonly WebApplicationFactory<Program> _signedFactory;

    public RouteAuthorizationTests() => _signedFactory = CreateSignedFactory();

    public static TheoryData<string, string> ProtectedRoutes =>
        new()
        {
            { "GET", "/api/ascents" },
            { "POST", "/api/ascents" },
            { "DELETE", $"/api/ascents/{SampleId}" },
            { "POST", $"/api/ascents/{SampleId}/photos" },
            { "DELETE", $"/api/ascents/{SampleId}/companions/me" },
            { "GET", "/api/collections" },
            { "GET", "/api/profiles/me" },
            { "PUT", "/api/profiles/me/slug" },
            { "POST", "/api/auth/logout" },
            { "POST", "/api/auth/logout/all" },
            { "DELETE", "/api/auth/me" },
            { "GET", "/api/social/me/export" },
            { "POST", "/api/social/follows" },
            { "DELETE", $"/api/social/follows/{SampleId}" },
            { "GET", "/api/social/follow-requests" },
            { "POST", $"/api/social/follow-requests/{SampleId}/accept" },
            { "DELETE", $"/api/social/followers/{SampleId}" },
            { "PUT", $"/api/social/ascents/{SampleId}/kudos" },
            { "DELETE", $"/api/social/ascents/{SampleId}/kudos" },
            { "POST", $"/api/social/ascents/{SampleId}/comments" },
            { "PUT", $"/api/social/comments/{SampleId}" },
            { "DELETE", $"/api/social/comments/{SampleId}" },
            { "POST", "/api/social/clubs" },
            { "PUT", $"/api/social/clubs/{SampleId}" },
            { "DELETE", $"/api/social/clubs/{SampleId}" },
            { "POST", "/api/social/reports" },
            { "GET", "/api/social/notifications" },
            { "GET", $"/api/social/peaks/{SampleId}/followed-climbers" },
            { "GET", "/api/social/suggestions" },
            { "POST", $"/api/social/suggestions/{SampleId}/dismiss" },
            { "GET", "/api/social/me/suggestion-settings" },
            { "PUT", "/api/social/me/suggestion-settings" },
            { "POST", $"/api/social/challenges/{SampleId}/participants" },
            { "DELETE", $"/api/social/challenges/{SampleId}/participants/me" },
            { "PUT", $"/api/social/clubs/{SampleId}/members/me/ranking" },
            { "PUT", $"/api/social/me/push-devices/{SampleId}" },
            { "DELETE", $"/api/social/me/push-devices/{SampleId}" },
            { "GET", "/api/admin/social/challenges" },
            { "GET", "/api/admin/social/reports" },
            { "POST", "/api/admin/social/moderation/hide" },
            { "POST", $"/api/admin/users/{SampleId}/unlock" },
            { "POST", $"/api/admin/users/{SampleId}/roles" },
            { "DELETE", $"/api/admin/users/{SampleId}/roles/Admin" }
        };

    public static TheoryData<string, string> AdminRoutes =>
        new()
        {
            { "POST", $"/api/admin/users/{SampleId}/unlock" },
            { "POST", $"/api/admin/users/{SampleId}/roles" },
            { "DELETE", $"/api/admin/users/{SampleId}/roles/Admin" },
            { "GET", "/api/admin/social/reports" },
            { "POST", $"/api/admin/social/reports/{SampleId}/assign" },
            { "POST", "/api/admin/social/moderation/hide" },
            { "POST", "/api/admin/social/moderation/restore" },
            { "GET", "/api/admin/social/moderation/actions" },
            { "GET", "/api/admin/social/challenges" },
            { "POST", "/api/admin/social/challenges" },
            { "PUT", $"/api/admin/social/challenges/{SampleId}" },
            { "DELETE", $"/api/admin/social/challenges/{SampleId}" }
        };

    public static TheoryData<string> AnonymousRoutes =>
        new()
        {
            "/api/peaks",
            $"/api/ascents/{SampleId}",
            $"/api/ascents/by-user/{SampleId}",
            $"/api/ascents/by-user/{SampleId}/tagged",
            "/api/ascents/peaks/most-climbed",
            $"/api/profiles/{SampleId}",
            "/api/peak/swagger/v1/swagger.json",
            "/api/ascent/swagger/v1/swagger.json",
            "/api/social/swagger/v1/swagger.json",
            "/api/profiles/search?q=ruben",
            $"/api/profiles/cards?ids={SampleId}",
            $"/api/social/users/{SampleId}/followers",
            $"/api/social/users/{SampleId}/following",
            $"/api/social/users/{SampleId}/summary",
            $"/api/social/users/{SampleId}/badges",
            "/api/social/challenges",
            $"/api/social/ascents/{SampleId}/kudos",
            $"/api/social/ascents/{SampleId}/comments",
            "/api/social/clubs/search?q=avila",
            "/api/social/clubs/montaneros-de-avila",
            $"/api/social/clubs/{SampleId}/challenges",
            $"/api/social/clubs/{SampleId}/ranking?metric=AltitudeMeters&period=AllTime"
        };

    [Theory]
    [MemberData(nameof(ProtectedRoutes))]
    public async Task ProtectedRoute_WithoutToken_IsRejectedAtTheGateway(string method, string path)
    {
        using HttpClient client = _factory.CreateClient();
        using HttpRequestMessage request = new(new HttpMethod(method), path);

        using HttpResponseMessage response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [MemberData(nameof(AnonymousRoutes))]
    public async Task AnonymousRoute_WithoutToken_IsNotRejectedAtTheGateway(string path)
    {
        using HttpClient client = _factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative));

        response.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Notice_WithoutToken_IsNotRejectedAtTheGateway()
    {
        using HttpClient client = _factory.CreateClient();

        using HttpResponseMessage response = await client.PostAsync(new Uri("/api/social/notices", UriKind.Relative), null);

        response.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [MemberData(nameof(AdminRoutes))]
    public async Task AdminRoute_WithARegularToken_IsForbiddenAtTheGateway(string method, string path)
    {
        using HttpResponseMessage response = await SendSignedAsync(method, path, _tokenSigning.CreateAccessToken());

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [MemberData(nameof(AdminRoutes))]
    public async Task AdminRoute_WithAnAdminToken_IsNotRejectedAtTheGateway(string method, string path)
    {
        using HttpResponseMessage response = await SendSignedAsync(
            method, path, _tokenSigning.CreateAccessToken(PeakerRoles.Admin));

        response.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized);
        response.StatusCode.Should().NotBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [MemberData(nameof(ProtectedRoutes))]
    public async Task ProtectedRoute_WithATokenForAnotherService_IsRejectedAtTheGateway(string method, string path)
    {
        using HttpResponseMessage response = await SendSignedAsync(
            method, path, _tokenSigning.CreateAccessTokenForAudience("peaker-account"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    public void Dispose()
    {
        _signedFactory.Dispose();
        _factory.Dispose();
        _tokenSigning.Dispose();
    }

    private async Task<HttpResponseMessage> SendSignedAsync(string method, string path, string accessToken)
    {
        using HttpClient client = _signedFactory.CreateClient();
        using HttpRequestMessage request = new(new HttpMethod(method), path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        return await client.SendAsync(request);
    }

    private WebApplicationFactory<Program> CreateSignedFactory() =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IPostConfigureOptions<JwtBearerOptions>>(
                new TestJwtBearerConfiguration(_tokenSigning))));
}
