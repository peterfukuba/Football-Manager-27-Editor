using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Fm27Editor.Core.Agents;
using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Nations;
using Fm27Editor.Core.Staff;

namespace Fm27Editor.App;

/// <summary>List of the Coach, Club, Nation or Agent matches produced by Advanced Search; double-click or Open jumps to its tab.</summary>
internal sealed class SearchResultsWindow : Window
{
    sealed record StaffRow(StaffRecord Record, string Name, string Age, string Club, string Job, string BestRole, string Nationality, string Ca, string Pa);
    sealed record ClubRow(ClubEntry Record, string Name, string Id);
    sealed record NationRow(NationRecord Record, string Name, string ShortName, string Id);
    sealed record AgentResultRow(AgentRecord Record, string Name, string Age, string Nationality, string BaseNation, string Clients, string Patience, string FeeDemands, string WillingnessToTout, string PlayerOwnership, string Id);

    readonly DataGrid grid;
    readonly Action<StaffRecord>? onOpenStaff;
    readonly Action<ClubEntry>? onOpenClub;
    readonly Action<NationRecord>? onOpenNation;
    readonly Action<AgentRecord>? onOpenAgent;

    internal DataGrid ResultsGrid => grid;
    public string StatusMessage { get; } = "";

    public SearchResultsWindow(string scope, IReadOnlyList<StaffRecord> staff, IReadOnlyList<ClubEntry> clubs, DateOnly? gameDate,
        int? totalCount = null, string? filterNote = null, IReadOnlyList<NationRecord>? nations = null,
        Action<StaffRecord>? onOpenStaff = null, Action<ClubEntry>? onOpenClub = null, Action<NationRecord>? onOpenNation = null,
        IReadOnlyList<AgentRecord>? agents = null, Action<AgentRecord>? onOpenAgent = null, IReadOnlyDictionary<ulong, string>? nationNames = null)
    {
        this.onOpenStaff = onOpenStaff;
        this.onOpenClub = onOpenClub;
        this.onOpenNation = onOpenNation;
        this.onOpenAgent = onOpenAgent;
        int shown = scope switch
        {
            "Coach" => staff.Count,
            "Nation" => nations?.Count ?? 0,
            "Agent" => agents?.Count ?? 0,
            _ => clubs.Count,
        };
        string noun = Loc.S(scope switch
        {
            "Coach" => "staff",
            "Nation" => "nations",
            "Agent" => "agents",
            _ => "clubs",
        });
        Title = Loc.F("Advanced Search Results - {0:N0} {1}", shown, noun);
        if (totalCount is { } total && shown < total)
        {
            string note = string.IsNullOrEmpty(filterNote) ? "" : $", {Loc.S(filterNote)}";
            StatusMessage = Loc.F("{0:N0} of {1:N0} {2} shown ({3:N0} hidden{4})", shown, total, noun, total - shown, note);
        }
        Width = 940;
        Height = 600;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = UiKit.WindowBg;
        FontSize = 13;
        Foreground = UiKit.TextPrimary;

        grid = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            SelectionMode = DataGridSelectionMode.Single,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            CanUserReorderColumns = false,
            CanUserResizeColumns = true,
            RowBackground = UiKit.Surface,
        };

