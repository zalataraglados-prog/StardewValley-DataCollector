using StardewModdingAPI;
using StardewValley;

namespace StardewDataCollector;

public sealed partial class ModEntry : Mod
{
    private CollectorConfig config = new();
    private RecordingSession? active;
    private string run = "";
    private string label = "";
    private int day;
    private bool pendingStart;
    private (int X, int Y, int Facing, int Slot, bool Using)? lastPose;
    private readonly List<Task> closing = new();
    private readonly object shutdown = new();
    private volatile bool exiting;

    public override void Entry(IModHelper helper)
    {
        config = helper.ReadConfig<CollectorConfig>();
        helper.ConsoleCommands.Add("sdc_start", "Start a recording in a single-player save. Usage: sdc_start [label]",
            (_, args) => Start(string.Join(" ", args)));
        helper.ConsoleCommands.Add("sdc_stop", "Seal the recording.", (_, _) => Stop());
        helper.ConsoleCommands.Add("sdc_mark", "Add a marker and snapshot. Usage: sdc_mark <text>",
            (_, args) => Mark(string.Join(" ", args)));
        helper.ConsoleCommands.Add("sdc_status", "Show recording status.", (_, _) => Status());

        var events = helper.Events;
        events.Input.ButtonPressed += (_, e) =>
        {
            if (!Context.IsWorldReady || IsTyping()) return;
            if (config.ToggleKey != SButton.None && e.Button == config.ToggleKey)
            {
                if (active is null) Start("");
                else Stop();
            }
            else if (config.MarkKey != SButton.None && e.Button == config.MarkKey)
                Mark("hotkey");
        };
        events.Input.ButtonsChanged += (s, e) => Guard(() => OnButtonsChanged(s, e));
        events.Player.Warped += (s, e) => Guard(() =>
        {
            OnWarped(s, e);
            if (config.SnapshotOnWarp && e.IsLocalPlayer && Context.IsWorldReady) Capture("warp");
        });
        events.Player.InventoryChanged += (s, e) => Guard(() => OnInventoryChanged(s, e));
        SubscribeWorldChanges(helper);
        events.World.ObjectListChanged += (s, e) => Guard(() => OnObjectsChanged(s, e));
        events.World.TerrainFeatureListChanged += (s, e) => Guard(() => OnTerrainChanged(s, e));
        events.Display.MenuChanged += (s, e) => Guard(() => OnMenuChanged(s, e));
        events.GameLoop.TimeChanged += (_, e) => Guard(() =>
        {
            active!.Enqueue("time_changed", new { old_time = e.OldTime, new_time = e.NewTime, game_anchor = GameAnchor() });
            if (config.HourlySnapshots && e.NewTime % 100 == 0 && Context.IsWorldReady) Capture("hour");
        });
        events.GameLoop.SaveLoaded += (_, _) => pendingStart = config.AutoStart;
        events.GameLoop.DayStarted += (_, _) => Guard(() =>
        {
            if (Game1.Date.TotalDays == day) return;
            Close("next_day");
            BeginSegment();
        });
        events.GameLoop.DayEnding += (_, _) => Guard(() =>
        {
            if (Context.IsWorldReady) Capture("day_ending");
        });
        events.GameLoop.Saving += (_, _) => Guard(() =>
            active!.Enqueue("saving", new { game_anchor = GameAnchor() }));
        events.GameLoop.ReturnedToTitle += (_, _) =>
        {
            pendingStart = false;
            Close("returned_to_title");
        };
        events.GameLoop.UpdateTicked += (_, _) =>
        {
            closing.RemoveAll(task => task.IsCompleted);
            if (pendingStart && Context.IsWorldReady) Start("");
            if (active is not null) Guard(RecordPose);
        };
        events.GameLoop.GameLaunched += (_, _) => GameRunner.instance.Exiting += Finish;
        AppDomain.CurrentDomain.ProcessExit += Finish;
        Monitor.Log(config.AutoStart ? "AutoStart enabled for single-player saves." :
            "Recording off. Use sdc_start in a single-player save.", LogLevel.Info);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Finish(null, EventArgs.Empty);
        base.Dispose(disposing);
    }

