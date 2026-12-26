using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Competitions;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Tests;

/// <summary>Expected values are worked out by hand from the calendar; the dates and day counts are those of a real save (5/9/2028).</summary>
public sealed class TeamStatusTests
{
    static readonly DateOnly Today = new(2028, 9, 5);
    const ulong Club = 0x9000, OtherClub = 0x9100, Nation = 0x8000, OtherNation = 0x8100, Team = 0x7000;

    static PlayerRecord Player(string name, DateOnly? expires = null, byte goalkeeper = 1, DateOnly? born = null) => new()
    {
        Address = 0x1000, VtableRva = 1, CommonName = name,
        CurrentAbility = 120, PotentialAbility = 140, HomeReputation = 0, CurrentReputation = 0, WorldReputation = 0, Height = 180,
        Contract = new ContractInfo(0, 0, expires, null, new ClubInfo(Club, "Club", "Club")),
        DateOfBirth = born, GameDate = Today,
        RawAttributes = new byte[54], AttributeScale = 5, Positions = [goalkeeper, .. new byte[13]], Personality = new byte[8],
    };

    static TeamIssue Only(TeamPlayerFacts facts) => Assert.Single(TeamIssues.Of(facts, Today));

    static PlayerBan Ban(sbyte matches, sbyte fulfilled, short days, DateOnly? start = null) =>
        new(1, -1, 6, start, days, 0, 2, matches, fulfilled);

    static PromiseRecord Promise(int type, DateOnly? deadline) => new(1, type, 0, 0, 0, 0, new(2028, 8, 1), deadline, -1, -1, "");

    [Fact]
    public void Injury_counts_the_days_left_from_the_start_date()
    {
        // 21 August + 37 days = 27 September (22 days away); + 25 more = 22 October (47 days away).
        var issue = Only(new(Player("A")) { Injuries = [new(1, 7, "badly fractured ribs", new(2028, 8, 21), 37, 25)] });
        Assert.Equal(TeamIssueKind.Injury, issue.Kind);
        Assert.Equal("badly fractured ribs", issue.Text);
        Assert.Equal(new DateOnly(2028, 9, 27), issue.Date);
        Assert.Equal((22, 47), (issue.Amount, issue.AmountMax));
    }

    [Fact]
    public void Injury_past_its_shortest_time_has_no_negative_days_and_an_unknown_start_stays_unknown()
    {
        var late = Only(new(Player("A")) { Injuries = [new(1, 7, "knock", new(2028, 8, 26), 5, 13)] });
        // 26 August + 5 days = 31 August; + 13 more = 13 September, 8 days away.
        Assert.Equal((0, 8), (late.Amount, late.AmountMax));
        var unknown = Only(new(Player("A")) { Injuries = [new(1, 7, null, null, 5, 13)] });
        Assert.Null(unknown.Date);
        Assert.Null(unknown.Amount);
        Assert.Null(unknown.AmountMax);
    }

    [Fact]
    public void Match_bans_show_what_is_left_and_served_ones_are_left_out()
    {
        var issue = Only(new(Player("A")) { Bans = [Ban(3, 1, -1), Ban(2, 2, -1)] });
        Assert.Equal((TeamIssueKind.MatchBan, 2, 6), (issue.Kind, issue.Amount, issue.Code));
    }

    [Fact]
    public void Day_bans_are_kept_apart_because_lifting_bans_does_not_remove_them()
    {
        // 1 September + 30 days = 1 October, 26 days away. The second ended on 5 September.
        var issue = Only(new(Player("A")) { Bans = [Ban(0, 0, 30, new(2028, 9, 1)), Ban(0, 0, 4, new(2028, 9, 1))] });
        Assert.Equal((TeamIssueKind.OtherBan, new DateOnly(2028, 10, 1), 26), (issue.Kind, issue.Date!.Value, issue.Amount));
    }

    [Fact]
    public void Only_unhappiness_that_is_still_open_is_listed()
    {
        PlayerUnhappiness Motive(int index, DateOnly? end) => new(index, new(2028, 8, 1), end, -1, -1, 600, 1);
        var issue = Only(new(Player("A")) { Unhappiness = [Motive(0, Today), Motive(1, null)] });
        Assert.Equal((TeamIssueKind.Unhappy, 600), (issue.Kind, issue.Code));
        Assert.Null(issue.Date);
    }

    [Theory]
    [InlineData(7999, true)]
    [InlineData(8000, false)]
    [InlineData(-1, false)]
    public void Condition_below_eighty_percent_is_low(int condition, bool listed) =>
        Assert.Equal(listed, TeamIssues.Of(new TeamPlayerFacts(Player("A")) { Condition = condition }, Today).Any());

    [Fact]
    public void An_injured_player_is_not_listed_again_for_low_condition() =>
        Assert.Equal(TeamIssueKind.Injury, Only(new(Player("A")) { Condition = 7000, Injuries = [new(1, 7, "knock", Today, 5, 1)] }).Kind);

    [Fact]
    public void A_playing_time_promise_carries_the_role_it_names()
    {
        var issue = Only(new(Player("A")) { Promises = [Promise(5, new(2029, 5, 20)) with { Parameter0 = 3 }] });
        Assert.Equal(3, issue.Amount);
        Assert.Null(Only(new(Player("A")) { Promises = [Promise(2, new(2029, 5, 20)) with { Parameter0 = 3 }] }).Amount);
    }

