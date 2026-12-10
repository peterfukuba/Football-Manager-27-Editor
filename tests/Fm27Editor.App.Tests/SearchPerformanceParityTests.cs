using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;
using Fm27Editor.Core.Staff;

namespace Fm27Editor.App.Tests;

public sealed class SearchPerformanceParityTests
{
    static PlayerRecord MakePlayer(ulong addr, int id, string commonName, string fullName, byte ca, string clubName = "", string nationName = "", Gender gender = Gender.Men) => new()
    {
        Address = addr,
        VtableRva = 1,
        Id = id,
        CommonName = commonName,
        FullName = fullName,
        FirstName = fullName.Split(' ')[0],
        LastName = fullName.Contains(' ') ? fullName[(fullName.LastIndexOf(' ') + 1)..] : "",
        CurrentAbility = ca,
        PotentialAbility = ca,
        HomeReputation = 0,
        CurrentReputation = 0,
        WorldReputation = 0,
        Height = 180,
        Gender = gender,
        RawAttributes = new byte[64],
        AttributeScale = 5,
        Positions = new byte[14],
        Personality = new byte[8],
        Contract = string.IsNullOrEmpty(clubName) ? null : new ContractInfo(addr + 0x150, 1000, null, null, new ClubInfo(addr + 0x100, clubName, null, gender)),
        Nationality = string.IsNullOrEmpty(nationName) ? null : new NationInfo(addr + 0x200, nationName, nationName[..Math.Min(3, nationName.Length)].ToUpperInvariant()),
    };

    [Fact]
    public void Fold_handles_ascii_lowercase_uppercase_accents_and_long_strings()
    {
        Assert.Equal("", MainWindow.Fold(""));
        string alreadyLower = "kobbie mainoo";
        Assert.Same(alreadyLower, MainWindow.Fold(alreadyLower));
        Assert.Equal("kobbie mainoo", MainWindow.Fold("Kobbie MAINOO"));
        Assert.Equal("nguyen quang hai", MainWindow.Fold("Nguyễn Quang Hải".Replace('đ', 'd').Replace('Đ', 'D')));
        Assert.Equal("jose angel", MainWindow.Fold("José Ángel"));

        string longInput = new string('É', 300) + "ABC";
        Assert.Equal(new string('e', 300) + "abc", MainWindow.Fold(longInput));
    }

    [Fact]
    public void PickerSearch_scoring_preserves_exact_prefix_word_token_and_substring_tiers()
    {
        Assert.Equal(100, PickerSearch.Score("Arsenal", "Arsenal"));
        Assert.Equal(85, PickerSearch.Score("arse", "Arsenal"));
        Assert.Equal(65, PickerSearch.Score("utd", "Manchester Utd"));
        Assert.Equal(45, PickerSearch.Score("man united", "Manchester United"));
        Assert.Equal(20, PickerSearch.Score("che", "Manchester United"));
        Assert.Equal(1000, PickerSearch.Score("680", "Manchester United", "Man Utd", 680));
        Assert.Equal(-1, PickerSearch.Score("chelsea", "Manchester United", "Man Utd", 680));
        Assert.True(PickerSearch.Hit("le havre", "Havre AC", null, 1));
    }

    [Fact]
    public void PlayerSearchIndex_filters_by_folded_name_fullname_and_id_and_resets_cleanly()
    {
        var p1 = MakePlayer(0x1000, 200100, "José", "José Ángel", 155, "Sevilla", "Spain");
        var p2 = MakePlayer(0x2000, 300200, "Kobbie Mainoo", "Kobbie Mainoo", 160, "Man Utd", "England");
        var index = new PlayerSearchIndex();
        var pm = new PlayersModule();
        object[] src = [p1, p2];

        var byAccent = index.Filter(src, pm, new PlayerFilter { NameQuery = "jose" }, new PlayerSortSpec());
        Assert.Single(byAccent);
        Assert.Same(p1, byAccent[0]);

        var byFullName = index.Filter(src, pm, new PlayerFilter { NameQuery = "angel" }, new PlayerSortSpec());
        Assert.Single(byFullName);
        Assert.Same(p1, byFullName[0]);

        var byId = index.Filter(src, pm, new PlayerFilter { NameQuery = "300200" }, new PlayerSortSpec());
        Assert.Single(byId);
        Assert.Same(p2, byId[0]);

        index.Clear();
        var allAfterClear = index.Filter(src, pm, new PlayerFilter(), new PlayerSortSpec());
        Assert.Equal(2, allAfterClear.Count);
    }

    [Fact]
    public void StaffFilter_uses_cached_best_role_mask()
    {
        var scoutRoles = new byte[Enum.GetValues<StaffRole>().Length];
        scoutRoles[(int)StaffRole.Scout] = 19;
        var staff = new StaffRecord
        {
            Address = 0x5000,
            StaffAddress = 0x5001,
            Id = 77,
            FirstName = "Dan",
            LastName = "Ashworth",
            JobCode = null,
            Attributes = [],
            Personality = [],
            Roles = scoutRoles,
            Kind = new StaffKind(0, 0, 0, 0, false),
        };
        var row = new StaffRow(staff, staff.DisplayName, "", "", "", null, 150, 160);
        Assert.Single(StaffFilter.Apply([row], "", null, null, bestRole: StaffRole.Scout));
        Assert.Empty(StaffFilter.Apply([row], "", null, null, bestRole: StaffRole.Manager));
    }
}
