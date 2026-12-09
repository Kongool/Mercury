using System;
using System.Collections.Generic;

namespace Mercury;

/// <summary>One marked group of weather sprites: map coordinates, sprite kind and level.</summary>
public sealed record SpriteSpot(string Sprite, int Level, float X, float Y);

/// <summary>
/// Where Eureka's weather sprites spawn, and which weather brings each kind. Spots and levels are read off
/// the community "Locations Map" for each zone (ffxiv-eureka.com/maps; Pagos, Pyros and Hydatos by Noranda
/// La'luna of Excalibur, Anemos by Albeon Fulke of Balmung, with the Eurekan Explorers Discord). Each marker
/// was placed by hand on those maps, so a spot is the middle of a group, good to about one map unit. The
/// Anemos map only lists names, so its one spot is rougher.
/// </summary>
public static class EurekaSprites
{
    /// <summary>Hydatos's sprite island: level 65 sprites of whichever kind the current weather brings.</summary>
    public const string Any = "Any";

    private static readonly SpriteSpot[] Anemos =
    {
        new("Typhoon", 12, 17.8f, 18.7f),
    };

    private static readonly SpriteSpot[] Pagos =
    {
        new("Ember", 23, 15.8f, 27.4f),
        new("Ember", 27, 28.8f, 27.1f),
        new("Ember", 31, 15.9f, 22.1f),
        new("Ember", 35, 5.7f, 21.0f),
        new("Ember", 35, 9.1f, 17.3f),
        new("Ember", 39, 24.1f, 17.2f),
        new("Snowmelt", 22, 13.5f, 25.7f),
        new("Snowmelt", 26, 26.9f, 26.9f),
        new("Snowmelt", 29, 33.0f, 24.9f),
        new("Snowmelt", 34, 7.0f, 14.0f),
        new("Snowmelt", 38, 22.5f, 16.4f),
        new("Snowstorm", 20, 9.8f, 23.5f),
        new("Snowstorm", 24, 18.7f, 28.2f),
        new("Snowstorm", 28, 30.9f, 28.0f),
        new("Snowstorm", 32, 10.8f, 13.0f),
        new("Snowstorm", 36, 22.2f, 18.0f),
        new("Snowstorm", 40, 37.1f, 15.7f),
        new("Thunderstorm", 21, 13.0f, 27.9f),
        new("Thunderstorm", 25, 21.4f, 29.2f),
        new("Thunderstorm", 30, 29.7f, 23.1f),
        new("Thunderstorm", 33, 10.9f, 16.4f),
        new("Thunderstorm", 37, 31.3f, 17.4f),
    };

    private static readonly SpriteSpot[] Pyros =
    {
        new("Ember", 38, 13.1f, 29.1f),
        new("Ember", 38, 24.9f, 24.4f),
        new("Ember", 38, 25.3f, 26.9f),
        new("Ember", 39, 11.4f, 29.9f),
        new("Ember", 39, 27.1f, 24.0f),
        new("Ember", 43, 19.1f, 34.7f),
        new("Ember", 43, 25.3f, 37.9f),
        new("Ember", 44, 21.0f, 32.1f),
        new("Ember", 53, 29.8f, 17.4f),
        new("Ember", 53, 35.9f, 16.3f),
        new("Snowstorm", 47, 13.4f, 14.5f),
        new("Snowstorm", 50, 25.0f, 6.7f),
        new("Snowstorm", 50, 25.4f, 12.3f),
        new("Snowstorm", 52, 27.2f, 17.6f),
        new("Snowstorm", 52, 30.0f, 12.3f),
        new("Thunderstorm", 36, 18.0f, 27.5f),
        new("Thunderstorm", 37, 23.9f, 27.0f),
        new("Thunderstorm", 41, 24.0f, 34.2f),
        new("Thunderstorm", 41, 28.6f, 30.0f),
        new("Thunderstorm", 46, 11.6f, 17.4f),
        new("Thunderstorm", 51, 25.8f, 9.3f),
        new("Thunderstorm", 54, 12.2f, 33.8f),
        new("Thunderstorm", 54, 36.7f, 15.2f),
        new("Typhoon", 35, 16.7f, 26.1f),
        new("Typhoon", 40, 29.5f, 28.0f),
        new("Typhoon", 42, 28.5f, 33.2f),
        new("Typhoon", 42, 31.6f, 32.8f),
        new("Typhoon", 45, 18.2f, 15.3f),
        new("Typhoon", 45, 24.1f, 18.9f),
        new("Typhoon", 48, 14.4f, 9.1f),
        new("Typhoon", 49, 15.3f, 7.4f),
        new("Typhoon", 55, 15.8f, 37.1f),
        new("Typhoon", 55, 38.7f, 16.6f),
    };

