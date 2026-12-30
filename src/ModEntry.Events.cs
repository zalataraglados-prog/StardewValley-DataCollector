using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace StardewDataCollector;

public sealed partial class ModEntry
{
    private void OnObjectsChanged(object? sender, ObjectListChangedEventArgs e)
    {
        if (active is null || !Context.IsWorldReady || e.Location != Game1.currentLocation)
            return;
        active.Enqueue("semantic_boundary", new
        {
            reason = "objects_changed",
            added = e.Added.Select(pair => new { x=pair.Key.X, y=pair.Key.Y, item=ItemAnchor(pair.Value) }).ToArray(),
            removed = e.Removed.Select(pair => new { x=pair.Key.X, y=pair.Key.Y, item=ItemAnchor(pair.Value) }).ToArray(),
            game_anchor = GameAnchor()
        });
    }

    private void OnTerrainChanged(object? sender, TerrainFeatureListChangedEventArgs e)
    {
        if (active is null || !Context.IsWorldReady || e.Location != Game1.currentLocation)
            return;
        active.Enqueue("semantic_boundary", new
        {
            reason = "terrain_changed",
            added = e.Added.Select(pair => new { x=pair.Key.X, y=pair.Key.Y, kind=pair.Value.GetType().Name }).ToArray(),
            removed = e.Removed.Select(pair => new { x=pair.Key.X, y=pair.Key.Y, kind=pair.Value.GetType().Name }).ToArray(),
            game_anchor = GameAnchor()
        });
    }

    private static object? PlayerDetail()
    {
        if (!Context.IsWorldReady) return null;
        var player=Game1.player;
        return new
        {
            slots = player.Items.Select(item => item is null ? null : ItemAnchor(item)).ToArray(),
            experience = player.experiencePoints.ToArray()
        };
    }

    private static readonly Dictionary<SButton,string> Names = Enum.GetValues<SButton>()
        .Distinct().ToDictionary(value => value, value => value.ToString());

    private static bool IsTyping() =>
        Game1.keyboardDispatcher?.Subscriber is not null || Game1.chatBox?.isActive() == true;

    private string[] CopyButtons(IEnumerable<SButton> buttons)
    {
        var result = buttons.Where(b => b != config.ToggleKey && b != config.MarkKey)
            .Select(static value => Names.TryGetValue(value, out var name) ? name : value.ToString()).ToArray();
        if (result.Length > 1) Array.Sort(result, StringComparer.Ordinal);
        return result;
    }

    private void OnButtonsChanged(object? sender, ButtonsChangedEventArgs e)
    {
        var session = active;
        if (session is null || !Context.IsWorldReady || !config.CaptureInputs ||
            IsTyping()) return;
        var pressed = CopyButtons(e.Pressed);
        var released = CopyButtons(e.Released);
        if (pressed.Length == 0 && released.Length == 0) return;
        session.Enqueue("input_changed", new
        {
            pressed, held = CopyButtons(e.Held), released,
            cursor = new
            {
                screen_x = e.Cursor.ScreenPixels.X,
                screen_y = e.Cursor.ScreenPixels.Y,
                tile_x = e.Cursor.Tile.X,
                tile_y = e.Cursor.Tile.Y,
                grab_tile_x = e.Cursor.GrabTile.X,
                grab_tile_y = e.Cursor.GrabTile.Y
            },
            game_anchor = GameAnchor()
        });
    }

    private void OnWarped(object? sender, WarpedEventArgs e)
    {
        if (active is null || !e.IsLocalPlayer)
            return;
        active.Enqueue("semantic_boundary", new
        {
            reason = "location_changed",
            player_detail = PlayerDetail(),
            old_location = e.OldLocation.NameOrUniqueName,
            new_location = e.NewLocation.NameOrUniqueName,
            game_anchor = GameAnchor()
        });
    }

    private void OnInventoryChanged(object? sender, InventoryChangedEventArgs e)
    {
        if (active is null || !e.IsLocalPlayer)
            return;
        active.Enqueue("semantic_boundary", new
        {
            reason = "inventory_changed",
            player_detail = PlayerDetail(),
            added = e.Added.Select(ItemAnchor).ToArray(),
            removed = e.Removed.Select(ItemAnchor).ToArray(),
            quantity_changed = e.QuantityChanged.Select(change => new
            {
                item = ItemAnchor(change.Item),
                old_size = change.OldSize,
                new_size = change.NewSize
            }).ToArray(),
            game_anchor = GameAnchor()
        });
    }

    private void OnMenuChanged(object? sender, MenuChangedEventArgs e)
    {
        if (active is null)
            return;
        active.Enqueue("semantic_boundary", new
        {
            reason = "menu_changed",
            player_detail = PlayerDetail(),
            old_menu = e.OldMenu?.GetType().FullName ?? "none",
            new_menu = e.NewMenu?.GetType().FullName ?? "none",
            game_anchor = GameAnchor()
        });
    }

    private static object GameAnchor()
    {
        if (!Context.IsWorldReady)
            return new { world_ready = false };
        var player = Game1.player;
        return new
        {
            world_ready = true,
            game_tick = unchecked((long)Game1.ticks),
            year = Game1.year,
            season = Game1.currentSeason,
            day = Game1.dayOfMonth,
            time = Game1.timeOfDay,
            location_id = Game1.currentLocation?.NameOrUniqueName ?? string.Empty,
            tile_x = player.TilePoint.X,
            tile_y = player.TilePoint.Y,
            facing = player.FacingDirection,
            stamina = player.Stamina,
            health = player.health,
            money = player.Money,
            selected_slot = player.CurrentToolIndex,
            selected_item = player.CurrentItem?.QualifiedItemId ?? string.Empty,
            using_tool = player.UsingTool,
            can_move = player.CanMove,
            active_menu = Game1.activeClickableMenu?.GetType().FullName ?? "none"
        };
    }

    private static object ItemAnchor(Item value) => new
    {
        qualified_item_id = value.QualifiedItemId,
        stack = value.Stack,
        quality = value.Quality,
        runtime_type = value.GetType().FullName ?? value.GetType().Name
    };

}