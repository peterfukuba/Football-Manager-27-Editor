using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Fm27Editor.Core.Players;

namespace Fm27Editor.App;

public sealed partial class MainWindow
{
    /// <summary>Formats a national squad label for direct call-up selection.</summary>
    internal static string NationalTeamLabel(string? nationName, NationalTeamSquad squad, bool includeCount = true)
    {
        string name = string.IsNullOrWhiteSpace(nationName) ? Loc.S("National team") : nationName;
        string title = squad.AgeLimit is >= 15 and <= 23 ? $"{name} U{squad.AgeLimit}" : name;
        return includeCount ? $"{title} ({squad.Count})" : title;
    }

    internal static IReadOnlyList<(NationalTeamSquad Squad, string Label)> BuildNationalTeamChoices(
        IEnumerable<NationalTeamSquad> teams,
        Func<ulong, string?> resolveNationName,
        string? preferredNationName)
    {
        return teams
            .Select(t => (Squad: t, RawName: resolveNationName(t.NationFootball)))
            .OrderByDescending(x => !string.IsNullOrWhiteSpace(preferredNationName)
                && string.Equals(x.RawName, preferredNationName, StringComparison.OrdinalIgnoreCase))
            .ThenBy(x => x.RawName ?? "", StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(x => x.Squad.AgeLimit is >= 15 and <= 23 ? (int)x.Squad.AgeLimit.Value : 100)
            .ThenBy(x => x.Squad.Team)
            .Select(x => (x.Squad, NationalTeamLabel(x.RawName, x.Squad)))
            .ToArray();
    }

    /// <summary>Direct national call-up / removal alongside FMRTE 27's Swap National Call Up.</summary>
    Control CallUpPanel(PlayerRecord player)
    {
        var panel = new StackPanel { Spacing = 10, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
        var session = backend.Session;
        if (session.Profile.CallUps is null) return panel;

        // Walking every national squad takes a few seconds on the first call; keep it off the UI thread and cache the
        // result in the session reader, so opening this tab never freezes the window.
        IReadOnlyDictionary<ulong, NationalCallUp>? all = null;
        IReadOnlyList<NationalTeamSquad>? teams = null;
        string SquadName(NationalCallUp c)
        {
            string? nationName = session.CareerPlans.Item(c.NationFootball)?.Name;
            var squad = teams?.FirstOrDefault(t => t.Team == c.Team);
            return squad is not null ? NationalTeamLabel(nationName, squad, includeCount: false) : nationName ?? Loc.S("National team");
        }
        string From(PlayerRecord p) => all is null
            ? Loc.S("Reading call-ups…")
            : all.TryGetValue(p.Address, out var c) ? SquadName(c) : Loc.S("None");

        var directCurrent = new TextBlock { Text = From(player), Foreground = UiKit.TextSecondary };
        var teamPick = new Button { Width = 300, HorizontalContentAlignment = HorizontalAlignment.Left, Content = Loc.S("Choose national team…"), IsEnabled = false };
        NationalTeamSquad? selectedTeam = null;
        var callUpBtn = new Button { Content = Loc.S("Call Up"), IsEnabled = false, Classes = { "accent" } };
        var removeBtn = new Button { Content = Loc.S("Remove Call-Up"), IsEnabled = false };

        var fromPlayer = new TextBlock { Text = From(player), Foreground = UiKit.TextSecondary };
        var pick = new Button { Width = 300, HorizontalContentAlignment = HorizontalAlignment.Left, Content = Loc.S("Choose player…") };
        PlayerRecord? other = null;
        var otherFrom = new TextBlock { Text = Loc.S("None"), Foreground = UiKit.TextPrimary, VerticalAlignment = VerticalAlignment.Center };
        var swap = new Button { Content = Loc.S("Swap Call-Up"), IsEnabled = false, Classes = { "accent" } };
        var others = rows.OfType<PlayerRecord>().ToList();
        PlayerRecord? Other() => other;
        void RefreshState()
        {
            string currentText = From(player);
            directCurrent.Text = currentText;
            fromPlayer.Text = currentText;
            otherFrom.Text = Other() is { } o ? From(o) : Loc.S("None");
            teamPick.IsEnabled = teams is not null && teams.Count > 0;
            bool isCalledUp = all is not null && all.ContainsKey(player.Address);
            removeBtn.IsEnabled = isCalledUp;
            callUpBtn.IsEnabled = all is not null && selectedTeam is { } chosenTeam
                && (!all.TryGetValue(player.Address, out var cur) || cur.Team != chosenTeam.Team);
            swap.IsEnabled = all is not null && Other() is { } chosen &&
                (all.ContainsKey(player.Address) || all.ContainsKey(chosen.Address));
        }

        teamPick.Click += async (_, _) =>
        {
            if (teams is null) return;
            var choices = BuildNationalTeamChoices(teams, nf => session.CareerPlans.Item(nf)?.Name, player.NationalityName);
            var chosen = await PickerDialog.Show<NationalTeamSquad>(this, Loc.S("Choose national team"), q => choices
                .Where(c => PickerSearch.Hit(q, c.Label))
                .Select(c => (c.Label, c.Squad))
                .ToList());
            if (chosen is null) return;
            selectedTeam = chosen;
            teamPick.Content = NationalTeamLabel(session.CareerPlans.Item(chosen.NationFootball)?.Name, chosen);
            RefreshState();
        };
        callUpBtn.Click += (_, _) =>
        {
            if (all is null || selectedTeam is not { } targetTeam) return;
            try
            {
                backend.Edits.Execute("Player", player.DisplayName, "Page save", () =>
                {
                    if (all.TryGetValue(player.Address, out var cur) && cur.Team != targetTeam.Team)
                        session.RemoveNationalCallUp(player, cur);
                    session.CallUpToNationalTeam(player, targetTeam);
                });
                session.CallUps.Invalidate();
                string label = NationalTeamLabel(session.CareerPlans.Item(targetTeam.NationFootball)?.Name, targetTeam, includeCount: false);
                status.Text = Loc.F("Called up {0} to {1}. Continue in FM to see updates.", player.DisplayName, label);
                RenderEditor();
            }
            catch (Exception ex) { status.Text = UserMessage.For(ex); }
        };
        removeBtn.Click += (_, _) =>
        {
            if (all is null || !all.TryGetValue(player.Address, out var cur)) return;
            try
            {
                string currentName = SquadName(cur);
                backend.Edits.Execute("Player", player.DisplayName, "Page save", () => session.RemoveNationalCallUp(player, cur));
                session.CallUps.Invalidate();
                status.Text = Loc.F("Removed {0} from {1}. Continue in FM to see updates.", player.DisplayName, currentName);
                RenderEditor();
            }
            catch (Exception ex) { status.Text = UserMessage.For(ex); }
        };

        pick.Click += async (_, _) =>
        {
            var choices = others.Where(p => p.Address != player.Address
                && p.Gender != Fm27Editor.Core.Offsets.Gender.Women && p.Club?.Gender != Fm27Editor.Core.Offsets.Gender.Women)
                .Select(p => new RelationTarget($"{p.DisplayName} ({p.ClubName})", p.Address)).ToList();
            var chosen = await PickerDialog.Show<RelationTarget>(this, Loc.S("Choose player to swap with"), q => choices.Where(t => PickerSearch.Hit(q, t.Label)).Select(t => (t.Label, t)).ToList());
            if (chosen is null) return;
            other = others.FirstOrDefault(p => p.Address == chosen.Address);
            pick.Content = chosen.Label;
            RefreshState();
        };
        swap.Click += (_, _) =>
        {
            if (all is null || Other() is not { } o) return;
            try
            {
                backend.Edits.Execute("Player", player.DisplayName, "Page save", () => session.CallUpWriter.Swap(player, all.GetValueOrDefault(player.Address), o, all.GetValueOrDefault(o.Address)));
                session.CallUps.Invalidate();
                status.Text = Loc.F("Swapped national call-ups of {0} and {1}. Continue in FM to see updates.", player.DisplayName, o.DisplayName);
                RenderEditor();
            }
            catch (Exception ex) { status.Text = UserMessage.For(ex); }
        };

        _ = Task.Run(() => (All: session.CallUps.All(), Teams: session.CallUps.Teams())).ContinueWith(task => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (task.IsFaulted) return;
            all = task.Result.All;
            teams = task.Result.Teams;
            RefreshState();
        }));

        var directBody = Pairs(
            (Loc.S("Player"), new TextBlock { Text = player.DisplayName, FontWeight = FontWeight.SemiBold, Foreground = UiKit.TextPrimary }),
            (Loc.S("Current"), directCurrent),
            (Loc.S("National team"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { teamPick } }));
        directBody.Margin = new Thickness(12, 10);

        panel.Children.Add(UiKit.Card("Direct Call-Up", directBody));
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { callUpBtn, removeBtn } });

        var body = Pairs(
            (Loc.S("Swap"), new TextBlock { Text = player.DisplayName, FontWeight = FontWeight.SemiBold, Foreground = UiKit.TextPrimary }),
            (Loc.S("From"), fromPlayer),
            (Loc.S("With"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { pick } }),
            (Loc.S("From"), otherFrom));
        body.Margin = new Thickness(12, 10);

        panel.Children.Add(UiKit.Card("Swap National Call Up", body));
        panel.Children.Add(swap);
        return panel;
    }
}
