using StardewValley;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;

namespace StardewDataCollector;

public sealed partial class ModEntry
{
    private static object LocationState(GameLocation location) => new
    {
        location_id = location.NameOrUniqueName,
        outdoors = location.IsOutdoors,
        objects = location.objects.Pairs.Select(pair => new
        {
            x = pair.Key.X, y = pair.Key.Y, item = ItemAnchor(pair.Value),
            ready = pair.Value.readyForHarvest.Value,
            minutes_until_ready = pair.Value.MinutesUntilReady,
            held = pair.Value.heldObject.Value is { } held ? ItemAnchor(held) : null
        }).ToArray(),
        terrain = location.terrainFeatures.Pairs.Select(pair => new
        {
            x = pair.Key.X, y = pair.Key.Y, kind = pair.Value.GetType().Name,
            soil_state = (pair.Value as HoeDirt)?.state.Value,
            crop = pair.Value is HoeDirt { crop: { } crop } ? new
            {
                harvest_id = crop.indexOfHarvest.Value, phase = crop.currentPhase.Value,
                day_in_phase = crop.dayOfCurrentPhase.Value, dead = crop.dead.Value,
                fully_grown = crop.fullyGrown.Value
            } : null
        }).ToArray(),
        characters = location.characters.Select(npc => new
        {
            id = npc.Name, kind = npc.GetType().Name, x = npc.TilePoint.X, y = npc.TilePoint.Y,
            facing = npc.FacingDirection
        }).ToArray()
    };

    // Only copy observed state. No calls to action, prediction or planning APIs.
    private static object SnapshotState()
    {
        var player = Game1.player;
        var location = Game1.currentLocation;
        var farm = Game1.getFarm();
        return new
        {
            game_anchor = GameAnchor(), player_detail = PlayerDetail(),
            player = new
            {
                max_health = player.maxHealth, max_energy = player.MaxStamina,
                professions = player.professions.ToArray(), daily_luck = player.DailyLuck,
                tools = player.Items.Select((item, index) => (item, index))
                    .Where(pair => pair.item is Tool)
                    .Select(pair => new
                    {
                        slot = pair.index, upgrade_level = ((Tool)pair.item).UpgradeLevel,
                        water_left = (pair.item as WateringCan)?.WaterLeft
                    }).ToArray(),
                friendships = player.friendshipData.Pairs.Select(pair => new
                {
                    npc = pair.Key, points = pair.Value.Points, gifts_today = pair.Value.GiftsToday,
                    talked_today = pair.Value.TalkedToToday
                }).ToArray(),
                quests = player.questLog.Select(q => new { id = q.id.Value, completed = q.completed.Value }).ToArray()
            },
            world = new
            {
                total_days = Game1.Date.TotalDays, current_weather = CurrentWeather(),
                green_rain = Game1.isGreenRain, weather_by_context = ReadExistingLocationContextWeather(),
                mine_level = Game1.CurrentMineLevel
            },
            current_location = LocationState(location),
            farm = ReferenceEquals(farm, location) ? null : LocationState(farm)
        };
    }

    private static object[] ReadExistingLocationContextWeather()
    {
        var weatherByContext =
            Game1.netWorldState.Value.LocationWeather;
        return weatherByContext.Keys
            .OrderBy(key => key, StringComparer.Ordinal)
            .Select(key =>
            {
                var weather = weatherByContext[key];
                return new
                {
                    location_context_id = key,
                    weather = weather.Weather,
                    weather_for_tomorrow =
                        weather.WeatherForTomorrow,
                    is_raining = weather.IsRaining,
                    is_snowing = weather.IsSnowing,
                    is_lightning = weather.IsLightning,
                    is_debris_weather =
                        weather.IsDebrisWeather,
                    is_green_rain = weather.IsGreenRain
                };
            })
            .ToArray<object>();
    }

    private static string CurrentWeather()
    {
        if (Game1.isLightning)
        {
            return "lightning";
        }

        if (Game1.isRaining)
        {
            return "rain";
        }

        if (Game1.isSnowing)
        {
            return "snow";
        }

        if (Game1.isDebrisWeather)
        {
            return "debris";
        }

        return "sun";
    }
}
