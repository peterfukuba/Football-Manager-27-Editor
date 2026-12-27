using Fm27Editor.Core.Competitions;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Tests;

public sealed class CompetitionFixtureSubstitutionTests
{
    [Fact]
    public void ReadUpcoming_returns_matchday_and_future_fixtures_for_target_competition_only()
    {
        var world = new FixtureWorld();
        var access = new CompetitionFixtureSubstitutionAccess(world.Memory, world.Profile, FixtureWorld.Module);
        Assert.True(access.IsSupported);

        var upcoming = access.ReadUpcoming(world.TargetComp);
        Assert.Equal(2, upcoming.Count);
        Assert.Equal([world.MatchdayFixture, world.FutureFixture], upcoming.Select(f => f.Address).ToArray());
        Assert.Equal([new DateOnly(2026, 8, 8), new DateOnly(2026, 8, 12)], upcoming.Select(f => f.Date).ToArray());
        Assert.Equal([(byte)0x3D, (byte)0x12], upcoming.Select(f => f.CurrentRules).ToArray());
    }

    [Fact]
    public void Apply_updates_only_differing_fixtures_and_reads_back()
    {
        var world = new FixtureWorld();
        var access = new CompetitionFixtureSubstitutionAccess(world.Memory, world.Profile, FixtureWorld.Module);
        var upcoming = access.ReadUpcoming(world.TargetComp);

        int updated = access.Apply(world.TargetComp, upcoming, 0x12);
        Assert.Equal(1, updated);

        int subsOff = world.Profile.Competition!.Fixtures!.SubstitutionRules!.Value;
        Assert.Equal((byte)0x12, world.Memory.Read(world.MatchdayFixture + (ulong)subsOff, 1)[0]);
        Assert.Equal((byte)0x12, world.Memory.Read(world.FutureFixture + (ulong)subsOff, 1)[0]);
        Assert.Equal((byte)0x3D, world.Memory.Read(world.PastFixture + (ulong)subsOff, 1)[0]);
        Assert.Equal((byte)0x49, world.Memory.Read(world.OtherCompFixture + (ulong)subsOff, 1)[0]);
    }

    [Fact]
    public void Apply_guards_stale_fixture_and_rejects_override_none()
    {
        var world = new FixtureWorld();
        var access = new CompetitionFixtureSubstitutionAccess(world.Memory, world.Profile, FixtureWorld.Module);
        var upcoming = access.ReadUpcoming(world.TargetComp);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            access.Apply(world.TargetComp, upcoming, CompetitionWriter.SubstitutionRulesNone));

        int subsOff = world.Profile.Competition!.Fixtures!.SubstitutionRules!.Value;
        world.Memory.Inner.TryWrite(world.MatchdayFixture + (ulong)subsOff, [(byte)0x11]);
        Assert.Throws<StaleObjectException>(() => access.Apply(world.TargetComp, upcoming, 0x12));

