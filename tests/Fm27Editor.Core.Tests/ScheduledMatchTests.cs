using Fm27Editor.Core.Competitions;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;

namespace Fm27Editor.Core.Tests;

public sealed class ScheduledMatchTests
{
    const ulong Module = 0x1000_0000_0000, Home = 0x5000, Away = 0x6000, League = 0x7000;
    static readonly DateOnly Today = new(2028, 9, 5);

    /// <summary>Every shipped build whose profile knows fixtures, so a layout that lacks a field fails here and not in the game.</summary>
    public static TheoryData<string> Builds()
    {
        var data = new TheoryData<string>();
        foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "offsets"), "27.2.1*.json"))
            if (OffsetProfile.LoadFile(path).Competition?.Fixtures is not null) data.Add(Path.GetFileName(path));
        return data;
    }

    [Theory]
    [MemberData(nameof(Builds))]
    public void Reads_the_matches_still_to_be_played_once_each_and_in_order(string file)
    {
        var world = new World(OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets", file)));
        ulong name = world.Name(League), broken = world.Name(League, valid: false);
        world.Match(new(2028, 9, 9), Home, Away, name);
        world.Match(new(2028, 9, 4), Home, Away, name);     // played
        world.Match(new(2028, 9, 5), Away, Home, name);     // today counts
        world.Match(new(2028, 9, 9), Home, Away, name);     // the same match held twice
        world.Match(new(2028, 9, 6), Home, Away, broken);   // competition record of another class
        world.Match(new(2028, 9, 7), 0, 0, name);           // nobody drawn yet
        world.Match(new(2028, 9, 8), Home, Away, name, valid: false);

        var matches = new ScheduledMatchReader(world.Memory, world.Profile, Module).ReadUpcoming(Today);

        Assert.Equal(
        [
            new ScheduledMatch(new(2028, 9, 5), Away, Home, League),
            new ScheduledMatch(new(2028, 9, 6), Home, Away, 0),
            new ScheduledMatch(new(2028, 9, 9), Home, Away, League),
        ], matches);
    }

    [Fact]
    public void Stops_when_cancelled()
    {
        var world = new World(OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets", "27.2.1+2536568-gamepass.json")));
        world.Match(new(2028, 9, 9), Home, Away, world.Name(League));
        Assert.ThrowsAny<OperationCanceledException>(() =>
            new ScheduledMatchReader(world.Memory, world.Profile, Module).ReadUpcoming(Today, new CancellationToken(canceled: true)));
    }

    sealed class World(OffsetProfile profile)
    {
        ulong next = 0x2000_0000;
        LeagueFixtureOffsets F => Profile.Competition!.Fixtures!;
        public OffsetProfile Profile { get; } = profile;
        public RegionMemory Memory { get; } = new();

        public ulong Name(ulong competition, bool valid = true)
        {
            ulong at = Alloc(F.Competition + 8, out var bytes);
            TestWorld.Set64(bytes, 0, Module + F.NameVtable + (valid ? 0u : 8u));
            TestWorld.Set64(bytes, F.Competition, competition);
            return at;
        }

        public void Match(DateOnly date, ulong home, ulong away, ulong name, bool valid = true)
        {
            ulong at = Alloc(0x60, out var bytes);
            Memory.Regions.Add(new(at, 0x60, false));
            TestWorld.Set64(bytes, 0, Module + F.FixtureVtable + (valid ? 0u : 8u));
            TestWorld.Set64(bytes, F.Home, home);
            TestWorld.Set64(bytes, F.Away, away);
            TestWorld.Set64(bytes, F.Name, name);
            // The game keeps flags above the nine bits of the day; 0x8A00 is what real records carry on promise dates.
            BitConverter.GetBytes((ushort)(date.DayOfYear | 0x8A00)).CopyTo(bytes, F.Date);
            BitConverter.GetBytes((ushort)date.Year).CopyTo(bytes, F.Date + 2);
        }

        ulong Alloc(int length, out byte[] bytes)
        {
            ulong at = next;
            next += 0x1000;
            bytes = Memory.Inner.Map(at, length);
            return at;
        }
    }

    sealed class RegionMemory : IProcessMemory, IMemoryRegions
    {
        public FakeMemory Inner { get; } = new();
        public List<MemoryRegion> Regions { get; } = [];
        public IEnumerable<MemoryRegion> EnumerateWritableRegions(ulong imageStart = 0, ulong imageEnd = 0) => Regions;
        public bool TryRead(ulong address, Span<byte> destination) => Inner.TryRead(address, destination);
        public bool TryWrite(ulong address, ReadOnlySpan<byte> data) => Inner.TryWrite(address, data);
    }
}
