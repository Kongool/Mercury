using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Memory;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using ContentsNote = FFXIVClientStructs.FFXIV.Client.Game.UI.ContentsNote;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Mercury;

/// <summary>Live count for one Challenge Log entry scraped from the open in-game window.</summary>
public readonly record struct ChallengeProgress(int Current, int Max)
{
    public bool HasCount => this.Max > 0;
}

/// <summary>
/// Reads the live Challenge Log count out of the open ContentsNote addon. The game keeps no
/// persistent per-entry counter, so this only works while that window is open on the Field
/// Operations tab. The addon lays out one 11-value numeric record per displayed entry
/// (icon, required, current, ...), in menu order; we find that block by matching the
/// "required" column against our known entries' required amounts, then read the current
/// count beside each. Wrapped so a mismatch yields no data rather than throwing. Use
/// <see cref="DumpToLog"/> (via "/mercury cl") to re-capture the layout if it ever changes.
/// </summary>
public sealed class ChallengeLogScraper
{
    // Each entry's numeric record in the addon: [icon, required, current, ...] (see /mercury cl).
    private const int BlockWidth = 11;
    private const int RequiredOffset = 1;
    private const int CurrentOffset = 2;

    private readonly Dictionary<string, uint> nameToRow = new(StringComparer.OrdinalIgnoreCase);
    private readonly IReadOnlyList<ChallengeEntry> order;
    private readonly List<IReadOnlyList<ChallengeEntry>> layouts = new();
    private readonly Configuration config;
    private readonly uint fieldOpsCategory;

    // AgentContentsNote's "open on category" (the game uses it to open the log on Deep Dungeons):
    // opens the log on that tab, or switches an open log to it. Resolved on first Sync; 0 if not found.
    private const string OpenWithCategorySig =
        "40 55 53 57 41 54 41 56 41 57 48 8D AC 24 ?? ?? ?? ?? B8 ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 2B E0 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 85 ?? ?? ?? ?? 48 8B 01 44 8B F2 48 8B D9 FF 50 30";
    private nint? openWithCategory;

    // The Occult Crescent CE / FATE challenges, identified by objective text, whose counts
    // Mercury can auto-increment live from its own trackers between window syncs.
    private readonly List<uint> ceChallengeRows = new();
    private readonly List<uint> fateChallengeRows = new();
    private readonly List<uint> interlopingRows = new();

    // Best-known counts, kept so they persist after the window closes (the game only exposes
    // them while it is open). Seeded from persisted config and written back on change.
    private readonly Dictionary<uint, ChallengeProgress> cache = new();

    private long? lastResetUnix; // most recent weekly-reset time seen, for persisting increments

    /// <summary>When the counts were last captured from the open window, or null if never.</summary>
    public DateTime? LastSyncUtc { get; private set; }

    // A Sync in progress: when it opened the log, whether Mercury opened it (so only then closes it),
    // and when the game finished sending the counts.
    private DateTime? syncStartedUtc;
    private bool syncOpenedWindow;
    private DateTime? syncLoadedUtc;

    /// <summary>True while <see cref="Sync"/> has the Challenge Log open.</summary>
    public bool Syncing => this.syncStartedUtc != null;

    /// <summary>Why the last Sync didn't get the counts, or null if it worked (or none ran).</summary>
    public string? SyncProblem { get; private set; }

    public ChallengeLogScraper(ChallengeLog data, Configuration config)
    {
        this.order = data.Entries; // already sorted by menu order, matching the addon's blocks
        this.layouts.Add(this.order);
        foreach (var op in new[] { FieldOp.Occult, FieldOp.Eureka })
            if (data.For(op) is { Count: > 0 } only && only.Count < this.order.Count)
                this.layouts.Add(only);
        this.config = config;
        this.fieldOpsCategory = data.CategoryId;
        foreach (var e in data.Entries)
        {
            this.nameToRow[e.Name] = e.RowId;

            // classify by objective so the auto-increment isn't tied to hard-coded row ids
            if (e.Description.Contains("critical encounters on the Occult Crescent", StringComparison.OrdinalIgnoreCase))
                this.ceChallengeRows.Add(e.RowId);
            else if (e.Description.Contains("FATEs on the Occult Crescent", StringComparison.OrdinalIgnoreCase))
                this.fateChallengeRows.Add(e.RowId);
            else if (e.Description.Contains("monsters with a knowledge level", StringComparison.OrdinalIgnoreCase))
                this.interlopingRows.Add(e.RowId);
        }

        // seed the cache from the last persisted sync so counts show before the window is
        // reopened (staleness across a weekly reset is handled in Update)
        foreach (var (rowId, cm) in config.ChallengeCounts)
            if (cm.Length == 2)
                this.cache[rowId] = new ChallengeProgress(cm[0], cm[1]);
        if (config.ChallengeCountsSyncedUnix > 0)
            this.LastSyncUtc = DateTimeOffset.FromUnixTimeSeconds(config.ChallengeCountsSyncedUnix).UtcDateTime;
    }

