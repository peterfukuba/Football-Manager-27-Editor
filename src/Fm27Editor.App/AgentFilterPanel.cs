using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Fm27Editor.Core.Agents;
using Fm27Editor.Core.Players;

namespace Fm27Editor.App;

/// <summary>Agent pages of Advanced Search: General, Attributes, Relationships.</summary>
internal sealed class AgentFilterPanel : UserControl
{
    const string AllNationalities = "All Nationalities";
    const string AllBaseNations = "All Base Nations";

    static readonly AgentField[] NegotiationFields =
        [AgentField.Patience, AgentField.FeeDemands, AgentField.WillingnessToTout, AgentField.PlayerOwnership];

    static readonly AgentField[] PersonalityFields =
    [
        AgentField.Adaptability, AgentField.Ambition, AgentField.Loyalty, AgentField.Pressure,
        AgentField.Professionalism, AgentField.Sportsmanship, AgentField.Temperament, AgentField.Controversy,
    ];

    readonly IReadOnlyList<AgentRecord> source;
    readonly IReadOnlyDictionary<ulong, string> nationNames;
    readonly DateOnly today;
    readonly Func<AgentRecord, IReadOnlyList<RelationEntry>>? relations;
    readonly Dictionary<string, Control> pages = [];
    readonly List<(AgentField Field, TextBox Min, TextBox Max)> fieldInputs = [];
    readonly List<(ComboBox Kind, TextBox Min, TextBox Max, Border Card)> relationRows = [];
    readonly StackPanel relationStack = new() { Spacing = 8 };

