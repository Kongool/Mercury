using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FateSheet = Lumina.Excel.Sheets.Fate;

namespace Mercury.Windows;

// The Eureka notorious monster tracker.
public sealed partial class MainWindow
{
    private IReadOnlyList<ZoneWeatherWindow> nmWeather = Array.Empty<ZoneWeatherWindow>();
    private long nmWeatherAt;
    private FieldZone nmWeatherZone = FieldZone.None;
    private readonly Dictionary<ushort, string> nmSheetNames = new();

    // The zone's next day of weather. It only changes with the clock, so it is looked up once a second.
    private IReadOnlyList<ZoneWeatherWindow> EurekaForecast(FieldZone zone, DateTimeOffset now)
    {
        var unix = now.ToUnixTimeSeconds();
        if (this.nmWeatherAt != unix || this.nmWeatherZone != zone)
        {
            this.nmWeather = ZoneWeather.Upcoming(FieldZones.WeatherRate(zone), now, 60);
            this.nmWeatherAt = unix;
            this.nmWeatherZone = zone;
        }

        return this.nmWeather;
    }

    // "1:23:45" above an hour, "23:45" below it.
    private static string FormatClock(long seconds)
        => seconds >= 3600 ? $"{seconds / 3600}:{seconds % 3600 / 60:00}:{seconds % 60:00}" : FormatTime((uint)Math.Max(0, seconds));