    /// <summary>
    /// Refreshes the cache from the open Challenge Log window. Called every frame from the
    /// plugin update loop so the counts are captured whenever the window is open, regardless
    /// of which Mercury tab (if any) is being drawn. Cheap and silent when it isn't open.
    /// <paramref name="nextResetUnix"/> is the game's next weekly reset time, used to discard
    /// persisted counts once the week rolls over.
    /// </summary>
    public unsafe void Update(long? nextResetUnix)
    {
        this.lastResetUnix = nextResetUnix ?? this.lastResetUnix;

        // once the weekly reset boundary moves, last week's counts are stale - drop them
        if (nextResetUnix is { } nr && this.config.ChallengeCountsResetUnix != 0 &&
            this.config.ChallengeCountsResetUnix != nr)
        {
            this.cache.Clear();
            this.config.ChallengeCounts.Clear();
            this.config.ChallengeCountsResetUnix = nr;
            this.config.ChallengeCountsSyncedUnix = 0;
            this.LastSyncUtc = null;
            this.config.Save();
        }

        // While syncing, wait for the game to send the counts before reading, so zeros aren't saved.
        if (this.syncStartedUtc is { } started)
        {
            var now = DateTime.UtcNow;
            if (this.syncLoadedUtc == null && NoteLoaded())
                this.syncLoadedUtc = now;
            if (this.syncLoadedUtc is { } loaded && now - loaded >= TimeSpan.FromMilliseconds(300))
                this.RefreshFromWindow(nextResetUnix);

            if (this.LastSyncUtc is { } synced && this.syncLoadedUtc is { } l && synced > l.AddMilliseconds(300))
                this.EndSync(null);
            else if (now - started > TimeSpan.FromSeconds(5))
                this.EndSync(Service.Condition[ConditionFlag.InCombat] && !LogShown() ? "The game wouldn't open the Challenge Log in combat. Sync again after the fight."
                    : this.syncLoadedUtc == null ? "The game didn't send the Challenge Log counts. Try again in a moment."
                    : !LogShown() ? "The Challenge Log didn't open."
                    : "The Challenge Log opened on another tab. Click Field Operations in it once so Mercury learns that tab, then Sync again.");
            return;
        }

        this.RefreshFromWindow(nextResetUnix);
    }

    /// <summary>
    /// Opens the in-game Challenge Log, reads the counts as soon as the game sends them, and closes it again
    /// (unless it was already open). Takes under a second when it works; see <see cref="SyncProblem"/> if not.
    /// </summary>
    public unsafe void Sync()
    {
        if (this.Syncing)
            return;

        var c = Service.Condition;
        if (c[ConditionFlag.OccupiedInEvent] || c[ConditionFlag.OccupiedInCutSceneEvent] || c[ConditionFlag.OccupiedInQuestEvent] ||
            c[ConditionFlag.WatchingCutscene] || c[ConditionFlag.WatchingCutscene78] || c[ConditionFlag.BetweenAreas] || c[ConditionFlag.BetweenAreas51])
        {
            this.SyncProblem = "Can't sync during a cutscene, conversation or zone change.";
            return;
        }

        var module = AgentModule.Instance();
        var agent = module == null ? null : module->GetAgentByInternalId(AgentId.ContentsNote);
        if (agent == null)
        {
            this.SyncProblem = "Couldn't reach the Challenge Log.";
            return;
        }

        this.openWithCategory ??= Service.SigScanner.TryScanText(OpenWithCategorySig, out var addr) ? addr : 0;

        this.syncOpenedWindow = !agent->IsAgentActive();
        if (this.openWithCategory != 0 && this.fieldOpsCategory != 0)
        {
            // Opens the log straight on Field Operations, or moves an already-open log to that tab.
            ((delegate* unmanaged<AgentInterface*, uint, void>)this.openWithCategory.Value)(agent, this.fieldOpsCategory);
        }
        else if (this.syncOpenedWindow)
        {
            // Ask for the Field Operations tab, if Mercury has seen which one it is.
            var note = ContentsNote.Instance();
            if (note != null && this.config.ChallengeLogFieldOpsTab >= 0)
                note->SelectedTab = (byte)this.config.ChallengeLogFieldOpsTab;
            agent->Show();
        }
        this.syncStartedUtc = DateTime.UtcNow;
        this.syncLoadedUtc = null;
        this.SyncProblem = null;
    }

