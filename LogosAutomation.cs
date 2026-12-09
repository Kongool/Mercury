using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game;
using Dalamud.Memory;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;

namespace Mercury;

/// <summary>
/// Drives the game's own windows for two Logos chores once you've opened them yourself:
/// appraising every logogram at Drake, and crafting a list of Logos actions at the Logos Manipulator.
/// It never moves you or talks to an NPC; it only clicks through the windows you open, and stops on
/// its own when the job is done, after a timeout, or when you press Stop.
///
/// The window layouts and button ids come from Kyuuso's Eureka Suite plugin, which recorded them.
/// </summary>
public sealed class LogosAutomation
{
    public enum Job
    {
        None,
        Appraise,
        Craft,
    }

    // How long Mercury waits for you to open the window before giving up.
    private static readonly TimeSpan OpenTimeout = TimeSpan.FromMinutes(2);

    private Job job;
    private DateTime nextStep;
    private DateTime startedUtc;

    public Job Running => this.job;

    /// <summary>What the running job is doing, or how the last one ended.</summary>
    public string Status { get; private set; } = string.Empty;

    public void Stop(string? why = null)
    {
        if (this.job == Job.None)
            return;
        this.job = Job.None;
        this.Status = why ?? "Stopped.";
    }

    public unsafe void Update()
    {
        if (this.job == Job.None || DateTime.UtcNow < this.nextStep)
            return;

        if (this.job == Job.Appraise)
        {
            this.nextStep = DateTime.UtcNow.AddMilliseconds(400);
            this.AppraiseStep();
        }
        else
        {
            this.nextStep = DateTime.UtcNow.AddMilliseconds(300);
            this.CraftStep();
        }
    }

    // ---- Appraising at Drake ----

    private uint currentItem;
    private bool menuPicked;
    private bool listOpened;
    private bool listClosed;
    private DateTime? waitingForResult;
    private readonly Dictionary<string, int> results = new();

    public void StartAppraise()
    {
        this.job = Job.Appraise;
        this.startedUtc = DateTime.UtcNow;
        this.currentItem = 0;
        this.menuPicked = this.listOpened = this.listClosed = false;
        this.waitingForResult = null;
        this.results.Clear();
        this.Status = "Talk to Drake in Pyros or Hydatos; Mercury takes it from there.";
    }

    private unsafe void AppraiseStep()
    {
        var result = Ready("ItemInspectionResult");
        if (result != null)
        {
            this.startedUtc = DateTime.UtcNow;
            this.waitingForResult = null;
            if (result->AtkValuesCount > 27 && result->AtkValues[27].Type == AtkValueType.String)
            {
                var name = MemoryHelper.ReadSeStringNullTerminated((nint)result->AtkValues[27].String.Value).TextValue;
                if (!string.IsNullOrWhiteSpace(name))
                    this.results[name] = this.results.GetValueOrDefault(name) + 1;
            }

            // 0 appraises another of the same logogram, -1 goes back to the list.
            var more = this.currentItem != 0 && ItemCount(this.currentItem) > 0;
            Fire(result, more ? 0 : -1);
            if (more)
                this.waitingForResult = DateTime.UtcNow;
            return;
        }

        // Only Drake's confirmation: a yes/no that shows up before the appraisal list is left alone.
        var yesno = this.listOpened ? Ready("SelectYesno") : null;
        if (yesno != null)
        {
            this.startedUtc = DateTime.UtcNow;
            Fire(yesno, 0);
            this.waitingForResult = DateTime.UtcNow;
            return;
        }

        if (this.waitingForResult is { } since && DateTime.UtcNow - since < TimeSpan.FromSeconds(8))
            return;
        this.waitingForResult = null;

        var inspection = Find("ItemInspection");
        if (inspection != null && inspection->IsVisible)
            return;

        var list = Ready("ItemInspectionList");
        if (list != null)
        {
            this.startedUtc = DateTime.UtcNow;
            this.listOpened = true;
            var row = NextLogogramRow(list, out var itemId);
            if (row < 0)
            {
                Fire(list, -1);
                this.listClosed = true;
                return;
            }

            this.currentItem = itemId;
            Fire(list, 0, row);
            return;
        }

        // Only Drake's menu: another NPC's menu is left alone.
        var menu = TalkingToDrake() ? Ready("SelectString") : null;
        if (menu != null)
        {
            this.startedUtc = DateTime.UtcNow;
            if (this.listClosed || (this.menuPicked && !this.listOpened))
            {
                Fire(menu, MenuEntries(menu) - 1); // the last entry leaves the conversation
                this.FinishAppraise();
                return;
            }

            if (!this.listOpened)
            {
                Fire(menu, 0); // the first entry is "appraise"
                this.menuPicked = true;
            }

            return;
        }

        if (this.listClosed)
            this.FinishAppraise();
        else if (DateTime.UtcNow - this.startedUtc > OpenTimeout)
            this.Stop("Stopped: no appraisal window for 2 minutes.");
    }

