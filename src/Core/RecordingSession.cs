using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;

namespace StardewDataCollector;

// Only immutable, serialized facts cross the game-thread boundary.
internal sealed class RecordingSession
{
    private sealed record Pending(string Kind, DateTime At, JsonElement Payload, bool Snapshot);
    private readonly Channel<Pending> queue;
    private readonly Task drain;
    private readonly string label;
    private readonly string runId;
    private readonly object gate = new();
    private readonly List<object> snapshots = new();
    private long sequence;
    private bool closed;
    private Exception? failure;

    public string SessionId { get; } = $"session-{DateTime.UtcNow:yyyyMMddTHHmmssZ}-{Guid.NewGuid():N}";
    public string Root { get; }
    public string EventPath => Path.Combine(Root, "events.jsonl");
    public Exception? Failure => Volatile.Read(ref failure);

    public RecordingSession(string parent, string runId, string label, int capacity = 4096)
    {
        this.label = label;
        this.runId = runId;
        Root = Path.Combine(parent, SessionId);
        Directory.CreateDirectory(Path.Combine(Root, "snapshots"));
        queue = Channel.CreateBounded<Pending>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true, FullMode = BoundedChannelFullMode.Wait
        });
        drain = Task.Run(WriteLoop);
    }

    public void Enqueue(string kind, object payload) => Add(kind, payload, false);
    public void Snapshot(string reason, object state) => Add(reason, state, true);

    private void Add(string kind, object payload, bool snapshot)
    {
        lock (gate)
        {
            if (closed) throw new InvalidOperationException("Session closed.");
            if (Failure is not null) throw new IOException("Collector writer stopped.", Failure);
            try
            {
                var row = new Pending(kind, DateTime.UtcNow, JsonSerializer.SerializeToElement(payload), snapshot);
                if (!queue.Writer.TryWrite(row))
                    throw new IOException("Capture queue full. Segment cannot be sealed.");
            }
            catch (Exception error)
            {
                Abort(error);
                throw;
            }
        }
    }

    public void Abort(Exception error)
    {
        lock (gate)
        {
            Interlocked.CompareExchange(ref failure, error, null);
            closed = true;
            queue.Writer.TryComplete();
        }
    }

    public async Task FinalizeAsync(string stopReason)
    {
        lock (gate)
        {
            if (closed && Failure is null) throw new InvalidOperationException("Already finalized.");
            closed = true;
            queue.Writer.TryComplete();
        }
        await drain.ConfigureAwait(false);
        if (Failure is not null) throw new IOException("Incomplete capture.", Failure);
        await Task.Run(() =>
        {
            using (var file = new StreamWriter(EventPath, append: true))
                WriteEvent(file, "session_completed", DateTime.UtcNow,
                    new { stop_reason = stopReason, snapshot_count = snapshots.Count });
            var manifest = new
            {
                schema_version = "sdv.session.v1", session_id = SessionId, run_id = runId,
                label, event_count = sequence, stop_reason = stopReason,
                event_log = Describe("events.jsonl"), snapshots
            };
            AtomicWrite("session-manifest.json", JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        }).ConfigureAwait(false);
    }

    private async Task WriteLoop()
    {
        try
        {
            using var stream = new FileStream(EventPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            using var file = new StreamWriter(stream);
            await foreach (var row in queue.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                if (row.Snapshot)
                {
                    var path = $"snapshots/snapshot-{snapshots.Count + 1:D5}.json";
                    AtomicWrite(path, JsonSerializer.Serialize(new
                    {
                        schema_version = "sdv.snapshot.v1", session_id = SessionId, sequence = sequence + 1,
                        reason = row.Kind, recorded_at_utc = row.At, state = row.Payload
                    }));
                    snapshots.Add(Describe(path));
                    WriteEvent(file, "snapshot_captured", row.At, new { reason = row.Kind, path });
                }
                else WriteEvent(file, row.Kind, row.At, row.Payload);
                if (row.Snapshot || sequence % 64 == 0) file.Flush();
            }
        }
        catch (Exception error) { Abort(error); }
    }

    private void WriteEvent(StreamWriter file, string kind, DateTime at, object payload)
    {
        file.WriteLine(JsonSerializer.Serialize(new
        {
            schema_version = "sdv.event.v1", session_id = SessionId, sequence = ++sequence,
            event_type = kind, recorded_at_utc = at, payload
        }));
    }

    private object Describe(string path)
    {
        using var file = File.OpenRead(Path.Combine(Root, path));
        using var sha = SHA256.Create();
        return new { path, bytes = file.Length, sha256 = Convert.ToHexString(sha.ComputeHash(file)).ToLowerInvariant() };
    }

    private void AtomicWrite(string path, string content)
    {
        var target = Path.Combine(Root, path);
        File.WriteAllText(target + ".tmp", content + "\n");
        File.Move(target + ".tmp", target);
    }
}
