using Fm27Editor.App;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;
using Fm27Editor.Core.Staff;

namespace Fm27Editor.App.Tests;

public class RelationshipPersonTargetsTests
{
    static StaffRecord MakeStaff(ulong addr, string first, string last, bool isManager, ClubInfo? club = null, Gender gender = Gender.Men) => new()
    {
        Address = addr,
        StaffAddress = addr + 0x100,
        Id = (int)(addr & 0xFFFF),
        FirstName = first,
        LastName = last,
        Club = club,
        Gender = gender,
        Attributes = [],
        Personality = [],
        Kind = new StaffKind(0x100, 0x200, 0x100, null, isManager),
    };

    static PlayerRecord MakePlayer(ulong addr, string name, ClubInfo? club = null, Gender gender = Gender.Men) => new()
    {
        Address = addr,
        VtableRva = 0x500,
        Id = (int)(addr & 0xFFFF),
        FullName = name,
        Gender = gender,
        Contract = club is null ? null : new ContractInfo(addr + 0x100, 1000, null, null, club),
        CurrentAbility = 120,
        PotentialAbility = 140,
        HomeReputation = 1,
        CurrentReputation = 1,
        WorldReputation = 1,
        Height = 180,
        RawAttributes = [],
        AttributeScale = 5,
        Positions = [],
        Personality = [],
    };

    [Fact]
    public void BuildPersonTargets_puts_human_managers_first_includes_staff_and_deduplicates_owner()
    {
        var arsenal = new ClubInfo(0x500, "Arsenal", "ARS");
        var womenClub = new ClubInfo(0x600, "Arsenal Women", "ARSW", Gender.Women);
        var me = MakeStaff(0x1000, "My", "Manager", isManager: true, club: arsenal);
        var coach = MakeStaff(0x2000, "Carlos", "Cuesta", isManager: false, club: arsenal);
        var selfPlayer = MakePlayer(0x3000, "Bukayo Saka", club: arsenal);
        var teammate = MakePlayer(0x4000, "Declan Rice", club: arsenal);
        var womenPlayer = MakePlayer(0x5000, "Kim Little", club: womenClub, gender: Gender.Women);

        var targets = RelationshipTargetBuilder.BuildPersonTargets(
            ownerPersonAddress: 0x13000, // selfPlayer's person address
            humanManagers: [me],
            staff: [me, coach],
            players: [selfPlayer, teammate, womenPlayer],
            staffPersonOf: s => s.Address,
            playerPersonOf: p => p.Address + 0x10000);

        Assert.Equal(3, targets.Count);
        Assert.Equal(0x1000UL, targets[0].Address);
        Assert.Contains("You", targets[0].Label);
        Assert.Equal(0x2000UL, targets[1].Address);
        Assert.Equal(0x14000UL, targets[2].Address);
        Assert.DoesNotContain(targets, t => t.Address == 0x13000UL || t.Address == 0x15000UL);
    }
}
