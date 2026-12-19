using System.Net;
using System.Text;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class AiDebuggerStopTests
{
    [Fact]
    public void ExplainOnlyContainsTheBoundedCpuProjection()
    {
        var snapshot = Snapshot(LightweightDebugStop.Watchpoint, data: 4, pc: 0x104);
        var stop = CopperScreenAiDebuggerStop.Capture(snapshot)!;
        using var json = JsonDocument.Parse(stop.Explain().Preview);
        var root = json.RootElement;
        var location = root.GetProperty("stop");
        Assert.Equal("Watchpoint", location.GetProperty("reason").GetString());
        Assert.Equal("$00000104", location.GetProperty("pc").GetString());
        Assert.Equal("$00000100", location.GetProperty("watchAccess").GetProperty("instructionPc").GetString());
        Assert.Equal("$00DFF180", location.GetProperty("watchAccess").GetProperty("address").GetString());
        var lines = location.GetProperty("instructions").EnumerateArray().ToArray();
        Assert.Equal(6, lines.Length);
        Assert.All(lines, line => Assert.True(line.GetString()!.Length <= 120));
        Assert.Equal("$00000004", root.GetProperty("registers").GetProperty("D0").GetString());
        Assert.DoesNotContain("PRIVATE", stop.Explain().Preview);
    }

    [Fact]
    public void ComparisonOnlyIncludesChangedCpuFieldsAndKeepsBothStopContexts()
    {
        var baseline = CopperScreenAiDebuggerStop.Capture(Snapshot(null, data: 1, pc: 0x100))!;
        var current = CopperScreenAiDebuggerStop.Capture(Snapshot(LightweightDebugStop.Step, data: 2, pc: 0x102))!;
        var request = baseline.CompareWith(current);
        using var json = JsonDocument.Parse(request.Preview);
        var root = json.RootElement;
        Assert.True(request.Compare);
        Assert.Equal("Manual pause", root.GetProperty("baseline").GetProperty("reason").GetString());
        Assert.Equal("Step", root.GetProperty("current").GetProperty("reason").GetString());
        var changes = root.GetProperty("changedCpuFields").EnumerateArray().ToArray();
        Assert.Equal(["PC", "D0"], changes.Select(c => c.GetProperty("field").GetString()!).ToArray());
        Assert.Equal("$00000001", changes[1].GetProperty("baseline").GetString());
        Assert.Equal("$00000002", changes[1].GetProperty("current").GetString());
        Assert.Empty(JsonDocument.Parse(current.CompareWith(current).Preview).RootElement.GetProperty("changedCpuFields").EnumerateArray());
        Assert.DoesNotContain("PRIVATE", request.Preview);
    }

    [Theory]
    [InlineData(false, "debugger_stop")]
    [InlineData(true, "debugger_stop_comparison")]
    public async Task SendsExactlyTheReviewedExcerptWithNoTools(bool compare, string format)
    {
        var stop = CopperScreenAiDebuggerStop.Capture(Snapshot(LightweightDebugStop.Breakpoint, 4, 0x104))!;
        var request = compare
            ? CopperScreenAiDebuggerStop.Capture(Snapshot(null, 2, 0x100))!.CompareWith(stop)
            : stop.Explain();
        using var client = new HttpClient(new Handler(request, format));
        var answer = await new CopperScreenAiStartup(client, new("gpt-6-luna", "gpt-5.4"))
            .ExplainDebuggerStopAsync("sk-fake-debugger-test", request, CancellationToken.None);
        Assert.Equal("Read the stop reason.", answer.Observation);
        Assert.Equal("Inspect the register history.", answer.Interpretation);
    }

    private static CopperScreenDebugSnapshot Snapshot(LightweightDebugStop? reason, uint data, uint pc)
    {
        var regs = new uint[8];
        regs[0] = data;
        return new(DateTimeOffset.UnixEpoch, "PRIVATE reason", "PRIVATE message", "PRIVATE profile",
            "PRIVATE backend", "PRIVATE disk", @"C:\PRIVATE.adf", 0,
            new CopperScreenDebugCpuSnapshot(pc, 0x100, 0x4E71, 0x2000, 0, 0, 10, false, false, regs, new uint[8]),
            [], ["PRIVATE diagnostics"], ["PRIVATE selected disassembly"], ["PRIVATE raw stack"])
        {
            StopContext = new(reason, false, new(0, 0, 2, 3),
                reason == LightweightDebugStop.Watchpoint ? new(0x100, 0xDFF180, 2, LightweightWatchKind.Write) : null,
                Enumerable.Repeat(new string('x', 160), 12).ToArray())
        };
    }

    private sealed class Handler(CopperScreenAiDebuggerStopRequest review, string format) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var root = json.RootElement;
            Assert.Equal(review.Preview, root.GetProperty("input").GetString());
            Assert.Equal("gpt-5.4", root.GetProperty("model").GetString());
            Assert.Equal(format, root.GetProperty("text").GetProperty("format").GetProperty("name").GetString());
            Assert.False(root.GetProperty("store").GetBoolean());
            Assert.False(root.TryGetProperty("tools", out _));
            var text = JsonSerializer.Serialize(new { observation = "Read the stop reason.", interpretation = "Inspect the register history." });
            var body = JsonSerializer.Serialize(new
            {
                status = "completed",
                output = new[] { new { type = "message", content = new[] { new { type = "output_text", text } } } }
            });
            return new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
