using Fm27Editor.Core.Staff;

namespace Fm27Editor.Core.Tests;

public class StaffBestRoleTests
{
    static StaffRecord MakeStaff(short? jobCode, byte[]? roles = null, string name = "Test Staff") => new()
    {
        Address = 0x1000,
        StaffAddress = 0x1001,
        Id = 42,
        FirstName = name,
        JobCode = jobCode,
        Attributes = [],
        Personality = [],
        Roles = roles,
        Kind = new StaffKind(0, 0, 0, 0, false),
    };

    static byte[] RolesWith(params (StaffRole Role, byte Value)[] values)
    {
        var arr = new byte[Enum.GetValues<StaffRole>().Length];
        Array.Fill(arr, (byte)1);
        foreach (var (r, v) in values) arr[(int)r] = v;
        return arr;
    }

    [Fact]
    public void Best_and_AllTiedBest_work_for_unemployed_staff_and_handle_ties()
    {
        var noRoles = MakeStaff(jobCode: null, roles: null);
        Assert.Null(StaffBestRole.Best(noRoles));
        Assert.Empty(StaffBestRole.AllTiedBest(noRoles));
        Assert.Equal("", StaffBestRole.Format(noRoles));

        var roles = RolesWith((StaffRole.Scout, 20), (StaffRole.DirectorOfFootball, 20), (StaffRole.Manager, 14));
        var unemployed = MakeStaff(jobCode: null, roles: roles);

        var best = StaffBestRole.Best(unemployed)!;
        Assert.Equal(StaffRole.Scout, best.Role);
        Assert.Equal(20, best.Rating);

        var tied = StaffBestRole.AllTiedBest(unemployed);
        Assert.Equal([StaffRole.Scout, StaffRole.DirectorOfFootball], tied.Select(t => t.Role).ToArray());
        Assert.True(StaffBestRole.MatchesBestRole(unemployed, StaffRole.Scout));
        Assert.True(StaffBestRole.MatchesBestRole(unemployed, StaffRole.DirectorOfFootball, minRating: 20));
        Assert.False(StaffBestRole.MatchesBestRole(unemployed, StaffRole.Manager));
        Assert.Contains("20", StaffBestRole.Format(unemployed));
    }

    [Fact]
    public void Overrides_update_best_role_live_during_editing()
    {
        var staff = MakeStaff(jobCode: 2, roles: RolesWith((StaffRole.Coach, 16), (StaffRole.AssistantManager, 15)));
        Assert.Equal(StaffRole.Coach, StaffBestRole.Best(staff)!.Role);

        var updated = StaffBestRole.Best(staff, new Dictionary<StaffRole, int> { [StaffRole.AssistantManager] = 19 })!;
        Assert.Equal(StaffRole.AssistantManager, updated.Role);
        Assert.Equal(19, updated.Rating);
    }

    [Fact]
    public void StaffSearch_Matches_filters_by_BestRole_MinBestRoleRating_and_RoleRanges()
    {
        var today = new DateOnly(2026, 11, 10);
        var scout = MakeStaff(jobCode: null, roles: RolesWith((StaffRole.Scout, 19), (StaffRole.Coach, 10)));
        var coach = MakeStaff(jobCode: 2, roles: RolesWith((StaffRole.Coach, 17), (StaffRole.Scout, 14)));
        var weakScout = MakeStaff(jobCode: null, roles: RolesWith((StaffRole.Scout, 12)));

        var searchScout18 = new StaffSearchCriteria(BestRole: StaffRole.Scout, MinBestRoleRating: 18);
        Assert.True(StaffSearch.Matches(scout, searchScout18, today));
        Assert.False(StaffSearch.Matches(coach, searchScout18, today));
        Assert.False(StaffSearch.Matches(weakScout, searchScout18, today));

        var roleRange = new StaffSearchCriteria(RoleRanges: new Dictionary<StaffRole, (int? Min, int? Max)>
        {
            [StaffRole.Scout] = (14, 18),
        });
        Assert.True(StaffSearch.Matches(coach, roleRange, today));
        Assert.False(StaffSearch.Matches(scout, roleRange, today));
    }

    [Fact]
    public void ComputeBestMask_matches_AllTiedBest_and_MatchesBestRole()
    {
        var empty = MakeStaff(jobCode: null, roles: null);
        Assert.Equal((0, 0), StaffBestRole.ComputeBestMask(empty));

        var tied = MakeStaff(jobCode: null, roles: RolesWith((StaffRole.Scout, 19), (StaffRole.AssistantManager, 19), (StaffRole.Coach, 15)));
        var (mask, maxRating) = StaffBestRole.ComputeBestMask(tied);
        Assert.Equal(19, maxRating);
        Assert.True((mask & (1 << (int)StaffRole.Scout)) != 0);
        Assert.True((mask & (1 << (int)StaffRole.AssistantManager)) != 0);
        Assert.Equal(0, mask & (1 << (int)StaffRole.Coach));
        Assert.True(StaffBestRole.MatchesBestRole(tied, StaffRole.Scout, minRating: 19));
        Assert.False(StaffBestRole.MatchesBestRole(tied, StaffRole.Scout, minRating: 20));
        Assert.False(StaffBestRole.MatchesBestRole(tied, StaffRole.Coach));
    }
}