        var world2 = new FixtureWorld();
        var access2 = new CompetitionFixtureSubstitutionAccess(world2.Memory, world2.Profile, FixtureWorld.Module);
        var upcoming2 = access2.ReadUpcoming(world2.TargetComp);
        world2.Memory.Inner.TryWrite(world2.MatchdayFixture, BitConverter.GetBytes(0xDEADBEEFUL));
        Assert.Throws<StaleObjectException>(() => access2.Apply(world2.TargetComp, upcoming2, 0x12));
    }

    [Fact]
    public void A_rescheduled_or_reassigned_second_match_invalidates_the_whole_preview()
    {
        foreach (bool moved in new[] { false, true })
        {
            var world = new FixtureWorld();
            var access = new CompetitionFixtureSubstitutionAccess(world.Memory, world.Profile, FixtureWorld.Module);
            var preview = access.ReadUpcoming(world.TargetComp);
            var layout = world.Profile.Competition!.Fixtures!;
            if (moved)
                world.Memory.Inner.TryWrite(preview[1].NameAddress + (ulong)layout.Competition, BitConverter.GetBytes(0UL));
            else
                world.Memory.Inner.TryWrite(world.FutureFixture + (ulong)layout.Date, BitConverter.GetBytes((ushort)1));
            Assert.Throws<StaleObjectException>(() => access.Apply(world.TargetComp, preview, 0x49));
            Assert.Equal(0x3D, world.Memory.Read(world.MatchdayFixture + (ulong)layout.SubstitutionRules!.Value, 1)[0]);
        }
    }

    sealed class FixtureWorld
    {
        public const ulong Module = 0x1000_0000_0000;
        public OffsetProfile Profile { get; } = OffsetProfile.LoadFile(
            Path.Combine(AppContext.BaseDirectory, "offsets", "27.1.1+2511875-gamepass.json"));
        public SimulatedMemory Memory { get; } = new();
        public CompetitionRecord TargetComp { get; }
        public ulong PastFixture { get; }
        public ulong MatchdayFixture { get; }
        public ulong FutureFixture { get; }
        public ulong OtherCompFixture { get; }

        ulong next = 0x2000_0000;

        public FixtureWorld()
        {
            var comp = Profile.Competition!;
            var fixtures = comp.Fixtures!;
            var clock = Profile.GameDate!.Primary!;

            ulong targetCompAddr = Alloc(0x1B0, out _);
            ulong otherCompAddr = Alloc(0x1B0, out _);
            TargetComp = new(targetCompAddr, 640, 1301397, "UEFA Super Cup", "UEFA Super Cup", 150, 0, 0, 0, 0, null, null, 0x12);

            ulong targetName = Alloc(0x30, out var targetNameBytes);
            TestWorld.Set64(targetNameBytes, 0, Module + fixtures.NameVtable);
            TestWorld.Set64(targetNameBytes, fixtures.Competition, targetCompAddr);

            ulong otherName = Alloc(0x30, out var otherNameBytes);
            TestWorld.Set64(otherNameBytes, 0, Module + fixtures.NameVtable);
            TestWorld.Set64(otherNameBytes, fixtures.Competition, otherCompAddr);

            SetupClock(clock, EncodeDate(new DateOnly(2026, 8, 8)));

            PastFixture = AddFixture(targetName, new DateOnly(2026, 8, 7), 0x3D);
            MatchdayFixture = AddFixture(targetName, new DateOnly(2026, 8, 8), 0x3D);
            FutureFixture = AddFixture(targetName, new DateOnly(2026, 8, 12), 0x12);
            OtherCompFixture = AddFixture(otherName, new DateOnly(2026, 8, 12), 0x49);

            ulong AddFixture(ulong nameAddr, DateOnly date, byte subRule)
            {
                ulong addr = Alloc(0x58, out var bytes);
                Memory.Regions.Add(new(addr, 0x58, false));
                TestWorld.Set64(bytes, 0, Module + fixtures.FixtureVtable);
                TestWorld.Set64(bytes, fixtures.Name, nameAddr);
                BitConverter.GetBytes(EncodeDate(date)).CopyTo(bytes, fixtures.Date);
                bytes[fixtures.SubstitutionRules!.Value] = subRule;
                return addr;
            }
        }

        static uint EncodeDate(DateOnly d) => (uint)((d.Year << 16) | (d.DayOfYear & 0x1FF));

        void SetupClock(DateChain clock, uint encodedDate)
        {
            ulong obj = Alloc(clock.PointerOffset is { } pOff ? pOff + 8 : clock.DateOffset + 4, out var objBytes);
            var rootBytes = Memory.Inner.Map(Module + clock.RootRva, 8);
            TestWorld.Set64(rootBytes, 0, obj);
            if (clock.ObjectVtableRva is { } vt) TestWorld.Set64(objBytes, 0, Module + vt);
            var node = objBytes;
            if (clock.PointerOffset is { } pointer)
            {
                Alloc(clock.DateOffset + 4, out node);
                TestWorld.Set64(objBytes, pointer, next - 0x1000);
            }
            BitConverter.GetBytes(encodedDate).CopyTo(node, clock.DateOffset);
        }

        ulong Alloc(int length, out byte[] bytes)
        {
            ulong addr = next;
            next += 0x1000;
            bytes = Memory.Inner.Map(addr, length);
            return addr;
        }
    }

    sealed class SimulatedMemory : IProcessMemory, IMemoryRegions
    {
        public FakeMemory Inner { get; } = new();
        public List<MemoryRegion> Regions { get; } = [];
        public IEnumerable<MemoryRegion> EnumerateWritableRegions(ulong imageStart = 0, ulong imageEnd = 0) => Regions;
        public bool TryRead(ulong address, Span<byte> destination) => Inner.TryRead(address, destination);
        public bool TryWrite(ulong address, ReadOnlySpan<byte> data) => Inner.TryWrite(address, data);
    }
}
