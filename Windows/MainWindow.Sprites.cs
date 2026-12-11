using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using MapSheet = Lumina.Excel.Sheets.Map;

namespace Mercury.Windows;

public sealed partial class MainWindow
{
    private FieldZone spriteZone = FieldZone.None;     // None = follow the Eureka zone you're in
    private FieldZone spriteViewZone = FieldZone.None; // zone the zoom/pan below belongs to
    private float spriteZoom = 1f;
    private Vector2 spriteCenter = new(0.5f, 0.5f);
    private string? spriteShown;                       // sprite kind to draw; null = whatever the current weather brings
    private bool spriteUndeadOnly;
    private bool spriteAll;                            // draw every sprite kind at once, whatever the weather

    private unsafe void DrawSpriteMapPage()
    {
        MercuryTheme.PageHeader("Monster map", "Weather sprites that are up right now, and where every monster roams");

        var here = FieldZones.Current;
        var zone = this.spriteZone != FieldZone.None ? this.spriteZone
            : FieldZones.OpOf(here) == FieldOp.Eureka ? here : FieldZone.Anemos;

        foreach (var z in FieldZones.EurekaZones)
        {
            if (ImGui.RadioButton(FieldZones.DisplayName(z), zone == z))
                this.spriteZone = z;
            ImGui.SameLine();
        }

        ImGui.NewLine();

        var now = DateTimeOffset.UtcNow;
        var weather = ZoneWeather.Upcoming(FieldZones.WeatherRate(zone), now, 2);
        if (weather.Count < 2)
        {
            MercuryTheme.Text("No forecast for this zone.", MercuryTheme.TextDim);
            return;
        }

        var sprite = EurekaSprites.SpriteFor(zone, weather[0].Name);
        var nextSprite = EurekaSprites.SpriteFor(zone, weather[1].Name);
        var left = FormatTime((uint)Math.Max(0, (weather[0].End - now).TotalSeconds));
        MercuryTheme.Text(
            sprite is null
                ? $"{weather[0].Name} for {left} more: no sprites in this weather."
                : $"{weather[0].Name} for {left} more: {sprite} Sprites are up.",
            sprite is null ? MercuryTheme.TextDim : SpriteColour(sprite));
        MercuryTheme.Text(
            $"Next: {weather[1].Name}" + (nextSprite is null ? " (no sprites)" : $" ({nextSprite} Sprites)"),
            MercuryTheme.TextDim);

        var (isNight, nightFlips) = EurekaNms.NightAt(now);
        MercuryTheme.Text(
            isNight ? $"Night for {FormatClock(nightFlips)} more: night-only monsters are out." : $"Day: night falls in {FormatClock(nightFlips)}.",
            isNight ? MercuryTheme.TextPrimary : MercuryTheme.TextDim);

        // which sprites to draw: the current weather's, or any kind this zone has, with when it is next up
        var forecast = this.EurekaForecast(zone, now);
        var kinds = EurekaSprites.Spots(zone).Select(k => k.Sprite).Where(k => k != EurekaSprites.Any).Distinct().ToList();
        var kindWhen = new System.Collections.Generic.Dictionary<string, string>();
        if (this.spriteShown is not null && !kinds.Contains(this.spriteShown))
            this.spriteShown = null;
        if (ImGui.RadioButton("Current weather", this.spriteShown is null))
            this.spriteShown = null;
        foreach (var kind in kinds)
        {
            var first = -1;
            for (var i = 0; i < forecast.Count && first < 0; i++)
                if (EurekaSprites.SpriteFor(zone, forecast[i].Name) == kind)
                    first = i;

            var when = first == 0 ? "up now" : first < 0 ? "not in the next day" : $"in {FormatClock((long)(forecast[first].Start - now).TotalSeconds)}";
            kindWhen[kind] = when;
            var label = $"{kind} ({when})";
            ImGui.SameLine();
            if (ImGui.GetContentRegionAvail().X < ImGui.CalcTextSize(label).X + (40f * ImGuiHelpers.GlobalScale))
                ImGui.NewLine();
            if (ImGui.RadioButton($"{label}###spriteKind{kind}", this.spriteShown == kind))
                this.spriteShown = kind;
        }

        var shownSprite = this.spriteShown ?? sprite;

        var showNms = this.plugin.Config.EurekaMapNms;
        if (ImGui.Checkbox("Show NMs", ref showNms))
        {
            this.plugin.Config.EurekaMapNms = showNms;
            this.plugin.Config.Save();
        }

        ImGui.SameLine();
        var showMonsters = this.plugin.Config.EurekaMapMonsters;
        if (ImGui.Checkbox("Show monsters", ref showMonsters))
        {
            this.plugin.Config.EurekaMapMonsters = showMonsters;
            this.plugin.Config.Save();
        }

        ImGui.SameLine();
        ImGui.Checkbox("Undead only", ref this.spriteUndeadOnly);
        ImGui.SameLine();
        ImGui.Checkbox("All elementals", ref this.spriteAll);

        var drawMonsters = showMonsters || this.spriteUndeadOnly;
        if (drawMonsters)
        {
            foreach (var element in Enum.GetValues<EurekaElement>())
            {
                MercuryTheme.Text(element.ToString(), ElementColour(element));
                ImGui.SameLine();
            }

            ImGui.NewLine();
        }

        var row = Service.DataManager.GetExcelSheet<MapSheet>().GetRow(EurekaStory.MapId(zone));

        // the level that gives the most EXP: six above yours (your level is capped by the zone you view)
        var myLevel = Math.Min(this.plugin.Progress.Current.ElementalLevel, FieldZones.EurekaRange(zone).Cap);
        var peakLevel = myLevel > 0 ? myLevel + 6 : 0;
        if (showMonsters && peakLevel > 0)
        {
            var names = EurekaMonsters.Spots(zone).Where(m => m.Level == peakLevel)
                .Select(m => $"{m.Name} ({m.Element}{(m.Night ? ", night" : string.Empty)})").Distinct().ToList();
            MercuryTheme.TextWrapped(
                names.Count > 0
                    ? $"Peak EXP at Elemental Lv {myLevel} is Lv {peakLevel}, ringed in white: {string.Join(", ", names)}."
                    : $"Peak EXP at Elemental Lv {myLevel} is Lv {peakLevel}, and this map lists no monsters of that level.",
                MercuryTheme.TextPrimary);
        }

        // where to farm now: the nearest group at the best level on offer, skipping night-only monsters by day.
        // Six above you is peak EXP; five and seven are equal second best; eight and up is too slow to kill.
        MonsterSpot? farmPick = null;
        if (showMonsters && myLevel > 0)
        {
            var farmWorld = Vector3.Zero;
            var farmDistance = -1f;
            var me = Service.ObjectTable.LocalPlayer is { } lp && here == zone ? lp.Position : (Vector3?)null;
            foreach (var gap in new[] { 6, 5, 7, 4 })
            {
                foreach (var m in EurekaMonsters.Spots(zone))
                {
                    if (m.Level != myLevel + gap || (m.Night && !isNight))
                        continue;

                    var w = new Vector3(((m.X - 1f) / 41f * 2048f) - 1024f - row.OffsetX, 0f, ((m.Y - 1f) / 41f * 2048f) - 1024f - row.OffsetY);
                    var d = me is { } p ? Vector2.Distance(new Vector2(p.X, p.Z), new Vector2(w.X, w.Z)) : -1f;
                    if (farmPick is null || d < farmDistance)
                        (farmPick, farmWorld, farmDistance) = (m, w, d);
                }

                if (farmPick is not null)
                    break;
            }

            if (farmPick is not null)
            {
                if (ImGui.SmallButton("Flag##farmPick"))
                    FlagEureka(zone, farmWorld);
                ImGui.SameLine();
                var gap = farmPick.Level - myLevel;
                MercuryTheme.TextWrapped(
                    $"Farm now: {farmPick.Name}, Lv {farmPick.Level} {farmPick.Element}, at ({farmPick.X:0.0}, {farmPick.Y:0.0})"
                    + (farmDistance >= 0f ? $", {farmDistance:0} yalms away" : string.Empty)
                    + (gap == 6 ? ". Ringed in gold." : $". Nothing {(isNight ? string.Empty : "out by day ")}is six above you, so this is {gap} above. Ringed in gold."),
                    MercuryTheme.Amber);
            }

            if (myLevel < FieldZones.EurekaRange(zone).Cap)
            {
                var next = EurekaMonsters.Spots(zone).Where(m => m.Level == myLevel + 7)
                    .Select(m => $"{m.Name} ({m.Element}{(m.Night ? ", night" : string.Empty)})").Distinct().ToList();
                if (next.Count > 0)
                    MercuryTheme.TextWrapped($"At Elemental Lv {myLevel + 1}, move on to: {string.Join(", ", next)}.", MercuryTheme.TextDim);
            }
        }

        if (this.spriteUndeadOnly)
        {
            var undead = EurekaMonsters.Spots(zone).Where(m => EurekaMonsters.IsUndead(m) && m.Level >= myLevel).GroupBy(m => m.Name)
                .Select(g => $"{g.Key} (Lv {string.Join(", ", g.Select(m => m.Level).Distinct().OrderBy(l => l))}{(g.First().Night ? ", night" : string.Empty)})").ToList();
            MercuryTheme.TextWrapped(
                undead.Count > 0
                    ? $"Undead that count for the weekly entry at Elemental Lv {myLevel}: {string.Join("; ", undead)}. Lower ones are faded."
                    : $"This map lists no undead at Elemental Lv {myLevel} or above.",
                MercuryTheme.TextPrimary);
        }

        MercuryTheme.TextWrapped(
            "Round dots are sprite groups with their level; pick a sprite kind above to see where it spawns before its weather arrives, or tick All elementals to see every kind at once (hollow when its weather isn't up, faded when below your level). Squares are monsters, coloured by element; hollow ones only spawn at night. Undead only keeps the ashkin the weekly entry counts. Diamonds are notorious monsters: green can spawn (ringed and named when up), amber is on cooldown, grey is unknown. Hover for names, zoom in for levels, click to flag. Spots are from the community Eureka maps at ffxiv-eureka.com, good to a map unit or two. Mouse wheel zooms; middle or right drag pans.",
            MercuryTheme.TextDim);

        var id = row.Id.ExtractText();
        var tex = Service.TextureProvider.GetFromGame($"ui/map/{id}/{id.Replace("/", string.Empty)}_m.tex").GetWrapOrDefault();
        if (tex is null)
        {
            ImGui.TextDisabled("Map image is still loading...");
            return;
        }

        if (this.spriteViewZone != zone)
        {
            this.spriteViewZone = zone;
            this.spriteZoom = 1f;
            this.spriteCenter = new Vector2(0.5f, 0.5f);
        }

        var side = MathF.Max(96f, MathF.Min(ImGui.GetContentRegionAvail().X, this.plugin.Config.MapDisplaySize));
        var origin = ImGui.GetCursorScreenPos();
        var viewSize = 1f / this.spriteZoom;
        var halfView = viewSize * 0.5f;
        this.spriteCenter = Vector2.Clamp(this.spriteCenter, new Vector2(halfView), new Vector2(1f - halfView));
        var uv0 = this.spriteCenter - new Vector2(halfView);
        ImGui.Image(tex.Handle, new Vector2(side, side), uv0, this.spriteCenter + new Vector2(halfView));

        var hovered = ImGui.IsItemHovered();
        var io = ImGui.GetIO();
        if (hovered && io.MouseWheel != 0f)
        {
            // keep the point under the cursor fixed while zooming
            var relative = Vector2.Clamp((io.MousePos - origin) / side, Vector2.Zero, Vector2.One);
            var anchor = uv0 + (relative * viewSize);
            this.spriteZoom = Math.Clamp(this.spriteZoom * MathF.Pow(1.2f, io.MouseWheel), 1f, 8f);
            this.spriteCenter = anchor + ((new Vector2(0.5f) - relative) / this.spriteZoom);
        }

        if (hovered && (ImGui.IsMouseDragging(ImGuiMouseButton.Middle) || ImGui.IsMouseDragging(ImGuiMouseButton.Right)))
            this.spriteCenter -= io.MouseDelta / side * viewSize;

        Vector2 MapPoint(float x, float y)
            => origin + (((new Vector2(x, y) - uv0) / viewSize) * side);

        var drawList = ImGui.GetWindowDrawList();
        var outline = ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.85f));
        var white = ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 1f));
        drawList.PushClipRect(origin, origin + new Vector2(side), true);

        void Flag(float x, float y)
        {
            var world = new Vector3(((x - 1f) / 41f * 2048f) - 1024f - row.OffsetX, 0f, ((y - 1f) / 41f * 2048f) - 1024f - row.OffsetY);
            var agent = AgentMap.Instance();
            if (agent != null)
            {
                agent->SetFlagMapMarker(EurekaStory.TerritoryId(zone), row.RowId, world);
                agent->OpenMapByMapId(row.RowId, EurekaStory.TerritoryId(zone));
            }
        }

        if (drawMonsters)
        {
            MonsterSpot? nearest = null;
            foreach (var mob in EurekaMonsters.Spots(zone))
            {
                var undead = EurekaMonsters.IsUndead(mob);
                if (this.spriteUndeadOnly && !undead)
                    continue;

                // map coordinate -> texture fraction (every Eureka map has SizeFactor 100)
                var c = MapPoint((mob.X - 1f) / 41f, (mob.Y - 1f) / 41f);
                // in undead-only view, ones below your level don't count for the weekly entry
                var mobColour = ElementColour(mob.Element);
                if (this.spriteUndeadOnly && mob.Level < myLevel)
                    mobColour.W = 0.35f;
                var colour = ImGui.GetColorU32(mobColour);
                var half = new Vector2(4f, 4f);
                if (mob.Night)
                    drawList.AddRect(c - half, c + half, colour, 0f, ImDrawFlags.None, 2f);
                else
                    drawList.AddRectFilled(c - half, c + half, colour);
                drawList.AddRect(c - half - Vector2.One, c + half + Vector2.One, outline);

                if (ReferenceEquals(mob, farmPick))
                {
                    drawList.AddCircle(c, 14f, outline, 0, 4.5f);
                    drawList.AddCircle(c, 14f, ImGui.GetColorU32(MercuryTheme.Amber), 0, 2.5f);
                }

                var peak = mob.Level == peakLevel;
                if (peak)
                {
                    drawList.AddCircle(c, 10f, outline, 0, 4f);
                    drawList.AddCircle(c, 10f, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 1f)), 0, 2f);
                }

                if (peak || this.spriteZoom >= 2f)
                {
                    var text = mob.Level.ToString();
                    var tp = new Vector2(c.X + 7f, c.Y - (ImGui.GetTextLineHeight() / 2f));
                    drawList.AddText(tp + new Vector2(1f, 1f), outline, text);
                    drawList.AddText(tp, colour, text);
                }

                // labels sit close together, so the tooltip lists every monster under the cursor
                if (hovered && Vector2.Distance(io.MousePos, c) <= 8f)
                {
                    ImGui.BeginTooltip();
                    MercuryTheme.Text($"{mob.Name}  Lv {mob.Level}  {mob.Element}{(undead ? "  undead" : string.Empty)}{(mob.Night ? "  (night only)" : string.Empty)}", ElementColour(mob.Element));
                    ImGui.EndTooltip();
                    nearest ??= mob;
                }
            }

            if (nearest is not null && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                Flag(nearest.X, nearest.Y);
        }

        foreach (var spot in EurekaSprites.Spots(zone))
        {
            var anyKind = spot.Sprite == EurekaSprites.Any;
            if (!this.spriteAll && (shownSprite is null || (spot.Sprite != shownSprite && !anyKind)))
                continue;

            // the kind to draw this spot as; the island that takes any sprite follows the weather
            var kind = anyKind ? (this.spriteAll ? sprite : shownSprite) ?? "Any" : spot.Sprite;
            var upNow = sprite is not null && (anyKind || spot.Sprite == sprite);
            var kindColour = SpriteColour(kind);
            if (myLevel > 0 && spot.Level < myLevel)
                kindColour.W = 0.4f; // below your level: no weekly credit

            // map coordinate -> texture fraction (every Eureka map has SizeFactor 100)
            var c = MapPoint((spot.X - 1f) / 41f, (spot.Y - 1f) / 41f);
            if (this.spriteAll && !upNow)
                drawList.AddCircle(c, 5.5f, ImGui.GetColorU32(kindColour), 0, 2.5f); // hollow: its weather isn't up
            else
                drawList.AddCircleFilled(c, 6f, ImGui.GetColorU32(kindColour));
            drawList.AddCircle(c, 7f, outline, 0, 1.5f);
            if (spot.Level == peakLevel)
                drawList.AddCircle(c, 11f, white, 0, 2f);

            var label = spot.Level.ToString();
            var lp = new Vector2(c.X + 9f, c.Y - (ImGui.GetTextLineHeight() / 2f));
            drawList.AddText(lp + new Vector2(1f, 1f), outline, label);
            drawList.AddText(lp, white, label);

            if (hovered && Vector2.Distance(io.MousePos, c) <= 8f)
            {
                ImGui.BeginTooltip();
                ImGui.TextUnformatted(anyKind ? $"Any sprite (follows the weather), level {spot.Level}" : $"{kind} Sprite, level {spot.Level}");
                if (!anyKind && kindWhen.TryGetValue(kind, out var whenUp))
                    ImGui.TextDisabled(whenUp);
                ImGui.TextDisabled($"({spot.X:0.0}, {spot.Y:0.0})  -  click to set a map flag");
                ImGui.EndTooltip();

                if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                    Flag(spot.X, spot.Y);
            }
        }

        // notorious monsters: diamonds at their spawn points, coloured by what the tracker knows
        if (showNms)
        {
            var live = LiveFates(now);
            foreach (var nm in EurekaNms.For(zone))
            {
                var c = MapPoint((nm.Position.X + row.OffsetX + 1024f) / 2048f, (nm.Position.Y + row.OffsetY + 1024f) / 2048f);
                var (state, status) = this.NmStatus(zone, nm, live, now);
                var colour = ImGui.GetColorU32(state switch
                {
                    NmState.Up or NmState.Ready => MercuryTheme.Green,
                    NmState.Cooldown => MercuryTheme.Amber,
                    _ => new Vector4(0.72f, 0.72f, 0.76f, 1f),
                });
                var r = state == NmState.Up ? 9f : 6.5f;
                Vector2 north = c - new Vector2(0f, r), east = c + new Vector2(r, 0f), south = c + new Vector2(0f, r), west = c - new Vector2(r, 0f);
                drawList.AddQuadFilled(north, east, south, west, colour);
                drawList.AddQuad(north, east, south, west, outline, 1.5f);

                if (state == NmState.Up)
                {
                    drawList.AddCircle(c, r + 4f, white, 0, 2f);
                    var np = new Vector2(c.X + r + 7f, c.Y - (ImGui.GetTextLineHeight() / 2f));
                    drawList.AddText(np + new Vector2(1f, 1f), outline, nm.Name);
                    drawList.AddText(np, white, nm.Name);
                }

                if (hovered && Vector2.Distance(io.MousePos, c) <= 9f)
                {
                    ImGui.BeginTooltip();
                    ImGui.TextUnformatted($"{nm.Name}  (notorious monster, Lv {nm.Level})");
                    MercuryTheme.Text(status, NmColour(state));
                    if (nm.SpawnMob.Length > 0)
                        ImGui.TextDisabled($"Spawned by {nm.SpawnMob}, Lv {nm.SpawnMobLevel}");
                    if (EurekaNms.MagiciteDrop(nm.FateId) is { } drop)
                        ImGui.TextDisabled($"Can drop {drop.Name} (magicite)");
                    ImGui.EndTooltip();

                    if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                        FlagEureka(zone, new Vector3(nm.Position.X, 0f, nm.Position.Y));
                }
            }
        }

        // you - a white arrowhead pointing where you face, when you're in the zone shown
        var player = Service.ObjectTable.LocalPlayer;
        if (player is not null && here == zone)
        {
            var me = MapPoint((player.Position.X + row.OffsetX + 1024f) / 2048f, (player.Position.Z + row.OffsetY + 1024f) / 2048f);
            var dir = new Vector2(MathF.Sin(player.Rotation), MathF.Cos(player.Rotation));
            var perp = new Vector2(-dir.Y, dir.X);
            var tip = me + (dir * 7f);
            var b1 = me - (dir * 4.2f) + (perp * 4.2f);
            var b2 = me - (dir * 4.2f) - (perp * 4.2f);
            drawList.AddTriangleFilled(tip, b1, b2, white);
            drawList.AddTriangle(tip, b1, b2, outline, 1.5f);
        }

        drawList.PopClipRect();
    }

    private static Vector4 ElementColour(EurekaElement element) => element switch
    {
        EurekaElement.Fire => new Vector4(0.93f, 0.30f, 0.26f, 1f),
        EurekaElement.Earth => new Vector4(0.92f, 0.76f, 0.25f, 1f),
        EurekaElement.Ice => new Vector4(0.45f, 0.85f, 0.96f, 1f),
        EurekaElement.Lightning => new Vector4(0.76f, 0.42f, 0.95f, 1f),
        EurekaElement.Water => new Vector4(0.32f, 0.52f, 0.96f, 1f),
        _ => new Vector4(0.40f, 0.80f, 0.35f, 1f), // Wind
    };

    private static Vector4 SpriteColour(string sprite) => sprite switch
    {
        "Snowstorm" => new Vector4(0.40f, 0.78f, 0.96f, 1f),
        "Ember" => new Vector4(0.93f, 0.30f, 0.26f, 1f),
        "Snowmelt" => new Vector4(0.36f, 0.50f, 0.95f, 1f),
        "Thunderstorm" => new Vector4(0.80f, 0.40f, 0.90f, 1f),
        "Typhoon" => new Vector4(0.45f, 0.80f, 0.25f, 1f),
        _ => new Vector4(0.75f, 0.25f, 0.55f, 1f), // Death
    };
}
