using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mercury;

/// <summary>
/// A Eureka notorious monster: its FATE, level, the monster you kill to spawn it, and what it needs.
/// <paramref name="Weather"/> is the weather it (or its spawn monster) needs, <paramref name="Night"/> is set when
/// its spawn monster only comes out at night, and <paramref name="RespawnSeconds"/> is 0 for the two that don't
/// follow the usual rule. <paramref name="Position"/> is the world (X, Z) where the FATE appears.
/// </summary>
public sealed record NotoriousMonster(ushort FateId, string Name, int Level, string SpawnMob, int SpawnMobLevel, string? Weather, bool Night, int RespawnSeconds, Vector2 Position);

/// <summary>
/// Every notorious monster in Eureka, in level order. An NM can spawn again two hours after its FATE last
/// ended, once enough of its spawn monster have been killed. FATE ids and positions are from the
/// EurekaTrackerAutoPopper plugin; levels, spawn monsters and conditions are from the Eurekan Academy wiki.
/// FATE ids were checked against the game's Fate sheet.
/// </summary>
public static class EurekaNms
{
    // An Eorzean day is 70 real minutes; Eureka's night runs from 19:00 to 06:00 Eorzea time.
    private const long EorzeaDay = 86400;
    private const long NightStart = 19 * 3600;
    private const long NightEnd = 6 * 3600;

    // Ovni keeps its own clock: per the wiki it returns 30 minutes after it is killed and 20 minutes after
    // its FATE runs out, and it holds off while a group is inside the Baldesion Arsenal.
    public const ushort OvniFateId = 1424;
    public const int OvniRespawnKilled = 1800;
    public const int OvniRespawnMissed = 1200;

    private static readonly NotoriousMonster[] Anemos =
    {
        new(1332, "Sabotender Corrido", 1, "Flowering Sabotender", 6, null, false, 7200, new Vector2(-374.272f, 46.065f)),
        new(1348, "The Lord of Anemos", 2, "Sea Bishop", 7, null, false, 7200, new Vector2(422.198f, 295.295f)),
        new(1333, "Teles", 3, "Anemos Harpeia", 8, null, false, 7200, new Vector2(219.879f, 278.616f)),
        new(1328, "The Emperor of Anemos", 4, "Darner", 9, null, false, 7200, new Vector2(-216.584f, 36.581f)),
        new(1344, "Callisto", 5, "Val Bear", 10, null, false, 7200, new Vector2(217.419f, 69.252f)),
        new(1347, "Number", 6, "Pneumaflayer", 11, null, false, 7200, new Vector2(92.41f, 42.252f)),
        new(1345, "Jahannam", 7, "Typhoon Sprite", 12, "Gales", false, 7200, new Vector2(-116.856f, -92.852f)),
        new(1334, "Amemet", 8, "Abraxas", 13, null, false, 7200, new Vector2(-339.417f, -304.344f)),
        new(1335, "Caym", 9, "Stalker Ziz", 14, null, false, 7200, new Vector2(-425.393f, -409.68f)),
        new(1336, "Bombadeel", 10, "Traveling Gourmand", 15, null, true, 7200, new Vector2(339.0f, -59.0f)),
        new(1339, "Serket", 11, "Khor Claw", 16, null, false, 7200, new Vector2(174.274f, -161.008f)),
        new(1346, "Judgmental Julika", 12, "Henbane", 17, null, false, 7200, new Vector2(22.311f, -346.764f)),
        new(1343, "The White Rider", 13, "Duskfall Dullahan", 18, null, true, 7200, new Vector2(-82.823f, -410.886f)),
        new(1337, "Polyphemus", 14, "Monoeye", 19, null, false, 7200, new Vector2(254.101f, -336.717f)),
        new(1342, "Simurgh's Strider", 15, "Old World Zu", 20, null, false, 7200, new Vector2(381.183f, -420.454f)),
        new(1341, "King Hazmat", 16, "Anemos Anala", 21, null, false, 7200, new Vector2(672.856f, -118.538f)),
        new(1331, "Fafnir", 17, "Fossil Dragon", 22, null, true, 7200, new Vector2(695.816f, -2.495f)),
        new(1340, "Amarok", 18, "Voidscale", 23, null, false, 7200, new Vector2(-685.638f, -179.588f)),
        new(1338, "Lamashtu", 19, "Val Specter", 24, null, true, 7200, new Vector2(-693.54f, 256.086f)),
        new(1329, "Pazuzu", 20, "Shadow Wraith", 25, "Gales", true, 7200, new Vector2(-703.714f, 8.446f)),
    };

