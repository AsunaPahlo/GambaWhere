using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using GambaWhere.Alerting;

namespace GambaWhere.UI.Components;

/// <summary>Combo box for searching and selecting a world.</summary>
public static class WorldSearchCombo
{
    public static bool Draw(string id, IReadOnlyList<string> worlds, ref string? selected, ref string search)
    {
        using var combo = ImRaii.Combo(id, selected ?? HostNameMatcher.AnyWorld);
        if (!combo)
            return false;

        var changed = false;

        ImGui.SetNextItemWidth(-1f);
        ImGui.InputTextWithHint("##WorldSearchInput", "Search", ref search, 32);

        if (ImGui.Selectable($"{HostNameMatcher.AnyWorld}##AnyWorldOpt", selected == null))
        {
            selected = null;
            changed = true;
        }

        ImGui.Separator();

        var filter = search.Trim();

        foreach (var world in worlds)
        {
            if (filter.Length > 0 && !world.Contains(filter, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!ImGui.Selectable(world, string.Equals(world, selected, StringComparison.OrdinalIgnoreCase)))
                continue;

            selected = world;
            changed = true;
        }

        return changed;
    }
}
