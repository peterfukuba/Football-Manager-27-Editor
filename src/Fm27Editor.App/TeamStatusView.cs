using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Competitions;
using Fm27Editor.Core.Game;
using Fm27Editor.Core.Players;

namespace Fm27Editor.App;

/// <summary>The words of the Team Status tab, apart from the window so they can be tested.</summary>
internal static class TeamStatusLabels
{
    public const string Heal = "Heal", LiftBans = "Remove bans", RemoveUnhappiness = "Remove unhappiness",
        Renew = "Renew for 4 Years", KeepPlaying = "Prevent retirement", OpenPlayer = "Open Player";

    public static string Issue(TeamIssueKind kind) => Loc.S(kind switch
    {
        TeamIssueKind.Injury => "Injury",
        TeamIssueKind.MatchBan or TeamIssueKind.OtherBan => "Ban",
        TeamIssueKind.Unhappy => "Unhappiness",
        TeamIssueKind.LowCondition => "Low condition",
        TeamIssueKind.ContractExpiring => "Contract ending",
        TeamIssueKind.Retirement => "Retirement",
        TeamIssueKind.Promise => "Promise",
        _ => "On loan",
    });

    /// <summary>The editor's own action that ends the problem, or Open Player when there is none.</summary>
    public static string Fix(TeamIssueKind kind) => kind switch
    {
        TeamIssueKind.Injury or TeamIssueKind.LowCondition => Heal,
        TeamIssueKind.MatchBan => LiftBans,
        TeamIssueKind.Unhappy => RemoveUnhappiness,
        TeamIssueKind.ContractExpiring => Renew,
        TeamIssueKind.Retirement => KeepPlaying,
        _ => OpenPlayer,
    };

    public static string Detail(TeamIssue issue, DateOnly today, Func<ulong, string?> teamName)
    {
        string Team() => teamName(issue.Team) ?? Loc.S("Unknown");
        switch (issue.Kind)
        {
            case TeamIssueKind.Injury:
                string name = string.IsNullOrEmpty(issue.Text) ? Loc.S("Injured") : char.ToUpper(issue.Text[0]) + issue.Text[1..];
                return issue switch
                {
                    { Amount: null } or { AmountMax: null } => name,
                    { AmountMax: 0 } => $"{name}, {Loc.S("due back")}",
                    { Amount: 0 } => $"{name}, {Loc.F("up to {0} days left", issue.AmountMax)}",
                    _ => $"{name}, {Loc.F("{0} to {1} days left", issue.Amount, issue.AmountMax)}",
                };
            case TeamIssueKind.MatchBan:
                return $"{Loc.F("{0} match ban", issue.Amount)}, {BanLabels.ScopeName(issue.Code)}";
            case TeamIssueKind.OtherBan:
                return issue.Amount is { } days ? $"{BanLabels.ScopeName(issue.Code)}, {Loc.F("{0} days left", days)}" : BanLabels.ScopeName(issue.Code);
            case TeamIssueKind.Unhappy: return UnhappinessLabels.Motive((short)issue.Code);
            case TeamIssueKind.LowCondition: return $"{issue.Amount / 100}%";
            case TeamIssueKind.ContractExpiring: return Loc.F("{0} days left", Math.Max(0, issue.Date!.Value.DayNumber - today.DayNumber));
            case TeamIssueKind.Retirement: return Loc.S("Planned retirement");
            case TeamIssueKind.Promise:
                string promise = Loc.S(issue.Text ?? "");
                return issue.Amount is > 0 and { } role && Enum.IsDefined((PlayingTime)role)
                    ? promise.Replace($"'{Loc.S("Playing Time")}'", ContractLabels.Of((PlayingTime)role)) : promise;
            case TeamIssueKind.LoanedIn: return Loc.F("From {0}", Team());
            default: return Loc.F("At {0}", Team());
        }
    }

    public static string RuleState(TeamRuleCheck check)
    {
        if (check.Gap is not { } gap) return Loc.S("Unknown");
        if (gap == 0) return Loc.S("Met");
        return Loc.F(check.IsMinimum ? "{0} short" : "{0} over", gap);
    }
}

public sealed partial class MainWindow
{
    const int FirstMatches = 10;

    sealed record TeamIssueRow(TeamIssue Issue, string Label, string Detail);
    sealed record TeamStatusPage(TeamStatusReport Report, IReadOnlyList<TeamIssueRow> Rows, CompetitionRecord? League, IReadOnlyList<TeamRuleCheck> Checks, int OtherRules);
    sealed record TeamMatchRow(ScheduledMatch Match, bool Home, string Opponent, ulong OpponentClub, string Competition);
    sealed record MatchSchedule(GameSession Session, IReadOnlyList<ScheduledMatch> Matches);

