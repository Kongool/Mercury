using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Game.Chat;
using Dalamud.Game.Text.SeStringHandling;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using MapSheet = Lumina.Excel.Sheets.Map;

namespace Mercury;

/// <summary>
/// Narrows down where a bunny's coffer is. While you have the bunny, each "You sense something ... to the
/// north" hint (from using the fortune carrot) gives a direction and a distance band; Mercury keeps only the
/// known coffer spots that fit every hint so far, flags the nearest one, and says how many are left.
/// </summary>
public sealed class BunnyCofferLocator
{
    private const uint BunnyStatus = 1531;
    private const uint LogTreasureFound = 10996;

    // LogMessage 9003-9006: immediately / (near) / far / far, far. Min and max distance in yalms for each.
    private const uint LogFirstHint = 9003;
    private static readonly (float Min, float Max)[] Bands = { (0f, 40f), (15f, 110f), (90f, 215f), (185f, 5000f) };
    private static readonly string[] BandNames = { "immediately to the", "to the", "far to the", "far, far to the" };
    private static readonly string[] Directions = { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };

    // A hint's direction is one of 8; allow a little more than the 22.5 degrees either side.
    private const float SectorHalfAngle = 34.5f;

    private readonly List<(Vector2 From, int Direction, int Band)> hints = new();
    private readonly List<Vector2> candidates = new();
    private FieldZone zone;
    private bool hadBunny;
    private uint lastBunnyFateId;

    /// <summary>The bunny FATE your current bunny came from, or null if you don't have one.</summary>
    public BunnyFate? Source { get; private set; }

    /// <summary>Coffer spots that still fit every hint since you got the bunny.</summary>
    public IReadOnlyList<Vector2> Candidates => this.candidates;

    public int HintCount => this.hints.Count;

    public unsafe void Update()
    {
        var here = FieldZones.Current;
        if (here != this.zone)
        {
            this.zone = here;
            this.lastBunnyFateId = 0;
            this.hadBunny = false;
            this.Source = null;
            this.Reset();
        }

        var me = Service.ObjectTable.LocalPlayer;
        if (me is null || BunnyFates.For(here).Count == 0)
            return;

        var fm = FateManager.Instance();
        if (fm != null && fm->CurrentFate != null && BunnyFates.ById(fm->CurrentFate->FateId) is { } inFate)
            this.lastBunnyFateId = inFate.FateId;

        var hasBunny = me.StatusList.Any(s => s.StatusId == BunnyStatus);
        if (hasBunny == this.hadBunny)
            return;

        this.hadBunny = hasBunny;
        this.Source = hasBunny ? BunnyFates.ById(this.lastBunnyFateId) ?? Nearest(BunnyFates.For(here), Flat(me.Position)) : null;
        this.Reset();
    }

    public void OnLogMessage(ILogMessage message)
    {
        if (this.Source is null)
            return;

        if (message.LogMessageId == LogTreasureFound)
        {
            this.Reset();
            return;
        }

        var band = (int)(message.LogMessageId - LogFirstHint);
        var me = Service.ObjectTable.LocalPlayer;
        if (band is < 0 or > 3 || me is null || !message.TryGetIntParameter(0, out var raw))
            return;

        var hint = (From: Flat(me.Position), Direction: (((raw - 1) % 8) + 8) % 8, Band: band);
        this.hints.Add(hint);
        var fits = this.candidates.Where(c => Fits(hint, c)).ToList();
        if (fits.Count == 0)
        {
            // Nothing fits every hint (a misread or a spot we don't know): start over from this hint alone.
            this.hints.Clear();
            this.hints.Add(hint);
            fits = this.Source.Coffers.Where(c => Fits(hint, c)).ToList();
        }

        this.candidates.Clear();
        this.candidates.AddRange(fits);

        var left = fits.Count == 1 ? "1 spot left" : $"{fits.Count} spots left";
        if (Nearest(fits, hint.From) is not { } nearest)
        {
            Service.ChatGui.Print($"[Mercury] Bunny coffer: {BandNames[band]} {Directions[hint.Direction]}, but no known spot fits.");
            return;
        }

        var (territory, map, x, y) = this.FlagSpot(nearest);
        Service.ChatGui.Print(new SeStringBuilder()
            .AddText($"[Mercury] Bunny coffer: {BandNames[band]} {Directions[hint.Direction]}, {left}. Flagged the nearest: ")
            .Append(SeString.CreateMapLink(territory, map, x, y))
            .Build());
    }

    /// <summary>Puts the map flag on a coffer spot and returns its map coordinates.</summary>
    public unsafe (uint Territory, uint Map, float X, float Y) FlagSpot(Vector2 spot)
    {
        var territory = EurekaStory.TerritoryId(this.zone);
        var map = EurekaStory.MapId(this.zone);
        var agent = AgentMap.Instance();
        if (agent != null)
            agent->SetFlagMapMarker(territory, map, new Vector3(spot.X, 0f, spot.Y));

        var row = Service.DataManager.GetExcelSheet<MapSheet>().GetRow(map);
        var c = row.SizeFactor / 100f;
        float Coord(float world, short offset) => (41f / c * ((((world + offset) * c) + 1024f) / 2048f)) + 1f;
        return (territory, map, Coord(spot.X, row.OffsetX), Coord(spot.Y, row.OffsetY));
    }

    private void Reset()
    {
        this.hints.Clear();
        this.candidates.Clear();
        if (this.Source is not null)
            this.candidates.AddRange(this.Source.Coffers);
    }

    private static bool Fits((Vector2 From, int Direction, int Band) hint, Vector2 spot)
    {
        var d = Vector2.Distance(hint.From, spot);
        var (min, max) = Bands[hint.Band];
        if (d < min || d > max)
            return false;
        if (d < 10f)
            return true;

        // Bearing clockwise from north; north is -Z in world space.
        var bearing = MathF.Atan2(spot.X - hint.From.X, -(spot.Y - hint.From.Y)) * 180f / MathF.PI;
        var diff = MathF.Abs(bearing - (hint.Direction * 45f)) % 360f;
        return (diff > 180f ? 360f - diff : diff) <= SectorHalfAngle;
    }

    private static Vector2 Flat(Vector3 p) => new(p.X, p.Z);

    private static Vector2? Nearest(IEnumerable<Vector2> spots, Vector2 from)
        => spots.Select(s => (Vector2?)s).MinBy(s => Vector2.Distance(s!.Value, from));

    private static BunnyFate? Nearest(IEnumerable<BunnyFate> fates, Vector2 from)
        => fates.MinBy(f => Vector2.Distance(f.Position, from));
}
