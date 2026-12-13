using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace Mercury.Windows;

public sealed partial class MainWindow
{
    private void DrawLogosPage()
    {
        MercuryTheme.PageHeader("Logos actions", "Pick what you want; Mercury works out the logograms, then appraises and crafts for you");
        var cfg = this.plugin.Config;
        var wanted = cfg.LogosWanted;
        var scale = ImGuiHelpers.GlobalScale;

        ImGui.SetNextItemWidth(280f * scale);
        using (var combo = ImRaii.Combo("##logosAdd", "Add a Logos action..."))
        {
            if (combo)
            {
                foreach (var action in LogosData.Recipes.Keys.OrderBy(k => k))
                {
                    if (ImGui.Selectable(action))
                    {
                        wanted.Add(action);
                        cfg.Save();
                    }
                }
            }
        }

        // a suggested pair goes in as two neighbours, ahead of an action left over without a partner
        ImGui.SameLine();
        ImGui.SetNextItemWidth(280f * scale);
        using (var combo = ImRaii.Combo("##logosAddPair", "Add a dual action pair..."))
        {
            if (combo)
            {
                foreach (var pair in LogosData.Pairs)
                {
                    if (ImGui.Selectable($"{pair.For}: {pair.First} + {pair.Second}"))
                    {
                        wanted.InsertRange(wanted.Count - (wanted.Count % 2), new[] { pair.First, pair.Second });
                        cfg.LogosPairs = true;
                        cfg.Save();
                    }

                    if (ImGui.IsItemHovered())
                    {
                        var mnemes = (LogosData.RecipesByCost(pair.First).FirstOrDefault()?.Length ?? 0) + (LogosData.RecipesByCost(pair.Second).FirstOrDefault()?.Length ?? 0);
                        ImGui.SetTooltip(pair.Why + (mnemes > 3 ? $"\nTakes {mnemes} mnemes, and the wiki says a synthesis of more than 3 can fail and lose them." : string.Empty));
                    }
                }
            }
        }

        if (wanted.Count == 0)
        {
            MercuryTheme.TextWrapped("Add the Logos actions you want to craft. Add one twice to craft it twice. Picking a dual action pair adds both and ticks crafting in pairs.", MercuryTheme.TextDim);
        }
        else if (ImGui.BeginTable("##logosWanted", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH))
        {
            ImGui.TableSetupColumn("Logos action", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Cheapest recipe", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Logograms", ImGuiTableColumnFlags.WidthFixed, 80f * scale);
            ImGui.TableSetupColumn(string.Empty, ImGuiTableColumnFlags.WidthFixed, 24f * scale);
            ImGui.TableHeadersRow();

            var remove = -1;
            for (var i = 0; i < wanted.Count; i++)
            {
                var recipe = LogosData.RecipesByCost(wanted[i]).FirstOrDefault();
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                MercuryTheme.Text(wanted[i], MercuryTheme.TextPrimary);
                ImGui.TableNextColumn();
                MercuryTheme.TextWrapped(recipe is null ? "No known recipe" : string.Join(" + ", recipe), MercuryTheme.TextDim);
                ImGui.TableNextColumn();
                MercuryTheme.Text(recipe is null ? "-" : $"~{recipe.Sum(LogosData.ExpectedLogograms)}", MercuryTheme.TextPrimary);
                ImGui.TableNextColumn();
                if (ImGui.SmallButton($"x##logosRemove{i}"))
                    remove = i;
            }

            ImGui.EndTable();
            if (remove >= 0)
            {
                wanted.RemoveAt(remove);
                cfg.Save();
            }

            this.DrawLogogramTotals(wanted);
        }

        this.DrawLogosAutomation(wanted);
        this.DrawLogogramSources(wanted);
    }

