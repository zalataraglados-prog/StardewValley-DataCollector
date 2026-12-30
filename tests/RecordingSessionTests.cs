using System.Security.Cryptography;
using System.Text.Json;

namespace StardewDataCollector;

public sealed class RecordingSessionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "sdc-tests-" + Guid.NewGuid().ToString("N"));
    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    [Fact]
    public async Task StressPreservesOneOrderedStreamAndFrozenValues()
    {
        var session = new RecordingSession(root, "test", "样本", 40000);
        var mutable = new[] { 1 };
        session.Enqueue("session_started", mutable);
        session.Snapshot("session_started", new { slots = mutable });
        mutable[0] = 99;
        await Task.WhenAll(Enumerable.Range(0, 4).Select(worker => Task.Run(() =>
        {
            for (int i = 0; i < 9000; i++) session.Enqueue("input_changed", new { worker, i });
        })));
        var manifest = Path.Join(session.Root, "session-manifest.json");
        Assert.False(File.Exists(manifest));
        await session.FinalizeAsync("test");
        var m = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(manifest));
        Assert.Equal(36003, m.GetProperty("event_count").GetInt32());
        var workers = new int[4];
        int count = 0;
        foreach (string line in File.ReadLines(session.EventPath))
        {
            var e = JsonSerializer.Deserialize<JsonElement>(line);
            Assert.Equal(++count, e.GetProperty("sequence").GetInt32());
            var payload = e.GetProperty("payload");
            if (count == 1) Assert.Equal(1, payload[0].GetInt32());
            if (count > 2 && count <= 36002)
                Assert.Equal(workers[payload.GetProperty("worker").GetInt32()]++, payload.GetProperty("i").GetInt32());
        }
        Assert.All(workers, n => Assert.Equal(9000, n));
        Assert.Equal(36003, count);
        var snap = m.GetProperty("snapshots")[0];
        foreach (var entry in new[] { m.GetProperty("event_log"), snap })
        {
            var data = File.ReadAllBytes(Path.Join(session.Root, entry.GetProperty("path").GetString()));
            Assert.Equal(data.Length, entry.GetProperty("bytes").GetInt32());
            Assert.Equal(Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(), entry.GetProperty("sha256").GetString());
        }
        var snapshot = JsonSerializer.Deserialize<JsonElement>(
            File.ReadAllText(Path.Join(session.Root, snap.GetProperty("path").GetString())));
        Assert.Equal(1, snapshot.GetProperty("state").GetProperty("slots")[0].GetInt32());
        Assert.Throws<InvalidOperationException>(() => session.Enqueue("late", new { }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.FinalizeAsync("again"));
    }

    [Fact]
    public async Task CaptureErrorPreventsSeal()
    {
        var session = new RecordingSession(root, "test", "");
        session.Enqueue("session_started", new { });
        Assert.Throws<ArgumentException>(() => session.Snapshot("bad", double.NaN));
        await Assert.ThrowsAsync<IOException>(() => session.FinalizeAsync("stop"));
        Assert.False(File.Exists(Path.Join(session.Root, "session-manifest.json")));
    }

    [Fact]
    public async Task CannotPublishWhenSnapshotWriteFails()
    {
        var session = new RecordingSession(root, "test", "");
        Directory.Delete(Path.Join(session.Root, "snapshots"));
        session.Snapshot("session_started", new { });
        await Assert.ThrowsAsync<IOException>(() => session.FinalizeAsync("stop"));
        Assert.False(File.Exists(Path.Join(session.Root, "session-manifest.json")));
    }

    [Fact]
    public async Task AdjacentSegmentsStaySeparateEvenWhenSealingOverlaps()
    {
        var a = new RecordingSession(root, "one", "same");
        var b = new RecordingSession(root, "one", "same");
        Assert.NotEqual(a.Root, b.Root);
        a.Enqueue("session_started", new { day = 1 });
        a.Snapshot("session_started", new { day = 1 });
        var closing = a.FinalizeAsync("next_day");
        b.Enqueue("session_started", new { day = 2 });
        b.Snapshot("session_started", new { day = 2 });
        await Task.WhenAll(closing, b.FinalizeAsync("stop"));
        Assert.DoesNotContain(b.SessionId, File.ReadAllText(a.EventPath));
        Assert.DoesNotContain(a.SessionId, File.ReadAllText(b.EventPath));
    }
}
