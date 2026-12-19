using System.Net;
using System.Text;
using System.Text.Json;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class AiStartupTests
{
    private const string FakeKey = "sk-test-only-not-a-real-key";
    private const string PrivatePath = @"C:\Users\PrivateUser\unpublished-game.adf";

    [Fact]
    public void ReportContainsOnlyTypedDiagnostics()
    {
        var draft = new CopperScreenSettingsDraft
        {
            DisplayName = PrivatePath, Id = FakeKey, Description = "PRIVATE-NOTES", KickstartRomPath = PrivatePath
        };
        draft.DriveDiskPaths[0] = PrivatePath;
        var report = CopperScreenAiReport.Capture(draft, null, false, true, CopperScreenBootSymptom.InsertDisk);
        var preview = report.Preview();
        Assert.True(report.Df0HasMedia);
        Assert.Equal(1, report.FloppyMedia);
        Assert.Contains("InsertDisk", preview);
        Assert.Contains("LaunchError", preview, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PrivateUser", preview);
        Assert.DoesNotContain("unpublished-game", preview);
        Assert.DoesNotContain("PRIVATE-NOTES", preview);
        Assert.DoesNotContain(FakeKey, preview);
        var markdown = report.ToBugReportMarkdown();
        Assert.Contains("## Steps to reproduce", markdown);
        Assert.Contains("## Expected behavior", markdown);
        Assert.Contains("## Actual behavior", markdown);
        Assert.Contains("Selected symptom: Insert disk screen", markdown);
        Assert.Contains("DF0 populated: yes", markdown);
        Assert.Contains("Profile: Amiga 500 (PAL)", markdown);
        Assert.DoesNotContain("PrivateUser", markdown);
        Assert.DoesNotContain("unpublished-game", markdown);
        Assert.DoesNotContain("PRIVATE-NOTES", markdown);
        Assert.DoesNotContain(FakeKey, markdown);
    }

    [Fact]
    public async Task SendsExactPreviewWithAuthorizationOnlyInHeaderAndParsesResponse()
    {
        var inner = JsonSerializer.Serialize(new { observation = "DF0 is empty.", next_test = "Insert a bootable floppy." });
        var reply = JsonSerializer.Serialize(new
        {
            status = "completed",
            output = new[] { new { type = "message", content = new[] { new { type = "output_text", text = inner } } } }
        });
        var report = CopperScreenAiReport.Capture(new(), null, false, false, CopperScreenBootSymptom.NoBoot);
        using var handler = new StubHandler((request, body) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(CopperScreenAiStartup.Endpoint, request.RequestUri);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal(FakeKey, request.Headers.Authorization?.Parameter);
            Assert.DoesNotContain(FakeKey, body);
            using var json = JsonDocument.Parse(body);
            Assert.Equal(report.Preview(), json.RootElement.GetProperty("input").GetString());
            Assert.False(json.RootElement.GetProperty("store").GetBoolean());
            Assert.False(json.RootElement.TryGetProperty("tools", out _));
            return JsonResponse(HttpStatusCode.OK, reply);
        });
        using var client = new HttpClient(handler);
        var diagnosis = await new CopperScreenAiStartup(client).AnalyzeAsync(FakeKey, report, CancellationToken.None);
        Assert.Equal("DF0 is empty.", diagnosis.Observation);
        Assert.Equal("Insert a bootable floppy.", diagnosis.NextTest);
        Assert.Equal(1, handler.Count);
    }

    [Fact]
    public async Task InvalidKeyNeverSendsARequest()
    {
        using var handler = new StubHandler((_, _) => throw new InvalidOperationException("Unexpected API call."));
        using var client = new HttpClient(handler);
        var service = new CopperScreenAiStartup(client);
        var report = CopperScreenAiReport.Capture(new(), null, false, false, CopperScreenBootSymptom.NoBoot);
        await Assert.ThrowsAsync<CopperScreenAiException>(() => service.AnalyzeAsync("invalid", report, CancellationToken.None));
        Assert.Equal(0, handler.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "did not accept")]
    [InlineData(HttpStatusCode.TooManyRequests, "quota")]
    [InlineData(HttpStatusCode.OK, "usable")]
    [InlineData(HttpStatusCode.Redirect, "could not complete")]
    public async Task UntrustedApiErrorsAndMalformedResultsDoNotSurfaceRawResponse(HttpStatusCode status, string message)
    {
        var report = CopperScreenAiReport.Capture(new(), null, false, false, CopperScreenBootSymptom.NoBoot);
        using var handler = new StubHandler((_, _) => JsonResponse(status, FakeKey));
        using var client = new HttpClient(handler);
        var failure = await Assert.ThrowsAsync<CopperScreenAiException>(() =>
            new CopperScreenAiStartup(client).AnalyzeAsync(FakeKey, report, CancellationToken.None));
        Assert.Contains(message, failure.Message);
        Assert.DoesNotContain(FakeKey, failure.Message);
        Assert.Equal(1, handler.Count);
    }

    [Fact]
    public void CanRememberReplaceAndRemoveAnIsolatedWindowsKey()
    {
        if (!OperatingSystem.IsWindows()) return;
        var vault = new CopperScreenAiKeyVault("CopperScreen/tests/" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Null(vault.Read());
            vault.Save(FakeKey);
            Assert.Equal(FakeKey, vault.Read());
            vault.Save(FakeKey + "-replacement");
            Assert.Equal(FakeKey + "-replacement", vault.Read());
            vault.Forget();
            Assert.Null(vault.Read());
        }
        finally { vault.Forget(); }
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Count { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            return respond(request, await request.Content!.ReadAsStringAsync(cancellationToken));
        }
    }
}
