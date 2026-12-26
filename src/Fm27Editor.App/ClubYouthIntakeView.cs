using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Game;
using Fm27Editor.Core.Nations;
using Fm27Editor.Core.Players;

namespace Fm27Editor.App;

/// <summary>Staged youth-intake edits for one club: snapshots read from the game plus changed values.</summary>
sealed class YouthIntakeDraft
{
    public Dictionary<ulong, YouthCandidate> Snapshots { get; set; } = [];
    public Dictionary<(ulong Address, string Field), int> Staged { get; } = [];
    public Dictionary<ulong, DateOnly> StagedDates { get; } = [];
    public Dictionary<ulong, ulong> StagedNationalities { get; } = [];
    public HashSet<(ulong Address, string Field)> Invalid { get; } = [];
    public int Count => Staged.Count + StagedDates.Count + StagedNationalities.Count;
    public int InvalidCount => Invalid.Count;
    public bool HasChanges => Count > 0 && Invalid.Count == 0;

    /// <summary>Fresh candidates replace snapshots without staged edits; staged rows keep their baseline for stale checks.</summary>
    public void Absorb(IEnumerable<YouthCandidate> fresh)
    {
        var stagedAddresses = new HashSet<ulong>(Staged.Keys.Select(k => k.Address)
            .Concat(StagedDates.Keys)
            .Concat(StagedNationalities.Keys));
        var next = new Dictionary<ulong, YouthCandidate>();
        foreach (var c in fresh)
            next[c.Address] = stagedAddresses.Contains(c.Address) && Snapshots.TryGetValue(c.Address, out var old) ? old : c;
        Snapshots = next;
    }

    public void StagePatch(YouthCandidate snapshot, YouthCandidatePatch patch)
    {
        ulong addr = snapshot.Address;
        void SetInt(string field, int value, int baseline)
        {
            var key = (addr, field);
            Invalid.Remove(key);
            if (value == baseline) Staged.Remove(key);
            else Staged[key] = value;
        }

        if (patch.CurrentAbility is { } ca) SetInt("CA", ca, snapshot.CurrentAbility);
        if (patch.PotentialAbility is { } pa) SetInt("PA", pa, snapshot.PotentialAbility);
        if (patch.Height is { } h) SetInt("Height", h, snapshot.Height);
        if (patch.DateOfBirth is { } dob)
        {
            Invalid.Remove((addr, "DOB"));
            if (dob == snapshot.DateOfBirth) StagedDates.Remove(addr);
            else StagedDates[addr] = dob;
        }
        if (patch.NationalityAddress is { } nat && nat != 0)
        {
            if (nat == snapshot.NationalityAddress) StagedNationalities.Remove(addr);
            else StagedNationalities[addr] = nat;
        }
        if (patch.Attributes is not null)
        {
            foreach (var (attr, val) in patch.Attributes)
                SetInt($"attr:{attr}", val, snapshot.Attribute(attr));
        }
        if (patch.Positions is not null)
        {
            foreach (var (pos, val) in patch.Positions)
                SetInt($"pos:{pos}", val, snapshot.Position(pos));
        }
    }
}

public sealed partial class MainWindow
{
    readonly Dictionary<ulong, YouthIntakeDraft> youthIntakeDrafts = [];

    static int YouthValue(YouthCandidate c, string field) =>
        field switch
        {
            "CA" => c.CurrentAbility,
            "PA" => c.PotentialAbility,
            "Height" => c.Height,
            _ when field.StartsWith("attr:", StringComparison.Ordinal) =>
                c.Attribute(Enum.Parse<PlayerAttribute>(field[5..])),
            _ => c.Position(Enum.Parse<PlayerPosition>(field[4..])),
        };

    static (int Min, int Max) YouthBounds(string field) =>
        field switch
        {
            "CA" or "PA" => (1, 200),
            "Height" => (100, 250),
            _ => (1, 20),
        };