    private void FinishAppraise()
    {
        var total = this.results.Values.Sum();
        var summary = string.Join(", ", this.results.OrderByDescending(r => r.Value).Select(r => $"{r.Key} x{r.Value}"));
        this.Stop(total == 0 ? "No logograms to appraise." : $"Appraised {total}: {summary}.");
        if (total > 0)
            Service.ChatGui.Print($"[Mercury] Appraised {total} logogram(s): {summary}.");
    }

    private static bool TalkingToDrake() => string.Equals(Service.TargetManager.Target?.Name.TextValue, "Drake", StringComparison.OrdinalIgnoreCase);

    // The list's AtkValues: [5] = row count, then 6 values per row from [6]: item id at +0, count you hold at +4.
    private static unsafe int NextLogogramRow(AtkUnitBase* list, out uint itemId)
    {
        itemId = 0;
        var values = list->AtkValues;
        var count = list->AtkValuesCount;
        if (values == null || count <= 6)
            return -1;

        for (var i = 0; i < values[5].Int; i++)
        {
            var at = 6 + (i * 6);
            if (at + 4 >= count)
                break;
            if (values[at + 4].Int > 0)
            {
                itemId = (uint)values[at].Int;
                return i;
            }
        }

        return -1;
    }

    private static unsafe int MenuEntries(AtkUnitBase* menu)
    {
        var n = 0;
        for (var i = 7; i < menu->AtkValuesCount && menu->AtkValues[i].Type == AtkValueType.String; i++)
            n++;
        return Math.Max(n, 1);
    }

    // ---- Crafting at the Logos Manipulator ----

    private const string Synthesis = "EurekaMagiciteItemSynthesis";
    private const string ShardList = "EurekaMagiciteItemShardList";
    private const int SelectedArray = 2;
    private const int AstralSlots = 15;
    private const int UmbralSlots = 18;
    private const int CanExtract = 34;

    private enum Phase
    {
        NextUnit,
        Clear,
        PlaceAstral,
        PlaceUmbral,
        Extract,
        WaitExtract,
        Dismiss,
    }

    private sealed class Unit
    {
        public string Astral = string.Empty;
        public string? Umbral;
        public int AstralRecipe;
        public int UmbralRecipe;
    }

    private readonly Queue<Unit> units = new();
    private readonly List<string> crafted = new();
    private readonly List<string> missed = new();
    private Unit? unit;
    private Phase phase;
    private int placed;
    private DateTime? placeSince;
    private DateTime extractSince;
    private int clearTries;
    private bool sawManipulator;
    private static Dictionary<string, uint>? mnemeRows;

    /// <summary>Crafts each action in turn; with pairs, two at a time (umbral + astral) as dual actions.</summary>
    public void StartCraft(IReadOnlyList<string> actions, bool pairs)
    {
        this.units.Clear();
        this.crafted.Clear();
        this.missed.Clear();
        for (var i = 0; i < actions.Count; i++)
        {
            this.units.Enqueue(pairs && i + 1 < actions.Count
                ? new Unit { Umbral = actions[i], Astral = actions[++i] }
                : new Unit { Astral = actions[i] });
        }

        this.unit = null;
        this.phase = Phase.NextUnit;
        this.sawManipulator = false;
        this.job = Job.Craft;
        this.startedUtc = DateTime.UtcNow;
        this.Status = "Open the Logos Manipulator; Mercury takes it from there.";
    }

