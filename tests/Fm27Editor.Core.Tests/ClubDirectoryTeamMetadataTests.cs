using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Tests;

public class ClubDirectoryTeamMetadataTests
{
    readonly FakeMemory _memory = new();
    static OffsetProfile LoadProfile(string name) =>
        OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets", name));

    void MakeClub(OffsetProfile profile, ulong club, int id, string name)
    {
        var k = profile.Club!;
        var b = _memory.Map(club, 0xD0);
        TestWorld.Set64(b, 0, TestWorld.ModuleBase + k.ClubVtableRva);
        BitConverter.GetBytes(id).CopyTo(b, k.Id!.Value);
        ulong nAddr = club + 0x1000;
        _memory.MapString(nAddr, name);
        TestWorld.Set64(b, k.Name, nAddr);
        TestWorld.Set64(b, k.ShortName, nAddr);
    }

    void MakeTeam(OffsetProfile profile, ulong team, ulong club, ulong squad, int classification, byte ageLimit, ulong[] players)
    {
        var t = profile.Team!;
        var c = profile.Contract!;
        var b = _memory.Map(team, 0x60);
        TestWorld.Set64(b, 0, TestWorld.ModuleBase + t.VtableRva);
        TestWorld.Set64(b, c.TeamClub, club);
        if (t.Classification is { } cls) BitConverter.GetBytes(classification).CopyTo(b, cls);
        if (t.AgeLimit is { } age) b[age] = ageLimit;
        TestWorld.Set64(b, t.Squad, squad);
        TestWorld.Set64(b, t.Squad + 8, squad + (ulong)players.Length * 8);
        TestWorld.Set64(b, t.Squad + 16, squad + 64);
        var s = _memory.Map(squad, 64);
        for (int i = 0; i < players.Length; i++) TestWorld.Set64(s, i * 8, players[i]);
    }

    void MakePlayer(OffsetProfile profile, ulong addr, ulong playingTeam, ulong contract, ulong contractTeam)
    {
        var t = profile.Team!;
        var c = profile.Contract!;
        var p = _memory.Map(addr, 0x600);
        TestWorld.Set64(p, 0, TestWorld.ModuleBase + profile.PlayerVtableRvas[0]);
        TestWorld.Set64(p, t.PlayerTeam, playingTeam);
        TestWorld.Set64(p, c.PlayerContract, contract);
        var cb = _memory.Map(contract, 0x60);
        TestWorld.Set64(cb, 0, TestWorld.ModuleBase + c.ContractVtableRva);
        TestWorld.Set64(cb, c.Team, contractTeam);
    }

    [Theory]
    [InlineData("27.1.0+2505117-steam.json")]
    [InlineData("27.1.0+2505117-gamepass.json")]
    public void FromPlayers_reads_classification_and_age_limit_from_team_objects(string profileFile)
    {
        var profile = LoadProfile(profileFile);
        const ulong club = 0x7000_0000;
        const ulong first = 0x7001_0000, u18 = 0x7002_0000, u21 = 0x7003_0000;
        const ulong p1 = 0x7100_0000, p2 = 0x7101_0000, p3 = 0x7102_0000;
        MakeClub(profile, club, 680, "Test United");
        // Map U18 before U21 in player iteration order to verify metadata survives arbitrary discovery order.
        MakeTeam(profile, first, club, 0x7001_1000, classification: 0, ageLimit: 100, [p1]);
        MakeTeam(profile, u18, club, 0x7002_1000, classification: 0x10C, ageLimit: 18, [p2]);
        MakeTeam(profile, u21, club, 0x7003_1000, classification: 0x10A, ageLimit: 21, [p3]);
        MakePlayer(profile, p1, first, 0x7200_0000, first);
        MakePlayer(profile, p2, u18, 0x7201_0000, first);
        MakePlayer(profile, p3, u21, 0x7202_0000, first);

        var repo = new PlayerRepository(_memory, profile, TestWorld.ModuleBase);
        var players = new[] { repo.Reload(p2)!, repo.Reload(p1)!, repo.Reload(p3)! };

        var entry = Assert.Single(ClubDirectory.FromPlayers(_memory, players, profile, TestWorld.ModuleBase));
        var firstTeam = entry.Teams.Single(t => t.Address == first);
        var u18Team = entry.Teams.Single(t => t.Address == u18);
        var u21Team = entry.Teams.Single(t => t.Address == u21);

        Assert.True(firstTeam.IsFirstTeam);
        Assert.Equal((0, (byte)100), (firstTeam.Classification, firstTeam.AgeLimit));
        Assert.Equal((0x10C, (byte)18), (u18Team.Classification, u18Team.AgeLimit));
        Assert.Equal((0x10A, (byte)21), (u21Team.Classification, u21Team.AgeLimit));
    }
}
