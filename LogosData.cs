using System;
using System.Collections.Generic;
using System.Linq;

namespace Mercury;

/// <summary>
/// A logogram: appraising one at Drake gives one of its mnemes at random. <paramref name="Pyros"/> and
/// <paramref name="Hydatos"/> say where it drops in each zone (empty when it doesn't drop there).
/// </summary>
public sealed record Logogram(uint ItemId, string Name, string[] Mnemes, string Pyros, string Hydatos);

/// <summary>Two Logos actions worth crafting together as one dual action, who they suit and why.</summary>
public sealed record LogosPair(string For, string First, string Second, string Why);

/// <summary>
/// Logogram contents and Logos action recipes (each recipe is the mnemes to place on one array of the
/// Logos Manipulator), and where each logogram drops. From the Eurekan Academy Wiki (eurekan-academy.fandom.com), shared under CC-BY-SA.
/// </summary>
public static class LogosData
{
    public static readonly IReadOnlyList<Logogram> Logograms = new Logogram[]
    {
        new(24007, "Conceptual Logogram", new[] { "Wisdom of the Aetherweaver", "Wisdom of the Martialist", "Wisdom of the Platebearer", "Incense L", "Cure L", "Backstep L", "Paralyze L" },
            "Bronze bunny coffers. Sprites at or above your level (a sprite that can adapt only drops them once adapted).",
            "Thunderstorm and Snowmelt sprites at or above your level, so during Thunderstorms or Showers. Sprite Island is the usual spot; solo it with Reflect L."),
        new(24008, "Fundamental Logogram", new[] { "Esuna L", "Raise L", "Feint L", "Tranquilizer L", "Protect L" },
            "Bronze bunny coffers. Lv 41 Thunderstorm sprites. Lv 51+ NM spawn monsters: Pyros Treant, Val Skatene, Pyros Hecteyes, Pyros Shuck, Val Bloodglider.",
            "Snowstorm and Death sprites at or above your level, so during Snow or Gloom. Sprite Island is the usual spot; solo it with Reflect L."),
        new(24010, "Offensive Logogram", new[] { "Wisdom of the Skirmisher", "Bloodbath L" },
            "Gold bunny coffers.",
            "Gold bunny coffers. Adapted Lv 60 and Lv 64 Snowstorm sprites, best killed at the end of a kill chain (a 30 chain guarantees 20). Adapted Lv 61+ monsters."),
        new(24011, "Protective Logogram", new[] { "Wisdom of the Guardian", "Spirit of the Remembered" },
            "Gold bunny coffers. NMs: Flauros, Askalaphos, Lesath, Lamebrix Strikebocks, Glaukopis, Skoll.",
            "Bronze bunny coffers."),
        new(24009, "Curative Logogram", new[] { "Wisdom of the Ordained", "Cure L II" },
            "Silver bunny coffers. NMs: Leucosia, Graffiacane, Aetolus, Iris, Lumber Jack, Penthesilea.",
            "Bronze bunny coffers."),
        new(24012, "Tactical Logogram", new[] { "Featherfoot L", "Stealth L" },
            "Heat-warped lockboxes, from mutated monsters such as the Lv 55 Val Gigantopithecus during Umbral Wind.",
            "Moist-warped lockboxes, from mutated monsters: Lv 64 Hydatos Peiste by day, Lv 64 Val Gargoyle and Lv 65 Void Wyvern at night, Lv 65 Hydatos Zebu during Snow."),
        new(24014, "Inimical Logogram", new[] { "Spirit Dart L", "Dispel L" },
            "Adapted Lv 52 Snowstorm, Lv 54 Thunderstorm and Lv 55 Typhoon sprites, best killed at 10, 20 and 30 in a kill chain. NMs: The Sophist, Grand Duke Batym, Eldthurs, Dux, Ying-Yang.",
            "Bronze and silver bunny coffers."),
        new(24013, "Mitigative Logogram", new[] { "Shell L", "Stoneskin L" },
            "Adapted Lv 43 Ember and Lv 46 Thunderstorm sprites.",
            "Silver bunny coffers."),
        new(24809, "Obscure Logogram", new[] { "Magic Burst L", "Eagle Eye Shot L", "Double Edge L", "Wisdom of the Breathtaker" },
            "",
            "Lv 61+ NM spawn monsters: Tigerhawk, Laboratory Lion, Hydatos Delphyne, Crystal Claw. NMs: Khalamari, Stegodon, Frostmane, Ovni, Tristitia. The Baldesion Arsenal."),
    };

