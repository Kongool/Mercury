using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;

namespace Mercury;

/// <summary>
/// FATEs, like Critical Encounters, expose no respawn countdown, so Mercury times them
/// itself: while you are inside the Occult Crescent it watches the live FATE list every
/// frame and records when each FATE was last active. Tracking is per-session (cleared on
/// leaving the instance), since respawns are per-instance and stale data would mislead.
///
/// Unlike CE slots - which persist in their container and merely flip to Inactive - a
/// FATE is removed from <see cref="FateManager.Fates"/> entirely once it ends, so we anchor
/// its "last up" time the frame it stops being active or disappears from the list.
/// </summary>
public sealed class FateTracker
{
    private readonly Dictionary<string, long> lastActiveUnix = new();
    private readonly HashSet<string> currentlyActive = new();
    private readonly Dictionary<string, (float X, float Z)> locations = new();

    // the live name of each FATE id seen this session, so data keyed by id can find its timers
    private readonly Dictionary<ushort, string> namesById = new();

    // when this session's tracking began (zone entry or plugin load); 0 outside a field op
    private long enteredUnix;

    // Peak progress a FATE must reach to count as completed (see CeTracker for the rationale).
    private const byte CompletionProgress = 95;

    // per-active-FATE state used to detect a genuine completion (peaked near 100% while you
    // were inside its ring), so the Challenge Log auto-increment doesn't count FATEs you skipped
    private readonly Dictionary<string, byte> maxProgress = new();
    private readonly HashSet<string> participated = new();

    // whether each FATE was beaten the last time it ended, for the ones whose respawn depends on it
    private readonly Dictionary<string, bool> endedBeaten = new();

    // reused each frame to avoid per-update allocations
    private readonly HashSet<string> activeThisFrame = new();
    private readonly List<string> justEnded = new();

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>Raised the frame a FATE first becomes active (goes up or respawns).</summary>
    public event Action<string>? FateActivated;

    /// <summary>Raised when a FATE you took part in ends at 100% (a genuine completion).</summary>
    public event Action<string>? FateCompleted;

    /// <summary>Raised the first time this session a FATE's world position is observed.</summary>
    public event Action<string, float, float>? LocationLearned;

    /// <summary>This session's observed world (X, Z) for a FATE, if seen live.</summary>
    public bool TryGetLocation(string name, out float x, out float z)
    {
        if (this.locations.TryGetValue(name, out var p))
        {
            (x, z) = p;
            return true;
        }

        x = z = 0f;
        return false;
    }

    /// <summary>How long the tracker has been watching this instance, in seconds.</summary>
    public long SecondsTracking => this.enteredUnix == 0 ? 0 : Now - this.enteredUnix;

    /// <summary>The name a FATE id was seen under this session, or null if it hasn't been up.</summary>
    public string? NameOf(ushort fateId) => this.namesById.TryGetValue(fateId, out var n) ? n : null;

    /// <summary>Names the tracker has seen this session (whether or not currently up).</summary>
    public IReadOnlyCollection<string> TrackedNames => this.lastActiveUnix.Keys;

    /// <summary>Seconds since this FATE was last active this session, or null if not seen yet.</summary>
    public long? SecondsSinceLastActive(string name)
        => this.lastActiveUnix.TryGetValue(name, out var t) ? Now - t : null;

    /// <summary>When this FATE was last active this session (unix seconds), or null if not seen yet.</summary>
    public long? LastActiveUnix(string name)
        => this.lastActiveUnix.TryGetValue(name, out var t) ? t : null;

    /// <summary>
    /// Whether this FATE was beaten (rather than running out) the last time it ended this session,
    /// or null if it hasn't ended yet.
    /// </summary>
    public bool? LastEndedBeaten(string name)
        => this.endedBeaten.TryGetValue(name, out var beaten) ? beaten : null;

    /// <summary>True if this FATE is up right now.</summary>
    public bool IsActive(string name) => this.currentlyActive.Contains(name);

    public unsafe void Update()
    {
        // Only meaningful inside a field op; elsewhere FateManager is full of
        // unrelated overworld FATEs, so forget this session's timers when we leave.
        if (FieldZones.Current == FieldZone.None)
        {
            this.lastActiveUnix.Clear();
            this.currentlyActive.Clear();
            this.locations.Clear();
            this.maxProgress.Clear();
            this.participated.Clear();
            this.endedBeaten.Clear();
            this.namesById.Clear();
            this.enteredUnix = 0;
            return;
        }

        if (this.enteredUnix == 0)
            this.enteredUnix = Now;

        var manager = FateManager.Instance();
        if (manager == null)
            return;

        var now = Now;
        this.activeThisFrame.Clear();

        ref var fates = ref manager->Fates;
        for (var i = 0; i < fates.Count; i++)
        {
            var fate = fates[i].Value;
            if (fate == null)
                continue;

            var name = fate->Name.ToString();
            if (string.IsNullOrEmpty(name))
                continue;

            // Preparing = about to pop, Running = live; both count as "up".
            if (fate->State is FateState.Preparing or FateState.Running)
            {
                this.activeThisFrame.Add(name);
                this.namesById[fate->FateId] = name;

                // Learn the spawn position (once) before announcing, so the alert can name
                // the nearest crystal. Location is 0,0 until the game places the FATE.
                var loc = fate->Location;
                if ((loc.X != 0f || loc.Z != 0f) && !this.locations.ContainsKey(name))
                {
                    this.locations[name] = (loc.X, loc.Z);
                    this.LocationLearned?.Invoke(name, loc.X, loc.Z);
                }

                // Track peak progress and whether you're inside the ring, to judge completion
                // when the FATE ends (it is removed from the list entirely once over).
                if (!this.maxProgress.TryGetValue(name, out var mp) || fate->Progress > mp)
                    this.maxProgress[name] = fate->Progress;
                if (fate->Radius > 0f && WithinRange(loc.X, loc.Z, fate->Radius))
                    this.participated.Add(name);

                // Add returns true only on the frame it first becomes active - the
                // moment to alert. It stays in the set (and re-fires on respawn).
                if (this.currentlyActive.Add(name))
                    this.FateActivated?.Invoke(name);
                this.lastActiveUnix[name] = now; // keep bumping while it is up
            }
        }

        // Anything we were tracking as active that is no longer up (ended, failed, or gone
        // from the list) gets its "last up" anchored here.
        this.justEnded.Clear();
        foreach (var name in this.currentlyActive)
            if (!this.activeThisFrame.Contains(name))
                this.justEnded.Add(name);

        foreach (var name in this.justEnded)
        {
            this.currentlyActive.Remove(name);
            this.lastActiveUnix[name] = now;
            this.endedBeaten[name] = this.maxProgress.TryGetValue(name, out var peak) && peak >= CompletionProgress;

            // a FATE you were in that peaked near 100% is a genuine completion
            if (this.participated.Contains(name) &&
                this.maxProgress.TryGetValue(name, out var prog) && prog >= CompletionProgress)
                this.FateCompleted?.Invoke(name);

            this.participated.Remove(name);
            this.maxProgress.Remove(name);
        }
    }

    // True if the local player is within <paramref name="range"/> yalms of a world (X, Z).
    private static bool WithinRange(float x, float z, float range)
    {
        var player = Service.ObjectTable.LocalPlayer;
        if (player is null)
            return false;
        var dx = player.Position.X - x;
        var dz = player.Position.Z - z;
        return (dx * dx) + (dz * dz) <= range * range;
    }
}