    /// <summary>
    /// Every notorious monster of the zone with what Mercury knows about it: up now, on its two-hour
    /// cooldown, or able to spawn. Mercury only sees FATEs while you are in the instance, so a monster
    /// killed before you arrived stays "unknown" until it either spawns or you have watched for two hours.
    /// </summary>
    private unsafe void DrawNmTracker(FieldZone zone)
    {
        var tracker = this.plugin.FateTracker;
        var now = DateTimeOffset.UtcNow;
        var unix = now.ToUnixTimeSeconds();
        var watched = tracker.SecondsTracking;

        // live FATEs by id: progress and seconds left
        var live = new Dictionary<ushort, (byte Progress, long Left)>();
        var manager = FateManager.Instance();
        if (manager != null)
        {
            ref var fates = ref manager->Fates;
            for (var i = 0; i < fates.Count; i++)
            {
                var f = fates[i].Value;
                if (f != null && f->State is FateState.Running or FateState.Preparing)
                    live[f->FateId] = (f->Progress, f->State == FateState.Running ? (long)f->StartTimeEpoch + f->Duration - unix : -1);
            }
        }

        var forecast = this.EurekaForecast(zone, now);
        var (night, nightFlips) = EurekaNms.NightAt(now);
        var nms = EurekaNms.For(zone);

        this.DrawFateAlertToggles();
        MercuryTheme.TextWrapped(
            $"Watching this instance for {FormatClock(watched)}. Mercury only sees a monster while you are here, so one that was killed before you arrived shows as unknown until it spawns, or until you have watched for two hours. Click a monster to flag where it appears, or its spawn monster to flag where those roam. Right-click a monster to be alerted when it is up.",
            MercuryTheme.TextDim);

        if (!ImGui.BeginTable("##nmTable", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.ScrollY))
            return;

        ImGui.TableSetupColumn("Lv", ImGuiTableColumnFlags.WidthFixed, 28f * ImGuiHelpers.GlobalScale);
        ImGui.TableSetupColumn("Notorious monster", ImGuiTableColumnFlags.WidthStretch, 1.2f);
        ImGui.TableSetupColumn("Spawned by", ImGuiTableColumnFlags.WidthStretch, 1.2f);
        ImGui.TableSetupColumn("Needs", ImGuiTableColumnFlags.WidthStretch, 1f);
        ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthStretch, 1.6f);
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        foreach (var nm in nms)
        {
            if (!this.nmSheetNames.TryGetValue(nm.FateId, out var sheetName))
                this.nmSheetNames[nm.FateId] = sheetName = Service.DataManager.GetExcelSheet<FateSheet>().GetRow(nm.FateId).Name.ExtractText();
            var fateName = tracker.NameOf(nm.FateId) ?? sheetName;
            var isUp = live.TryGetValue(nm.FateId, out var up);
            var since = tracker.SecondsSinceLastActive(fateName);

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            MercuryTheme.Text(nm.Level.ToString(), MercuryTheme.TextDim);

            // name: left-click flags the FATE's spot, right-click toggles the alert
            ImGui.TableNextColumn();
            var alerting = this.plugin.Config.AlertFates.Contains(fateName);
            if (alerting)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, MercuryTheme.Amber);
                ImGui.PushFont(UiBuilder.IconFont);
                ImGui.TextUnformatted(FontAwesomeIcon.Bell.ToIconString());
                ImGui.PopFont();
                ImGui.PopStyleColor();
                ImGui.SameLine();
            }

            ImGui.PushStyleColor(ImGuiCol.Text, alerting ? MercuryTheme.Amber : isUp ? MercuryTheme.Green : MercuryTheme.TextPrimary);
            if (ImGui.Selectable($"{nm.Name}##nm{nm.FateId}"))
                FlagEureka(zone, new Vector3(nm.Position.X, 0f, nm.Position.Y));
            ImGui.PopStyleColor();
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                if (!this.plugin.Config.AlertFates.Remove(fateName))
                    this.plugin.Config.AlertFates.Add(fateName);
                this.plugin.Config.Save();
            }

            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{fateName.Trim()}\nClick to flag where it appears.\n{(alerting ? "Alerting when it is up. Right-click to stop." : "Right-click to alert when it is up.")}");

            // spawn monster: click flags the nearest place those roam
            ImGui.TableNextColumn();
            if (nm.SpawnMob.Length == 0)
            {
                MercuryTheme.Text("Spawns on its own", MercuryTheme.TextDim);
            }
            else
            {
                ImGui.PushStyleColor(ImGuiCol.Text, MercuryTheme.TextPrimary);
                var clicked = ImGui.Selectable($"{nm.SpawnMob}  Lv {nm.SpawnMobLevel}##mob{nm.FateId}");
                ImGui.PopStyleColor();
                var spot = clicked || ImGui.IsItemHovered() ? NearestSpawnSpot(zone, nm) : null;
                if (clicked && spot is { } s)
                    FlagEureka(zone, s);
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(spot is null ? "This monster isn't on the community map." : "Click to flag the nearest place these roam.");
            }

            // conditions, with when they next hold
            ImGui.TableNextColumn();
            var ready = true;
            if (nm.Weather is { } weather)
            {
                var first = -1;
                for (var i = 0; i < forecast.Count && first < 0; i++)
                    if (forecast[i].Name == weather)
                        first = i;

                if (first == 0)
                {
                    var last = 0;
                    while (last + 1 < forecast.Count && forecast[last + 1].Name == weather)
                        last++;
                    MercuryTheme.Text($"{weather} now, {FormatClock((long)(forecast[last].End - now).TotalSeconds)} left", MercuryTheme.Green);
                }
                else
                {
                    ready = false;
                    MercuryTheme.Text(
                        first < 0 ? $"{weather}: none in the next day" : $"{weather} in {FormatClock((long)(forecast[first].Start - now).TotalSeconds)}",
                        MercuryTheme.Amber);
                }
            }

            if (nm.Night)
            {
                ready &= night;
                MercuryTheme.Text(
                    night ? $"Night now, {FormatClock(nightFlips)} left" : $"Night in {FormatClock(nightFlips)}",
                    night ? MercuryTheme.Green : MercuryTheme.Amber);
            }

            if (nm.Weather is null && !nm.Night)
                MercuryTheme.Text("-", MercuryTheme.TextDim);

            ImGui.TableNextColumn();
            if (isUp)
            {
                var text = up.Left < 0 ? "UP, starting" : $"UP {up.Progress}%, {FormatClock(up.Left)} left";
                if (Service.ObjectTable.LocalPlayer is { } me && FieldZones.Current == zone)
                    text += $", {Vector2.Distance(new Vector2(me.Position.X, me.Position.Z), nm.Position):0} yalms away";
                MercuryTheme.Text(text, MercuryTheme.Green);
            }
            else if (nm.RespawnSeconds == 0)
            {
                MercuryTheme.Text(since is { } s ? $"Last up {FormatClock(s)} ago (own timer)" : "Not seen yet (own timer)", MercuryTheme.TextDim);
            }
            else if (since is { } s && s < nm.RespawnSeconds)
            {
                var left = nm.RespawnSeconds - s;
                MercuryTheme.Text($"Cooldown {FormatClock(left)}, open at {now.AddSeconds(left).ToLocalTime():HH:mm}", MercuryTheme.Amber);
            }
            else if (since is not null || watched >= nm.RespawnSeconds)
            {
                MercuryTheme.Text(ready ? "Can spawn now" : "Off cooldown, waiting on conditions", ready ? MercuryTheme.Green : MercuryTheme.TextDim);
            }
            else
            {
                MercuryTheme.Text($"Unknown, open within {FormatClock(nm.RespawnSeconds - watched)}", MercuryTheme.TextDim);
            }
        }

        ImGui.EndTable();
    }

    // World position of the spot nearest you (or nearest the NM, when you aren't in the zone) where the
    // NM's spawn monster roams, from the community map data; null when the map doesn't list it.
    private static Vector3? NearestSpawnSpot(FieldZone zone, NotoriousMonster nm)
    {
        var spots = new List<(float X, float Y)>();
        if (nm.SpawnMob.EndsWith(" Sprite", StringComparison.Ordinal))
        {
            spots.AddRange(EurekaSprites.Spots(zone)
                .Where(s => nm.SpawnMob.StartsWith(s.Sprite, StringComparison.Ordinal) && s.Level == nm.SpawnMobLevel)
                .Select(s => (s.X, s.Y)));
        }
        else
        {
            var named = EurekaMonsters.Spots(zone).Where(m => m.Name.Equals(nm.SpawnMob, StringComparison.OrdinalIgnoreCase)).ToList();
            var exact = named.Where(m => m.Level == nm.SpawnMobLevel).ToList();
            spots.AddRange((exact.Count > 0 ? exact : named).Select(m => (m.X, m.Y)));
        }

        if (spots.Count == 0)
            return null;

        var from = Service.ObjectTable.LocalPlayer is { } me && FieldZones.Current == zone
            ? new Vector2(me.Position.X, me.Position.Z)
            : nm.Position;
        return spots
            .Select(s => EurekaStory.ToWorld(zone, new StoryMark(nm.SpawnMob, s.X, s.Y)))
            .MinBy(w => Vector2.DistanceSquared(new Vector2(w.X, w.Z), from));
    }

    private static unsafe void FlagEureka(FieldZone zone, Vector3 world)
    {
        var agent = AgentMap.Instance();
        if (agent == null)
            return;
        agent->SetFlagMapMarker(EurekaStory.TerritoryId(zone), EurekaStory.MapId(zone), world);
        agent->OpenMapByMapId(EurekaStory.MapId(zone), EurekaStory.TerritoryId(zone));
    }
}