    private static readonly NotoriousMonster[] Pagos =
    {
        new(1351, "The Snow Queen", 20, "Yukinko", 25, null, false, 7200, new Vector2(11.382f, 241.963f)),
        new(1369, "Taxim", 21, "Demon of the Incunable", 26, null, true, 7200, new Vector2(225.633f, 296.361f)),
        new(1353, "Ash Dragon", 22, "Blood Demon", 27, null, false, 7200, new Vector2(430.406f, 417.229f)),
        new(1354, "Glavoid", 23, "Val Worm", 28, null, false, 7200, new Vector2(569.55f, 290.306f)),
        new(1355, "Anapos", 24, "Snowmelt Sprite", 29, "Fog", false, 7200, new Vector2(574.972f, 3.143f)),
        new(1366, "Hakutaku", 25, "Blubber Eyes", 30, null, false, 7200, new Vector2(374.767f, 43.833f)),
        new(1357, "King Igloo", 26, "Huwasi", 31, null, false, 7200, new Vector2(-213.825f, -266.344f)),
        new(1356, "Asag", 27, "Wandering Opken", 32, null, false, 7200, new Vector2(-548.321f, -521.281f)),
        new(1352, "Surabhi", 28, "Pagos Billygoat", 33, null, false, 7200, new Vector2(-580.272f, -122.945f)),
        new(1360, "King Arthro", 29, "Val Snipper", 34, "Fog", false, 7200, new Vector2(-634.173f, -301.533f)),
        new(1358, "Mindertaur and Eldertaur", 30, "Lab Minotaur", 35, null, false, 7200, new Vector2(-379.075f, -136.462f)),
        new(1361, "Holy Cow", 31, "Elder Buffalo", 36, null, false, 7200, new Vector2(251.451f, -225.843f)),
        new(1362, "Hadhayosh", 32, "Lesser Void Dragon", 37, "Thunder", false, 7200, new Vector2(478.674f, -149.159f)),
        new(1359, "Horus", 33, "Void Vouivre", 38, "Heat Waves", false, 7200, new Vector2(226.311f, -63.235f)),
        new(1363, "Arch Angra Mainyu", 34, "Gawper", 39, null, false, 7200, new Vector2(112.608f, 178.729f)),
        new(1365, "Copycat Cassie", 35, "Ameretat", 40, "Blizzards", false, 7200, new Vector2(39.758f, -359.487f)),
        new(1364, "Louhi", 35, "Val Corpse", 40, null, true, 7200, new Vector2(722.135f, -136.944f)),
    };

    private static readonly NotoriousMonster[] Pyros =
    {
        new(1388, "Leucosia", 35, "Pyros Bhoot", 40, null, true, 7200, new Vector2(289.079f, 229.34f)),
        new(1389, "Flauros", 36, "Thunderstorm Sprite", 41, "Thunder", false, 7200, new Vector2(371.929f, 398.315f)),
        new(1390, "The Sophist", 37, "Pyros Apanda", 42, null, false, 7200, new Vector2(532.646f, 501.803f)),
        new(1391, "Graffiacane", 38, "Valking", 43, null, false, 7200, new Vector2(78.03f, 788.137f)),
        new(1392, "Askalaphos", 39, "Overdue Tome", 44, "Umbral Wind", false, 7200, new Vector2(-110.167f, 388.126f)),
        new(1393, "Grand Duke Batym", 40, "Dark Troubadour", 45, null, true, 7200, new Vector2(-180.768f, -369.788f)),
        new(1394, "Aetolus", 41, "Islandhander", 46, null, false, 7200, new Vector2(-567.044f, -363.884f)),
        new(1395, "Lesath", 42, "Bird Eater", 47, null, false, 7200, new Vector2(-442.154f, -519.942f)),
        new(1396, "Eldthurs", 43, "Pyros Crab", 48, null, false, 7200, new Vector2(-312.68f, -751.977f)),
        new(1397, "Iris", 44, "Northern Swallow", 49, null, false, 7200, new Vector2(-8.461f, -463.125f)),
        new(1398, "Lamebrix Strikebocks", 45, "Illuminati Escapee", 50, null, false, 7200, new Vector2(17.849f, -655.973f)),
        new(1399, "Dux", 46, "Matanga Castaway", 51, "Thunder", false, 7200, new Vector2(298.7f, -627.158f)),
        new(1400, "Lumber Jack", 47, "Pyros Treant", 52, null, false, 7200, new Vector2(442.155f, -503.844f)),
        new(1401, "Glaukopis", 48, "Val Skatene", 53, null, false, 7200, new Vector2(528.319f, -314.761f)),
        new(1402, "Ying-Yang", 49, "Pyros Hecteyes", 54, null, false, 7200, new Vector2(-499.806f, 641.563f)),
        new(1403, "Skoll", 50, "Pyros Shuck", 55, "Blizzards", false, 7200, new Vector2(128.825f, 431.166f)),
        new(1404, "Penthesilea", 50, "Val Bloodglider", 55, "Heat Waves", false, 7200, new Vector2(722.758f, -776.778f)),
    };

