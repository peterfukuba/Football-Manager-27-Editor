using Fm27Editor.App;
using Fm27Editor.Core.Staff;

namespace Fm27Editor.App.Tests;

public class StaffNavigationTests
{
    [Fact]
    public void Open_selected_matches_current_address_and_unique_id_even_for_duplicate_names()
    {
        var kind = new StaffKind(0, 0, 0, 0, false);
        StaffRecord Person(ulong address, int id) => new()
        {
            Address = address, StaffAddress = address + 1, Id = id,
            Attributes = [], Personality = [], Kind = kind,
        };
        var jim = new StaffRow(Person(0x10000, 5209579), "Same Name", "", "", "", null, 96, 133);
        var david = new StaffRow(Person(0x20000, 2019010), "Same Name", "", "", "", null, 128, 140);
        StaffRow[] rows = [jim, david];

        Assert.Same(jim, StaffNavigation.Find(rows, 0x10000, 5209579));
        Assert.Same(david, StaffNavigation.Find(rows, 0x20000, 2019010));
        Assert.Null(StaffNavigation.Find(rows, 0x10000, 2019010));
        Assert.Null(StaffNavigation.Find(rows, 0x30000, 5209579));
    }

    [Fact]
    public void Filter_matches_folded_name_or_unique_id_while_respecting_club_and_job_filters()
    {
        var kind = new StaffKind(0, 0, 0, 0, false);
        StaffRecord Person(ulong address, int id) => new()
        {
            Address = address, StaffAddress = address + 1, Id = id,
            Attributes = [], Personality = [], Kind = kind,
        };
        var ferguson = new StaffRow(Person(0x10000, 2020287), "Alex Ferguson", "Director", "Man Utd", "Scotland", 84, 150, 200);
        var duong = new StaffRow(Person(0x20000, 2002081897), "Duong Vu", "Manager", "Man Utd", "Vietnam", 30, 160, 180);
        var pep = new StaffRow(Person(0x30000, 6700222), "Pep Guardiola", "Manager", "Man City", "Spain", 55, 195, 200);
        StaffRow[] rows = [ferguson, duong, pep];

        Assert.Equal([ferguson], StaffFilter.Apply(rows, "2020287", null, null));
        Assert.Equal([duong], StaffFilter.Apply(rows, "2002081897", "Man Utd", "Manager"));
        Assert.Empty(StaffFilter.Apply(rows, "2020287", "Man City", null));
        Assert.Empty(StaffFilter.Apply(rows, "2020287", "Man Utd", "Manager"));
    }

    [Fact]
    public void Filter_matches_best_role_for_unemployed_staff()
    {
        var kind = new StaffKind(0, 0, 0, 0, false);
        byte[] RolesWith(params (StaffRole Role, byte Value)[] values)
        {
            var arr = new byte[Enum.GetValues<StaffRole>().Length];
            Array.Fill(arr, (byte)1);
            foreach (var (r, v) in values) arr[(int)r] = v;
            return arr;
        }
        StaffRecord Person(ulong addr, int id, short? job, byte[] roles) => new()
        {
            Address = addr, StaffAddress = addr + 1, Id = id, JobCode = job, Roles = roles,
            Attributes = [], Personality = [], Kind = kind,
        };

        var unemployedScout = new StaffRow(
            Person(0x1000, 10, null, RolesWith((StaffRole.Scout, 20))),
            "Free Agent Scout", "", "", "England", 42, 130, 150);
        var employedCoach = new StaffRow(
            Person(0x2000, 11, 2, RolesWith((StaffRole.Coach, 19))),
            "Club Coach", "Coach", "Arsenal", "Spain", 39, 145, 160);
        StaffRow[] rows = [unemployedScout, employedCoach];

        Assert.Equal([unemployedScout], StaffFilter.Apply(rows, "", null, null, gender: null, excludeWomenClubs: false, bestRole: StaffRole.Scout));
        Assert.Equal([employedCoach], StaffFilter.Apply(rows, "", null, null, gender: null, excludeWomenClubs: false, bestRole: StaffRole.Coach));
    }
}
