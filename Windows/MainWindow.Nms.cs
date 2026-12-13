using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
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
        var watched = tracker.SecondsTracking;
        var live = LiveFates(now);
        var forecast = this.EurekaForecast(zone, now);
        var (night, nightFlips) = EurekaNms.NightAt(now);
        var nms = EurekaNms.For(zone);

        this.DrawFateAlertToggles();

        // the three NM drops of this zone's magicite, until you have all seven
        var needMagicite = MagiciteOwned() < 7;
        var drops = nms.Select(n => EurekaNms.MagiciteDrop(n.FateId)).Where(d => d is not null).Select(d => d!.Value).ToList();
        if (needMagicite && drops.Count > 0)
        {
            MercuryTheme.TextWrapped(
                $"Magicite {MagiciteOwned()} of 7. This zone's magicite is traded at the Expedition Engineer for: "
                + string.Join(", ", drops.Select(d => $"{d.Name} ({(LogosAutomation.Owned(d.ItemId) > 0 ? "have" : "need")})")) + ".",
                MercuryTheme.Amber);
        }

        MercuryTheme.TextWrapped(
            $"Watching this instance for {FormatClock(watched)}. Mercury only sees a monster while you are here, so one that was killed before you arrived shows as unknown until it spawns, or until you have watched for two hours. Click a monster to flag where it appears, or its spawn monster to flag where those roam. Right-click a monster to be alerted when it is up.",
            MercuryTheme.TextDim);

        var link = this.plugin.TrackerLink;
        var readLinks = this.plugin.Config.EurekaTrackerLinks;
        if (ImGui.Checkbox("Read a tracker from shout or yell", ref readLinks))
        {
            this.plugin.Config.EurekaTrackerLinks = readLinks;
            this.plugin.Config.Save();
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("When someone shouts or yells an ffxiv-eureka.com tracker link in this zone, or just the tracker's id,\nMercury connects to that site and reads the tracker's kill times, once per stay in an instance. Whatever Mercury sees itself\nafter that takes over. The site is sent nothing but the id in the link.");
        if (link.Source is { } source)
        {
            ImGui.SameLine();
            MercuryTheme.Text($"Kill times read from ffxiv-eureka.com/{source}", MercuryTheme.Green);
        }
        else if (readLinks)
        {
            ImGui.SameLine();
            MercuryTheme.Text("No tracker seen yet", MercuryTheme.TextDim);
        }

        // your own tracker on the site, made from what Mercury knows, for sharing
        var export = this.plugin.TrackerExport;
        if (export.Id is { } own)
        {
            var url = $"https://ffxiv-eureka.com/{own}";
            if (export.CopyLink)
            {
                export.CopyLink = false;
                ImGui.SetClipboardText(url);
            }

            if (ImGui.Button("Copy tracker link"))
                ImGui.SetClipboardText(url);
            ImGui.SameLine();
            MercuryTheme.Text(
                export.Failed ? $"ffxiv-eureka.com/{own}: the last update didn't reach the site, trying again" : $"ffxiv-eureka.com/{own}, kept up to date while you are here",
                export.Failed ? MercuryTheme.Amber : MercuryTheme.Green);
        }
        else if (FieldZones.Current == zone)
        {
            using (ImRaii.Disabled(export.Busy))
            {
                if (ImGui.Button("Make a tracker link"))
                    export.Create();
            }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Makes a new tracker at ffxiv-eureka.com with the kill times Mercury knows and copies its link, for you to paste\ninto chat. Mercury then adds each monster it sees end, until you leave the instance. The site is sent the zone and\nthe kill times, nothing about you.");
            if (export.Busy || export.Failed)
            {
                ImGui.SameLine();
                MercuryTheme.Text(export.Busy ? "Making the tracker..." : "Couldn't reach ffxiv-eureka.com", export.Busy ? MercuryTheme.TextDim : MercuryTheme.Amber);
            }
        }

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
            var fateName = this.NmFateName(nm);
            var isUp = live.ContainsKey(nm.FateId);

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
                    ImGui.SetTooltip($"{nm.SpawnMob}, Lv {nm.SpawnMobLevel}\n{(spot is null ? "This monster isn't on the community map." : "Click to flag the nearest place these roam.")}");
            }

            // conditions, with when they next hold
            ImGui.TableNextColumn();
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
                    MercuryTheme.TextWrapped($"{weather} now, {FormatClock((long)(forecast[last].End - now).TotalSeconds)} left", MercuryTheme.Green);
                }
                else
                {
                    MercuryTheme.TextWrapped(
                        first < 0 ? $"{weather}: none in the next day" : $"{weather} in {FormatClock((long)(forecast[first].Start - now).TotalSeconds)}",
                        MercuryTheme.Amber);
                }
            }

            if (nm.Night)
            {
                MercuryTheme.TextWrapped(
                    night ? $"Night now, {FormatClock(nightFlips)} left" : $"Night in {FormatClock(nightFlips)}",
                    night ? MercuryTheme.Green : MercuryTheme.Amber);
            }

            if (nm.Weather is null && !nm.Night)
                MercuryTheme.Text("-", MercuryTheme.TextDim);

            ImGui.TableNextColumn();
            var (state, status) = this.NmStatus(zone, nm, live, now);
            MercuryTheme.TextWrapped(status, NmColour(state));
            if (needMagicite && EurekaNms.MagiciteDrop(nm.FateId) is { } drop)
            {
                var have = LogosAutomation.Owned(drop.ItemId) > 0;
                MercuryTheme.TextWrapped(have ? $"Drops {drop.Name}: you have it" : $"Can drop {drop.Name}, needed for magicite", have ? MercuryTheme.TextDim : MercuryTheme.Amber);
            }
        }

        ImGui.EndTable();
    }

    private enum NmState
    {
        Up,
        Ready,
        Waiting,
        Cooldown,
        Unknown,
    }

    private static Vector4 NmColour(NmState state) => state switch
    {
        NmState.Up or NmState.Ready => MercuryTheme.Green,
        NmState.Cooldown => MercuryTheme.Amber,
        _ => MercuryTheme.TextDim,
    };

    // The FATE's name as the tracker saw it this session, else as the game's Fate sheet has it.
    private string NmFateName(NotoriousMonster nm)
    {
        if (!this.nmSheetNames.TryGetValue(nm.FateId, out var sheetName))
            this.nmSheetNames[nm.FateId] = sheetName = Service.DataManager.GetExcelSheet<FateSheet>().GetRow(nm.FateId).Name.ExtractText();
        return this.plugin.FateTracker.NameOf(nm.FateId) ?? sheetName;
    }

    // Live FATEs by id: progress, and seconds left (-1 while one is still starting).
    private static unsafe Dictionary<ushort, (byte Progress, long Left)> LiveFates(DateTimeOffset now)
    {
        var live = new Dictionary<ushort, (byte Progress, long Left)>();
        var manager = FateManager.Instance();
        if (manager == null)
            return live;

        var unix = now.ToUnixTimeSeconds();
        ref var fates = ref manager->Fates;
        for (var i = 0; i < fates.Count; i++)
        {
            var f = fates[i].Value;
            if (f != null && f->State is FateState.Running or FateState.Preparing)
                live[f->FateId] = (f->Progress, f->State == FateState.Running ? (long)f->StartTimeEpoch + f->Duration - unix : -1);
        }

        return live;
    }

    // What Mercury knows about an NM right now. Timers only exist for the zone you are in.
    private (NmState State, string Text) NmStatus(FieldZone zone, NotoriousMonster nm, Dictionary<ushort, (byte Progress, long Left)> live, DateTimeOffset now)
    {
        if (FieldZones.Current != zone)
            return (NmState.Unknown, "Tracked only while you are in this zone");

        var tracker = this.plugin.FateTracker;
        var watched = tracker.SecondsTracking;
        var since = tracker.SecondsSinceLastActive(this.NmFateName(nm));

        // a kill time read from a linked tracker counts when it is newer than anything seen here
        var linked = false;
        if (this.plugin.TrackerLink.KilledUnix(nm.FateId) is { } killed)
        {
            var ago = Math.Max(0, now.ToUnixTimeSeconds() - killed);
            if (since is null || ago < since)
            {
                since = ago;
                linked = true;
            }
        }

        if (live.TryGetValue(nm.FateId, out var up))
        {
            var text = up.Left < 0 ? "UP, starting" : $"UP {up.Progress}%, {FormatClock(up.Left)} left";
            if (Service.ObjectTable.LocalPlayer is { } me)
                text += $", {Vector2.Distance(new Vector2(me.Position.X, me.Position.Z), nm.Position):0} yalms away";
            return (NmState.Up, text);
        }

        if (nm.FateId == EurekaNms.OvniFateId)
        {
            const string arsenal = "a group is in the Baldesion Arsenal";
            if (since is { } ended)
            {
                var killedIt = tracker.LastEndedBeaten(this.NmFateName(nm)) ?? false;
                var left = (killedIt ? EurekaNms.OvniRespawnKilled : EurekaNms.OvniRespawnMissed) - ended;
                return left > 0
                    ? (NmState.Cooldown, $"Due in {FormatClock(left)}, at {now.AddSeconds(left).ToLocalTime():HH:mm} ({(killedIt ? "30 min after a kill" : "20 min after it ran out")}). Later if {arsenal}.")
                    : (NmState.Ready, $"Due now. It waits while {arsenal}.");
            }

            return watched < EurekaNms.OvniRespawnKilled
                ? (NmState.Unknown, $"Not seen yet, due within {FormatClock(EurekaNms.OvniRespawnKilled - watched)} unless {arsenal}")
                : (NmState.Unknown, $"Not seen in 30 minutes. It waits while {arsenal}.");
        }

        if (nm.RespawnSeconds == 0)
            return (NmState.Unknown, since is { } last ? $"Last up {FormatClock(last)} ago (own timer)" : "Not seen yet (own timer)");

        if (since is { } s && s < nm.RespawnSeconds)
        {
            var left = nm.RespawnSeconds - s;
            return (NmState.Cooldown, $"Cooldown {FormatClock(left)}, open at {now.AddSeconds(left).ToLocalTime():HH:mm}{(linked ? " (linked tracker)" : string.Empty)}");
        }

        if (since is not null || watched >= nm.RespawnSeconds)
        {
            var weatherOk = nm.Weather is not { } w || (this.EurekaForecast(zone, now) is { Count: > 0 } f && f[0].Name == w);
            var ready = weatherOk && (!nm.Night || EurekaNms.NightAt(now).Night);
            return ready ? (NmState.Ready, "Can spawn now") : (NmState.Waiting, "Off cooldown, waiting on conditions");
        }

        return (NmState.Unknown, $"Unknown, open within {FormatClock(nm.RespawnSeconds - watched)}");
    }

    // Magicite you own: the wheel's count, or what is placed on it if that is higher.
    private static int MagiciteOwned()
        => FieldProgress.Eureka() is { } e ? Math.Max(e.Magicite, e.Fire + e.Ice + e.Wind + e.Earth + e.Lightning + e.Water) : 0;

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