    // One scan finds the matches of every team, so it is kept for the connection and shared by all clubs.
    MatchSchedule? matchSchedule;
    CancellationTokenSource? matchScan;
    string? matchScanNote;
    Action? repaintMatches;
    int teamStatusVersion;

    void ClearTeamStatus()
    {
        matchScan?.Cancel();
        matchScan = null;
        matchSchedule = null;
        matchScanNote = null;
        repaintMatches = null;
        teamStatusVersion++;
    }

    /// <summary>Clubs → Team Status: what needs doing in the squad, the next matches and the league's squad rules.</summary>
    void RenderTeamStatus(GameSession session, ClubEntry club, IReadOnlyList<TeamEntry> orderedTeams, TeamEntry? team)
    {
        if (team is null)
        {
            clubEditorPanel.Children.Add(MutedText(Loc.S("No teams available for this club.")));
            return;
        }
        if (orderedTeams.Count > 1) clubEditorPanel.Children.Add(BuildClubTeamSelector(club, orderedTeams, team.Address));
        if (session.ReadGameDate() is not { } today)
        {
            clubEditorPanel.Children.Add(MutedText(Loc.S("The game date could not be read")));
            return;
        }

        int version = ++teamStatusVersion;
        repaintMatches = null;
        IReadOnlyList<PlayerRecord> squad = [];
        var note = MutedText(Loc.S("Reading…"));
        var registration = new ContentControl();
        bool writable = session.CanWrite;
        var tools = new StackPanel { Spacing = 5, Margin = new Thickness(7) };
        DataGrid grid = null!;
        grid = BuildTeamIssueGrid(() => Load());
        grid.IsVisible = false;

        Button Whole(string text, Func<Task> action, bool enabled) => ToolGrid.ToolButton(text, async () => { await action(); Load(); }, enabled: enabled);
        void ShowTools(IReadOnlyList<TeamIssue> issues)
        {
            bool Has(params TeamIssueKind[] kinds) => writable && issues.Any(i => kinds.Contains(i.Kind));
            tools.Children.Clear();
            // Each opens the squad preview used by the Squads tab; nothing is written before Apply.
            tools.Children.Add(Whole("Heal all", () => ShowSquadPresetAsync(squad, PlayerPreset.Fitness, false, true, false, false), Has(TeamIssueKind.Injury, TeamIssueKind.LowCondition)));
            tools.Children.Add(Whole("Lift bans", () => ShowSquadPresetAsync(squad, PlayerPreset.Fitness, false, false, false, true), Has(TeamIssueKind.MatchBan)));
            tools.Children.Add(Whole("Remove unhappiness", () => ShowSquadPresetAsync(squad, PlayerPreset.Fitness, false, false, true, false), Has(TeamIssueKind.Unhappy)));
            tools.Children.Add(Whole("Prevent retirement", () => ShowSquadPresetAsync(squad, PlayerPreset.Fitness, false, false, false, false, false, true), Has(TeamIssueKind.Retirement)));
            tools.Children.Add(ToolGrid.ToolButton("Refresh", Load));
        }
        ShowTools([]);

        clubEditorPanel.Children.Add(ToolGrid.WithTools(new StackPanel { Spacing = 8, Children = { grid, note } }, UiKit.Card("Whole Team", tools)));
        var lower = new List<(Control, int)>();
        if (new ScheduledMatchReader(session.Memory, session.Profile, session.ModuleBase).IsSupported)
            lower.Add((BuildTeamMatchesCard(session, team.Address, today), 10));
        lower.Add((registration, 4));
        clubEditorPanel.Children.Add(UiKit.TwoColumnMasonry(lower, gap: 14));
        Load();

        async void Load()
        {
            // The page may have been drawn again, or the club changed, while this read ran.
            bool Current() => version == teamStatusVersion;
            try
            {
                var page = await Task.Run(() => ReadTeamStatus(session, club.Address, team.Address, today));
                if (!Current()) return;
                squad = page.Report.Players.Select(p => p.Player).ToArray();
                ToolGrid.SetItems(grid, page.Rows);
                grid.IsVisible = page.Rows.Count > 0;
                note.Text = TeamStatusNote(page.Report, page.Rows.Count);
                note.IsVisible = note.Text.Length > 0;
                ShowTools(page.Report.Issues);
                registration.Content = page.League is null ? null : BuildTeamRegistrationCard(page.League, page.Checks, page.OtherRules);
            }
            catch (Exception ex) { if (Current()) note.Text = UserMessage.For(ex); }
            // The scan keeps every core busy for seconds, so it starts once the squad is on screen.
            if (Current() && repaintMatches is not null && matchSchedule is null && matchScan is null && matchScanNote is null)
                await LoadMatchScheduleAsync(session, today);
        }
    }

