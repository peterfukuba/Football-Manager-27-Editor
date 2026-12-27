using Fm27Editor.App;
using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Players;
using Fm27Editor.Core.Settings;

namespace Fm27Editor.App.Tests;

public sealed class TeamStatusLabelsTests : IDisposable
{
    public void Dispose() => LanguageSetting.Set(AppLanguage.English);

    static readonly DateOnly Today = new(2028, 9, 5);

    static PlayerRecord Player() => new()
    {
        Address = 1, VtableRva = 1, CommonName = "Micky van de Ven", CurrentAbility = 150, PotentialAbility = 160,
        HomeReputation = 0, CurrentReputation = 0, WorldReputation = 0, Height = 193,
        RawAttributes = new byte[54], AttributeScale = 5, Positions = new byte[14], Personality = new byte[8],
    };

    static string Detail(TeamIssue issue) => TeamStatusLabels.Detail(issue, Today, team => team == 7 ? "Leeds United" : null);

    static TeamIssue Injury(int? min, int? max) => new(Player(), TeamIssueKind.Injury, null, min, max, 7, "badly fractured ribs");

    [Fact]
    public void Unknown_promises_never_show_an_all_clear_message()
    {
        var p = new PromiseRecord(1, 7, 0, 0, 0, 0, Today, Today.AddDays(2), -1, -1, "");
        var report = new TeamStatusReport(Today, [new(Player()) { Promises = [p] }], []);
        var note = MainWindow.TeamStatusNote(report, 0);
        Assert.Contains("Micky van de Ven", note);
        Assert.DoesNotContain(Loc.S("Nothing needs attention"), note);
        Assert.Contains("1", note);
    }

    [Fact]
    public void Details_say_how_long_and_where()
    {
        Assert.Equal("Badly fractured ribs, 22 to 47 days left", Detail(Injury(22, 47)));
        Assert.Equal("Badly fractured ribs, up to 3 days left", Detail(Injury(0, 3)));
        Assert.Equal("Badly fractured ribs, due back", Detail(Injury(0, 0)));
        Assert.Equal("Badly fractured ribs", Detail(Injury(null, null)));
        Assert.Equal("Injured", Detail(Injury(null, null) with { Text = null }));
        Assert.Equal("2 match ban, Domestic League", Detail(new(Player(), TeamIssueKind.MatchBan, null, 2, Code: 6)));
        Assert.Equal("Global Ban, 26 days left", Detail(new(Player(), TeamIssueKind.OtherBan, new(2028, 10, 1), 26, Code: 25)));
        Assert.Equal("Global Ban", Detail(new(Player(), TeamIssueKind.OtherBan, Code: 25)));
        Assert.Equal("74%", Detail(new(Player(), TeamIssueKind.LowCondition, Amount: 7431)));
        // 5 September 2028 to 30 June 2029 is 298 days.
        Assert.Equal("298 days left", Detail(new(Player(), TeamIssueKind.ContractExpiring, new(2029, 6, 30))));
        Assert.Equal("At Leeds United", Detail(new(Player(), TeamIssueKind.LoanedOut, Team: 7)));
        // Playing time 3 is Regular Starter in the contract list; a code outside it leaves the text as it is.
        TeamIssue Promise(int role) => new(Player(), TeamIssueKind.Promise, new(2029, 5, 20), role, Code: 5, Text: "Increase agreed playing time to 'Playing Time'");
        Assert.Equal("Increase agreed playing time to Regular Starter", Detail(Promise(3)));
        Assert.Equal("Increase agreed playing time to 'Playing Time'", Detail(Promise(200)));
        Assert.Equal("From Unknown", Detail(new(Player(), TeamIssueKind.LoanedIn, Team: 8)));
    }

    [Fact]
    public void Details_are_translated()
    {
        LanguageSetting.Set(AppLanguage.Vietnamese);
        Assert.Equal("Badly fractured ribs, còn 22–47 ngày", Detail(Injury(22, 47)));
        Assert.Equal("Tình trạng đội", ClubFieldInfo.SectionTitle(ClubSection.TeamStatus));
        foreach (var kind in Enum.GetValues<TeamIssueKind>())
        {
            string vietnamese = TeamStatusLabels.Issue(kind), action = TeamStatusLabels.Fix(kind);
            Assert.True(Loc.VietnameseTable.ContainsKey(action), action);
            LanguageSetting.Set(AppLanguage.English);
            Assert.NotEqual(TeamStatusLabels.Issue(kind), vietnamese);
            LanguageSetting.Set(AppLanguage.Vietnamese);
        }
    }

    [Fact]
    public void Every_promise_type_is_translated_and_keeps_its_placeholder()
    {
        LanguageSetting.Set(AppLanguage.Vietnamese);
        foreach (var type in PromiseTypes.All)
        {
            Assert.True(Loc.VietnameseTable.ContainsKey(type.Text), type.Text);
            if (type.Parameter == PromiseParameter.PlayingTime) Assert.Contains($"'{Loc.S("Playing Time")}'", Loc.S(type.Text));
        }
    }

    [Fact]
    public void Only_problems_the_editor_can_end_offer_a_fix()
    {
        // Lifting bans keeps day bans, and nothing here can fulfil a promise or end a loan, so those only open the player.
        Assert.Equal(
            ["Injury Heal", "MatchBan Remove bans", "OtherBan Open Player", "Unhappy Remove unhappiness", "LowCondition Heal",
             "ContractExpiring Renew for 4 Years", "Retirement Prevent retirement", "Promise Open Player", "LoanedIn Open Player", "LoanedOut Open Player"],
            Enum.GetValues<TeamIssueKind>().Select(k => $"{k} {TeamStatusLabels.Fix(k)}"));
    }

    [Fact]
    public void Rule_state_gives_numbers_and_never_a_guess()
    {
        Assert.Equal("Met", TeamStatusLabels.RuleState(new(0x92, true, 8, 11, 3)));
        Assert.Equal("2 short", TeamStatusLabels.RuleState(new(0x92, true, 8, 6, 3)));
        Assert.Equal("6 over", TeamStatusLabels.RuleState(new(0x09, false, 25, 31, 9)));
        Assert.Equal("Unknown", TeamStatusLabels.RuleState(new(0x92, true, 8, null, 0)));
    }
}
