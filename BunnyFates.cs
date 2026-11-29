using System;
using System.Collections.Generic;
using System.Linq;

namespace Mercury;

/// <summary>A bunny FATE (the one that hands out the treasure-finding bunny) and which part of the zone it's in.</summary>
public sealed record BunnyFate(string Name, FieldZone Zone, string Area);

/// <summary>
/// The five bunny FATEs (Fate sheet rows 1367, 1368, 1407, 1408 and 1425). Each comes back
/// 530 to 1000 seconds after it ends (the window Eureka Suite uses); Mercury times it from the
/// moment the FateTracker sees it end, so a FATE that ended before you arrived shows as unknown.
/// </summary>
public static class BunnyFates
{
    public const int MinRespawnSeconds = 530;
    public const int MaxRespawnSeconds = 1000;

    public static readonly IReadOnlyList<BunnyFate> All = new[]
    {
        new BunnyFate("Down the Rabbit Hole", FieldZone.Pagos, "South"),
        new BunnyFate("Curiouser and Curiouser", FieldZone.Pagos, "North"),
        new BunnyFate("We're All Mad Here", FieldZone.Pyros, "South"),
        new BunnyFate("Uncommon Nonsense", FieldZone.Pyros, "North"),
        new BunnyFate("Drink Me", FieldZone.Hydatos, string.Empty),
    };

    public static IReadOnlyList<BunnyFate> For(FieldZone zone) => All.Where(b => b.Zone == zone).ToArray();
}