    private unsafe void EndSync(string? problem)
    {
        if (this.syncOpenedWindow)
        {
            var module = AgentModule.Instance();
            var agent = module == null ? null : module->GetAgentByInternalId(AgentId.ContentsNote);
            if (agent != null && agent->IsAgentActive())
                agent->Hide();
        }

        this.syncStartedUtc = null;
        this.syncOpenedWindow = false;
        this.syncLoadedUtc = null;
        this.SyncProblem = problem;
    }

    private static unsafe bool LogShown()
    {
        var module = AgentModule.Instance();
        var agent = module == null ? null : module->GetAgentByInternalId(AgentId.ContentsNote);
        return agent != null && agent->IsAddonShown();
    }

    private static unsafe bool NoteLoaded()
    {
        var note = ContentsNote.Instance();
        return note != null && note->State == ContentsNote.ContentsNoteState.Loaded;
    }

    /// <summary>
    /// The best-known counts keyed by ContentsNote row id: the values last captured from the
    /// window (kept after it closes, across reloads). Empty until synced at least once.
    /// </summary>
    public Dictionary<uint, ChallengeProgress> TryScrape()
        => new(this.cache);

    /// <summary>
    /// Live estimate: a Critical Encounter you completed advances the "Critically Endangered"
    /// challenges by one, from the last synced baseline. Corrected to the true value the next
    /// time the Challenge Log window is opened. No-op until synced at least once.
    /// </summary>
    public void OnCriticalEncounterCompleted() => this.Bump(this.ceChallengeRows);

    /// <summary>As <see cref="OnCriticalEncounterCompleted"/>, for the "Fateful Contention" FATE challenges.</summary>
    public void OnFateCompleted() => this.Bump(this.fateChallengeRows);

    /// <summary>As <see cref="OnCriticalEncounterCompleted"/>, for the "Occult Interloping" kill challenges.</summary>
    public void OnInterlopingKill() => this.Bump(this.interlopingRows);

    // Adds one to each given challenge's current count (never past its max), but only for
    // entries we already have a baseline for - so this refines a synced count rather than
    // inventing one. Persists when anything changed.
    private void Bump(IReadOnlyList<uint> rows)
    {
        var changed = false;
        foreach (var rowId in rows)
        {
            if (this.cache.TryGetValue(rowId, out var p) && p.Current < p.Max)
            {
                this.cache[rowId] = new ChallengeProgress(p.Current + 1, p.Max);
                changed = true;
            }
        }

        if (changed)
            this.Persist(this.lastResetUnix);
    }