    static TeamStatusPage ReadTeamStatus(GameSession session, ulong club, ulong team, DateOnly shownDate)
    {
        var reader = new TeamStatusReader(session.Memory, session.Profile, session.ModuleBase);
        var report = reader.Read(team, session.ReadSquad(team), session.ReadGameDate() ?? shownDate);
        var rows = report.Issues.Select(i => new TeamIssueRow(i, TeamStatusLabels.Issue(i.Kind),
            TeamStatusLabels.Detail(i, report.Today, session.TransferDeals.TeamName))).ToList();
        if (LeagueOf(session, team) is not { } league) return new(report, rows, null, [], 0);
        ulong clubNation = session.Profile.Club?.Nation is null ? 0 : session.NationOfClub(club);
        var (checks, others) = TeamRuleChecks.Of(session.CompetitionSquadRules.ReadVariants(league), report.Players, club, reader.RuleNation(league, clubNation));
        return new(report, rows, league, checks, others);
    }

    static TextBlock MutedText(string text) => new() { Text = text, Foreground = UiKit.TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 2) };

    internal static string TeamStatusNote(TeamStatusReport report, int rows)
    {
        var lines = new List<string>();
        if (rows == 0 && report.Unread.Count == 0 && report.UnnamedPromises == 0) lines.Add(Loc.S("Nothing needs attention"));
        if (report.UnnamedPromises > 0)
        {
            var affected = report.Players.Where(p => p.Promises.Any(x => x.Type is null && x.Deadline >= report.Today));
            lines.Add(Loc.F("{0:N0} unrecognized promise(s) · {1}", report.UnnamedPromises,
                string.Join(", ", affected.Select(p => p.Player.DisplayName))));
        }
        foreach (var group in report.Unread.GroupBy(u => UserMessage.For(u.Error)))
            lines.Add(Loc.F("Not read: {0} ({1})", string.Join(", ", group.Select(u => u.Player.DisplayName)), group.Key));
        return string.Join("\n", lines);
    }

    static CompetitionRecord? LeagueOf(GameSession session, ulong team)
    {
        if (session.Profile.Competition is not { } offsets) return null;
        var pointer = new byte[8];
        return session.Memory.TryRead(team + (ulong)offsets.TeamCompetition, pointer) && BitConverter.ToUInt64(pointer) is var league && league != 0
            ? session.Competitions.Reload(league) : null;
    }

    DataGrid BuildTeamIssueGrid(Action refresh)
    {
        var grid = ToolGrid.Create();
        grid.Columns.Add(ToolGrid.StarText<TeamIssueRow>("Player", r => r.Issue.Player.DisplayName, 1.1, 118, "Player Name", "#F1F5F9", bold: true));
        grid.Columns.Add(ToolGrid.StarText<TeamIssueRow>("Issue", r => r.Label, 0.8, 122, "Issue"));
        grid.Columns.Add(ToolGrid.StarText<TeamIssueRow>("Details", r => r.Detail, 1.8, 150, "Details"));
        grid.Columns.Add(ToolGrid.Text<TeamIssueRow>("Date", r => DateSetting.Format(r.Issue.Date), 92, "Return, expiry or deadline"));
        grid.Columns.Add(ToolGrid.RowButton<TeamIssueRow>(r => TeamStatusLabels.Fix(r.Issue.Kind), r => FixTeamIssue(r.Issue, refresh), 138,
            r => TeamStatusLabels.Fix(r.Issue.Kind) == TeamStatusLabels.OpenPlayer || backend.Session.CanWrite));
        ToolGrid.EnableSort(grid, new Dictionary<string, Func<TeamIssueRow, IComparable?>>
        {
            ["Player"] = r => r.Issue.Player.DisplayName.ToLowerInvariant(),
            ["Issue"] = r => r.Issue.Kind,
            ["Details"] = r => r.Detail.ToLowerInvariant(),
            ["Date"] = r => r.Issue.Date,
        });
        grid.DoubleTapped += (_, e) => { if (UiKit.OnRow(e) && grid.SelectedItem is TeamIssueRow row) OpenPlayerFromSquad(row.Issue.Player); };
        grid.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || grid.SelectedItem is not TeamIssueRow row) return;
            OpenPlayerFromSquad(row.Issue.Player);
            e.Handled = true;
        };
        AttachPlayerContextMenu(grid, item => (item as TeamIssueRow)?.Issue.Player, refresh);
        return grid;
    }

    /// <summary>Runs the row's action as one recorded edit, so Undo and the edit history treat it like the player page's own button.</summary>
    void FixTeamIssue(TeamIssue issue, Action refresh)
    {
        var session = backend.Session;
        string action = TeamStatusLabels.Fix(issue.Kind);
        switch (action)
        {
            case TeamStatusLabels.Heal: Run(p => Wrote(() => session.Heal(p))); break;
            case TeamStatusLabels.LiftBans: Run(p => session.RemoveMatchBans(p) > 0); break;
            case TeamStatusLabels.RemoveUnhappiness: Run(p => session.RemoveUnhappiness(p) > 0); break;
            case TeamStatusLabels.Renew: Run(p => Wrote(() => SquadAdapter.RenewForYears(session, p, 4))); break;
            case TeamStatusLabels.KeepPlaying:
                Run(p =>
                {
                    var writer = new KeepPlayingWriter(session.Memory, session.Profile, session.ModuleBase);
                    if (writer.TryPlan(p) is not { } plan) return false;
                    writer.Apply(plan);
                    return true;
                });
                break;
            default: OpenPlayerFromSquad(issue.Player); break;
        }

        void Run(Func<PlayerRecord, bool> write) => ExecuteGridBulk(action, [issue.Player], write, () =>
        {
            status.Text = Loc.F("{0} applied to {1}. Continue in FM to see updates.", Loc.S(action), issue.Player.DisplayName);
            refresh();
        });
        bool Wrote(Action write)
        {
            long before = backend.Edits.WriteCount;
            write();
            return before < 0 || backend.Edits.WriteCount > before;
        }
    }

    Control BuildTeamRegistrationCard(CompetitionRecord league, IReadOnlyList<TeamRuleCheck> checks, int others)
    {
        var link = UiKit.MetaLinkButton(league.DisplayName);
        link.Click += (_, _) => OpenPlayerCompetition(league.Address);
        var body = new StackPanel();
        if (checks.Count > 0)
        {
            var grid = ToolGrid.Create();
            grid.CanUserSortColumns = false;
            grid.BorderThickness = new Thickness(0);
            grid.Columns.Add(ToolGrid.StarText<TeamRuleCheck>("Rule", c => CompetitionScreen.RuleLabel(c.Code, c.IsMinimum), 1, 130, "Rule"));
            grid.Columns.Add(ToolGrid.Number<TeamRuleCheck>("Limit", c => c.Limit.ToString(Inv), 50, "Limit"));
            grid.Columns.Add(ToolGrid.Number<TeamRuleCheck>("Squad", c => c.Count?.ToString(Inv) ?? "", 74, "Players at the club, without those out on loan"));
            grid.Columns.Add(ToolGrid.Number<TeamRuleCheck>("≤ 21", c => c.Count is null ? "" : c.Young.ToString(Inv), 46, "Of these, aged 21 or under"));
            grid.Columns.Add(ToolGrid.Text<TeamRuleCheck>("Status", TeamStatusLabels.RuleState, 84, "Status"));
            grid.ItemsSource = checks;
            body.Children.Add(grid);
        }
        if (others > 0) body.Children.Add(MutedText(Loc.F("{0} more rule(s) on the competition page", others)));
        else if (checks.Count == 0) body.Children.Add(MutedText(Loc.S("No squad rules found for this competition")));
        return UiKit.Card("Squad Registration", body, rightHeader: link);
    }

    Control BuildTeamMatchesCard(GameSession session, ulong team, DateOnly today)
    {
        var body = new StackPanel();
        bool all = false;
        repaintMatches = Paint;
        Paint();
        return UiKit.Card("Upcoming Matches", body);

        void Paint()
        {
            body.Children.Clear();
            if (matchScan is { } scan)
            {
                var cancel = new Button { Content = Loc.S("Cancel") };
                cancel.Click += (_, _) => scan.Cancel();
                body.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 3, MinHeight = 3 });
                body.Children.Add(Footer(MutedText(Loc.S("Scanning upcoming matches…")), cancel));
                return;
            }
            var load = new Button { Content = Loc.S(matchSchedule is null ? "Load matches" : "Refresh") };
            load.Click += (_, _) => _ = LoadMatchScheduleAsync(session, session.ReadGameDate() ?? today);
            if (matchSchedule is not { } schedule || !ReferenceEquals(schedule.Session, session))
            {
                body.Children.Add(Footer(MutedText(matchScanNote ?? ""), load));
                return;
            }
            var from = session.ReadGameDate() ?? today;
            var matches = schedule.Matches.Where(m => m.Date >= from && (m.HomeTeam == team || m.AwayTeam == team)).ToArray();
            if (matches.Length > 0) body.Children.Add(BuildTeamMatchGrid(TeamMatchRows(session, team, all ? matches : matches.Take(FirstMatches))));
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (matches.Length > FirstMatches && !all)
            {
                var more = new Button { Content = Loc.F("Show all {0}", matches.Length) };
                more.Click += (_, _) => { all = true; Paint(); };
                actions.Children.Add(more);
            }
            actions.Children.Add(load);
            body.Children.Add(Footer(MutedText(matches.Length == 0 ? Loc.S("No upcoming matches found") : ""), actions));
        }

        static Control Footer(Control text, Control action)
        {
            var row = UiKit.ActionRow(text, action);
            row.Margin = new Thickness(8, 6);
            text.VerticalAlignment = VerticalAlignment.Center;
            return row;
        }
    }

    static IReadOnlyList<TeamMatchRow> TeamMatchRows(GameSession session, ulong team, IEnumerable<ScheduledMatch> matches)
    {
        var deals = session.TransferDeals;
        var competitions = new Dictionary<ulong, string>();
        return matches.Select(m =>
        {
            bool home = m.HomeTeam == team;
            ulong opponent = deals.ClubOf(home ? m.AwayTeam : m.HomeTeam);
            if (!competitions.TryGetValue(m.Competition, out var competition))
                competitions[m.Competition] = competition = m.Competition == 0 ? Loc.S("Unknown") : session.Competitions.Reload(m.Competition)?.DisplayName ?? Loc.S("Unknown");
            return new TeamMatchRow(m, home, deals.ClubName(opponent) ?? Loc.S("Unknown"), opponent, competition);
        }).ToArray();
    }

    DataGrid BuildTeamMatchGrid(IReadOnlyList<TeamMatchRow> matches)
    {
        var grid = ToolGrid.Create();
        grid.CanUserSortColumns = false;
        grid.BorderThickness = new Thickness(0);
        grid.Columns.Add(ToolGrid.Text<TeamMatchRow>("Date", r => DateSetting.Format(r.Match.Date), 92, "Date"));
        grid.Columns.Add(ToolGrid.Link<TeamMatchRow>("Opponent", r => r.Opponent, r => { if (r.OpponentClub != 0) _ = OpenPlayerClubAsync(r.OpponentClub); }, 1.2, 110, "Opponent"));
        grid.Columns.Add(ToolGrid.Text<TeamMatchRow>("Venue", r => r.Home ? Loc.T("Home", "Sân nhà") : Loc.T("Away", "Sân khách"), 82, "Venue"));
        grid.Columns.Add(ToolGrid.Link<TeamMatchRow>("Competition", r => r.Competition, r => { if (r.Match.Competition != 0) OpenPlayerCompetition(r.Match.Competition); }, 1.2, 110, "Competition"));
        grid.ItemsSource = matches;
        return grid;
    }

    async Task LoadMatchScheduleAsync(GameSession session, DateOnly today)
    {
        if (matchScan is not null) return;
        var scan = matchScan = new CancellationTokenSource();
        matchScanNote = null;
        repaintMatches?.Invoke();
        MatchSchedule? found = null;
        string? note = null;
        try
        {
            found = new(session, await Task.Run(() =>
                new ScheduledMatchReader(session.Memory, session.Profile, session.ModuleBase).ReadUpcoming(today, scan.Token)));
        }
        catch (OperationCanceledException) { note = Loc.S("Scan cancelled"); }
        catch (Exception ex) { note = UserMessage.For(ex); }
        // A reconnect clears the field; what an older scan found belongs to a save that is no longer loaded.
        if (ReferenceEquals(matchScan, scan))
        {
            matchScan = null;
            matchSchedule = found ?? matchSchedule;
            matchScanNote = note;
            repaintMatches?.Invoke();
            if (note is not null) status.Text = note;
        }
        scan.Dispose();
    }
}