    // What each logogram can give and where it drops; the ones the list needs are listed first, in amber.
    private void DrawLogogramSources(List<string> wanted)
    {
        var needed = wanted
            .Select(a => LogosData.RecipesByCost(a).FirstOrDefault())
            .Where(r => r is not null)
            .SelectMany(r => r!)
            .Select(m => LogosData.Source(m)?.ItemId ?? 0)
            .ToHashSet();

        MercuryTheme.SectionHeader("Where logograms come from");
        if (!ImGui.BeginTable("##logogramSources", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH))
            return;

        ImGui.TableSetupColumn("Logogram", ImGuiTableColumnFlags.WidthStretch, 0.7f);
        ImGui.TableSetupColumn("Can give", ImGuiTableColumnFlags.WidthStretch, 1f);
        ImGui.TableSetupColumn("Pyros", ImGuiTableColumnFlags.WidthStretch, 1.6f);
        ImGui.TableSetupColumn("Hydatos", ImGuiTableColumnFlags.WidthStretch, 1.6f);
        ImGui.TableHeadersRow();

        foreach (var logogram in LogosData.Logograms.OrderByDescending(l => needed.Contains(l.ItemId)))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            MercuryTheme.TextWrapped(logogram.Name.Replace(" Logogram", string.Empty), needed.Contains(logogram.ItemId) ? MercuryTheme.Amber : MercuryTheme.TextPrimary);
            ImGui.TableNextColumn();
            MercuryTheme.TextWrapped(string.Join(", ", logogram.Mnemes), MercuryTheme.TextDim);
            ImGui.TableNextColumn();
            MercuryTheme.TextWrapped(logogram.Pyros.Length > 0 ? logogram.Pyros : "-", MercuryTheme.TextDim);
            ImGui.TableNextColumn();
            MercuryTheme.TextWrapped(logogram.Hydatos.Length > 0 ? logogram.Hydatos : "-", MercuryTheme.TextDim);
        }

        ImGui.EndTable();
        MercuryTheme.TextWrapped("Logograms your list needs are in amber. Sprites of each weather are on the Monster Map. Drop data from the Eurekan Academy Wiki.", MercuryTheme.TextDim);
    }

    // How many of each logogram the list needs on average, against how many you carry.
    private void DrawLogogramTotals(List<string> wanted)
    {
        var need = new Dictionary<uint, int>();
        foreach (var action in wanted)
        {
            var recipe = LogosData.RecipesByCost(action).FirstOrDefault();
            if (recipe is null)
                continue;
            foreach (var mneme in recipe)
                if (LogosData.Source(mneme) is { } logogram)
                    need[logogram.ItemId] = need.GetValueOrDefault(logogram.ItemId) + logogram.Mnemes.Length;
        }

        MercuryTheme.SectionHeader("Logograms to appraise");
        if (ImGui.BeginTable("##logograms", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH))
        {
            ImGui.TableSetupColumn("Logogram", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Needed", ImGuiTableColumnFlags.WidthFixed, 80f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn("You have", ImGuiTableColumnFlags.WidthFixed, 80f * ImGuiHelpers.GlobalScale);
            ImGui.TableHeadersRow();

            foreach (var logogram in LogosData.Logograms)
            {
                if (!need.TryGetValue(logogram.ItemId, out var n))
                    continue;
                var have = LogosAutomation.Owned(logogram.ItemId);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                MercuryTheme.Text(logogram.Name, MercuryTheme.TextPrimary);
                ImGui.TableNextColumn();
                MercuryTheme.Text($"~{n}", MercuryTheme.TextPrimary);
                ImGui.TableNextColumn();
                MercuryTheme.Text(have.ToString(), have >= n ? MercuryTheme.Green : MercuryTheme.Amber);
            }

            ImGui.EndTable();
        }

        MercuryTheme.TextWrapped("Averages: each logogram gives one of its mnemes at random. Mnemes already in your Logos Manipulator aren't counted.", MercuryTheme.TextDim);
    }

    private void DrawLogosAutomation(List<string> wanted)
    {
        var cfg = this.plugin.Config;
        var auto = this.plugin.Logos;

        MercuryTheme.SectionHeader("Appraise and craft");
        var pairs = cfg.LogosPairs;
        if (ImGui.Checkbox("Craft in pairs as dual actions (needs the level 38 Pyros quest)", ref pairs))
        {
            cfg.LogosPairs = pairs;
            cfg.Save();
        }

        if (auto.Running != LogosAutomation.Job.None)
        {
            if (ImGui.Button("Stop"))
                auto.Stop();
        }
        else
        {
            if (ImGui.Button("Appraise logograms"))
                auto.StartAppraise();
            ImGui.SameLine();
            using (ImRaii.Disabled(wanted.Count == 0))
            {
                if (ImGui.Button("Craft my list"))
                    auto.StartCraft(wanted.ToList(), cfg.LogosPairs);
            }
        }

        if (auto.Status.Length > 0)
            MercuryTheme.TextWrapped(auto.Status, auto.Running != LogosAutomation.Job.None ? MercuryTheme.Amber : MercuryTheme.TextDim);

        MercuryTheme.TextWrapped(
            "Press a button, then talk to Drake (to appraise) or open the Logos Manipulator (to craft). Mercury only clicks through those windows: it never moves you or talks to anyone, and you can press Stop at any time. " +
            "A recipe whose mnemes you don't have is skipped for the next one. Recipes: Eurekan Academy Wiki (CC-BY-SA).",
            MercuryTheme.TextDim);
    }
}