    // Some exit paths dispose mods or terminate the process before Game.Exiting runs.
    // Do not read game state here. Only drain facts already captured.
    private void Finish(object? sender, EventArgs args)
    {
        lock (shutdown)
        {
            if (exiting) return;
            exiting = true;
            Close("game_exit");
            try { Task.WaitAll(closing.ToArray(), TimeSpan.FromSeconds(5)); }
            catch (AggregateException) { /* A failed writer cannot publish a manifest. */ }
        }
    }

    private void Mark(string text)
    {
        if (active is null || !Context.IsWorldReady || string.IsNullOrWhiteSpace(text))
        {
            Monitor.Log("Use sdc_mark <text> during active gameplay and recording.", LogLevel.Warn);
            return;
        }
        Guard(() =>
        {
            active.Enqueue("marker", new { text, game_anchor = GameAnchor() });
            Capture("marker");
        });
    }

    private void Stop()
    {
        pendingStart = false;
        if (active is null) { Status(); return; }
        Guard(() =>
        {
            if (Context.IsWorldReady) Capture("manual_stop");
            Close("manual_stop");
        });
    }

    private void RecordPose()
    {
        if (!Context.IsWorldReady) return;
        var p = Game1.player;
        var pose = (p.TilePoint.X, p.TilePoint.Y, p.FacingDirection, p.CurrentToolIndex, p.UsingTool);
        if (pose == lastPose) return;
        lastPose = pose;
        active!.Enqueue("pose_changed", new { game_anchor = GameAnchor() });
    }

    private static bool Multiplayer => Context.IsMultiplayer || Game1.IsMultiplayer || Game1.server is not null;

    private void Start(string name)
    {
        if (exiting) return;
        pendingStart = false;
        if (active is not null) { Status(); return; }
        if (!Context.IsWorldReady || !Context.IsMainPlayer || Multiplayer)
        {
            Monitor.Log("Load a single-player save first.", LogLevel.Warn);
            return;
        }
        run = Guid.NewGuid().ToString("N");
        label = name;
        try { BeginSegment(); }
        catch (Exception error) { Fail(error); }
    }

    private void BeginSegment()
    {
        var root = Path.GetFullPath(config.OutputRoot, Helper.DirectoryPath);
        day = Game1.Date.TotalDays;
        lastPose = null;
        active = new RecordingSession(root, run, label);
        active.Enqueue("session_started", new
        {
            game_anchor = GameAnchor(), game_version = Game1.version,
            smapi_version = Constants.ApiVersion.ToString(), collector_version = ModManifest.Version.ToString(),
            capture_inputs = config.CaptureInputs, hourly_snapshots = config.HourlySnapshots,
            snapshot_on_warp = config.SnapshotOnWarp
        });
        Capture("session_started");
        Status();
    }

    private void Capture(string reason) => active!.Snapshot(reason, SnapshotState());

    private void Status() => Monitor.Log(active is null
        ? $"Recording off. Pending writes: {closing.Count}."
        : $"Recording to {active.Root}", LogLevel.Info);

    private void Guard(Action read)
    {
        if (active is null) return;
        try
        {
            if (Multiplayer) throw new InvalidOperationException("Multiplayer detected.");
            if (active.Failure is { } error) throw new IOException("Writer failed.", error);
            read();
        }
        catch (Exception error) { Fail(error); }
    }

    private void Fail(Exception error)
    {
        active?.Abort(error);
        active = null;
        Monitor.Log($"Recording stopped. No completion manifest for this segment. {error}", LogLevel.Error);
    }

    private void Close(string reason)
    {
        if (active is not { } current) return;
        active = null;
        closing.Add(Seal(current, reason));
    }

    private async Task Seal(RecordingSession current, string reason)
    {
        try
        {
            await current.FinalizeAsync(reason).ConfigureAwait(false);
            if (!exiting) Monitor.Log($"Sealed {current.Root}", LogLevel.Info);
        }
        catch (Exception error)
        {
            if (!exiting) Monitor.Log($"Incomplete segment {current.Root}: {error}", LogLevel.Error);
        }
    }
}
