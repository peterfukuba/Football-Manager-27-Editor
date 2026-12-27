using System.Buffers.Binary;
using Fm27Editor.Core.Game;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Tests;

public class InMatchAbilityTests
{
    const int Dribbling = 0x488, Crossing = 0x487, InjuryProneness = 0x4B7;
    const int ConditionInitial = 0x120A, Morale = 0x1233, Striker = 0x484;

    /// <summary>The displayed condition word of each build, from its profile (Steam macOS measured live on 24/11/2026).</summary>
    static int ConditionOf(bool touch) => LoadProfile(touch).InMatch!.Condition;
    static readonly ClubInfo United = new(0x100, "Man Utd", "Man Utd");
    static readonly ClubInfo Arsenal = new(0x200, "Arsenal", "Arsenal");
    static readonly ClubInfo Barcelona = new(0x300, "Barcelona", "Barcelona");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Discovers_both_copies_of_a_fixture_and_assigns_a_loan_player_to_the_match_side(bool touch)
    {
        var (editor, players, _, _) = BuildFixture(touch);
        var match = Assert.Single(editor.FindFixtures(players));
        Assert.Equal(new[] { United.Address, Arsenal.Address }, match.Teams.Select(x => x.Address));
        Assert.Equal(15, match.Members.Count);
        Assert.Equal(8, match.Members.Count(x => x.Side == United));
        var loanee = Assert.Single(match.Members, x => x.Player.Id == 8);
        Assert.Equal(Barcelona, loanee.Player.Club);
        Assert.Equal(United, loanee.Side);
        Assert.True(match.IsSameFixture(Assert.Single(editor.FindFixtures(players))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Applies_attribute_overrides_and_both_condition_words_to_the_selected_match_copies_only(bool touch)
    {
        var (editor, players, copies, permanent) = BuildFixture(touch);
        var match = Assert.Single(editor.FindFixtures(players));
        var changes = new InMatchChanges(true, new Dictionary<PlayerAttribute, int> { [PlayerAttribute.Dribbling] = 19 }, 100, 20);
        var untouchedOpponent = copies[1, 9].ToArray();
        var untouchedTeammate = copies[1, 2].ToArray();
        var originalPlayer = permanent[1].ToArray();
        var targets = new HashSet<int> { 1, 2, 8 };
        var result = editor.Apply(match, targets, changes, PlayerPosition.Striker, 18);
        Assert.Equal(new InMatchResult(2, 4), result);
        foreach (var i in new[] { 0, 1 })
            foreach (var uid in new[] { 1, 8 })
            {
                Assert.Equal(100, copies[i, uid][Crossing]);
                Assert.Equal(95, copies[i, uid][Dribbling]);
                Assert.Equal(15, copies[i, uid][InjuryProneness]);
                Assert.Equal(10000, ReadCondition(copies[i, uid], ConditionInitial));
                Assert.Equal(10000, ReadCondition(copies[i, uid], ConditionOf(touch)));
                if (LoadProfile(touch).InMatch!.LiveCondition is { } live)
                    Assert.Equal(1_000_000u, BinaryPrimitives.ReadUInt32LittleEndian(copies[i, uid].AsSpan(live)));
                Assert.Equal(20, copies[i, uid][Morale]);
            }
        Assert.Equal(untouchedOpponent, copies[1, 9]);
        Assert.Equal(untouchedTeammate, copies[1, 2]);
        Assert.Equal(originalPlayer, permanent[1]);
        Assert.Equal(default, editor.Apply(match, targets, changes, PlayerPosition.Striker, 18));
    }

    [Fact]
    public void Refuses_an_out_of_range_condition_and_aborts_all_writes_if_a_match_copy_was_reused()
    {
        var (editor, players, copies, _) = BuildFixture();
        var match = Assert.Single(editor.FindFixtures(players));
        var before = copies[0, 1].ToArray();
        var targets = new HashSet<int> { 1 };
        Assert.Throws<ArgumentOutOfRangeException>(() => editor.Apply(match, targets, new(false, new Dictionary<PlayerAttribute, int>(), InMatchAbility.MinimumConditionPercent - 1)));
        TestWorld.Set64(copies[1, 1], 0x280, 0x3_0000);
        Assert.Throws<StaleObjectException>(() => editor.Apply(match, targets, new(false, new Dictionary<PlayerAttribute, int>(), 100)));
        Assert.Equal(before, copies[0, 1]);
        Assert.Equal(7500, ReadCondition(copies[1, 1], ConditionOf(false)));
    }

    [Theory]
    [InlineData(false, 1, 5)]
    [InlineData(false, 12, 60)]
    [InlineData(true, 16, 80)]
    [InlineData(true, 20, 100)]
    public void Reads_live_values_and_applies_exact_ratings_to_selected_players_from_both_teams(bool touch, int rating, byte expectedRaw)
    {
        var (editor, players, copies, permanent) = BuildFixture(touch);
        var match = Assert.Single(editor.FindFixtures(players));
        var initial = editor.ReadPlayers(match);
        Assert.Equal(17, initial[1].Attributes[PlayerAttribute.Dribbling]);
        Assert.Equal(75, initial[1].ConditionPercent);
        Assert.Equal(12, initial[1].Morale);

        var ratings = editor.Attributes.ToDictionary(attribute => attribute, _ => rating);
        var unchanged = copies[0, 10].ToArray();
        var permanentPlayer = permanent[1].ToArray();
        var selected = new HashSet<int> { 1, 9 };
        var applied = editor.Apply(match, selected, new(false, ratings, 100, 20));

        Assert.Equal(new InMatchResult(2, 4), applied);
        Assert.Equal(expectedRaw, copies[0, 1][Dribbling]);
        Assert.Equal(expectedRaw, copies[1, 9][Crossing]);
        Assert.Equal(expectedRaw, copies[1, 9][InjuryProneness]);
        Assert.Equal(10000, ReadCondition(copies[0, 9], ConditionOf(touch)));
        Assert.Equal(20, copies[0, 9][Morale]);
        Assert.Equal(unchanged, copies[0, 10]);
        Assert.Equal(permanentPlayer, permanent[1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Match_offsets_round_trip_through_the_profile(bool touch)
    {
        var profile = LoadProfile(touch);
        Assert.NotNull(profile.InMatch);
        Assert.Equal(profile.InMatch, OffsetProfile.Load(profile.ToJson()).InMatch);
    }

    [Theory]
    [InlineData("27.1.0+2505117-steam")]
    [InlineData("27.1.0+2505117-gamepass")]
    [InlineData("27.2.0+2531741-gamepass")]
    [InlineData("27.2.1+2536568-gamepass")]
    public void Windows_profile_reads_live_condition_from_active_replica_and_updates_active_slots(string build)
    {
        var profile = OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets", build + ".json"));
        var im = Assert.IsType<InMatchOffsets>(profile.InMatch);
        Assert.NotNull(im.LiveCondition);
        Assert.Equal(im, OffsetProfile.Load(profile.ToJson()).InMatch);

        var (editor, players, copies) = BuildWindowsFixture(profile, replicaCount: 4);
        var match = Assert.Single(editor.FindFixtures(players));
        var values = editor.ReadPlayers(match);
        Assert.Equal(75, values[1].ConditionPercent);
        Assert.Equal(20, values[1].Morale);

        var (kickoffEditor, kickoffPlayers, _) = BuildWindowsFixture(profile, replicaCount: 2);
        var kickoffMatch = Assert.Single(kickoffEditor.FindFixtures(kickoffPlayers));
        var kickoffValues = kickoffEditor.ReadPlayers(kickoffMatch);
        Assert.Equal(81, kickoffValues[1].ConditionPercent);
        Assert.Equal(17, kickoffValues[1].Morale);

        var applied = editor.Apply(match, new HashSet<int> { 1 }, new(false, new Dictionary<PlayerAttribute, int>(), 100, 18));
        Assert.Equal(new InMatchResult(1, 4), applied);
        Assert.Equal(0, ReadCondition(copies[0, 1], im.Condition));
        Assert.Equal(10000, ReadCondition(copies[0, 1], im.InitialCondition));
        Assert.Equal(18, copies[0, 1][im.Morale!.Value]);
        foreach (int replica in new[] { 1, 2, 3 })
        {
            Assert.Equal(10000, ReadCondition(copies[replica, 1], im.InitialCondition));
            Assert.Equal(10000, ReadCondition(copies[replica, 1], im.Condition));
            Assert.Equal(1_000_000u, BinaryPrimitives.ReadUInt32LittleEndian(copies[replica, 1].AsSpan(im.LiveCondition!.Value)));
            Assert.Equal(18, copies[replica, 1][im.Morale!.Value]);
        }
    }

    [Fact]
    public void GamePass_27_2_profile_uses_shifted_in_match_offsets_without_breaking_27_1()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "offsets");
        var v271 = OffsetProfile.LoadFile(Path.Combine(dir, "27.1.1+2511875-gamepass.json"));
        var v272 = OffsetProfile.LoadFile(Path.Combine(dir, "27.2.0+2531741-gamepass.json"));
        var v2721 = OffsetProfile.LoadFile(Path.Combine(dir, "27.2.1+2536568-gamepass.json"));

        Assert.NotNull(v271.InMatch);
        Assert.Equal(0x1222, v271.InMatch.InitialCondition);
        Assert.Equal(0x2168, v271.InMatch.Condition);
        Assert.Equal(0x2214, v271.InMatch.LiveCondition);
        Assert.Equal(0x123B, v271.InMatch.Morale);

        Assert.NotNull(v272.InMatch);
        Assert.Equal(0x123A, v272.InMatch.InitialCondition);
        Assert.Equal(0x2178, v272.InMatch.Condition);
        Assert.Equal(0x2224, v272.InMatch.LiveCondition);
        Assert.Equal(0x1253, v272.InMatch.Morale);
        Assert.Equal(0x480, v272.InMatch.PositionBase);
        Assert.Equal(0x48F, v272.InMatch.AttributeBase);

        Assert.NotNull(v2721.InMatch);
        Assert.Equal(0x121A, v2721.InMatch.InitialCondition);
        Assert.Equal(0x2158, v2721.InMatch.Condition);
        Assert.Equal(0x2204, v2721.InMatch.LiveCondition);
        Assert.Equal(0x1233, v2721.InMatch.Morale);
        Assert.Equal(0x480, v2721.InMatch.PositionBase);
        Assert.Equal(0x48F, v2721.InMatch.AttributeBase);
    }

    [Fact]
    public void Guards_abort_writes_when_live_condition_or_morale_values_are_out_of_range()
    {
        var profile = OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets", "27.2.0+2531741-gamepass.json"));
        var im = Assert.IsType<InMatchOffsets>(profile.InMatch);

        // Out-of-range morale in ReadPlayers returns null instead of reporting garbage bytes.
        var (readEditor, readPlayers, readCopies) = BuildWindowsFixture(profile, replicaCount: 2);
        readCopies[1, 1][im.Morale!.Value] = 37;
        var readMatch = Assert.Single(readEditor.FindFixtures(readPlayers));
        Assert.Null(readEditor.ReadPlayers(readMatch)[1].Morale);

        // InitialCondition == 0 aborts condition write with zero bytes modified.
        var (initEditor, initPlayers, initCopies) = BuildWindowsFixture(profile, replicaCount: 2);
        TestWorld.Set16(initCopies[1, 1], im.InitialCondition, 0);
        var beforeInit = initCopies[1, 1].ToArray();
        var initMatch = Assert.Single(initEditor.FindFixtures(initPlayers));
        Assert.Throws<InvalidOperationException>(() =>
            initEditor.Apply(initMatch, new HashSet<int> { 1 }, new(false, new Dictionary<PlayerAttribute, int>(), 100)));
        Assert.Equal(beforeInit, initCopies[1, 1]);

        // Condition == 1 (< 100) aborts condition write with zero bytes modified.
        var (condEditor, condPlayers, condCopies) = BuildWindowsFixture(profile, replicaCount: 2);
        TestWorld.Set16(condCopies[1, 1], im.Condition, 1);
        var beforeCond = condCopies[1, 1].ToArray();
        var condMatch = Assert.Single(condEditor.FindFixtures(condPlayers));
        Assert.Throws<InvalidOperationException>(() =>
            condEditor.Apply(condMatch, new HashSet<int> { 1 }, new(false, new Dictionary<PlayerAttribute, int>(), 100)));
        Assert.Equal(beforeCond, condCopies[1, 1]);

        // LiveCondition == 16 (< 10_000) when Condition > 0 aborts condition write with zero bytes modified.
        var (liveEditor, livePlayers, liveCopies) = BuildWindowsFixture(profile, replicaCount: 2);
        BinaryPrimitives.WriteUInt32LittleEndian(liveCopies[1, 1].AsSpan(im.LiveCondition!.Value), 16u);
        var beforeLive = liveCopies[1, 1].ToArray();
        var liveMatch = Assert.Single(liveEditor.FindFixtures(livePlayers));
        Assert.Throws<InvalidOperationException>(() =>
            liveEditor.Apply(liveMatch, new HashSet<int> { 1 }, new(false, new Dictionary<PlayerAttribute, int>(), 100)));
        Assert.Equal(beforeLive, liveCopies[1, 1]);

        // Morale > 20 aborts morale write with zero bytes modified.
        var (moraleEditor, moralePlayers, moraleCopies) = BuildWindowsFixture(profile, replicaCount: 2);
        moraleCopies[1, 1][im.Morale.Value] = 37;
        var beforeMorale = moraleCopies[1, 1].ToArray();
        var moraleMatch = Assert.Single(moraleEditor.FindFixtures(moralePlayers));
        Assert.Throws<InvalidOperationException>(() =>
            moraleEditor.Apply(moraleMatch, new HashSet<int> { 1 }, new(false, new Dictionary<PlayerAttribute, int>(), null, 20)));
        Assert.Equal(beforeMorale, moraleCopies[1, 1]);
    }

    [Fact]
    public void Code_probes_extract_unique_windows_in_match_condition_and_morale_offsets()
    {
        byte[] condCode = BuildConditionProbeBuffer(initOff: 0x123A, condOff: 0x2178, liveOff: 0x2224);
        Assert.True(NewBuildDiscoverer.TryFindInMatchConditionOffsetsInCode(
            condCode, 0x1000, out int init, out int cond, out int live, out uint condRva));
        Assert.Equal(0x123A, init);
        Assert.Equal(0x2178, cond);
        Assert.Equal(0x2224, live);
        Assert.True(condRva >= 0x1000);

        // Duplicate sequence is rejected.
        byte[] dupCond = [.. condCode, .. condCode];
        Assert.False(NewBuildDiscoverer.TryFindInMatchConditionOffsetsInCode(
            dupCond, 0x1000, out _, out _, out _, out _));

        byte[] moraleCode = BuildMoraleProbeBuffer(moraleOff: 0x1253);
        Assert.True(NewBuildDiscoverer.TryFindInMatchMoraleOffsetInCode(
            moraleCode, 0x1000, out int morale, out uint moraleRva));
        Assert.Equal(0x1253, morale);
        Assert.True(moraleRva >= 0x1000);

        byte[] dupMorale = [.. moraleCode, .. moraleCode];
        Assert.False(NewBuildDiscoverer.TryFindInMatchMoraleOffsetInCode(
            dupMorale, 0x1000, out _, out _));
    }

    static byte[] BuildConditionProbeBuffer(int initOff, int condOff, int liveOff)
    {
        var buf = new byte[180];
        int p = 16;
        // movsxd rax, dword ptr [rcx + liveOff]
        buf[p++] = 0x48; buf[p++] = 0x63; buf[p++] = 0x81;
        BitConverter.GetBytes(liveOff).CopyTo(buf, p); p += 4;
        // imul rcx, rax, 0x68db8bad
        buf[p++] = 0x48; buf[p++] = 0x69; buf[p++] = 0xC8;
        buf[p++] = 0xAD; buf[p++] = 0x8B; buf[p++] = 0xDB; buf[p++] = 0x68;
        p += 32;
        // imul ecx, ecx, 0x64; mov [rsi + condOff], ecx
        buf[p++] = 0x6B; buf[p++] = 0xC9; buf[p++] = 0x64;
        buf[p++] = 0x89; buf[p++] = 0x8E;
        BitConverter.GetBytes(condOff).CopyTo(buf, p); p += 4;
        p += 64;
        // movsx edx, word ptr [rsi + initOff]; imul edx, edx, 0x64; cmp edx, ecx; cmovl ecx, edx; mov [rsi + liveOff], ecx
        buf[p++] = 0x0F; buf[p++] = 0xBF; buf[p++] = 0x96;
        BitConverter.GetBytes(initOff).CopyTo(buf, p); p += 4;
        buf[p++] = 0x6B; buf[p++] = 0xD2; buf[p++] = 0x64;
        buf[p++] = 0x39; buf[p++] = 0xCA;
        buf[p++] = 0x0F; buf[p++] = 0x4C; buf[p++] = 0xCA;
        buf[p++] = 0x89; buf[p++] = 0x8E;
        BitConverter.GetBytes(liveOff).CopyTo(buf, p);
        return buf;
    }

    static byte[] BuildMoraleProbeBuffer(int moraleOff)
    {
        var buf = new byte[64];
        int p = 8;
        buf[p++] = 0x0F; buf[p++] = 0xB6; buf[p++] = 0x86;
        BitConverter.GetBytes(moraleOff).CopyTo(buf, p); p += 4;
        byte[] mid = [0x3C, 0x02, 0xB9, 0x01, 0x00, 0x00, 0x00, 0x0F, 0x4D, 0xC8, 0x80, 0xF9, 0x14, 0xBA, 0x14, 0x00, 0x00, 0x00, 0x0F, 0x4C, 0xD1, 0x88, 0x96];
        mid.CopyTo(buf, p); p += mid.Length;
        BitConverter.GetBytes(moraleOff).CopyTo(buf, p);
        return buf;
    }

    static (InMatchAbility Editor, List<PlayerRecord> Players, byte[,][] Copies) BuildWindowsFixture(OffsetProfile profile, int replicaCount)
    {
        var im = profile.InMatch!;
        uint playerVt = profile.PlayerVtableRvas[0];
        int personOffset = profile.Relations!.PlayerPerson;
        var memory = new MatchMemory();
        var players = new List<PlayerRecord>();
        var copies = new byte[replicaCount, 16][];
        (ushort CondU16, uint LiveU32, byte Morale)[] states =
        [
            (0, 1_000_000u, 17),
            (8000, 807_900u, 17),
            (7400, 745_422u, 20),
            (7400, 742_167u, 19),
        ];
        for (int uid = 1; uid <= 15; uid++)
        {
            var club = uid < 8 ? United : Arsenal;
            ulong address = 0x1000_0000 + (ulong)uid * 0x1000;
            byte[] bytes = memory.Map(address, profile.PlayerObjectSize);
            TestWorld.Set64(bytes, 0, TestWorld.ModuleBase + playerVt);
            TestWorld.Set64(bytes, personOffset, TestWorld.ModuleBase + im.PersonVtable);
            BitConverter.GetBytes(uid).CopyTo(bytes, personOffset + im.PersonUid);
            players.Add(new PlayerRecord
            {
                Address = address, VtableRva = playerVt, Id = uid, FirstName = $"Player {uid}",
                CurrentAbility = 140, PotentialAbility = 160, HomeReputation = 0, CurrentReputation = 0, WorldReputation = 0, Height = 180,
                Contract = new ContractInfo(0, 0, null, null, club), AttributeScale = profile.AttributeScale, RawAttributes = new byte[54],
                Positions = new byte[14], Personality = new byte[8],
            });
            for (int replica = 0; replica < replicaCount; replica++)
            {
                ulong matchAddress = 0x2000_0000 + (ulong)replica * 0x10_0000 + (ulong)uid * 0x2400;
                var match = memory.Map(matchAddress, 0x2400, find: true);
                copies[replica, uid] = match;
                TestWorld.Set64(match, 0, TestWorld.ModuleBase + im.PlayerVtable);
                TestWorld.Set64(match, im.Data, TestWorld.ModuleBase + im.DataVtable);
                TestWorld.Set64(match, im.SourcePerson, address + (ulong)personOffset);
                TestWorld.Set64(match, im.Fixture, 0x1_0000 + (ulong)replica * 0x1000);
                TestWorld.Set64(match, im.Side, replica == 0 ? 0x2_0000UL : uid < 8 ? 0x2_1000UL : 0x2_2000UL);
                TestWorld.Set16(match, im.InitialCondition, 8079);
                BinaryPrimitives.WriteUInt16LittleEndian(match.AsSpan(im.Condition), states[replica].CondU16);
                BinaryPrimitives.WriteUInt32LittleEndian(match.AsSpan(im.LiveCondition!.Value), states[replica].LiveU32);
                match[im.Morale!.Value] = states[replica].Morale;
            }
        }
        return (new InMatchAbility(memory, profile, TestWorld.ModuleBase), players, copies);
    }

    static int ReadCondition(byte[] data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));

    static OffsetProfile LoadProfile(bool touch) => OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets",
        touch ? "27.1.0+2505719-touch-mac.json" : "27.1.0+2505117-mac.json"));

    static (InMatchAbility Editor, List<PlayerRecord> Players, byte[,][] Copies, Dictionary<int, byte[]> Permanent) BuildFixture(bool touch = false)
    {
        var profile = LoadProfile(touch);
        // Independent vtable/RTTI measurements from each game's ARM64 image, and the permanent player rating offset.
        (uint playerVtable, uint personVtable, int person, int dribbling, uint matchVtable, uint dataVtable) = touch
            ? (0x57FACE0u, 0x57FC578u, 0x2D8, 0xA8, 0x5910CB0u, 0x59104A8u)
            : (0x5655368u, 0x5656C00u, 0x388, 0x158, 0x576BBF0u, 0x576B3E8u);
        var memory = new MatchMemory();
        var players = new List<PlayerRecord>();
        var copies = new byte[2, 16][];
        var permanent = new Dictionary<int, byte[]>();
        for (int uid = 1; uid <= 15; uid++)
        {
            var club = uid < 8 ? United : uid == 8 ? Barcelona : Arsenal;
            ulong address = 0x1000_0000 + (ulong)uid * 0x1000;
            byte[] bytes = memory.Map(address, profile.PlayerObjectSize);
            TestWorld.Set64(bytes, 0, TestWorld.ModuleBase + playerVtable);
            TestWorld.Set64(bytes, person, TestWorld.ModuleBase + personVtable);
            BitConverter.GetBytes(uid).CopyTo(bytes, person + 0xC);
            bytes[dribbling] = 85;
            permanent.Add(uid, bytes);
            players.Add(new PlayerRecord
            {
                Address = address, VtableRva = playerVtable, Id = uid, FirstName = $"Player {uid}",
                CurrentAbility = 140, PotentialAbility = 160, HomeReputation = 0, CurrentReputation = 0, WorldReputation = 0, Height = 180,
                Contract = new ContractInfo(0, 0, null, null, club), AttributeScale = 5, RawAttributes = new byte[54],
                Positions = new byte[14], Personality = new byte[8],
            });
            for (int copy = 0; copy < 2; copy++)
            {
                ulong matchAddress = 0x2000_0000 + (ulong)copy * 0x10_0000 + (ulong)uid * 0x4000; // room for the live condition word past +0x2000
                var im = profile.InMatch!;
                var match = memory.Map(matchAddress, Math.Max(0x1240, (im.LiveCondition ?? 0) + 4), find: true);
                copies[copy, uid] = match;
                TestWorld.Set64(match, 0, TestWorld.ModuleBase + matchVtable);
                TestWorld.Set64(match, 0x470, TestWorld.ModuleBase + dataVtable);
                TestWorld.Set64(match, 0x20, address + (ulong)person);
                TestWorld.Set64(match, 0x280, 0x1_0000 + (ulong)copy * 0x1000);
                TestWorld.Set64(match, 0x288, copy == 0 ? 0x2_0000UL : uid <= 8 ? 0x2_1000UL : 0x2_2000UL);
                match[Crossing] = 45;
                match[Dribbling] = 85;
                match[InjuryProneness] = 15;
                match[Morale] = 12;
                match[Striker] = uid is 1 or 8 ? (byte)20 : (byte)15;
                TestWorld.Set16(match, ConditionInitial, 7500);
                TestWorld.Set16(match, im.Condition, 7500);
                if (im.LiveCondition is { } live) BinaryPrimitives.WriteUInt32LittleEndian(match.AsSpan(live), 750_000);
            }
        }
        return (new InMatchAbility(memory, profile, TestWorld.ModuleBase), players, copies, permanent);
    }

    [Theory]
    [InlineData("27.2.1+2536568-steam", false)]
    [InlineData("27.2.1+2536568-gamepass", false)]
    [InlineData("27.1.0+2505117-steam", true)]
    [InlineData("27.2.0+2531741-gamepass", true)]
    public void Live_session_keeps_unverified_match_profiles_out_of_the_editor(string file, bool available)
    {
        var profile = OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets", file + ".json"));
        foreach (var p in new[] { profile, OffsetProfile.Load(profile.ToJson()) })
        {
            using var session = new GameSession(new MatchMemory(), new GameProcess(1, 0x10000000, 0x10000, p.Build, null), p);
            Assert.True(session.CanWrite);
            Assert.Equal(available, session.InMatch is not null);
        }
    }

    sealed class MatchMemory : IProcessMemory, IMemoryRegions, IRemoteAllocator
    {
        public bool CanWrite => true;
        public ulong Allocate(int bytes) => throw new NotSupportedException();
        readonly FakeMemory memory = new();
        readonly List<MemoryRegion> regions = [];
        public byte[] Map(ulong address, int size, bool find = false)
        {
            if (find) regions.Add(new(address, (ulong)size, false));
            return memory.Map(address, size);
        }
        public bool TryRead(ulong address, Span<byte> value) => memory.TryRead(address, value);
        public bool TryWrite(ulong address, ReadOnlySpan<byte> value) => memory.TryWrite(address, value);
        public IEnumerable<MemoryRegion> EnumerateWritableRegions(ulong imageStart = 0, ulong imageEnd = 0) => regions;
    }
}