    static void ApplyYouthField(YouthCandidateWriter writer, YouthCandidate snapshot, string field, int value)
    {
        if (field == "CA") writer.SetCurrentAbility(snapshot, value);
        else if (field == "PA") writer.SetPotentialAbility(snapshot, value);
        else if (field == "Height") writer.SetHeight(snapshot, value);
        else if (field.StartsWith("attr:", StringComparison.Ordinal))
            writer.SetAttribute(snapshot, Enum.Parse<PlayerAttribute>(field[5..]), value);
        else writer.SetPosition(snapshot, Enum.Parse<PlayerPosition>(field[4..]), value);
    }

    static string YouthPositionLabel(PlayerPosition p) => p.ToString();

    string YouthWindowSuffix(ClubEntry club)
    {
        // The game-read window takes precedence when it is ever found in memory; until then the nation's
        // usual window from the intake guide stands in, always labelled as usual, never as game data.
        string? nation = null;
        try
        {
            ulong nationAddress = backend.Session.NationOfClub(club.Address);
            nation = nationCatalogue?.FirstOrDefault(n => n.Address == nationAddress)?.DisplayName;
        }
        catch { }
        var usual = YouthIntakeWindows.UsualFor(nation);
        return usual is null ? "" : Loc.F(" · usually {0}", YouthIntakeWindows.FormatUsual(usual));
    }

