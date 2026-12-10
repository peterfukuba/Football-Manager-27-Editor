using Fm27Editor.Core.Players;

namespace Fm27Editor.App.Tests;

public class CallUpTargetTests
{
    [Fact]
    public void BuildNationalTeamChoices_puts_player_nationality_first_and_labels_youth_squads()
    {
        var englandSenior = new NationalTeamSquad(0x100, 0xA1, 0x1000, 0x10D0, 0x1100, AgeLimit: 0);
        var englandU21 = new NationalTeamSquad(0x101, 0xA1, 0x2000, 0x20A0, 0x2100, AgeLimit: 21);
        var vietnamSenior = new NationalTeamSquad(0x200, 0xB2, 0x3000, 0x30B8, 0x3100, AgeLimit: 100);
        var brazilU20 = new NationalTeamSquad(0x300, 0xC3, 0x4000, 0x4000, 0x4080, AgeLimit: 20);

        var names = new Dictionary<ulong, string>
        {
            [0xA1] = "England",
            [0xB2] = "Vietnam",
            [0xC3] = "Brazil",
        };

        var ordered = MainWindow.BuildNationalTeamChoices(
            [brazilU20, englandU21, vietnamSenior, englandSenior],
            nf => names.GetValueOrDefault(nf),
            "England");

        Assert.Equal(4, ordered.Count);
        Assert.Equal(("England (26)", 0x100UL), (ordered[0].Label, ordered[0].Squad.Team));
        Assert.Equal(("England U21 (20)", 0x101UL), (ordered[1].Label, ordered[1].Squad.Team));
        Assert.Equal(("Brazil U20 (0)", 0x300UL), (ordered[2].Label, ordered[2].Squad.Team));
        Assert.Equal(("Vietnam (23)", 0x200UL), (ordered[3].Label, ordered[3].Squad.Team));
    }
}