    // Reads the numeric block out of the open ContentsNote addon into the cache, persisting
    // to config only when a value actually changed. No-op if the window isn't open or its
    // layout doesn't match (e.g. a different category tab is showing).
    private unsafe void RefreshFromWindow(long? nextResetUnix)
    {
        try
        {
            var unit = this.FindWindow();
            if (unit == null || this.order.Count == 0)
                return;

            var count = (int)unit->AtkValuesCount;
            var values = unit->AtkValues;

            // Inside a field op the log lists only that zone's entries (until "Display All" is clicked),
            // so try the full list first, then each field op's own.
            foreach (var list in this.layouts)
            {
                var s = FindBlock(values, count, list);
                if (s < 0)
                    continue;

                var n = list.Count;
                var changed = false;
                for (var k = 0; k < n; k++)
                {
                    var baseIdx = s + (k * BlockWidth);
                    TryInt(values, baseIdx + RequiredOffset, out var req);
                    TryInt(values, baseIdx + CurrentOffset, out var cur);
                    var progress = new ChallengeProgress(cur, req);
                    var rowId = list[k].RowId;
                    if (!this.cache.TryGetValue(rowId, out var prev) || prev != progress)
                    {
                        this.cache[rowId] = progress;
                        changed = true;
                    }
                }

                this.LastSyncUtc = DateTime.UtcNow;
                this.SyncProblem = null;

                // Remember which tab Field Operations is, so Sync can open the log straight onto it.
                var note = ContentsNote.Instance();
                if (note != null && note->SelectedTab != this.config.ChallengeLogFieldOpsTab)
                {
                    this.config.ChallengeLogFieldOpsTab = note->SelectedTab;
                    this.config.Save();
                }
                if (changed || this.config.ChallengeCountsSyncedUnix == 0)
                    this.Persist(nextResetUnix);
                break;
            }
        }
        catch
        {
            // best-effort only - keep whatever is already cached
        }
    }

    // Writes the current cache to config so the counts survive reloads and sessions.
    private void Persist(long? nextResetUnix)
    {
        var saved = new Dictionary<uint, int[]>();
        foreach (var (rowId, p) in this.cache)
            saved[rowId] = new[] { p.Current, p.Max };

        this.config.ChallengeCounts = saved;
        this.config.ChallengeCountsSyncedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (nextResetUnix is { } nr)
            this.config.ChallengeCountsResetUnix = nr;
        this.config.Save();
    }

    // The offset where the "required" column of the list's consecutive 11-value blocks matches each entry's
    // required amount, in order (unique enough to only match the Field Operations tab), or -1.
    private static unsafe int FindBlock(AtkValue* values, int count, IReadOnlyList<ChallengeEntry> list)
    {
        var n = list.Count;
        for (var s = 0; s + (n * BlockWidth) <= count; s++)
        {
            var match = true;
            for (var k = 0; k < n && match; k++)
                if (!TryInt(values, s + (k * BlockWidth) + RequiredOffset, out var req) || req != list[k].RequiredAmount)
                    match = false;
            if (match)
                return s;
        }

        return -1;
    }

    // Reads an Int/UInt AtkValue as int (the union stores both in the same slot; our counts
    // are small and non-negative). False for any other value type.
    private static unsafe bool TryInt(AtkValue* values, int i, out int val)
    {
        val = 0;
        ref var v = ref values[i];
        if (v.Type is not (AtkValueType.Int or AtkValueType.UInt))
            return false;
        val = v.Int;
        return true;
    }

    /// <summary>
    /// Diagnostic: lists every visible addon and dumps the raw AtkValues of any that look
    /// like the Challenge Log (by addon name or by containing our entry names), so the value
    /// layout can be finalised even when the name-based <see cref="FindWindow"/> misses it.
    /// </summary>
    public unsafe string DumpToLog()
    {
        try
        {
            var atk = RaptureAtkModule.Instance();
            if (atk == null)
                return "UI module not available.";

            var entries = atk->RaptureAtkUnitManager.AllLoadedUnitsList.Entries;
            var listed = 0;
            var dumped = 0;

            for (var e = 0; e < entries.Length; e++)
            {
                var unit = entries[e].Value;
                if (unit == null || !unit->IsVisible)
                    continue;

                var name = unit->NameString ?? string.Empty;
                var count = unit->AtkValuesCount;
                var values = unit->AtkValues;
                listed++;

                // dump the values if the addon name mentions "Content" or it carries any of
                // our known Challenge Log entry names
                var nameHit = name.Contains("Content", StringComparison.OrdinalIgnoreCase);
                var contentHit = false;
                for (var i = 0; i < count && !contentHit; i++)
                    if (values[i].Type == AtkValueType.String && values[i].String.Value != null)
                    {
                        var t = MemoryHelper.ReadSeStringNullTerminated((nint)values[i].String.Value).TextValue;
                        if (this.nameToRow.ContainsKey(t.Trim()))
                            contentHit = true;
                    }

                if (nameHit || contentHit)
                {
                    Service.Log.Information($"[Mercury] === addon '{name}' ({count} values) ===");
                    for (var i = 0; i < count; i++)
                    {
                        ref var v = ref values[i];
                        var s = v.Type == AtkValueType.String && v.String.Value != null
                            ? MemoryHelper.ReadSeStringNullTerminated((nint)v.String.Value).TextValue
                            : v.Int.ToString();
                        Service.Log.Information($"  [{i}] {v.Type} = {s}");
                    }
                    dumped++;
                }
                else
                {
                    Service.Log.Information($"[Mercury] visible addon '{name}' ({count} values)");
                }
            }

            return dumped > 0
                ? $"Dumped {dumped} likely Challenge Log addon(s) to /xllog (of {listed} visible)."
                : $"No Challenge Log addon matched among {listed} visible addons (listed to /xllog). Open the Challenge Log to the Field Operations tab, then run this again.";
        }
        catch (Exception e)
        {
            return "Failed to dump: " + e.Message;
        }
    }