    private unsafe void CraftStep()
    {
        var addon = Ready(Synthesis);
        if (addon == null || addon->AtkValuesCount <= CanExtract || Ready(ShardList) == null)
        {
            if (this.sawManipulator)
                this.FinishCraft("Stopped: the Logos Manipulator was closed.");
            else if (DateTime.UtcNow - this.startedUtc > OpenTimeout)
                this.Stop("Stopped: the Logos Manipulator didn't open within 2 minutes.");
            return;
        }

        this.sawManipulator = true;
        var v = addon->AtkValues;
        switch (this.phase)
        {
            case Phase.NextUnit:
                if (!this.units.TryDequeue(out this.unit))
                {
                    if (ClearSlots(addon, ref this.clearTries))
                    {
                        Fire(addon, -1);
                        this.FinishCraft(null);
                    }

                    return;
                }

                this.Status = $"Crafting {Name(this.unit)}...";
                this.phase = Phase.Clear;
                return;

            case Phase.Clear:
                if (!ClearSlots(addon, ref this.clearTries))
                    return;
                this.placed = 0;
                this.placeSince = null;
                this.phase = Phase.PlaceAstral;
                return;

            case Phase.PlaceAstral:
                switch (this.Place(addon, 0, this.unit!.Astral, this.unit.AstralRecipe))
                {
                    case Placing.Done:
                        this.placed = 0;
                        this.placeSince = null;
                        this.phase = this.unit.Umbral is null ? Phase.Extract : Phase.PlaceUmbral;
                        break;
                    case Placing.RecipeFailed:
                        this.unit.AstralRecipe++;
                        this.phase = Phase.Clear;
                        break;
                    case Placing.NoRecipeLeft:
                        this.missed.Add(this.unit.Astral);
                        if (this.unit.Umbral is { } other)
                        {
                            this.unit = new Unit { Astral = other };
                            this.phase = Phase.Clear;
                        }
                        else
                        {
                            this.phase = Phase.NextUnit;
                        }

                        break;
                }

                return;

            case Phase.PlaceUmbral:
                switch (this.Place(addon, 1, this.unit!.Umbral!, this.unit.UmbralRecipe))
                {
                    case Placing.Done:
                        this.phase = Phase.Extract;
                        break;
                    case Placing.RecipeFailed:
                        this.unit.UmbralRecipe++;
                        this.phase = Phase.Clear;
                        break;
                    case Placing.NoRecipeLeft:
                        this.missed.Add(this.unit.Umbral!);
                        this.unit.Umbral = null;
                        this.phase = Phase.Clear;
                        break;
                }

                return;

            case Phase.Extract:
                if (v[CanExtract].Type != AtkValueType.Bool || !v[CanExtract].Bool)
                {
                    this.missed.Add(Name(this.unit!));
                    this.phase = Phase.NextUnit;
                    return;
                }

                Fire(addon, 24);
                this.extractSince = DateTime.UtcNow;
                this.phase = Phase.WaitExtract;
                return;

            case Phase.WaitExtract:
                if (v[0].UInt == 2)
                {
                    this.crafted.Add(Name(this.unit!));
                    this.phase = Phase.Dismiss;
                }
                else if (DateTime.UtcNow - this.extractSince > TimeSpan.FromSeconds(4))
                {
                    this.missed.Add(Name(this.unit!));
                    this.phase = Phase.NextUnit;
                }

                return;

            case Phase.Dismiss:
                Fire(addon, 25);
                this.phase = Phase.NextUnit;
                return;
        }
    }

    private enum Placing
    {
        Working,
        Done,
        RecipeFailed,
        NoRecipeLeft,
    }

