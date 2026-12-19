using System.Net;
using System.Text;
using System.Text.Json;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class AiGuideSearchTests
{
    private const string Key = "sk-fake-guide-test-key";
    private const string Source = "https://www.lemonamiga.com/doc/lemmings/1100";

    [Fact]
    public async Task SendsOnlyTheReviewedTextWithABoundedAllowlistedSearch()
    {
        var query = CopperScreenAiGuideQuery.Create("  Lemmings  ", "  How does the basher work?  ")!;
        using var handler = new StubHandler((request, payload) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(CopperScreenAiStartup.Endpoint, request.RequestUri);
            Assert.Equal(Key, request.Headers.Authorization?.Parameter);
            Assert.DoesNotContain(Key, payload);
            using var json = JsonDocument.Parse(payload);
            var root = json.RootElement;
            Assert.Equal("Game: Lemmings\nQuestion: How does the basher work?", root.GetProperty("input").GetString());
            Assert.False(root.GetProperty("store").GetBoolean());
            Assert.Equal(CopperScreenAiStartup.Model, root.GetProperty("model").GetString());
            Assert.Equal(1, root.GetProperty("max_tool_calls").GetInt32());
            var tool = Assert.Single(root.GetProperty("tools").EnumerateArray());
            Assert.Equal("web_search", tool.GetProperty("type").GetString());
            Assert.Contains("lemonamiga.com", tool.GetProperty("filters").GetProperty("allowed_domains")
                .EnumerateArray().Select(d => d.GetString()));
            Assert.DoesNotContain("input_image", payload);
            return Reply(Source, searched: true);
        });
        using var client = new HttpClient(handler);
        var guide = await new CopperScreenAiStartup(client, new("gpt-6-luna", "gpt-5.4")).SearchGameGuidesAsync(Key, query, CancellationToken.None);
        Assert.NotNull(guide);
        Assert.Equal("Bash horizontally through an obstacle.", guide.Hint);
        Assert.Equal(Source, Assert.Single(guide.Sources).AbsoluteUri);
        Assert.Equal(1, handler.Count);
    }

    [Theory]
    [InlineData(null, true, false)]
    [InlineData(Source, false, false)]
    [InlineData(Source, true, true)]
    [InlineData("http://www.lemonamiga.com/guide", true, false)]
    [InlineData("https://www.lemonamiga.com.example.org/guide", true, false)]
    [InlineData("https://www.lemonamiga.com@other.example/guide", true, false)]
    [InlineData("https://www.lemonamiga.com:1234/guide", true, false)]
    [InlineData("file:///C:/Data/guide", true, false)]
    public async Task DoesNotShowUnsearchedUncitedUnsafeOrRefusedResults(string? url, bool searched, bool refused)
    {
        using var handler = new StubHandler((_, _) => Reply(url, searched, refused));
        using var client = new HttpClient(handler);
        var query = CopperScreenAiGuideQuery.Create("Lemmings", "How do I climb?")!;
        Assert.Null(await new CopperScreenAiStartup(client).SearchGameGuidesAsync(Key, query, CancellationToken.None));
        Assert.Equal(1, handler.Count);
    }

    [Fact]
    public void QueryRequiresBothFieldsAndRejectsCredentialLikeText()
    {
        Assert.Null(CopperScreenAiGuideQuery.Create("", "How do I climb?"));
        Assert.Null(CopperScreenAiGuideQuery.Create("Lemmings", " "));
        Assert.Null(CopperScreenAiGuideQuery.Create("Lemmings", Key));
        Assert.Null(CopperScreenAiGuideQuery.Create(Key, "How do I climb?"));
        Assert.Null(CopperScreenAiGuideQuery.Create("Lemmings", new string('x', 401)));
        Assert.Null(CopperScreenAiGuideQuery.Create(new string('x', 101), "How do I climb?"));
    }

    private static HttpResponseMessage Reply(string? url, bool searched, bool refused = false)
    {
        object[] annotations = url == null ? [] : [new { type = "url_citation", url, title = "Guide", start_index = 0, end_index = 39 }];
        var blocks = new List<object>
        {
            new { type = "output_text", text = "Bash horizontally through an obstacle.", annotations }
        };
        if (refused) blocks.Add(new { type = "refusal", refusal = "Do not show this." });
        var output = new List<object>();
        if (searched) output.Add(new { type = "web_search_call", status = "completed" });
        output.Add(new { type = "message", content = blocks });
        var json = JsonSerializer.Serialize(new { status = "completed", output });
        return new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private sealed class StubHandler(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        internal int Count { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            return respond(request, await request.Content!.ReadAsStringAsync(cancellationToken));
        }
    }
}