    public static readonly IReadOnlyDictionary<string, string[][]> Recipes = new Dictionary<string, string[][]>
    {
        ["Aetherial Manipulation L"] = new[] { new[] { "Backstep L", "Stealth L" }, new[] { "Wisdom of the Martialist", "Backstep L", "Feint L" } },
        ["Backstep L"] = new[] { new[] { "Backstep L" } },
        ["Banish L"] = new[] { new[] { "Wisdom of the Aetherweaver", "Dispel L", "Dispel L" } },
        ["Banish L III"] = new[] { new[] { "Wisdom of the Ordained", "Dispel L", "Dispel L" } },
        ["Bloodbath L"] = new[] { new[] { "Bloodbath L" }, new[] { "Cure L", "Wisdom of the Skirmisher" }, new[] { "Wisdom of the Martialist", "Wisdom of the Martialist", "Cure L" } },
        ["Bravery L"] = new[] { new[] { "Wisdom of the Skirmisher", "Wisdom of the Guardian", "Wisdom of the Ordained" } },
        ["Catastrophe L"] = new[] { new[] { "Wisdom of the Guardian", "Spirit Dart L" }, new[] { "Bloodbath L", "Bloodbath L" }, new[] { "Spirit Dart L", "Spirit Dart L", "Spirit Dart L" } },
        ["Cure L"] = new[] { new[] { "Cure L" } },
        ["Cure L II"] = new[] { new[] { "Cure L II" }, new[] { "Cure L", "Wisdom of the Ordained" }, new[] { "Cure L", "Cure L", "Cure L" }, new[] { "Raise L", "Raise L", "Raise L" } },
        ["Cure L III"] = new[] { new[] { "Bloodbath L", "Wisdom of the Ordained" }, new[] { "Cure L II", "Cure L II" }, new[] { "Cure L", "Cure L", "Wisdom of the Ordained" } },
        ["Death L"] = new[] { new[] { "Raise L", "Dispel L" }, new[] { "Raise L", "Tranquilizer L", "Tranquilizer L" }, new[] { "Wisdom of the Aetherweaver", "Paralyze L", "Raise L" }, new[] { "Dispel L", "Dispel L", "Dispel L" } },
        ["Dispel L"] = new[] { new[] { "Dispel L" }, new[] { "Esuna L", "Wisdom of the Ordained" }, new[] { "Esuna L", "Esuna L", "Esuna L" }, new[] { "Tranquilizer L", "Tranquilizer L", "Tranquilizer L" } },
        ["Double Edge L"] = new[] { new[] { "Double Edge L" }, new[] { "Wisdom of the Skirmisher", "Bloodbath L", "Wisdom of the Guardian" } },
        ["Eagle Eye Shot L"] = new[] { new[] { "Eagle Eye Shot L" }, new[] { "Wisdom of the Skirmisher", "Spirit of the Remembered", "Spirit Dart L" } },
        ["Esuna L"] = new[] { new[] { "Esuna L" } },
        ["Featherfoot L"] = new[] { new[] { "Featherfoot L" }, new[] { "Feint L", "Feint L" } },
        ["Feint L"] = new[] { new[] { "Feint L" } },
        ["Focus L"] = new[] { new[] { "Wisdom of the Skirmisher", "Bloodbath L" }, new[] { "Bloodbath L", "Bloodbath L", "Bloodbath L" } },
        ["Haymaker L"] = new[] { new[] { "Wisdom of the Skirmisher", "Featherfoot L" }, new[] { "Wisdom of the Martialist", "Incense L", "Featherfoot L" } },
        ["Incense L"] = new[] { new[] { "Incense L" } },
        ["Magic Burst L"] = new[] { new[] { "Magic Burst L" }, new[] { "Spirit of the Remembered", "Wisdom of the Ordained", "Stoneskin L" } },
        ["Paralyze L"] = new[] { new[] { "Paralyze L" } },
        ["Paralyze L III"] = new[] { new[] { "Paralyze L", "Spirit Dart L" }, new[] { "Paralyze L", "Paralyze L", "Paralyze L" }, new[] { "Wisdom of the Aetherweaver", "Paralyze L", "Paralyze L" } },
        ["Perception L"] = new[] { new[] { "Wisdom of the Breathtaker", "Wisdom of the Breathtaker" }, new[] { "Stealth L", "Dispel L", "Wisdom of the Breathtaker" } },
        ["Protect L"] = new[] { new[] { "Protect L" } },
        ["Raise L"] = new[] { new[] { "Raise L" } },
        ["Rapid Recast L"] = new[] { new[] { "Esuna L", "Dispel L" }, new[] { "Cure L", "Esuna L", "Feint L" } },
        ["Reflect L"] = new[] { new[] { "Protect L", "Wisdom of the Ordained", "Shell L" } },
        ["Refresh L"] = new[] { new[] { "Wisdom of the Aetherweaver", "Wisdom of the Ordained", "Cure L II" } },
        ["Regen L"] = new[] { new[] { "Tranquilizer L", "Cure L II" }, new[] { "Feint L", "Cure L II" }, new[] { "Cure L", "Cure L", "Feint L" } },
        ["Rejuvenate L"] = new[] { new[] { "Bloodbath L", "Shell L" }, new[] { "Spirit of the Remembered", "Spirit Dart L" }, new[] { "Wisdom of the Aetherweaver", "Wisdom of the Martialist", "Cure L" } },
        ["Sacrifice L"] = new[] { new[] { "Esuna L", "Raise L", "Magic Burst L" } },
        ["Shell L"] = new[] { new[] { "Shell L" }, new[] { "Esuna L", "Protect L" } },
        ["Smite L"] = new[] { new[] { "Tranquilizer L", "Wisdom of the Skirmisher", "Spirit Dart L" } },
        ["Solid Shield L"] = new[] { new[] { "Protect L", "Wisdom of the Guardian", "Stoneskin L" } },
        ["Spell Shield L"] = new[] { new[] { "Wisdom of the Guardian", "Shell L", "Stoneskin L" } },
        ["Spirit Dart L"] = new[] { new[] { "Spirit Dart L" }, new[] { "Tranquilizer L", "Wisdom of the Ordained" }, new[] { "Wisdom of the Aetherweaver", "Paralyze L", "Tranquilizer L" } },
        ["Spirit of the Remembered"] = new[] { new[] { "Spirit of the Remembered" }, new[] { "Wisdom of the Martialist", "Wisdom of the Guardian" }, new[] { "Wisdom of the Aetherweaver", "Wisdom of the Martialist", "Wisdom of the Platebearer" } },
        ["Stealth L"] = new[] { new[] { "Stealth L" }, new[] { "Wisdom of the Ordained", "Shell L" } },
        ["Stoneskin L"] = new[] { new[] { "Stoneskin L" }, new[] { "Protect L", "Shell L" }, new[] { "Protect L", "Protect L", "Protect L" }, new[] { "Shell L", "Shell L", "Shell L" } },
        ["Swift L"] = new[] { new[] { "Featherfoot L", "Featherfoot L" }, new[] { "Backstep L", "Backstep L", "Featherfoot L" } },
        ["Tranquilizer L"] = new[] { new[] { "Tranquilizer L" } },
        ["Wisdom of the Aetherweaver"] = new[] { new[] { "Wisdom of the Aetherweaver" } },
        ["Wisdom of the Breathtaker"] = new[] { new[] { "Wisdom of the Breathtaker" }, new[] { "Featherfoot L", "Stealth L" }, new[] { "Stealth L", "Stealth L", "Stealth L" }, new[] { "Featherfoot L", "Featherfoot L", "Featherfoot L" } },
        ["Wisdom of the Duelist"] = new[] { new[] { "Wisdom of the Skirmisher", "Wisdom of the Skirmisher", "Double Edge L" }, new[] { "Backstep L", "Bloodbath L", "Double Edge L" } },
        ["Wisdom of the Elder"] = new[] { new[] { "Wisdom of the Aetherweaver", "Wisdom of the Ordained", "Magic Burst L" }, new[] { "Wisdom of the Guardian", "Stoneskin L", "Magic Burst L" } },
        ["Wisdom of the Fiendhunter"] = new[] { new[] { "Featherfoot L", "Spirit Dart L", "Eagle Eye Shot L" }, new[] { "Feint L", "Tranquilizer L", "Eagle Eye Shot L" } },
        ["Wisdom of the Guardian"] = new[] { new[] { "Wisdom of the Guardian" }, new[] { "Wisdom of the Platebearer", "Protect L" }, new[] { "Wisdom of the Platebearer", "Stoneskin L" }, new[] { "Wisdom of the Platebearer", "Incense L", "Incense L" }, new[] { "Stoneskin L", "Stoneskin L", "Stoneskin L" } },
        ["Wisdom of the Indomitable"] = new[] { new[] { "Wisdom of the Platebearer", "Incense L", "Double Edge L" }, new[] { "Protect L", "Spirit of the Remembered", "Double Edge L" } },
        ["Wisdom of the Irregular"] = new[] { new[] { "Wisdom of the Skirmisher", "Wisdom of the Guardian" }, new[] { "Wisdom of the Martialist", "Incense L", "Wisdom of the Skirmisher" } },
        ["Wisdom of the Martialist"] = new[] { new[] { "Wisdom of the Martialist" } },
        ["Wisdom of the Ordained"] = new[] { new[] { "Wisdom of the Ordained" }, new[] { "Wisdom of the Aetherweaver", "Esuna L" }, new[] { "Wisdom of the Aetherweaver", "Cure L", "Cure L" }, new[] { "Cure L II", "Cure L II", "Cure L II" } },
        ["Wisdom of the Platebearer"] = new[] { new[] { "Wisdom of the Platebearer" } },
        ["Wisdom of the Skirmisher"] = new[] { new[] { "Wisdom of the Skirmisher" }, new[] { "Wisdom of the Martialist", "Feint L" }, new[] { "Wisdom of the Martialist", "Wisdom of the Martialist", "Wisdom of the Martialist" } },
        ["Wisdom of the Templar"] = new[] { new[] { "Wisdom of the Skirmisher", "Cure L II" }, new[] { "Wisdom of the Skirmisher", "Stoneskin L" }, new[] { "Wisdom of the Platebearer", "Cure L", "Stoneskin L" } },
        ["Wisdom of the Watcher"] = new[] { new[] { "Stealth L", "Stealth L" } },
    };