    /// <summary>
    /// Diagnostic for "/mercury cl": reports whether the window is found and whether the
    /// numeric-block match succeeds, logging each entry's parsed count (or, on failure, every
    /// Int/UInt value so the layout can be re-checked).
    /// </summary>
    public unsafe string Diagnose()
    {
        try
        {
            var req = new System.Text.StringBuilder();
            foreach (var e in this.order)
                req.Append(e.RequiredAmount).Append(',');
            Service.Log.Information($"[Mercury] cl-diag: order.Count={this.order.Count} required=[{req}]");

            var unit = this.FindWindow();
            if (unit == null)
            {
                Service.Log.Information("[Mercury] cl-diag: FindWindow=NULL (ContentsNote not matched among visible addons)");
                return "Scrape: Challenge Log window not found. Open it to the Field Operations tab and rerun /mercury cl.";
            }

            var count = (int)unit->AtkValuesCount;
            var values = unit->AtkValues;
            Service.Log.Information($"[Mercury] cl-diag: FindWindow='{unit->NameString}' AtkValuesCount={count}");

            var foundS = -1;
            IReadOnlyList<ChallengeEntry> found = this.order;
            foreach (var list in this.layouts)
            {
                foundS = FindBlock(values, count, list);
                if (foundS >= 0)
                {
                    found = list;
                    break;
                }
            }

            var n = found.Count;

            if (foundS >= 0)
            {
                Service.Log.Information($"[Mercury] cl-diag: matched {n} blocks at offset {foundS}");
                for (var k = 0; k < n; k++)
                {
                    var b = foundS + (k * BlockWidth);
                    TryInt(values, b + RequiredOffset, out var r);
                    TryInt(values, b + CurrentOffset, out var cur);
                    Service.Log.Information($"    {found[k].Name}: {cur}/{r}");
                }
                return $"Scrape OK: matched {n} entries at offset {foundS}. See /xllog.";
            }

            Service.Log.Information("[Mercury] cl-diag: NO block match. Int/UInt values:");
            for (var i = 0; i < count; i++)
            {
                ref var v = ref values[i];
                if (v.Type is AtkValueType.Int or AtkValueType.UInt)
                    Service.Log.Information($"    [{i}] {v.Type}={v.Int}");
            }
            return $"Scrape: found '{unit->NameString}' ({count} values) but no block match - dumped Int/UInt values to /xllog.";
        }
        catch (Exception e)
        {
            return "cl-diag failed: " + e.Message;
        }
    }

    // Locates the loaded UI unit that contains several of our known Challenge Log entry names.
    private unsafe AtkUnitBase* FindWindow()
    {
        var atk = RaptureAtkModule.Instance();
        if (atk == null)
            return null;

        var entries = atk->RaptureAtkUnitManager.AllLoadedUnitsList.Entries;
        for (var e = 0; e < entries.Length; e++)
        {
            var unit = entries[e].Value;
            if (unit == null || !unit->IsVisible)
                continue;

            var count = unit->AtkValuesCount;
            if (count < 4)
                continue;
            var values = unit->AtkValues;

            var hits = 0;
            for (var i = 0; i < count && hits < 3; i++)
            {
                if (values[i].Type != AtkValueType.String || values[i].String.Value == null)
                    continue;
                var text = MemoryHelper.ReadSeStringNullTerminated((nint)values[i].String.Value).TextValue;
                if (this.nameToRow.ContainsKey(text.Trim()))
                    hits++;
            }

            if (hits >= 3)
                return unit;
        }

        return null;
    }
}
