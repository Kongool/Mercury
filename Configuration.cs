using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Mercury.Windows.Dock;

namespace Mercury;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Master switch: fire a prominent alert (toast + chat, with sound) when a watched FATE or CE goes up.</summary>
    public bool FateAlertsEnabled { get; set; } = true;

    /// <summary>Show the always-visible watched-FATE status panel above the tabs.</summary>
    public bool ShowWatchPanel { get; set; } = true;

    /// <summary>Alert on every FATE, not just the watch-list below. Off by default (too noisy).</summary>
    public bool AlertOnAnyFate { get; set; } = false;

    /// <summary>
    /// Encounter names to alert on when they spawn, matched case-insensitively. Shared
    /// across FATEs and Critical Encounters - a name alerts regardless of which system it
    /// belongs to. Seeded with the phantom-job shard CEs (Dark Artistry = Necromancer,
    /// Appalling Behavior = Blue Mage); right-click a FATE or CE row to add or remove one.
    /// </summary>
    public HashSet<string> AlertFates { get; set; } =
        new(StringComparer.OrdinalIgnoreCase) { "Dark Artistry", "Appalling Behavior" };

    /// <summary>Show every field op's collection and story pages in the sidebar, not just the current zone's.</summary>
    public bool ShowAllZones { get; set; } = false;

    /// <summary>In Eureka, flag the next story step on the map (and post a chat link) once your level reaches it.</summary>
    public bool EurekaStoryFlags { get; set; } = true;

    /// <summary>In Eureka, tag enemy nameplates +6 Elemental Levels above you as peak EXP and +7/+8 as reduced.</summary>
    public bool EurekaNameplateTags { get; set; } = true;

    /// <summary>Show ordinary monsters, coloured by element, on the Eureka monster map.</summary>
    public bool EurekaMapMonsters { get; set; } = true;

    /// <summary>Show notorious monsters, coloured by tracker status, on the Eureka monster map.</summary>
    public bool EurekaMapNms { get; set; } = true;

    /// <summary>In Eureka, read kill times from an ffxiv-eureka.com tracker whose link or id is shouted or yelled in your zone.</summary>
    public bool EurekaTrackerLinks { get; set; } = true;

    /// <summary>Logos actions to plan and craft, in order; an action listed twice is crafted twice.</summary>
    public List<string> LogosWanted { get; set; } = new();

    /// <summary>Craft the Logos list two at a time as dual actions (umbral + astral array).</summary>
    public bool LogosPairs { get; set; } = false;

    /// <summary>Last-seen field-op levels per character, keyed by content id.</summary>
    public Dictionary<ulong, CharacterProgress> Progress { get; set; } = new();

    /// <summary>
    /// Show the slim "Mercury" tab on the screen edge (shares the edges with the Daedalus / Charon tabs). The
    /// tab is Mercury's only UI; off hides Mercury until /mercury turns it back on.
    /// </summary>
    public bool EdgeDockEnabled { get; set; } = true;

    /// <summary>Which screen edge the Mercury tab is pinned to. Dragging the tab changes it.</summary>
    public DockEdge EdgeDockEdge { get; set; } = DockEdge.Right;

    /// <summary>Where along its edge the Mercury tab sits: its centre as a fraction of the edge (0.5 = the middle).</summary>
    public float EdgeDockAlong { get; set; } = 0.5f;

    /// <summary>The tab back to the right edge, in the middle.</summary>
    public void ResetEdgeDockPlacement()
    {
        this.EdgeDockEdge = DockEdge.Right;
        this.EdgeDockAlong = 0.5f;
    }

    /// <summary>Show record description text inline (may contain lore spoilers).</summary>
    public bool ShowDescriptions { get; set; } = false;

    /// <summary>Square Map-tab display size in pixels. The map is capped to the available window width.</summary>
    public float MapDisplaySize { get; set; } = 800f;

    // Pot CE respawn tracking (manual "popped" timestamps, unix seconds; 0 = untracked).
    public long PotPoppedNorthUnix;
    public long PotPoppedSouthUnix;
    public int PotRespawnMinutes = 25;

    // Enemy scan alert: chat/toast when an enemy whose name contains ScanAlertName streams in.
    public bool ScanAlertEnabled;
    public string ScanAlertName = string.Empty;

    // Phantom Blue Mage spells the player has marked as learned (by spell name).
    public HashSet<string> LearnedBlueSpells { get; set; } = new();

    /// <summary>
    /// Learned world (X, Z) positions of FATEs/CEs by name, so the nearest-crystal hint
    /// survives across sessions. Filled the first time an encounter is seen live (the game
    /// exposes no static spawn coords for these). Stored as [worldX, worldZ].
    /// </summary>
    public Dictionary<string, float[]> EncounterLocations { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Martial Memories objectives the player has manually ticked off, keyed by their
    /// PhantomWeaponExTodoDetailTxt row id. Used as a fallback when live progress can't be
    /// scraped from the in-game window (the game exposes no module for this data).
    /// </summary>
    public HashSet<int> MartialDone { get; set; } = new();

    /// <summary>Overlay live progress read from the open in-game Martial Memories window.</summary>
    public bool MartialUseScraping { get; set; } = true;

    /// <summary>
    /// Last Field Ops Challenge Log counts scraped from the open in-game window, keyed by
    /// ContentsNote row id as [current, max]. Persisted so the counts survive reloads and
    /// sessions - the game only exposes them while that window is open. Cleared automatically
    /// when the weekly reset boundary moves (see <see cref="ChallengeCountsResetUnix"/>).
    /// </summary>
    public Dictionary<uint, int[]> ChallengeCounts { get; set; } = new();

    /// <summary>The weekly-reset timestamp in effect when the counts were captured.</summary>
    public long ChallengeCountsResetUnix;

    /// <summary>When the counts were last captured (unix seconds), for the "synced X ago" hint.</summary>
    public long ChallengeCountsSyncedUnix;

    /// <summary>The Challenge Log's Field Operations tab index (ContentsNote.SelectedTab), learned when it's read; -1 until then.</summary>
    public int ChallengeLogFieldOpsTab = -1;

    public void Save() => Service.PluginInterface.SavePluginConfig(this);
}