        DateOnly today = gameDate ?? DateOnly.FromDateTime(DateTime.Today);
        if (scope == "Coach")
        {
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Name"), Binding = new Avalonia.Data.Binding(nameof(StaffRow.Name)), Width = new DataGridLength(200) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Age"), Binding = new Avalonia.Data.Binding(nameof(StaffRow.Age)), Width = new DataGridLength(64) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Club"), Binding = new Avalonia.Data.Binding(nameof(StaffRow.Club)), Width = new DataGridLength(200) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Job"), Binding = new Avalonia.Data.Binding(nameof(StaffRow.Job)), Width = new DataGridLength(145) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Best Role"), Binding = new Avalonia.Data.Binding(nameof(StaffRow.BestRole)), Width = new DataGridLength(175) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Nationality"), Binding = new Avalonia.Data.Binding(nameof(StaffRow.Nationality)), Width = new DataGridLength(140) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("CA"), Binding = new Avalonia.Data.Binding(nameof(StaffRow.Ca)), Width = new DataGridLength(64) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("PA"), Binding = new Avalonia.Data.Binding(nameof(StaffRow.Pa)), Width = new DataGridLength(64) });
            grid.ItemsSource = staff.Select(s => new StaffRow(
                s,
                s.DisplayName,
                s.DateOfBirth is { } born ? (today.Year - born.Year - (born.AddYears(today.Year - born.Year) > today ? 1 : 0)).ToString() : "",
                s.Club?.DisplayName ?? "",
                Loc.S(StaffLabels.Job(s.JobCode)),
                StaffBestRole.Format(s, Loc.S),
                s.Nationality?.DisplayName ?? "",
                s.CurrentAbility.ToString(),
                s.PotentialAbility.ToString())).ToArray();
        }
        else if (scope == "Nation")
        {
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Name"), Binding = new Avalonia.Data.Binding(nameof(NationRow.Name)), Width = new DataGridLength(320) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Short Name"), Binding = new Avalonia.Data.Binding(nameof(NationRow.ShortName)), Width = new DataGridLength(160) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("ID"), Binding = new Avalonia.Data.Binding(nameof(NationRow.Id)), Width = new DataGridLength(100) });
            grid.ItemsSource = (nations ?? []).Select(n => new NationRow(n, n.DisplayName, n.ShortName ?? "", n.Id?.ToString() ?? "")).ToArray();
        }
        else if (scope == "Agent")
        {
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Name"), Binding = new Avalonia.Data.Binding(nameof(AgentResultRow.Name)), Width = new DataGridLength(190) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Age"), Binding = new Avalonia.Data.Binding(nameof(AgentResultRow.Age)), Width = new DataGridLength(54) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Nationality"), Binding = new Avalonia.Data.Binding(nameof(AgentResultRow.Nationality)), Width = new DataGridLength(120) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Base Nation"), Binding = new Avalonia.Data.Binding(nameof(AgentResultRow.BaseNation)), Width = new DataGridLength(120) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Clients"), Binding = new Avalonia.Data.Binding(nameof(AgentResultRow.Clients)), Width = new DataGridLength(70) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Patience"), Binding = new Avalonia.Data.Binding(nameof(AgentResultRow.Patience)), Width = new DataGridLength(82) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Fee Demands"), Binding = new Avalonia.Data.Binding(nameof(AgentResultRow.FeeDemands)), Width = new DataGridLength(96) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Willingness to Tout"), Binding = new Avalonia.Data.Binding(nameof(AgentResultRow.WillingnessToTout)), Width = new DataGridLength(110) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Player Ownership"), Binding = new Avalonia.Data.Binding(nameof(AgentResultRow.PlayerOwnership)), Width = new DataGridLength(110) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("ID"), Binding = new Avalonia.Data.Binding(nameof(AgentResultRow.Id)), Width = new DataGridLength(90) });
            grid.ItemsSource = (agents ?? []).Select(a => new AgentResultRow(
                a,
                a.DisplayName,
                AgentSearch.AgeOn(a, today)?.ToString() ?? "",
                a.NationAddress != 0 && nationNames is not null && nationNames.TryGetValue(a.NationAddress, out string? nat) ? nat : "",
                a.BaseNationAddress != 0 && nationNames is not null && nationNames.TryGetValue(a.BaseNationAddress, out string? baseNat) ? baseNat : "",
                a.ClientCount.ToString(),
                a.Patience.ToString(),
                a.FeeDemands.ToString(),
                a.WillingnessToTout.ToString(),
                a.PlayerOwnership.ToString(),
                a.UniqueId.ToString())).ToArray();
        }
        else
        {
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Club"), Binding = new Avalonia.Data.Binding(nameof(ClubRow.Name)), Width = new DataGridLength(400) });
            grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("ID"), Binding = new Avalonia.Data.Binding(nameof(ClubRow.Id)), Width = new DataGridLength(100) });
            grid.ItemsSource = clubs.Select(c => new ClubRow(c, c.DisplayName, c.Id?.ToString() ?? "")).ToArray();
        }

        var open = new Button { Content = Loc.S("Open"), MinWidth = 80, IsEnabled = false, Classes = { "accent" } };
        var close = new Button { Content = Loc.S("Close"), MinWidth = 80 };
        open.Click += (_, _) => TryOpenSelected();
        close.Click += (_, _) => Close();
        grid.SelectionChanged += (_, _) => open.IsEnabled = grid.SelectedItem is not null;
        grid.DoubleTapped += (_, e) => { if (UiKit.OnRow(e)) TryOpenSelected(); };
        grid.KeyDown += (_, e) => { if (e.Key == Key.Enter) { TryOpenSelected(); e.Handled = true; } };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { open, close } };
        var bottomDock = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(actions, Dock.Right);
        bottomDock.Children.Add(actions);
        bottomDock.Children.Add(new TextBlock
        {
            Text = StatusMessage,
            Foreground = UiKit.TextMuted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        });
        var bottom = new Border
        {
            Background = UiKit.SurfaceHeader,
            BorderBrush = UiKit.BorderSubtle,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(14, 10),
            Child = bottomDock
        };

        var root = new DockPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(grid);
        Content = root;
    }

    internal bool TryOpenSelected()
    {
        switch (grid.SelectedItem)
        {
            case StaffRow s when onOpenStaff is not null:
                onOpenStaff(s.Record);
                return true;
            case ClubRow c when onOpenClub is not null:
                onOpenClub(c.Record);
                return true;
            case NationRow n when onOpenNation is not null:
                onOpenNation(n.Record);
                return true;
            case AgentResultRow a when onOpenAgent is not null:
                onOpenAgent(a.Record);
                return true;
            default:
                return false;
        }
    }
}
