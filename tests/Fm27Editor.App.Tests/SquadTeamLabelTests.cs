using Fm27Editor.App;
using Fm27Editor.Core.Clubs;

namespace Fm27Editor.App.Tests;

public class SquadTeamLabelTests
{
    [Fact]
    public void OrderedTeams_and_TeamLabel_use_age_limit_even_when_u18_discovered_before_u21()
    {
        var u18 = new TeamEntry(0x1000, 0x500, 0x2000, 22, 30, IsFirstTeam: false, Classification: 0x10C, AgeLimit: 18);
        var first = new TeamEntry(0x3000, 0x500, 0x4000, 25, 30, IsFirstTeam: true, Classification: 0, AgeLimit: 100);
        var u21 = new TeamEntry(0x2000, 0x500, 0x3000, 19, 30, IsFirstTeam: false, Classification: 0x10A, AgeLimit: 21);
        var club = new ClubEntry(0x500, 680, "Test FC", "TFC", 0, [u18, u21, first]);

        var ordered = ClubCatalog.OrderedTeams(club);
        Assert.Equal([first.Address, u21.Address, u18.Address], ordered.Select(t => t.Address).ToArray());
        Assert.Equal("First team", ClubCatalog.TeamLabel(ordered, 0));
        Assert.Equal("U21", ClubCatalog.TeamLabel(ordered, 1));
        Assert.Equal("U18", ClubCatalog.TeamLabel(ordered, 2));
    }

    [Fact]
    public void TeamLabel_handles_reserves_u19_and_legacy_teams_without_age_limit()
    {
        var first = new TeamEntry(0x10, 1, 0x100, 25, 30, true, 0, 100);
        var reserves = new TeamEntry(0x20, 1, 0x200, 18, 30, false, 1, 0);
        var u19 = new TeamEntry(0x30, 1, 0x300, 20, 30, false, 0x10B, 19);
        var club = new ClubEntry(1, 1, "Euro FC", "EFC", 0, [u19, reserves, first]);

        var ordered = ClubCatalog.OrderedTeams(club);
        Assert.Equal([first.Address, reserves.Address, u19.Address], ordered.Select(t => t.Address).ToArray());
        Assert.Equal("First team", ClubCatalog.TeamLabel(ordered, 0));
        Assert.Equal("Reserves", ClubCatalog.TeamLabel(ordered, 1));
        Assert.Equal("U19", ClubCatalog.TeamLabel(ordered, 2));

        // Legacy entries with null AgeLimit preserve backward-compatible fallback labels.
        var legacy = new[]
        {
            new TeamEntry(0x1, 2, 0x10, 20, 30, true),
            new TeamEntry(0x2, 2, 0x20, 15, 30, false),
            new TeamEntry(0x3, 2, 0x30, 12, 30, false),
        };
        Assert.Equal("U21", ClubCatalog.TeamLabel(legacy, 1));
        Assert.Equal("U18", ClubCatalog.TeamLabel(legacy, 2));
    }
}
