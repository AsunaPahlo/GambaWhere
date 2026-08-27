using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using GambaWhere.Alerting;
using GambaWhere.API;
using GambaWhere.Config;
using GambaWhere.GameData;
using GambaWhere.UI.Components;
using GambaWhere.Utility;

namespace GambaWhere.UI.Tabs;

/// <summary>Settings tab for configuring event alert rules with game, data centre, and venue filters.</summary>
public class AlertsTab
{
    private readonly Configuration _config;
    private readonly GambaWhereClient _client;
    private readonly IDataManager _dataManager;

    private volatile string[] _venueOptions = Array.Empty<string>();
    private volatile bool _isFetchingVenues;
    private bool _venuesFetched;

    private int? _pendingRowRemovalIndex;

    private string _hostFirstName = string.Empty;
    private string _hostLastName = string.Empty;
    private string? _hostWorld;
    private string _hostWorldSearch = string.Empty;
    private string _hostError = string.Empty;

    public AlertsTab(Configuration config, GambaWhereClient client, IDataManager dataManager)
    {
        _config = config;
        _client = client;
        _dataManager = dataManager;
    }

    public void Draw()
    {
        if (!_venuesFetched)
            FetchVenues();

        FlushPendingRowRemoval();

        using (ImRaii.PushColor(ImGuiCol.Text, ThemeColours.AccentText(_config.SecondaryColour)))
        {
            ImGui.TextWrapped("Get notified when an event matches your criteria.");
            ImGui.TextWrapped("Multiple selections in a field act as OR; fields combine as AND.");
            ImGui.TextWrapped("To be alerted when a host goes live, right-click them in game or in chat and choose \"Add to Gamba Where Alerts\".");
        }
        ImGui.Separator();
        ImGuiHelpers.ScaledDummy(4f);

        if (ImGuiComponents.IconButton("##AddAlert", FontAwesomeIcon.Plus))
        {
            _config.Alerts.Add(new AlertRule());
            _config.Save();
        }
        ImGui.SameLine();
        ImGui.TextDisabled("Add alert");

        ImGuiHelpers.ScaledDummy(6f);

        if (_config.Alerts.Count == 0)
        {
            ImGui.TextDisabled("No alerts configured. Click + Add alert above to create one.");
            return;
        }

        for (var i = 0; i < _config.Alerts.Count; i++)
            DrawRule(_config.Alerts[i], i);
    }

    private void DrawRule(AlertRule rule, int index)
    {
        using var id = ImRaii.PushId(index);

        var cardTopScreen = ImGui.GetCursorScreenPos();
        var availWidth = ImGui.GetContentRegionAvail().X;

        var drawList = ImGui.GetWindowDrawList();
        drawList.ChannelsSplit(2);
        drawList.ChannelsSetCurrent(1);

        var hPad = 12f * ImGuiHelpers.GlobalScale;

        try
        {
            ImGuiHelpers.ScaledDummy(6f);

            using var indent = ImRaii.PushIndent(hPad, scaled: false);

            var enabled = rule.Enabled;
            if (ImGui.Checkbox("##Enabled", ref enabled))
            {
                rule.Enabled = enabled;
                _config.Save();
            }
            ImGui.SameLine();

            var btn = 26f * ImGuiHelpers.GlobalScale;
            var nameWidth = Math.Max(ImGui.GetContentRegionAvail().X - btn - ImGui.GetStyle().ItemSpacing.X - hPad, 120f);
            ImGui.SetNextItemWidth(nameWidth);
            var name = rule.Name;
            if (ImGui.InputTextWithHint("##Name", "Alert name", ref name, 128))
                rule.Name = name;
            if (ImGui.IsItemDeactivatedAfterEdit())
                _config.Save();

            ImGui.SameLine();
            if (ImGuiComponents.IconButton("##Delete", FontAwesomeIcon.TrashAlt))
                _pendingRowRemovalIndex = index;

            if (rule.IsInert)
            {
                using (ImRaii.PushColor(ImGuiCol.Text, new Vector4(1f, 0.7f, 0.4f, 1f)))
                    ImGui.TextWrapped("(no criteria, will not fire)");
            }

            ImGuiHelpers.ScaledDummy(4f);

            var labelOffset = CalcLabelOffset();
            DrawFilterRow("Games", labelOffset, "##Games", GambaEventsTab.KnownGameTypes, rule.GameTypes);
            DrawFilterRow("Data Centres", labelOffset, "##DCs", GambaEventsTab.KnownDataCentres, rule.DataCentres);
            DrawFilterRow("Venues", labelOffset, "##Venues", _venueOptions, rule.VenueNames);
            DrawHostsRow(rule, labelOffset);

            ImGuiHelpers.ScaledDummy(6f);
        }
        finally
        {
            drawList.ChannelsSetCurrent(0);
            drawList.AddRectFilled(
                cardTopScreen,
                new Vector2(cardTopScreen.X + availWidth, ImGui.GetCursorScreenPos().Y),
                ImGui.GetColorU32(ThemeColours.CardBackground(_config.PrimaryColour)),
                4f * ImGuiHelpers.GlobalScale);
            drawList.ChannelsMerge();
        }

        ImGuiHelpers.ScaledDummy(6f);
    }

    private void DrawFilterRow(string label, float labelOffset, string id, IReadOnlyList<string> options, HashSet<string> selected)
    {
        ImGui.TextColored(ThemeColours.AccentText(_config.SecondaryColour), label);
        ImGui.SameLine(labelOffset);
        var prevCount = selected.Count;
        ImGui.SetNextItemWidth(240 * ImGuiHelpers.GlobalScale);
        MultiSelectCombo.Draw(id, "Any", options, selected);
        if (selected.Count != prevCount)
            _config.Save();
    }