    [Fact]
    public void Contracts_ending_within_twelve_months_are_listed_but_not_those_of_borrowed_players()
    {
        Assert.Equal(new DateOnly(2029, 6, 30), Only(new(Player("A", new(2029, 6, 30)))).Date);
        Assert.Equal(TeamIssueKind.ContractExpiring, Only(new(Player("A", new(2029, 9, 5)))).Kind);
        Assert.Empty(TeamIssues.Of(new TeamPlayerFacts(Player("A", new(2029, 9, 6))), Today));
        Assert.Equal(TeamIssueKind.LoanedIn, Only(new(Player("A", new(2029, 6, 30))) { ParentTeam = Team }).Kind);
    }

    [Fact]
    public void Promises_need_a_name_and_a_deadline_that_has_not_passed()
    {
        var facts = new TeamPlayerFacts(Player("A"))
        {
            // Type 7 is one the game makes itself and nobody has named; the overdue one is over.
            Promises = [Promise(2, new(2029, 5, 20)), Promise(2, new(2028, 9, 4)), Promise(7, new(2028, 12, 1)), Promise(7, new(2028, 8, 6))],
        };
        var report = new TeamStatusReport(Today, [facts], []);
        var issue = Assert.Single(report.Issues);
        Assert.Equal((TeamIssueKind.Promise, "Offer a new contract", new DateOnly(2029, 5, 20)), (issue.Kind, issue.Text, issue.Date!.Value));
        Assert.Equal(1, report.UnnamedPromises);
    }

    [Fact]
    public void Problems_come_in_order_of_urgency_then_date_then_name()
    {
        var issues = TeamIssues.Of(
        [
            new(Player("Zed", new(2029, 6, 30))),
            new(Player("Ann", new(2029, 6, 30))),
            new(Player("Cid")) { LoanTeam = Team },
            new(Player("Bob", new(2029, 1, 31))) { Bans = [Ban(1, 0, -1)] },
            new(Player("Dan")) { Retirement = new(5, new(2029, 7, 1)) },
        ], Today);
        Assert.Equal(["Bob MatchBan", "Bob ContractExpiring", "Ann ContractExpiring", "Zed ContractExpiring", "Dan Retirement", "Cid LoanedOut"],
            issues.Select(i => $"{i.Player.DisplayName} {i.Kind}"));
    }

    static TeamPlayerFacts Trained(string name, ulong nation, ulong club, bool complete = true, ulong loanTeam = 0, byte goalkeeper = 1, DateOnly? born = null, byte period = 1) =>
        new(Player(name, goalkeeper: goalkeeper, born: born))
        {
            LoanTeam = loanTeam,
            Statuses = new([], [new(new ClubInfo(club, null, null), period)], [new(new NationInfo(nation, null, null), period)]) { TrainingComplete = complete },
        };

    static CompetitionRuleVariant Rule(int code, int value, bool? minimum, string condition = "") => new(code, value, minimum, condition);

    [Fact]
    public void Rules_count_the_players_who_play_here()
    {
        TeamPlayerFacts[] squad =
        [
            Trained("A", Nation, Club, goalkeeper: 20),
            Trained("B", Nation, OtherClub, born: new(2009, 1, 1)),
            Trained("C", OtherNation, Club),
            Trained("D", OtherNation, OtherClub),
            Trained("E", Nation, Club, period: 2),
            Trained("F", Nation, Club, loanTeam: Team),
        ];
        var (checks, others) = TeamRuleChecks.Of(
        [
            Rule(0x92, 4, true), Rule(0x09, 3, false), Rule(0x26, 2, true), Rule(0xFD, 3, true), Rule(0x57, 2, true),
            Rule(0x12, 5, false), Rule(0x09, 27, false, "74627770"), Rule(0x26, 4, null),
        ], squad, Club, Nation);
        Assert.Equal([(0x92, 2, 2), (0x09, 5, 2), (0x26, 2, 0), (0xFD, 3, 0), (0x57, 1, 1)], checks.Select(c => (c.Code, c.Count!.Value, c.Gap!.Value)));
        Assert.Equal(1, checks[1].Young);
        Assert.Equal(3, others);
    }

    [Fact]
    public void A_player_who_is_no_longer_there_is_reported_not_shown_as_healthy()
    {
        var world = new TestWorld();
        var squad = new PlayerRepository(world.Memory, world.Profile, TestWorld.ModuleBase).LoadAll();
        var gone = Player("Gone");
        var report = new TeamStatusReader(world.Memory, world.Profile, TestWorld.ModuleBase).Read(0, [.. squad, gone], Today);
        Assert.Equal(["Kobbie Mainoo", "Lamine Yamal"], report.Players.Select(p => p.Player.DisplayName).Order());
        Assert.Same(gone, Assert.Single(report.Unread).Player);
    }

    [Fact]
    public void Homegrown_counts_are_unknown_when_a_training_history_is_incomplete()
    {
        var (checks, _) = TeamRuleChecks.Of([Rule(0x92, 8, true), Rule(0x09, 25, false)],
            [Trained("A", Nation, Club), Trained("B", Nation, Club, complete: false)], Club, Nation);
        Assert.Null(checks[0].Count);
        Assert.Null(checks[0].Gap);
        Assert.Equal((2, 0), (checks[1].Count!.Value, checks[1].Gap!.Value));
    }
}