    readonly TextBox nameBox = new() { Watermark = Loc.S("Name or ID"), Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
    readonly ComboBox nationCombo = new() { Width = 320, MinWidth = 320, MaxWidth = 320, Height = 28, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left };
    readonly ComboBox baseNationCombo = new() { Width = 320, MinWidth = 320, MaxWidth = 320, Height = 28, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBox minAge = Num(Loc.S("Min")), maxAge = Num(Loc.S("Max"));
    readonly TextBox minClients = Num(Loc.S("Min")), maxClients = Num(Loc.S("Max"));

    internal TextBox NameBox => nameBox;
    internal ComboBox NationCombo => nationCombo;
    internal ComboBox BaseNationCombo => baseNationCombo;
    internal TextBox MinAgeBox => minAge;
    internal TextBox MaxAgeBox => maxAge;
    internal TextBox MinClientsBox => minClients;
    internal TextBox MaxClientsBox => maxClients;
    internal (TextBox Min, TextBox Max) FieldBoxes(AgentField field) =>
        fieldInputs.First(x => x.Field == field) is var (_, min, max) ? (min, max) : default;
    internal void AddRelationRowForTest(byte relationCode, string min, string max)
    {
        AddRelationRow();
        var (kind, minBox, maxBox, _) = relationRows[^1];
        int idx = -1;
        for (int i = 0; i < RelationCatalog.All.Count; i++)
            if (RelationCatalog.All[i].Code == relationCode) { idx = i; break; }
        kind.SelectedIndex = idx;
        minBox.Text = min;
        maxBox.Text = max;
    }

    public event EventHandler? Changed;

    public AgentFilterPanel(
        IReadOnlyList<AgentRecord> source,
        IReadOnlyDictionary<ulong, string> nationNames,
        DateOnly today,
        Func<AgentRecord, IReadOnlyList<RelationEntry>>? relations = null)
    {
        this.source = source;
        this.nationNames = nationNames;
        this.today = today;
        this.relations = relations;

        nationCombo.ItemsSource = DistinctNations(a => a.NationAddress, AllNationalities);
        nationCombo.SelectedIndex = 0;
        nationCombo.ItemTemplate = TextItem(320);
        nationCombo.SelectionChanged += (_, _) => Raise();

        baseNationCombo.ItemsSource = DistinctNations(a => a.BaseNationAddress, AllBaseNations);
        baseNationCombo.SelectedIndex = 0;
        baseNationCombo.ItemTemplate = TextItem(320);
        baseNationCombo.SelectionChanged += (_, _) => Raise();

        foreach (var box in new[] { nameBox, minAge, maxAge, minClients, maxClients })
            box.TextChanged += (_, _) => Raise();

        pages["General"] = GeneralPage();
        pages["Attributes"] = AttributePage();
        pages["Relationships"] = BuildRelationships();

        Content = new SectionNav(pages.Select(page => (page.Key, page.Value)).ToArray());
    }

    string[] DistinctNations(Func<AgentRecord, ulong> addressOf, string allLabel) =>
        source
            .Select(a =>
            {
                ulong addr = addressOf(a);
                return addr != 0 && nationNames.TryGetValue(addr, out string? name) ? name : null;
            })
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .Prepend(Loc.S(allLabel))
            .ToArray()!;

    static TextBox Num(string watermark) =>
        new() { Watermark = watermark, Width = 62, HorizontalContentAlignment = HorizontalAlignment.Right };

    static FuncDataTemplate<string> TextItem(double width) =>
        new((text, _) => new TextBlock { Text = text, MaxWidth = width - 36, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });

    Control GeneralPage()
    {
        var personal = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(10, 8),
            Children =
            {
                Field("NAME", nameBox),
                Field("NATIONALITY", nationCombo),
                Field("BASE NATION", baseNationCombo),
            }
        };

        var details = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(10, 8),
            Children =
            {
                RangeRow("AGE", minAge, maxAge),
                RangeRow("CLIENTS", minClients, maxClients),
            }
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 10, Margin = new Thickness(14, 10) };
        var leftCard = UiKit.Card("Personal Details", personal);
        var rightCard = UiKit.Card("Details", details);
        leftCard.VerticalAlignment = VerticalAlignment.Top;
        rightCard.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(leftCard, 0);
        Grid.SetColumn(rightCard, 1);
        grid.Children.Add(leftCard);
        grid.Children.Add(rightCard);
        return new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = grid };
    }

    Control AttributePage()
    {
        var cards = new[]
        {
            BuildFieldCard("Agent Attributes", NegotiationFields),
            BuildFieldCard("Personality", PersonalityFields),
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 10, Margin = new Thickness(14, 10) };
        for (int i = 0; i < cards.Length; i++)
        {
            Grid.SetColumn(cards[i], i);
            grid.Children.Add(cards[i]);
        }
        return new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = grid };
    }

    Control BuildFieldCard(string title, AgentField[] fields)
    {
        var rows = new StackPanel { Spacing = 4, Margin = new Thickness(10, 8) };
        foreach (var field in fields)
        {
            var min = Num(Loc.S("Min"));
            var max = Num(Loc.S("Max"));
            fieldInputs.Add((field, min, max));
            min.TextChanged += (_, _) => Raise();
            max.TextChanged += (_, _) => Raise();
            var row = new DockPanel { LastChildFill = true, MinHeight = 30 };
            DockPanel.SetDock(max, Dock.Right); row.Children.Add(max);
            DockPanel.SetDock(min, Dock.Right); row.Children.Add(min);
            row.Children.Add(new TextBlock
            {
                Text = Loc.S(AgentDirectory.Label(field)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            rows.Children.Add(row);
        }
        var card = UiKit.Card(title, rows);
        card.VerticalAlignment = VerticalAlignment.Top;
        return card;
    }

    Control BuildRelationships()
    {
        var add = new Button { Content = Loc.S("Add") };
        add.Click += (_, _) => AddRelationRow();
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(14, 10, 14, 4),
            Children =
            {
                new TextBlock { Text = Loc.S("Add a relation"), Foreground = UiKit.TextMuted, VerticalAlignment = VerticalAlignment.Center },
                add,
            }
        };

        var stack = new StackPanel { Spacing = 10, Margin = new Thickness(14, 4, 14, 10) };
        stack.Children.Add(header);
        stack.Children.Add(relationStack);
        return new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = stack };
    }

    void AddRelationRow()
    {
        var kind = new ComboBox
        {
            ItemsSource = RelationCatalog.All.Select(t => Loc.S(t.Name)).ToArray(),
            SelectedIndex = -1,
            PlaceholderText = Loc.S("Select type..."),
            MaxDropDownHeight = 260,
            Width = 320,
            MinWidth = 320,
            MaxWidth = 320,
            HorizontalAlignment = HorizontalAlignment.Left,
            ItemTemplate = TextItem(320),
        };
        var min = new TextBox { Text = "0", Width = 80, HorizontalContentAlignment = HorizontalAlignment.Right };
        var max = new TextBox { Text = "100", Width = 80, HorizontalContentAlignment = HorizontalAlignment.Right };
        var remove = new Button { Content = Loc.S("Remove"), Width = 80, Padding = new Thickness(0) };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("320,*,80,80,80"), ColumnSpacing = 8 };
        Grid.SetColumn(kind, 0); grid.Children.Add(kind);
        Grid.SetColumn(min, 2); grid.Children.Add(min);
        Grid.SetColumn(max, 3); grid.Children.Add(max);
        Grid.SetColumn(remove, 4); grid.Children.Add(remove);
        var card = new Border
        {
            Background = UiKit.Surface,
            BorderBrush = UiKit.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8),
            Child = grid,
        };
        var entry = (kind, min, max, card);
        relationRows.Add(entry);
        relationStack.Children.Add(card);
        remove.Click += (_, _) =>
        {
            relationRows.Remove(entry);
            relationStack.Children.Remove(card);
            Raise();
        };
        kind.SelectionChanged += (_, _) => Raise();
        min.TextChanged += (_, _) => Raise();
        max.TextChanged += (_, _) => Raise();
        Raise();
    }

    static Control RangeRow(string label, TextBox min, TextBox max) => new StackPanel
    {
        Orientation = Orientation.Horizontal,
        Spacing = 8,
        VerticalAlignment = VerticalAlignment.Center,
        Children =
        {
            new TextBlock { Text = Loc.S(label), TextWrapping = TextWrapping.Wrap, Width = 90, VerticalAlignment = VerticalAlignment.Center },
            min,
            new TextBlock { Text = Loc.S("to"), VerticalAlignment = VerticalAlignment.Center, Foreground = UiKit.TextMuted },
            max
        }
    };

    static TextBlock Label(string text) => new()
    {
        Text = Loc.S(text),
        FontSize = 11,
        FontWeight = FontWeight.SemiBold,
        Foreground = UiKit.TextMuted,
        VerticalAlignment = VerticalAlignment.Center,
    };

    static Control Field(string label, Control input) => new StackPanel { Spacing = 3, Children = { Label(label), input } };

    void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    public int TotalCount => source.Count;

    public AgentSearchCriteria? Criteria()
    {
        var ranges = new Dictionary<AgentField, (int Min, int Max)>();
        foreach (var (field, minBox, maxBox) in fieldInputs)
        {
            if (!TryRange(minBox.Text, maxBox.Text, 1, 20, out int? lo, out int? hi)) return null;
            if (lo is null && hi is null) continue;
            ranges[field] = (lo ?? 1, hi ?? 20);
        }
        if (!TryRange(minAge.Text, maxAge.Text, 0, 120, out int? ageLo, out int? ageHi)) return null;
        if (!TryRange(minClients.Text, maxClients.Text, 0, 4_000, out int? clientsLo, out int? clientsHi)) return null;
        foreach (var (kind, minBox, maxBox, _) in relationRows)
        {
            if (kind.SelectedIndex < 0) continue;
            if (!TryRange(minBox.Text, maxBox.Text, 0, 100, out _, out _)) return null;
        }
        return new AgentSearchCriteria(
            NameContains: string.IsNullOrWhiteSpace(nameBox.Text) ? null : nameBox.Text.Trim(),
            Nationality: nationCombo.SelectedIndex > 0 && nationCombo.SelectedItem is string nation ? nation : null,
            BaseNation: baseNationCombo.SelectedIndex > 0 && baseNationCombo.SelectedItem is string baseNation ? baseNation : null,
            MinAge: ageLo,
            MaxAge: ageHi,
            MinClients: clientsLo,
            MaxClients: clientsHi,
            FieldRanges: ranges);
    }

    IReadOnlyList<(byte Type, int Min, int Max)> RelationCriteria()
    {
        var list = new List<(byte, int, int)>();
        foreach (var (kind, minBox, maxBox, _) in relationRows)
        {
            if (kind.SelectedIndex < 0) continue;
            if (!TryParse(minBox.Text, out int? min) || !TryParse(maxBox.Text, out int? max)) continue;
            int lo = Math.Clamp(min ?? 0, 0, 100), hi = Math.Clamp(max ?? 100, 0, 100);
            list.Add((RelationCatalog.All[kind.SelectedIndex].Code, Math.Min(lo, hi), Math.Max(lo, hi)));
        }
        return list;
    }

    public IReadOnlyList<AgentRecord> Matched()
    {
        var criteria = Criteria();
        if (criteria is null) return [];
        var filtered = AgentSearch.Filter(source, criteria, today, nationNames);
        var relationCriteria = RelationCriteria();
        if (relationCriteria.Count == 0) return filtered;
        return filtered.Where(agent =>
        {
            var entries = relations?.Invoke(agent) ?? [];
            return relationCriteria.All(c => entries.Any(e => e.Type == c.Type && e.Value >= c.Min && e.Value <= c.Max));
        }).ToArray();
    }

    public int FilterCount()
    {
        int count = 0;
        if (!string.IsNullOrWhiteSpace(nameBox.Text)) count++;
        if (nationCombo.SelectedIndex > 0) count++;
        if (baseNationCombo.SelectedIndex > 0) count++;
        foreach (var box in new[] { minAge, maxAge, minClients, maxClients })
            if (!string.IsNullOrWhiteSpace(box.Text)) count++;
        foreach (var (_, min, max) in fieldInputs)
            if (!string.IsNullOrWhiteSpace(min.Text) || !string.IsNullOrWhiteSpace(max.Text)) count++;
        count += relationRows.Count(row => row.Kind.SelectedIndex >= 0);
        return count;
    }

    public string SummaryStatus()
    {
        int count = FilterCount();
        bool hasRelations = relationRows.Any(r => r.Kind.SelectedIndex >= 0);
        if (hasRelations || Criteria() is null)
            return count == 0 ? Loc.S("No filters set") : Loc.F("{0} filter(s) set", count);

        int total = source.Count;
        if (count == 0)
            return total > 0 ? Loc.F("All {0:N0} agents", total) : Loc.S("No filters set");

        int shown = Matched().Count;
        string prefix = Loc.F("{0} filter(s)", count);
        if (total == 0) return prefix;
        return shown < total
            ? $"{prefix} — {Loc.F("{0:N0} of {1:N0} agents shown ({2:N0} hidden)", shown, total, total - shown)}"
            : $"{prefix} — {Loc.F("{0:N0} agents", shown)}";
    }

    public void Clear()
    {
        nameBox.Text = "";
        nationCombo.SelectedIndex = 0;
        baseNationCombo.SelectedIndex = 0;
        foreach (var box in new[] { minAge, maxAge, minClients, maxClients })
            box.Text = "";
        foreach (var (_, min, max) in fieldInputs)
        {
            min.Text = "";
            max.Text = "";
        }
        relationRows.Clear();
        relationStack.Children.Clear();
    }

    static bool TryRange(string? minText, string? maxText, int min, int max, out int? lo, out int? hi)
    {
        lo = hi = null;
        if (!TryParse(minText, out lo) || !TryParse(maxText, out hi)) return false;
        if (lo is { } l && (l < min || l > max)) return false;
        if (hi is { } h && (h < min || h > max)) return false;
        if (lo is { } low && hi is { } high && low > high) return false;
        return true;
    }

    static bool TryParse(string? text, out int? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) return false;
        value = parsed;
        return true;
    }
}
