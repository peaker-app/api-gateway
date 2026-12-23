using System.Net;
using System.Net.Http.Headers;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace ApiGateway.IntegrationTests;

public sealed class SocialRateLimitTests : IDisposable
{
    private const int PeopleSearchPermitLimit = 20;
    private const int SocialWritePermitLimit = 30;
    private const int NoticesPermitLimit = 5;

    private readonly IsolatedGateway _factory = new();
    private readonly TestTokenSigning _tokenSigning = new();
    private readonly WebApplicationFactory<Program> _signedFactory;

    public SocialRateLimitTests() =>
        _signedFactory = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IPostConfigureOptions<JwtBearerOptions>>(
                new TestJwtBearerConfiguration(_tokenSigning))));

    [Fact]
    public async Task PeopleSearch_BeyondItsOwnLimit_IsRejected()
    {
        using HttpClient client = _factory.CreateClient();

        for (int attempt = 0; attempt < PeopleSearchPermitLimit; attempt++)
        {
            using HttpResponseMessage allowed = await client.GetAsync(SearchRoute);
            allowed.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        }

        using HttpResponseMessage rejected = await client.GetAsync(SearchRoute);

        rejected.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task ClubSearch_SharesThePeopleSearchBudget()
    {
        using HttpClient client = _factory.CreateClient();

        for (int attempt = 0; attempt < PeopleSearchPermitLimit; attempt++)
        {
            using HttpResponseMessage allowed = await client.GetAsync(SearchRoute);
            allowed.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        }

        using HttpResponseMessage rejected = await client.GetAsync(new Uri("/api/social/clubs/search?q=avila", UriKind.Relative));

        rejected.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task SocialWrite_BeyondItsOwnLimitForTheSameUser_IsRejected()
    {
        using HttpClient client = SignedClient(_tokenSigning.CreateAccessToken());

        for (int attempt = 0; attempt < SocialWritePermitLimit; attempt++)
        {
            using HttpResponseMessage allowed = await client.PostAsync(FollowRoute, null);
            allowed.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        }

        using HttpResponseMessage rejected = await client.PostAsync(FollowRoute, null);

        rejected.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task SocialWrite_OfOneUser_DoesNotSpendTheBudgetOfAnother()
    {
        using HttpClient noisy = SignedClient(_tokenSigning.CreateAccessToken());
        using HttpClient quiet = SignedClient(_tokenSigning.CreateAccessToken());

        for (int attempt = 0; attempt < SocialWritePermitLimit + 1; attempt++)
        {
            using HttpResponseMessage warmUp = await noisy.PostAsync(FollowRoute, null);
        }

        using HttpResponseMessage response = await quiet.PostAsync(FollowRoute, null);

        response.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Notices_BeyondFivePerHourFromTheSameAddress_AreRejected()
    {
        using HttpClient client = _factory.CreateClient();

        for (int attempt = 0; attempt < NoticesPermitLimit; attempt++)
        {
            using HttpResponseMessage allowed = await client.PostAsync(NoticeRoute, null);
            allowed.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        }

        using HttpResponseMessage rejected = await client.PostAsync(NoticeRoute, null);

        rejected.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        rejected.Headers.RetryAfter.Should().NotBeNull();
    }

    [Fact]
    public async Task Notices_DoNotSpendTheSocialWriteBudget()
    {
        using HttpClient client = SignedClient(_tokenSigning.CreateAccessToken());

        for (int attempt = 0; attempt < NoticesPermitLimit + 1; attempt++)
        {
            using HttpResponseMessage warmUp = await client.PostAsync(NoticeRoute, null);
        }

        using HttpResponseMessage response = await client.PostAsync(FollowRoute, null);

        response.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
    }

    public void Dispose()
    {
        _signedFactory.Dispose();
        _factory.Dispose();
        _tokenSigning.Dispose();
    }

    private static Uri SearchRoute => new("/api/profiles/search?q=ruben", UriKind.Relative);

    private static Uri FollowRoute => new("/api/social/follows", UriKind.Relative);

    private static Uri NoticeRoute => new("/api/social/notices", UriKind.Relative);

    private HttpClient SignedClient(string accessToken)
    {
        HttpClient client = _signedFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        return client;
    }
}
