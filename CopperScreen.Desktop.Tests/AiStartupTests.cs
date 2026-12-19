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
        var cd32 = (report with { Cd32 = true, CdMediaPresent = true, Video = VideoStandard.Ntsc }).ToBugReportMarkdown();
        Assert.Contains("Profile: CD32 (NTSC)", cd32);
        Assert.Contains("CD mounted: yes", cd32);
        Assert.DoesNotContain("configured ROM", cd32);
        Assert.DoesNotContain("Floppy drives", cd32);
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
            Assert.Equal(CopperScreenAiStartup.Model, json.RootElement.GetProperty("model").GetString());
            Assert.False(json.RootElement.GetProperty("store").GetBoolean());
            Assert.False(json.RootElement.TryGetProperty("tools", out _));
            return JsonResponse(HttpStatusCode.OK, reply);
        });
        using var client = new HttpClient(handler);
        var diagnosis = await new CopperScreenAiStartup(client, new("gpt-6-luna", "gpt-5.4")).AnalyzeAsync(FakeKey, report, CancellationToken.None);
        Assert.Equal("DF0 is empty.", diagnosis.Observation);
        Assert.Equal("Insert a bootable floppy.", diagnosis.NextTest);
        Assert.Equal(1, handler.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task MissingModelAccessNamesTheModelWithoutRetrying(HttpStatusCode status)
    {
        using var handler = new StubHandler((_, payload) =>
        {
            using var json = JsonDocument.Parse(payload);
            Assert.Equal("gpt-6-luna", json.RootElement.GetProperty("model").GetString());
            return JsonResponse(status, FakeKey);
        });
        using var client = new HttpClient(handler);
        var service = new CopperScreenAiStartup(client, new(GameHintId: "gpt-6-luna"));
        var hint = CopperScreenAiGameHint.Create([0xFFFFFF], 1, 1, "")!;
        var error = await Assert.ThrowsAsync<CopperScreenAiException>(() => service.AskGameHintAsync(FakeKey, hint, default));
        Assert.Contains("GPT-6 Luna", error.Message);
        Assert.Contains("No other model was tried.", error.Message);
        Assert.DoesNotContain(FakeKey, error.Message);
        Assert.Equal(1, handler.Count);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("gpt-5.4", "gpt-6-luna")]
    [InlineData("unknown", "unknown")]
    public void MissingUnknownAndWrongPurposeModelIdsUseTheDefault(string? hint, string? debugger)
    {
        var models = new CopperScreenAiModels(hint, debugger);
        Assert.Same(CopperScreenAiModels.Default, models.GameHint);
        Assert.Same(CopperScreenAiModels.Default, models.Debugger);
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

    [Fact]
    public void DebuggerExcerptIncludesOnlySelectedLinesInViewOrder()
    {
        var excerpt = CopperScreenAiDebuggerExcerpt.FromDisassembly(
            ["MOVEQ #1,D0", "UNSELECTED", "RTS", "UNSELECTED TOO"], [2, 0, 0]);
        Assert.NotNull(excerpt);
        using var json = JsonDocument.Parse(excerpt.Preview());
        Assert.Equal("68k disassembly", json.RootElement.GetProperty("view").GetString());
        Assert.Equal(["MOVEQ #1,D0", "RTS"], json.RootElement.GetProperty("lines")
            .EnumerateArray().Select(v => v.GetString()!).ToArray());
        Assert.Null(CopperScreenAiDebuggerExcerpt.FromDisassembly(["RTS"], []));
        Assert.Null(CopperScreenAiDebuggerExcerpt.FromDisassembly(["RTS"], [-1]));
        Assert.Null(CopperScreenAiDebuggerExcerpt.FromDisassembly(Enumerable.Repeat("RTS", 25).ToArray(), Enumerable.Range(0, 25)));
        Assert.Null(CopperScreenAiDebuggerExcerpt.FromCopperTrace(new string('x', 4001)));
        Assert.Null(CopperScreenAiDebuggerExcerpt.FromCopperTrace("   "));
    }

    [Fact]
    public async Task DebuggerUsesThePreviewAndKeepsInterpretationSeparate()
    {
        var excerpt = CopperScreenAiDebuggerExcerpt.FromCopperTrace(
            "00000001 004 03A 00000200 MOVE COLOR00,$0F00\r\n00000001 004 03C 00000202 WAIT\r\n")!;
        using var handler = new StubHandler((request, body) =>
        {
            Assert.Equal(CopperScreenAiStartup.Endpoint, request.RequestUri);
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            Assert.Equal(excerpt.Preview(), root.GetProperty("input").GetString());
            Assert.False(root.GetProperty("store").GetBoolean());
            Assert.False(root.TryGetProperty("tools", out _));
            var format = root.GetProperty("text").GetProperty("format");
            Assert.Equal("debugger_explanation", format.GetProperty("name").GetString());
            Assert.True(format.GetProperty("schema").GetProperty("properties").TryGetProperty("interpretation", out _));
            var detail = JsonSerializer.Serialize(new { observation = "Line 1 writes color.", interpretation = "The later pixel color is not shown." });
            return JsonResponse(HttpStatusCode.OK, JsonSerializer.Serialize(new
            {
                status = "completed",
                output = new[] { new { type = "message", content = new[] { new { type = "output_text", text = detail } } } }
            }));
        });
        using var client = new HttpClient(handler);
        var result = await new CopperScreenAiStartup(client).ExplainDebuggerAsync(FakeKey, excerpt, CancellationToken.None);
        Assert.Equal("Line 1 writes color.", result.Observation);
        Assert.Equal("The later pixel color is not shown.", result.Interpretation);
        Assert.Equal(1, handler.Count);
    }

    [Fact]
    public async Task UsageHelpSendsOnlyTheTypedQuestionAndBuiltInGuide()
    {
        var question = CopperScreenUsageQuestion.Create("  How do I release the mouse?  ")!;
        Assert.Null(CopperScreenUsageQuestion.Create("My key: " + FakeKey));
        Assert.Null(CopperScreenUsageQuestion.Create(new string('x', 601)));
        Assert.Null(CopperScreenUsageQuestion.Create("  "));
        using var handler = new StubHandler((request, body) =>
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            Assert.Equal("How do I release the mouse?", root.GetProperty("input").GetString());
            Assert.Contains("F10 releases it", root.GetProperty("instructions").GetString());
            Assert.Equal("usage_help", root.GetProperty("text").GetProperty("format").GetProperty("name").GetString());
            Assert.False(root.GetProperty("store").GetBoolean());
            Assert.False(root.TryGetProperty("tools", out _));
            Assert.DoesNotContain(FakeKey, body);
            var detail = JsonSerializer.Serialize(new { disposition = "answer", observation = "Press F10.", reference = "PLAYING.md — Controls" });
            return JsonResponse(HttpStatusCode.OK, JsonSerializer.Serialize(new
            {
                status = "completed",
                output = new[] { new { type = "message", content = new[] { new { type = "output_text", text = detail } } } }
            }));
        });
        using var client = new HttpClient(handler);
        var answer = await new CopperScreenAiStartup(client).AskUsageAsync(FakeKey, question, CancellationToken.None);
        Assert.Equal("Press F10.", answer.Answer);
        Assert.Equal("PLAYING.md — Controls", answer.Reference);
        Assert.Equal(1, handler.Count);
    }

    [Fact]
    public async Task GameHintSendsOneExactPreviewImageAndQuestionWithoutToolsOrState()
    {
        var hint = CopperScreenAiGameHint.Create([0x00FF0000, 0x0000FF00], 2, 1, "  What should I try?  ")!;
        using var expected = new MemoryStream();
        CopperScreenPng.Encode(expected, [0x00FF0000, 0x0000FF00], 2, 1);
        using var handler = new StubHandler((request, body) =>
        {
            Assert.Equal(CopperScreenAiStartup.Endpoint, request.RequestUri);
            Assert.Equal(FakeKey, request.Headers.Authorization?.Parameter);
            Assert.DoesNotContain(FakeKey, body);
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            Assert.False(root.GetProperty("store").GetBoolean());
            Assert.False(root.TryGetProperty("tools", out _));
            var message = Assert.Single(root.GetProperty("input").EnumerateArray());
            Assert.Equal("user", message.GetProperty("role").GetString());
            var parts = message.GetProperty("content").EnumerateArray().ToArray();
            Assert.Equal(2, parts.Length);
            Assert.Equal("input_text", parts[0].GetProperty("type").GetString());
            Assert.Equal("What should I try?", parts[0].GetProperty("text").GetString());
            Assert.Equal("input_image", parts[1].GetProperty("type").GetString());
            Assert.Equal("data:image/png;base64," + Convert.ToBase64String(expected.ToArray()),
                parts[1].GetProperty("image_url").GetString());
            Assert.Equal("game_hint", root.GetProperty("text").GetProperty("format").GetProperty("name").GetString());
            Assert.Equal("gpt-6-luna", root.GetProperty("model").GetString());
            Assert.False(root.TryGetProperty("tools", out _));
            var detail = JsonSerializer.Serialize(new { disposition = "answer", observation = "Two colors.", hint = "Look for a match." });
            return JsonResponse(HttpStatusCode.OK, JsonSerializer.Serialize(new
            {
                status = "completed",
                output = new[] { new { type = "message", content = new[] { new { type = "output_text", text = detail } } } }
            }));
        });
        using var client = new HttpClient(handler);
        var answer = await new CopperScreenAiStartup(client, new("gpt-6-luna", "gpt-5.4")).AskGameHintAsync(FakeKey, hint, CancellationToken.None);
        Assert.Equal("Look for a match.", answer.Hint);
        Assert.Equal(1, handler.Count);
    }

    [Fact]
    public void GameHintRejectsOversizedOrInvalidInputsButAllowsNoQuestion()
    {
        Assert.Null(CopperScreenAiGameHint.Create([0], 1, 1, FakeKey));
        Assert.Null(CopperScreenAiGameHint.Create([0], 1, 1, new string('x', 401)));
        Assert.Null(CopperScreenAiGameHint.Create([0], 2, 1, ""));
        Assert.Null(CopperScreenAiGameHint.Create([0], 4096, 1, ""));
        Assert.Equal("", CopperScreenAiGameHint.Create([0], 1, 1, "   ")!.Question);
    }

    [Theory]
    [InlineData("decline")]
    [InlineData("provider")]
    [InlineData("content_filter")]
    public async Task FreeTextHelpDiscardsDeclinedContent(string kind)
    {
        const string rejected = "UNTRUSTED-DONT-SHOW";
        var text = JsonSerializer.Serialize(new { disposition = "decline", observation = rejected, hint = rejected, reference = rejected });
        object[] blocks = kind == "provider"
            ? [new { type = "output_text", text }, new { type = "refusal", refusal = rejected }]
            : [new { type = "output_text", text }];
        var reply = JsonSerializer.Serialize(new
        {
            status = kind == "content_filter" ? "incomplete" : "completed",
            incomplete_details = new { reason = kind },
            output = new[] { new { type = "message", content = blocks } }
        });
        using var handler = new StubHandler((_, body) =>
        {
            using var json = JsonDocument.Parse(body);
            var schema = json.RootElement.GetProperty("text").GetProperty("format").GetProperty("schema");
            Assert.Contains("disposition", schema.GetProperty("required").EnumerateArray().Select(x => x.GetString()));
            Assert.Equal(["answer", "decline"], schema.GetProperty("properties").GetProperty("disposition")
                .GetProperty("enum").EnumerateArray().Select(x => x.GetString()!).ToArray());
            return JsonResponse(HttpStatusCode.OK, reply);
        });
        using var client = new HttpClient(handler);
        var service = new CopperScreenAiStartup(client);
        var hint = CopperScreenAiGameHint.Create([0xFFFFFF], 1, 1, "Off-topic test")!;
        var game = await service.AskGameHintAsync(FakeKey, hint, CancellationToken.None);
        var guide = await service.AskUsageAsync(FakeKey, CopperScreenUsageQuestion.Create("Off-topic test")!, CancellationToken.None);
        Assert.True(game.Declined);
        Assert.Empty(game.Observation);
        Assert.Empty(game.Hint);
        Assert.True(guide.Declined);
        Assert.Empty(guide.Answer);
        Assert.Empty(guide.Reference);
        Assert.Equal(2, handler.Count);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"disposition\":\"other\"}")]
    public async Task GameHintRejectsMissingOrUnknownDisposition(string detail)
    {
        using var handler = new StubHandler((_, _) => JsonResponse(HttpStatusCode.OK, JsonSerializer.Serialize(new
        {
            status = "completed",
            output = new[] { new { type = "message", content = new[] { new { type = "output_text", text = detail } } } }
        })));
        using var client = new HttpClient(handler);
        var hint = CopperScreenAiGameHint.Create([0], 1, 1, "")!;
        await Assert.ThrowsAsync<CopperScreenAiException>(() =>
            new CopperScreenAiStartup(client).AskGameHintAsync(FakeKey, hint, CancellationToken.None));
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