    private void DrawHostsRow(AlertRule rule, float labelOffset)
    {
        ImGui.TextColored(ThemeColours.AccentText(_config.SecondaryColour), "Hosts");
        ImGui.SameLine(labelOffset);

        if (ImGui.Button($"{HostPreview(rule)}##HostsButton", new Vector2(240f * ImGuiHelpers.GlobalScale, 0f)))
        {
            ResetHostForm();
            ImGui.OpenPopup("##HostsPopup");
        }

        using var popup = ImRaii.Popup("##HostsPopup");
        if (!popup)
            return;

        DrawWatchedHosts(rule);
        ImGui.Separator();
        DrawAddHostForm(rule);
        ImGui.TextDisabled("Tip: right-click a player in game or in chat and choose \"Add to Gamba Where Alerts\".");
    }

    private void DrawWatchedHosts(AlertRule rule)
    {
        if (rule.HostNames.Count == 0)
        {
            ImGui.TextDisabled("No hosts watched.");
            return;
        }

        string? pendingRemoval = null;

        foreach (var entry in rule.HostNames)
        {
            using var entryId = ImRaii.PushId(entry);

            if (ImGuiComponents.IconButton("##RemoveHost", FontAwesomeIcon.TrashAlt))
                pendingRemoval = entry;

            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(HostNameMatcher.DisplayText(entry));
        }

        if (pendingRemoval == null)
            return;

        rule.HostNames.Remove(pendingRemoval);
        _config.Save();
    }

    private void DrawAddHostForm(AlertRule rule)
    {
        var fieldWidth = 150f * ImGuiHelpers.GlobalScale;

        ImGui.SetNextItemWidth(fieldWidth);
        ImGui.InputTextWithHint("##HostFirstName", "First name", ref _hostFirstName, 15);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(fieldWidth);
        ImGui.InputTextWithHint("##HostLastName", "Last name", ref _hostLastName, 15);

        ImGui.SetNextItemWidth(fieldWidth);
        WorldSearchCombo.Draw("##HostWorld", WorldList.Public(_dataManager), ref _hostWorld, ref _hostWorldSearch);
        ImGui.SameLine();
        if (ImGui.Button("Add##AddHost"))
            AddHost(rule);

        if (_hostError.Length > 0)
        {
            using (ImRaii.PushColor(ImGuiCol.Text, new Vector4(1f, 0.7f, 0.4f, 1f)))
                ImGui.TextWrapped(_hostError);
        }
    }

    private void AddHost(AlertRule rule)
    {
        _hostError = string.Empty;

        var firstName = _hostFirstName.Trim();
        var lastName = _hostLastName.Trim();

        if (firstName.Length == 0 || lastName.Length == 0)
        {
            _hostError = "Enter both a first and last name.";
            return;
        }

        if (!IsValidNamePart(firstName) || !IsValidNamePart(lastName))
        {
            _hostError = "Names may only contain letters, apostrophes and hyphens.";
            return;
        }

        var entry = HostNameMatcher.BuildEntry(firstName, lastName, _hostWorld);
        var key = HostNameMatcher.MatchKey(entry);

        foreach (var existing in rule.HostNames)
        {
            if (!string.Equals(HostNameMatcher.MatchKey(existing), key, StringComparison.Ordinal))
                continue;

            _hostError = "That host is already watched.";
            return;
        }

        rule.HostNames.Add(entry);
        _config.Save();

        _hostFirstName = string.Empty;
        _hostLastName = string.Empty;
        _hostWorld = null;
        _hostWorldSearch = string.Empty;
    }

    private void ResetHostForm()
    {
        _hostFirstName = string.Empty;
        _hostLastName = string.Empty;
        _hostWorld = null;
        _hostWorldSearch = string.Empty;
        _hostError = string.Empty;
    }

    private static bool IsValidNamePart(string text)
    {
        foreach (var ch in text)
        {
            if (!char.IsLetter(ch) && ch != '\'' && ch != '-')
                return false;
        }

        return true;
    }

    private static string HostPreview(AlertRule rule)
    {
        if (rule.HostNames.Count == 0)
            return "Any";

        if (rule.HostNames.Count > 1)
            return $"{rule.HostNames.Count} selected";

        HostNameMatcher.ParseEntry(rule.HostNames.First(), out var name, out _);
        return name;
    }

    private static float CalcLabelOffset()
    {
        var labels = new[] { "Games", "Data Centres", "Venues", "Hosts" };
        var max = 0f;
        foreach (var label in labels)
        {
            var w = ImGui.CalcTextSize(label).X;
            if (w > max) max = w;
        }
        return max + 16f * ImGuiHelpers.GlobalScale;
    }

    private void FlushPendingRowRemoval()
    {
        if (_pendingRowRemovalIndex is not { } index)
            return;
        _pendingRowRemovalIndex = null;
        if (index >= 0 && index < _config.Alerts.Count)
        {
            _config.Alerts.RemoveAt(index);
            _config.Save();
        }
    }

    private void FetchVenues()
    {
        if (_isFetchingVenues)
            return;
        _isFetchingVenues = true;
        _venuesFetched = true;
        _ = Task.Run(async () =>
        {
            var venues = await _client.GetVenuesAsync();
            _venueOptions = venues;
            _isFetchingVenues = false;
        });
    }
}