    private static readonly NotoriousMonster[] Hydatos =
    {
        new(1412, "Khalamari", 50, "Xzomit", 55, null, false, 7200, new Vector2(-518.11f, -288.121f)),
        new(1413, "Stegodon", 51, "Hydatos Primelephas", 56, null, false, 7200, new Vector2(-570.634f, -656.247f)),
        new(1414, "Molech", 52, "Val Nullchu", 57, null, false, 7200, new Vector2(-676.863f, -441.8f)),
        new(1415, "Piasa", 53, "Vivid Gastornis", 58, null, false, 7200, new Vector2(-737.209f, -829.455f)),
        new(1416, "Frostmane", 54, "Northern Tiger", 59, null, false, 7200, new Vector2(-681.433f, -243.361f)),
        new(1417, "Daphne", 55, "Dark Void Monk", 60, null, false, 7200, new Vector2(207.847f, -736.817f)),
        new(1418, "King Goldemar", 56, "Hydatos Wraith", 61, null, true, 7200, new Vector2(371.037f, -366.978f)),
        new(1419, "Leuke", 57, "Tigerhawk", 62, null, false, 7200, new Vector2(792.925f, -194.505f)),
        new(1420, "Barong", 58, "Laboratory Lion", 63, null, false, 7200, new Vector2(554.145f, -309.968f)),
        new(1421, "Ceto", 59, "Hydatos Delphyne", 64, null, false, 7200, new Vector2(747.895f, -878.876f)),
        new(1423, "Provenance Watcher", 60, "Crystal Claw", 65, null, false, 7200, new Vector2(564.046f, -568.686f)),
        new(1424, "Ovni", 60, "", 0, null, false, 0, new Vector2(266.106f, -97.0941f)),
        new(1422, "Tristitia", 60, "", 0, null, false, 0, new Vector2(-125.776f, -111.181f)),
    };
    // The rare NM drops traded to the Expedition Engineer for the sixth (Pyros) and seventh (Hydatos) magicite.
    private static readonly Dictionary<ushort, (uint ItemId, string Name)> MagiciteDrops = new()
    {
        [1398] = (24285, "Lamebrix's Dice"),
        [1402] = (24286, "Ying-Yang's Tissue"),
        [1403] = (24287, "Skoll's Claw"),
        [1414] = (24817, "Molech's Horn"),
        [1418] = (24818, "Goldemar's Horn"),
        [1421] = (24819, "Ceto's Claw"),
    };

    /// <summary>The magicite trade item this NM can drop, or null for the NMs that have none.</summary>
    public static (uint ItemId, string Name)? MagiciteDrop(ushort fateId)
        => MagiciteDrops.TryGetValue(fateId, out var d) ? d : null;

    // FATE ids in the order the tracker at ffxiv-eureka.com numbers its notorious monsters, from 1.
    // Ovni and the Baldesion Arsenal support FATE have no number there.
    private static readonly ushort[] TrackerOrder =
    {
        1332, 1348, 1333, 1328, 1344, 1347, 1345, 1334, 1335, 1336, 1339, 1346, 1343, 1337, 1342, 1341, 1331, 1340, 1338, 1329,
        1351, 1369, 1353, 1354, 1355, 1366, 1357, 1356, 1352, 1360, 1358, 1361, 1362, 1359, 1363, 1365, 1364,
        1388, 1389, 1390, 1391, 1392, 1393, 1394, 1395, 1396, 1397, 1398, 1399, 1400, 1401, 1402, 1403, 1404,
        1412, 1413, 1414, 1415, 1416, 1417, 1418, 1419, 1420, 1421, 1423,
    };

    /// <summary>The FATE of the NM that the tracker at ffxiv-eureka.com gives this number, or null.</summary>
    public static ushort? FateOfTrackerId(int number)
        => number >= 1 && number <= TrackerOrder.Length ? TrackerOrder[number - 1] : null;

    /// <summary>The number the tracker at ffxiv-eureka.com gives the NM of this FATE, or null when it has none.</summary>
    public static int? TrackerIdOf(ushort fateId)
        => Array.IndexOf(TrackerOrder, fateId) is >= 0 and var index ? index + 1 : null;

    public static IReadOnlyList<NotoriousMonster> For(FieldZone zone) => zone switch
    {
        FieldZone.Anemos => Anemos,
        FieldZone.Pagos => Pagos,
        FieldZone.Pyros => Pyros,
        FieldZone.Hydatos => Hydatos,
        _ => Array.Empty<NotoriousMonster>(),
    };

    /// <summary>Whether it is night in Eureka at this moment, and how many real seconds until that flips.</summary>
    public static (bool Night, long SecondsLeft) NightAt(DateTimeOffset when)
    {
        // 144 Eorzean seconds pass for every 7 real ones
        var eorzea = when.ToUnixTimeSeconds() * 144 / 7 % EorzeaDay;
        var night = eorzea >= NightStart || eorzea < NightEnd;
        var until = night
            ? (NightEnd - eorzea + EorzeaDay) % EorzeaDay
            : NightStart - eorzea;
        return (night, until * 7 / 144);
    }
}