    // Puts the mnemes of the action's recipe number `recipeIndex` (cheapest first) on one array.
    private unsafe Placing Place(AtkUnitBase* addon, uint array, string action, int recipeIndex)
    {
        var recipes = LogosData.RecipesByCost(action);
        if (recipeIndex >= recipes.Count)
            return Placing.NoRecipeLeft;
        var recipe = recipes[recipeIndex];

        var v = addon->AtkValues;
        if (v[SelectedArray].UInt != array)
        {
            Fire(addon, 29, array);
            return Placing.Working;
        }

        var filled = Filled(addon, array == 0 ? AstralSlots : UmbralSlots);
        if (filled >= recipe.Length)
            return Placing.Done;
        if (filled > this.placed)
        {
            this.placed = filled;
            this.placeSince = null;
        }

        // A mneme that didn't land within 1.5 s isn't in the manipulator: try the next recipe.
        if (this.placeSince is { } since)
            return DateTime.UtcNow - since > TimeSpan.FromMilliseconds(1500) ? Placing.RecipeFailed : Placing.Working;

        var list = Ready(ShardList);
        if (list == null)
            return Placing.Working;
        if (!MnemeRows().TryGetValue(recipe[this.placed], out var row))
            return Placing.RecipeFailed;

        Fire(list, 14, row);
        this.placeSince = DateTime.UtcNow;
        return Placing.Working;
    }

    private void FinishCraft(string? problem)
    {
        var parts = new List<string>();
        if (this.crafted.Count > 0)
            parts.Add("Crafted " + string.Join(", ", this.crafted) + ".");
        if (this.missed.Count > 0)
            parts.Add("Not crafted (mnemes missing or no free slot): " + string.Join(", ", this.missed) + ".");
        if (problem is not null)
            parts.Add(problem);
        var text = parts.Count == 0 ? "Nothing to craft." : string.Join(" ", parts);
        this.Stop(text);
        Service.ChatGui.Print("[Mercury] Logos: " + text);
    }

    private static string Name(Unit u) => u.Umbral is null ? u.Astral : $"{u.Umbral} + {u.Astral}";

    private static unsafe int Filled(AtkUnitBase* addon, int start)
    {
        var n = 0;
        for (var i = 0; i < 3; i++)
            if (addon->AtkValues[start + i].UInt != 0)
                n++;
        return n;
    }

    private static unsafe bool ClearSlots(AtkUnitBase* addon, ref int tries)
    {
        if (Filled(addon, AstralSlots) + Filled(addon, UmbralSlots) == 0 || tries >= 6)
        {
            tries = 0;
            return true;
        }

        Fire(addon, 28);
        tries++;
        return false;
    }

    // Mneme name -> EurekaMagiciteItem row, which is what the shard list's place button takes.
    private static Dictionary<string, uint> MnemeRows()
    {
        if (mnemeRows is not null)
            return mnemeRows;

        var items = Service.DataManager.GetExcelSheet<Item>(ClientLanguage.English);
        mnemeRows = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in Service.DataManager.GetExcelSheet<EurekaMagiciteItem>())
        {
            var itemId = m.Item.RowId;
            if (itemId != 0)
                mnemeRows.TryAdd(items.GetRow(itemId).Name.ExtractText(), m.RowId);
        }

        return mnemeRows;
    }

    // ---- Shared helpers ----

    private static unsafe AtkUnitBase* Find(string name) => Service.GameGui.GetAddonByName<AtkUnitBase>(name);

    private static unsafe AtkUnitBase* Ready(string name)
    {
        var a = Find(name);
        return a != null && a->IsVisible && a->IsReady ? a : null;
    }

    private static unsafe int ItemCount(uint itemId)
    {
        var inv = InventoryManager.Instance();
        return inv == null ? 0 : inv->GetInventoryItemCount(itemId);
    }

    /// <summary>How many of an item you carry.</summary>
    public static int Owned(uint itemId) => ItemCount(itemId);

    // Fires a window's callback with int values, or uint where the window expects one.
    private static unsafe void Fire(AtkUnitBase* addon, params object[] args)
    {
        var values = stackalloc AtkValue[args.Length];
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] is uint u)
                values[i].SetUInt(u);
            else
                values[i].SetInt(Convert.ToInt32(args[i]));
        }

        addon->FireCallback((uint)args.Length, values, true);
    }
}
