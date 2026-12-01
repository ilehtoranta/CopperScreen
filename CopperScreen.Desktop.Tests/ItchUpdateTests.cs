using System.Net;
using System.Text;
using System.Text.Json;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class ItchUpdateTests
{
    [Theory]
    [InlineData("1.2.1", null)]
    [InlineData("1.2.1.0", null)]
    [InlineData("1.2.0", null)]
    [InlineData("1.2.10", "1.2.10")]
    [InlineData("1.2.1.2", "1.2.1.2")]
    public async Task LooksUpTheWindowsChannelAndOnlyReportsNewerNumericVersions(string published, string? expected)
    {
        var updates = CopperScreenItchUpdates.FromProjectUrl("https://example.itch.io/copper-screen/")!;
        using var client = Client(JsonSerializer.Serialize(new { latest = published }), request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://api.itch.io/wharf/latest?target=example%2Fcopper-screen&channel_name=windows-x64",
                request.RequestUri!.AbsoluteUri);
        });

        var available = await updates.CheckAsync(client, new Version(1, 2, 1, 0), CancellationToken.None);

        Assert.Equal(expected, available?.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://example.itch.io/copper-screen")]
    [InlineData("https://example.itch.io/copper-screen?target=another")]
    [InlineData("https://example.itch.io.invalid/copper-screen")]
    public void MissingOrInvalidProjectUrlLeavesTheCheckUnavailable(string? url)
        => Assert.Null(CopperScreenItchUpdates.FromProjectUrl(url));

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"latest\":\"1.2.1-beta\"}")]
    [InlineData("{\"latest\":123}")]
    public async Task MissingOrUnusableReleaseVersionIsACheckFailure(string payload)
    {
        var updates = CopperScreenItchUpdates.FromProjectUrl("https://example.itch.io/copper-screen")!;
        using var client = Client(payload);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            updates.CheckAsync(client, new Version(1, 2, 1, 0), CancellationToken.None));
    }

    [Fact]
    public async Task ServiceErrorsAreCheckFailures()
    {
        var updates = CopperScreenItchUpdates.FromProjectUrl("https://example.itch.io/copper-screen")!;
        using var client = Client("{}", status: HttpStatusCode.ServiceUnavailable);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            updates.CheckAsync(client, new Version(1, 2, 1, 0), CancellationToken.None));
    }

    private static HttpClient Client(string payload, Action<HttpRequestMessage>? inspect = null,
        HttpStatusCode status = HttpStatusCode.OK) => new(new TestHandler(request =>
    {
        inspect?.Invoke(request);
        return new HttpResponseMessage(status) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
    }));

    private sealed class TestHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