    private static readonly SpriteSpot[] Hydatos =
    {
        new("Death", 50, 19.2f, 16.1f),
        new("Death", 54, 22.2f, 23.3f),
        new("Death", 58, 3.5f, 14.5f),
        new("Death", 58, 8.0f, 12.9f),
        new("Death", 58, 10.5f, 19.4f),
        new("Death", 62, 30.6f, 27.1f),
        new("Death", 62, 36.0f, 27.1f),
        new("Snowmelt", 51, 16.1f, 20.8f),
        new("Snowmelt", 55, 11.0f, 27.2f),
        new("Snowmelt", 59, 3.9f, 27.4f),
        new("Snowmelt", 63, 35.8f, 18.5f),
        new("Snowstorm", 52, 13.0f, 14.3f),
        new("Snowstorm", 52, 16.4f, 22.4f),
        new("Snowstorm", 56, 8.5f, 19.8f),
        new("Snowstorm", 56, 10.2f, 15.4f),
        new("Snowstorm", 56, 11.0f, 21.0f),
        new("Snowstorm", 60, 24.6f, 17.7f),
        new("Snowstorm", 64, 34.9f, 14.2f),
        new("Thunderstorm", 53, 11.6f, 23.9f),
        new("Thunderstorm", 53, 14.8f, 25.3f),
        new("Thunderstorm", 57, 5.6f, 21.2f),
        new("Thunderstorm", 57, 7.6f, 15.7f),
        new("Thunderstorm", 61, 26.3f, 20.2f),
        new("Thunderstorm", 65, 30.9f, 21.0f),
        new("Thunderstorm", 65, 34.5f, 17.2f),
        new("Any", 65, 32.5f, 28.6f),
    };
    public static IReadOnlyList<SpriteSpot> Spots(FieldZone zone) => zone switch
    {
        FieldZone.Anemos => Anemos,
        FieldZone.Pagos => Pagos,
        FieldZone.Pyros => Pyros,
        FieldZone.Hydatos => Hydatos,
        _ => Array.Empty<SpriteSpot>(),
    };

    /// <summary>The sprite kind a weather brings in a zone, or null when that weather has none.</summary>
    public static string? SpriteFor(FieldZone zone, string weather) => (zone, weather) switch
    {
        (FieldZone.Anemos, "Gales") => "Typhoon",
        (FieldZone.Pagos, "Blizzards") => "Snowstorm",
        (FieldZone.Pagos, "Heat Waves") => "Ember",
        (FieldZone.Pagos, "Fog") => "Snowmelt",
        (FieldZone.Pagos, "Thunder") => "Thunderstorm",
        (FieldZone.Pyros, "Umbral Wind") => "Typhoon",
        (FieldZone.Pyros, "Blizzards" or "Snow") => "Snowstorm",
        (FieldZone.Pyros, "Heat Waves") => "Ember",
        (FieldZone.Pyros, "Thunder") => "Thunderstorm",
        (FieldZone.Hydatos, "Snow") => "Snowstorm",
        (FieldZone.Hydatos, "Thunderstorms") => "Thunderstorm",
        (FieldZone.Hydatos, "Showers") => "Snowmelt",
        (FieldZone.Hydatos, "Gloom") => "Death",
        _ => null,
    };
}