    async void RenderClubYouthIntake(GameSession session, ClubEntry club)
    {
        var version = clubRenderGeneration;
        var section = selectedClubSection;
        try
        {
        IReadOnlyList<YouthCandidate> candidates = [];
        DateOnly? today = null;
        try
        {
            var result = await Task.Run(() =>
            {
                var list = session.YouthCandidates.ReadForClub(club.Address);
                return (List: list, Date: session.ReadGameDate());
            });
            candidates = result.List;
            today = result.Date;
        }
        catch (Exception ex) { if (version == clubRenderGeneration && clubsActive) status.Text = UserMessage.For(ex); return; }
        if (version != clubRenderGeneration || !clubsActive || selectedClub?.Address != club.Address || selectedClubSection != section) return;

        foreach (var c in candidates) c.GameDate = today;
        if (!youthIntakeDrafts.TryGetValue(club.Address, out var draft))
            youthIntakeDrafts[club.Address] = draft = new();
        draft.Absorb(candidates);

        string suffix = YouthWindowSuffix(club);
        clubEditorPanel.Children.Add(new TextBlock
        {
            Text = Loc.F(candidates.Count == 1 ? "Youth Intake · {0} candidate{1}" : "Youth Intake · {0} candidates{1}", candidates.Count, suffix),
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            FontSize = 13.5,
            Foreground = Brush("#F1F5F9"),
            Margin = new Thickness(4, 0, 0, 10),
        });

        if (session.Profile.YouthCandidates is null)
        {
            clubEditorPanel.Children.Add(YouthLine(Loc.S("Youth intake is not available for this game build.")));
            return;
        }
        if (candidates.Count == 0)
        {
            clubEditorPanel.Children.Add(YouthLine(Loc.F("No youth candidates.{0}", suffix)));
            var futureBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(4, 10, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var openAcademyBtn = new Button { Content = Loc.S("Wonderkid Academy"), Padding = new Thickness(10, 5) };
            openAcademyBtn.Click += (_, _) => OpenGameplayTools();
            futureBar.Children.Add(openAcademyBtn);
            futureBar.Children.Add(new TextBlock { Text = Loc.S("Open Wonderkid Academy to configure future youth intakes."), Foreground = Brush("#94A3B8"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
            clubEditorPanel.Children.Add(futureBar);
            return;
        }

        var key = (club.Address, section);
        int selected = clubListSelectedRow.TryGetValue(key, out int saved) ? Math.Clamp(saved, 0, candidates.Count - 1) : 0;
        clubListSelectedRow[key] = selected;
        var detail = new Border { Margin = new Thickness(0, 8, 0, 0) };
        var grid = BuildYouthIntakeGrid(candidates);
        grid.SelectionMode = Avalonia.Controls.DataGridSelectionMode.Extended;
        grid.MaxHeight = 29 * 12 + 30;
        grid.SelectionChanged += (_, _) =>
        {
            if (grid.SelectedItem is not YouthCandidate c) return;
            clubListSelectedRow[key] = candidates.ToList().IndexOf(c);
            detail.Child = BuildYouthIntakeDetail(club, draft, c);
        };
        clubEditorPanel.Children.Add(BuildYouthIntakePresetsCard(club, draft, candidates, grid, () =>
        {
            if (grid.SelectedItem is YouthCandidate current)
                detail.Child = BuildYouthIntakeDetail(club, draft, current);
            UpdateClubStatusFromDraft();
        }));
        clubEditorPanel.Children.Add(grid);
        clubEditorPanel.Children.Add(detail);
        grid.SelectedItem = candidates[selected];
        detail.Child = BuildYouthIntakeDetail(club, draft, candidates[selected]);
        }
        catch (Exception ex)
        {
            Fm27Editor.Core.Diagnostics.FlightRecorder.Current?.Log("error", "render youth intake: " + ex);
            if (version == clubRenderGeneration && clubsActive) status.Text = UserMessage.For(ex);
        }
    }

    Control BuildYouthIntakePresetsCard(
        ClubEntry club,
        YouthIntakeDraft draft,
        IReadOnlyList<YouthCandidate> candidates,
        Avalonia.Controls.DataGrid grid,
        Action refreshAfterStage)
    {
        IReadOnlyList<YouthCandidate> TargetCandidates(bool batchDefaultAll)
        {
            var picked = grid.SelectedItems?.OfType<YouthCandidate>().ToList() ?? [];
            if (batchDefaultAll && picked.Count <= 1) return candidates;
            if (picked.Count > 0) return picked;
            return grid.SelectedItem is YouthCandidate single ? [single] : [];
        }

        TextBox SmallNum(string value, int width = 48) => new()
        {
            Text = value, Width = width, MinWidth = 0, Height = 24, MinHeight = 24, Padding = new Thickness(5, 0),
            FontSize = 12.5, HorizontalContentAlignment = HorizontalAlignment.Right, VerticalContentAlignment = VerticalAlignment.Center,
        };

        var goldenBtn = new Button { Content = Loc.S("Golden Generation"), Padding = new Thickness(9, 4) };
        var caBox = SmallNum("135");
        var paBox = SmallNum("185");
        goldenBtn.Click += (_, _) =>
        {
            var targets = TargetCandidates(batchDefaultAll: true);
            if (targets.Count == 0) { status.Text = Loc.S("Select at least one candidate row first."); return; }
            int tCa = int.TryParse(caBox.Text, out int cVal) ? Math.Clamp(cVal, 1, 200) : 135;
            int tPa = int.TryParse(paBox.Text, out int pVal) ? Math.Clamp(pVal, 1, 200) : 185;
            var patches = YouthIntakePresets.GoldenGeneration(targets, tCa, tPa, spread: 5);
            foreach (var c in targets)
            {
                var snap = draft.Snapshots.GetValueOrDefault(c.Address, c);
                draft.StagePatch(snap, patches[c.Address]);
            }
            refreshAfterStage();
            status.Text = Loc.F("Staged preset changes for {0} candidate(s). Save changes to apply.", targets.Count);
        };

        var tieredBtn = new Button { Content = Loc.S("Tiered Potential"), Padding = new Thickness(9, 4) };
        tieredBtn.Click += (_, _) =>
        {
            var targets = TargetCandidates(batchDefaultAll: true);
            if (targets.Count == 0) { status.Text = Loc.S("Select at least one candidate row first."); return; }
            var patches = YouthIntakePresets.TieredPotential(targets);
            foreach (var c in targets)
            {
                var snap = draft.Snapshots.GetValueOrDefault(c.Address, c);
                draft.StagePatch(snap, patches[c.Address]);
            }
            refreshAfterStage();
            status.Text = Loc.F("Staged preset changes for {0} candidate(s). Save changes to apply.", targets.Count);
        };

        var bulkCaBox = SmallNum("+5", 42);
        var bulkPaBox = SmallNum("+10", 44);
        var bulkBtn = new Button { Content = Loc.S("Adjust CA/PA"), Padding = new Thickness(9, 4) };
        bulkBtn.Click += (_, _) =>
        {
            var targets = TargetCandidates(batchDefaultAll: true);
            if (targets.Count == 0) { status.Text = Loc.S("Select at least one candidate row first."); return; }
            int dCa = int.TryParse(bulkCaBox.Text?.Trim(), out int cd) ? cd : 0;
            int dPa = int.TryParse(bulkPaBox.Text?.Trim(), out int pd) ? pd : 0;
            var patches = YouthIntakePresets.BulkAdjustAbility(targets, dCa, dPa);
            foreach (var c in targets)
            {
                var snap = draft.Snapshots.GetValueOrDefault(c.Address, c);
                draft.StagePatch(snap, patches[c.Address]);
            }
            refreshAfterStage();
            status.Text = Loc.F("Staged preset changes for {0} candidate(s). Save changes to apply.", targets.Count);
        };

        var legends = PlayerLegends.All.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var legendBox = new ComboBox
        {
            ItemsSource = legends.Select(l => $"{l.Name} ({l.CurrentAbility}/{l.PotentialAbility})").ToList(),
            PlaceholderText = Loc.S("Legend archetype..."),
            SelectedIndex = -1,
            MinWidth = 210,
            Height = 26,
            FontSize = 12.5,
        };
        var legendBtn = new Button { Content = Loc.S("Legend Archetype"), Padding = new Thickness(9, 4) };
        legendBtn.Click += (_, _) =>
        {
            if (legendBox.SelectedIndex < 0 || legendBox.SelectedIndex >= legends.Count)
            {
                status.Text = Loc.S("Select a Legend archetype first.");
                return;
            }
            var targets = TargetCandidates(batchDefaultAll: false);
            if (targets.Count == 0) { status.Text = Loc.S("Select at least one candidate row first."); return; }
            var legend = legends[legendBox.SelectedIndex];
            ulong? natAddr = string.IsNullOrWhiteSpace(legend.Nationality)
                ? null
                : NationCatalogueForPicker().FirstOrDefault(n =>
                    string.Equals(n.Name, legend.Nationality, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n.ShortName, legend.Nationality, StringComparison.OrdinalIgnoreCase))?.Address;
            foreach (var c in targets)
            {
                var snap = draft.Snapshots.GetValueOrDefault(c.Address, c);
                var patch = YouthIntakePresets.ApplyLegendArchetype(snap, legend,
                    targetCa: Math.Min(snap.CurrentAbility < 90 ? 115 : snap.CurrentAbility, legend.CurrentAbility),
                    targetPa: legend.PotentialAbility,
                    nationAddress: natAddr);
                draft.StagePatch(snap, patch);
            }
            refreshAfterStage();
            status.Text = Loc.F("Staged preset changes for {0} candidate(s). Save changes to apply.", targets.Count);
        };

        var academyBtn = new Button { Content = Loc.S("Wonderkid Academy"), Padding = new Thickness(9, 4) };
        academyBtn.Click += (_, _) => OpenGameplayTools();

        var row1 = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 6, VerticalAlignment = VerticalAlignment.Center };
        row1.Children.Add(goldenBtn);
        row1.Children.Add(new TextBlock { Text = Loc.S("Target CA"), Foreground = Brush("#94A3B8"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        row1.Children.Add(caBox);
        row1.Children.Add(new TextBlock { Text = Loc.S("Target PA"), Foreground = Brush("#94A3B8"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        row1.Children.Add(paBox);
        row1.Children.Add(tieredBtn);
        row1.Children.Add(new TextBlock { Text = "CA/PA", Foreground = Brush("#94A3B8"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        row1.Children.Add(bulkCaBox);
        row1.Children.Add(bulkPaBox);
        row1.Children.Add(bulkBtn);

        var row2 = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 6, VerticalAlignment = VerticalAlignment.Center };
        row2.Children.Add(legendBox);
        row2.Children.Add(legendBtn);
        row2.Children.Add(academyBtn);

        var body = new StackPanel { Spacing = 6, Margin = new Thickness(0, 2, 0, 2), Children = { row1, row2 } };
        var card = UiKit.Card(Loc.S("Intake Presets"), body);
        card.Margin = new Thickness(0, 0, 0, 8);
        return card;
    }

    /// <summary>The candidate list in the editor's own table (same look as Squads), one row per candidate.</summary>
    static Avalonia.Controls.DataGrid BuildYouthIntakeGrid(IReadOnlyList<YouthCandidate> candidates)
    {
        var grid = ToolGrid.Create();
        grid.Columns.Add(ToolGrid.StarText<YouthCandidate>("Name", c => c.DisplayName, 1.4, 125, "Name", "#F1F5F9", bold: true));
        grid.Columns.Add(ToolGrid.StarText<YouthCandidate>("Position", c => c.PositionSummary, 0.85, 82, "Positions rated 15 or more"));
        grid.Columns.Add(ToolGrid.Number<YouthCandidate>("Age", c => c.Age?.ToString(Inv) ?? "", 56, "Age"));
        grid.Columns.Add(ToolGrid.Number<YouthCandidate>("Born", c => c.DateOfBirth is { } d ? DateSetting.Format(d) : "", 86, "Date of birth"));
        grid.Columns.Add(ToolGrid.StarText<YouthCandidate>("Nationality", c => c.NationalityName ?? "", 0.9, 85, "Nationality"));
        grid.Columns.Add(ToolGrid.StarText<YouthCandidate>("City", c => c.CityOfBirthName ?? "", 0.95, 90, "City of birth"));
        grid.Columns.Add(ToolGrid.Number<YouthCandidate>("Ht.", c => c.Height.ToString(Inv), 56, "Height (cm)"));
        grid.Columns.Add(ToolGrid.Number<YouthCandidate>("Left", c => c.Attribute(PlayerAttribute.LeftFoot).ToString(Inv), 54, "Left foot"));
        grid.Columns.Add(ToolGrid.Number<YouthCandidate>("Right", c => c.Attribute(PlayerAttribute.RightFoot).ToString(Inv), 60, "Right foot"));
        grid.Columns.Add(ToolGrid.Number<YouthCandidate>("CA", c => c.CurrentAbility.ToString(Inv), 48, "Current Ability"));
        grid.Columns.Add(ToolGrid.Number<YouthCandidate>("PA", c => c.PotentialAbility.ToString(Inv), 48, "Potential Ability"));
        ToolGrid.SetItems(grid, candidates.ToList());
        return grid;
    }

    /// <summary>
    /// One candidate's attributes in the player Information page's look: the same cards, zebra rows, labels and coloured
    /// 1-20 rating boxes (<see cref="AttributeCard"/>, <see cref="AttributeRow"/>, <see cref="RatingBox"/>), Technical and
    /// Goalkeeping behind the same Tec./GK switch, then Mental, Physical with Hidden, and Ability.
    /// </summary>
    Control BuildYouthIntakeDetail(ClubEntry club, YouthIntakeDraft draft, YouthCandidate candidate)
    {
        var snapshot = draft.Snapshots.GetValueOrDefault(candidate.Address, candidate);

        int Current(string field) => draft.Staged.TryGetValue((snapshot.Address, field), out int staged) ? staged : YouthValue(snapshot, field);
        void Stage(string field, int v)
        {
            var key = (snapshot.Address, field);
            draft.Invalid.Remove(key);
            if (v == YouthValue(snapshot, field)) draft.Staged.Remove(key);
            else draft.Staged[key] = v;
            UpdateClubStatusFromDraft();
        }

        Control Rating(string label, string field)
        {
            var (min, max) = YouthBounds(field);
            return AttributeRow(label, RatingBox(Current(field), min, max, v => Stage(field, v), () => Current(field)));
        }

        // CA, PA and height are not 1-20 ratings: a plain number box, checked against the field's range.
        Control Number(string label, string field)
        {
            var (min, max) = YouthBounds(field);
            var key = (snapshot.Address, field);
            var box = new TextBox
            {
                Text = draft.Invalid.Contains(key) ? "" : Current(field).ToString(Inv), Width = 56, MinWidth = 0, Height = 20, MinHeight = 20,
                Padding = new Thickness(4, 0), FontSize = 13, FontWeight = Avalonia.Media.FontWeight.SemiBold,
                HorizontalContentAlignment = HorizontalAlignment.Right, VerticalContentAlignment = VerticalAlignment.Center,
            };
            box.TextChanged += (_, _) =>
            {
                if (int.TryParse(box.Text, out int v) && v >= min && v <= max) Stage(field, v);
                else { draft.Invalid.Add(key); draft.Staged.Remove(key); UpdateClubStatusFromDraft(); }
            };
            return AttributeRow(label, box);
        }

        string Label(PlayerAttribute a) => Loc.Attribute(PlayerFields.All.First(f => f.Id == a.ToString()).Label);
        Control Group(string title, AttributeGroup group, Control? header = null) =>
            AttributeCard(title, Enum.GetValues<PlayerAttribute>().Where(a => PlayerAttributeInfo.GroupOf(a) == group)
                .Select(a => Rating(Label(a), $"attr:{a}")), header);

        // Technical / Goalkeeping switch, as on the player page; a goalkeeper candidate opens on Goalkeeping.
        var picker = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var technical = new Button { Content = Loc.S("Tec."), Padding = new Thickness(7, 0), MinHeight = 20, Height = 20, FontSize = 12 };
        var goalkeeping = new Button { Content = Loc.S("GK"), Padding = new Thickness(7, 0), MinHeight = 20, Height = 20, FontSize = 12 };
        var firstColumn = new ContentControl { HorizontalAlignment = HorizontalAlignment.Stretch };
        void Select(bool keeper)
        {
            technical.Classes.Set("accent", !keeper);
            goalkeeping.Classes.Set("accent", keeper);
            if (picker.Parent is Panel oldParent) oldParent.Children.Remove(picker);
            firstColumn.Content = keeper ? Group("Goalkeeping", AttributeGroup.Goalkeeping, picker) : Group("Technical", AttributeGroup.Technical, picker);
        }
        technical.Click += (_, _) => Select(false);
        goalkeeping.Click += (_, _) => Select(true);
        picker.Children.Add(technical); picker.Children.Add(goalkeeping);
        Select(Current($"pos:{PlayerPosition.Goalkeeper}") >= 15);

        DateOnly? currentDob = draft.StagedDates.TryGetValue(snapshot.Address, out var stagedDob)
            ? stagedDob : snapshot.DateOfBirth;
        var dobKey = (snapshot.Address, "DOB");
        var dobBox = new TextBox
        {
            Text = currentDob is { } d ? DateSetting.Format(d) : "",
            Watermark = DateSetting.Hint,
            Width = 104,
            MinWidth = 0,
            Height = 22,
            MinHeight = 22,
            Padding = new Thickness(5, 0),
            FontSize = 12.5,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        dobBox.TextChanged += (_, _) =>
        {
            string raw = dobBox.Text?.Trim() ?? "";
            if (DateSetting.TryParse(raw, out var parsed) && parsed.Year is >= 1800 and <= 2300 && snapshot.DateOfBirth is not null)
            {
                draft.Invalid.Remove(dobKey);
                if (parsed == snapshot.DateOfBirth) draft.StagedDates.Remove(snapshot.Address);
                else draft.StagedDates[snapshot.Address] = parsed;
            }
            else if (snapshot.DateOfBirth is null && string.IsNullOrEmpty(raw))
            {
                draft.Invalid.Remove(dobKey);
                draft.StagedDates.Remove(snapshot.Address);
            }
            else
            {
                draft.Invalid.Add(dobKey);
                draft.StagedDates.Remove(snapshot.Address);
            }
            UpdateClubStatusFromDraft();
        };

        var nations = NationCatalogueForPicker();
        ulong currentNation = draft.StagedNationalities.TryGetValue(snapshot.Address, out var stagedNat)
            ? stagedNat : snapshot.NationalityAddress;
        int natIdx = -1;
        for (int i = 0; i < nations.Count; i++)
        {
            if (nations[i].Address == currentNation) { natIdx = i; break; }
        }
        var natCombo = new ComboBox
        {
            ItemsSource = nations.Select(n => n.DisplayName).ToList(),
            SelectedIndex = natIdx,
            Width = 132,
            Height = 24,
            FontSize = 12.5,
        };
        natCombo.SelectionChanged += (_, _) =>
        {
            if (natCombo.SelectedIndex < 0 || natCombo.SelectedIndex >= nations.Count) return;
            ulong chosen = nations[natCombo.SelectedIndex].Address;
            if (chosen == snapshot.NationalityAddress) draft.StagedNationalities.Remove(snapshot.Address);
            else draft.StagedNationalities[snapshot.Address] = chosen;
            UpdateClubStatusFromDraft();
        };

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*"), ColumnSpacing = 6 };
        Control[] parts =
        [
            firstColumn,
            Group("Mental", AttributeGroup.Mental),
            new StackPanel { Spacing = 8, Children = { Group("Physical", AttributeGroup.Physical), Group("Hidden", AttributeGroup.Hidden) } },
            AttributeCard("Ability",
            [
                Number(Loc.S("Current Ability"), "CA"),
                Number(Loc.S("Potential Ability"), "PA"),
                Number(Loc.S("Height"), "Height"),
                AttributeRow(Loc.S("Date of birth"), dobBox),
                AttributeRow(Loc.S("Nationality"), natCombo),
            ]),
        ];
        for (int i = 0; i < parts.Length; i++) { Grid.SetColumn(parts[i], i); columns.Children.Add(parts[i]); }

        var positions = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 14, LineSpacing = 2, Margin = new Thickness(4, 2) };
        foreach (var p in Enum.GetValues<PlayerPosition>())
        {
            var field = $"pos:{p}";
            var (min, max) = YouthBounds(field);
            var row = AttributeRow(Loc.S(PositionLabels.Short(p)), RatingBox(Current(field), min, max, v => Stage(field, v), () => Current(field)));
            row.Width = 74;
            positions.Children.Add(row);
        }

        return new StackPanel { Spacing = 8, Children = { columns, UiKit.Card("Positions", positions) } };
    }

    static TextBlock YouthLine(string text) => new()
    {
        Text = text,
        Foreground = Brush("#94A3B8"),
        FontSize = 13,
        Margin = new Thickness(4, 12, 0, 0),
    };

    /// <summary>Writes the staged youth edits as one history group; returns how many values were written.</summary>
    int SaveYouthIntake(GameSession session, ClubEntry club)
    {
        if (!youthIntakeDrafts.TryGetValue(club.Address, out var draft)) return 0;
        if (draft.InvalidCount > 0) throw new FormatException(Loc.S("Fix invalid youth intake values before saving"));
        if (draft.Count == 0) return 0;
        var writer = session.YouthCandidateWriter;
        int saved = 0;
        using (backend.Edits.Group("Club", club.DisplayName, "Youth intake save"))
        {
            foreach (var ((address, field), value) in draft.Staged.ToArray())
            {
                if (!draft.Snapshots.TryGetValue(address, out var snapshot)) continue;
                backend.Edits.Execute(() => ApplyYouthField(writer, snapshot, field, value));
                saved++;
            }
            foreach (var (address, dob) in draft.StagedDates.ToArray())
            {
                if (!draft.Snapshots.TryGetValue(address, out var snapshot)) continue;
                backend.Edits.Execute(() => writer.SetDateOfBirth(snapshot, dob));
                saved++;
            }
            foreach (var (address, nation) in draft.StagedNationalities.ToArray())
            {
                if (!draft.Snapshots.TryGetValue(address, out var snapshot)) continue;
                backend.Edits.Execute(() => writer.SetNationality(snapshot, nation));
                saved++;
            }
        }
        var fresh = session.YouthCandidates.ReadForClub(club.Address);
        draft.Snapshots = fresh.ToDictionary(c => c.Address);
        draft.Staged.Clear();
        draft.StagedDates.Clear();
        draft.StagedNationalities.Clear();
        return saved;
    }
}
