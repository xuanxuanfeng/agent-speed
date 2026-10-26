using AgentSpeed.Core.History;
using AgentSpeed.Core.Monitoring;

namespace AgentSpeed.Core.Tests;

public sealed class CodexExtraRootTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private static readonly IReadOnlySet<SourceKind> CodexOnly = new HashSet<SourceKind> { SourceKind.Codex };

    public void Dispose() => _temp.Dispose();

    private MonitorConfiguration Configuration => new(CodexOnly,
        CodexRoot: _temp.Combine("desktop", "sessions"), CodexExtraRoot: _temp.Combine("cli", "sessions"));

    private static string Response(long time, string id, long output) => string.Join('\n',
        CodexLines.TaskStarted(time),
        CodexLines.UsageRecord(time + 500, id, CodexLines.Usage(10, 0, output, 0))) + "\n";

    private string WriteSession(string relative, long time, string id, long output) => _temp.WriteFile(relative,
        CodexLines.SessionMeta(time - 2000) + "\n" + CodexLines.TurnContext(time - 1000) + "\n" + Response(time, id, output));

    [Fact]
    public void BothFoldersSeedAndAppendedCliResponsesAreLive()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        WriteSession("desktop/sessions/rollout-desktop.jsonl", now - 10_000, "desktop", 20);
        var cli = WriteSession("cli/sessions/rollout-cli.jsonl", now - 5000, "cli", 30);
        var today = now - 60_000;
        using var monitor = new MonitorCore(Configuration, SourceLocations.Resolve(Configuration), today);
        monitor.Seed(now, today, CancellationToken.None);
        var (seeded, _) = monitor.BuildSnapshot(now, today, MonitorState.Running, observeLive: true);
        Assert.Equal(50, seeded.Today.Output);
        Assert.Equal(2, seeded.Sources.Single(s => s.Kind == SourceKind.Codex).SessionCount);
        Assert.Equal(2, monitor.WatchRoots.Count(r => r.Family == RootFamily.Codex));

        var started = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        File.AppendAllText(cli, Response(started - 1000, "cli-live", 40));
        Assert.True(monitor.ProcessPaths([cli], started, today));
        var (live, events) = monitor.BuildSnapshot(started, today, MonitorState.Running, observeLive: true);
        var completed = Assert.IsType<SpeedEvent.ResponseCompleted>(Assert.Single(events));
        Assert.Equal((SourceKind.Codex, 40L), (completed.Response.Source, completed.Response.OutputTokens));
        Assert.Equal(90, live.Today.Output);
    }

    [Fact]
    public void BothArchivesCountAndCopiedResponsesAreDeduplicated()
    {
        var t = ClaudeLines.T0;
        WriteSession("desktop/sessions/rollout-desktop.jsonl", t, "desktop", 20);
        WriteSession("cli/sessions/rollout-cli.jsonl", t, "cli", 30);
        WriteSession("desktop/archived_sessions/rollout-archive.jsonl", t, "archive-desktop", 40);
        WriteSession("cli/archived_sessions/rollout-archive.jsonl", t, "archive-cli", 50);
        WriteSession("cli/sessions/rollout-copy.jsonl", t, "desktop", 20);
        using var store = HistoryStore.Open(_temp.Combine("history.sqlite"));
        var analyzer = new HistoryAnalyzer(store);
        var report = analyzer.Run(SourceLocations.Resolve(Configuration), CodexOnly, TimeZoneInfo.Utc, CancellationToken.None);
        Assert.Equal(5, report.FilesDiscovered);
        var day = Assert.Single(analyzer.Days());
        Assert.Equal((4L, 140L), (day.Totals.Requests, day.Totals.Output));
    }

    [Fact]
    public void RepeatedRootIsOnlyWatchedOnce()
    {
        var config = Configuration with { CodexExtraRoot = Configuration.CodexRoot + Path.DirectorySeparatorChar };
        var roots = SourceLocations.Resolve(config).FileRoots().Where(r => r.Family == RootFamily.Codex).ToArray();
        Assert.Single(roots);
    }

    [Fact]
    public void ExtraFolderWorksWhenPrimaryDoesNotExist()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        WriteSession("cli/sessions/rollout-cli.jsonl", now - 5000, "cli", 30);
        var today = now - 60_000;
        using var monitor = new MonitorCore(Configuration, SourceLocations.Resolve(Configuration), today);
        monitor.Seed(now, today, CancellationToken.None);
        var (snapshot, _) = monitor.BuildSnapshot(now, today, MonitorState.Running, observeLive: true);
        Assert.Equal(30, snapshot.Today.Output);
        Assert.True(snapshot.Sources.Single(s => s.Kind == SourceKind.Codex).Available);
    }
}
