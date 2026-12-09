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
    private bool spriteNightOnly;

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
            var label = $"{kind} ({when})";
            ImGui.SameLine();
            if (ImGui.GetContentRegionAvail().X < ImGui.CalcTextSize(label).X + (40f * ImGuiHelpers.GlobalScale))
                ImGui.NewLine();
            if (ImGui.RadioButton($"{label}###spriteKind{kind}", this.spriteShown == kind))
                this.spriteShown = kind;
        }

        var shownSprite = this.spriteShown ?? sprite;

        var showMonsters = this.plugin.Config.EurekaMapMonsters;
        if (ImGui.Checkbox("Show monsters", ref showMonsters))
        {
            this.plugin.Config.EurekaMapMonsters = showMonsters;
            this.plugin.Config.Save();
        }

        if (showMonsters)
        {
            ImGui.SameLine();
            ImGui.Checkbox("Night-only at my level or above", ref this.spriteNightOnly);
            foreach (var element in Enum.GetValues<EurekaElement>())
            {
                ImGui.SameLine();
                MercuryTheme.Text(element.ToString(), ElementColour(element));
            }
        }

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

        if (showMonsters && this.spriteNightOnly)
        {
            var nightMobs = EurekaMonsters.Spots(zone).Where(m => m.Night && m.Level >= myLevel).GroupBy(m => m.Name)
                .Select(g => $"{g.Key} (Lv {string.Join(", ", g.Select(m => m.Level).Distinct().OrderBy(l => l))})").ToList();
            MercuryTheme.TextWrapped(
                nightMobs.Count > 0
                    ? $"Night-only at Elemental Lv {myLevel} or above: {string.Join("; ", nightMobs)}. The map can't tell which of these count as ashkin."
                    : $"This map lists no night-only monsters at Elemental Lv {myLevel} or above.",
                MercuryTheme.TextPrimary);
        }

        MercuryTheme.TextWrapped(
            "Round dots are sprite groups with their level; pick a sprite kind above to see where it spawns before its weather arrives. Squares are monsters, coloured by element; hollow ones only spawn at night. Hover for names, zoom in for levels, click to flag. Spots are from the community Eureka maps at ffxiv-eureka.com, good to a map unit or two. Mouse wheel zooms; middle or right drag pans.",
            MercuryTheme.TextDim);

        var row = Service.DataManager.GetExcelSheet<MapSheet>().GetRow(EurekaStory.MapId(zone));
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

        if (showMonsters)
        {
            MonsterSpot? nearest = null;
            foreach (var mob in EurekaMonsters.Spots(zone))
            {
                if (this.spriteNightOnly && (!mob.Night || mob.Level < myLevel))
                    continue;

                // map coordinate -> texture fraction (every Eureka map has SizeFactor 100)
                var c = MapPoint((mob.X - 1f) / 41f, (mob.Y - 1f) / 41f);
                var colour = ImGui.GetColorU32(ElementColour(mob.Element));
                var half = new Vector2(4f, 4f);
                if (mob.Night)
                    drawList.AddRect(c - half, c + half, colour, 0f, ImDrawFlags.None, 2f);
                else
                    drawList.AddRectFilled(c - half, c + half, colour);
                drawList.AddRect(c - half - Vector2.One, c + half + Vector2.One, outline);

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
                    MercuryTheme.Text($"{mob.Name}  Lv {mob.Level}  {mob.Element}{(mob.Night ? "  (night only)" : string.Empty)}", ElementColour(mob.Element));
                    ImGui.EndTooltip();
                    nearest ??= mob;
                }
            }

            if (nearest is not null && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                Flag(nearest.X, nearest.Y);
        }

        foreach (var spot in EurekaSprites.Spots(zone))
        {
            if (shownSprite is null || (spot.Sprite != shownSprite && spot.Sprite != EurekaSprites.Any))
                continue;

            // map coordinate -> texture fraction (every Eureka map has SizeFactor 100)
            var c = MapPoint((spot.X - 1f) / 41f, (spot.Y - 1f) / 41f);
            drawList.AddCircleFilled(c, 6f, ImGui.GetColorU32(SpriteColour(shownSprite)));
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
                ImGui.TextUnformatted($"{shownSprite} Sprite, level {spot.Level}");
                ImGui.TextDisabled($"({spot.X:0.0}, {spot.Y:0.0})  -  click to set a map flag");
                ImGui.EndTooltip();

                if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                    Flag(spot.X, spot.Y);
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