    /// <summary>
    /// Suggested dual actions. Each has at most one Wisdom, since a second Wisdom replaces the first, next to an
    /// action the same job can use. Worked out from the effects on the Console Games Wiki's Logos Actions page
    /// and the Baldesion Arsenal primer (fexlazhed.github.io/BA-primer); not an official list.
    /// </summary>
    public static readonly IReadOnlyList<LogosPair> Pairs = new LogosPair[]
    {
        new("Melee DPS", "Wisdom of the Skirmisher", "Double Edge L", "20% more damage, and a physical damage burst that builds while it runs."),
        new("Physical ranged DPS", "Wisdom of the Skirmisher", "Eagle Eye Shot L", "20% more damage, and a finisher that grows as the target's HP drops."),
        new("Caster DPS", "Wisdom of the Skirmisher", "Magic Burst L", "20% more damage, and double spell damage for 20 seconds."),
        new("Any DPS or healer, solo", "Wisdom of the Platebearer", "Bloodbath L", "80% less damage taken and 50% more HP, with healing from the damage you deal."),
        new("Tank, farming", "Wisdom of the Martialist", "Double Edge L", "40% more damage, and a physical damage burst that builds while it runs."),
        new("Tank, tanking", "Wisdom of the Guardian", "Bloodbath L", "45% less damage taken, with healing from the damage you deal."),
        new("Healer, solo", "Wisdom of the Aetherweaver", "Magic Burst L", "60% more magic damage, and double spell damage for 20 seconds."),
        new("Healer, undead", "Wisdom of the Aetherweaver", "Banish L III", "60% more magic damage, and an area attack that makes undead take 25% more from it."),
        new("Healer, group", "Wisdom of the Ordained", "Sacrifice L", "25% stronger healing and 50% more MP, and a full heal that also works on the fallen."),
        new("Baldesion Arsenal, first runs", "Spirit of the Remembered", "Wisdom of the Skirmisher", "A 70% chance to revive yourself for three hours, and 20% more damage."),
    };

    private static readonly Dictionary<string, Logogram> SourceByMneme = Logograms
        .SelectMany(l => l.Mnemes.Select(m => (m, l)))
        .ToDictionary(x => x.m, x => x.l, StringComparer.OrdinalIgnoreCase);

    /// <summary>The logogram a mneme comes from.</summary>
    public static Logogram? Source(string mneme) => SourceByMneme.GetValueOrDefault(mneme);

    /// <summary>Logograms you appraise, on average, to get this mneme: one per mneme the logogram can give.</summary>
    public static int ExpectedLogograms(string mneme) => Source(mneme)?.Mnemes.Length ?? 0;

    /// <summary>
    /// The recipes for an action, cheapest first: fewest logograms on average, then fewest mnemes
    /// (fewer mnemes also means a better success chance).
    /// </summary>
    public static IReadOnlyList<string[]> RecipesByCost(string action)
        => Recipes.TryGetValue(action, out var r)
            ? r.OrderBy(x => x.Sum(ExpectedLogograms)).ThenBy(x => x.Length).ToArray()
            : Array.Empty<string[]>();
}
