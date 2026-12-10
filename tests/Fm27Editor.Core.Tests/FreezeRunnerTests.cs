using Fm27Editor.Core.Game;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Players;
using Fm27Editor.Core.Staff;

namespace Fm27Editor.Core.Tests;

public sealed class FreezeRunnerTests
{
    sealed class WritableFakeMemory(FakeMemory inner) : IProcessMemory, IRemoteAllocator
    {
        ulong nextAlloc = 0x7100_0000;
        public bool CanWrite => true;
        public bool TryRead(ulong address, Span<byte> buffer) => inner.TryRead(address, buffer);
        public bool TryWrite(ulong address, ReadOnlySpan<byte> data) => inner.TryWrite(address, data);
        public ulong Allocate(int bytes)
        {
            ulong addr = nextAlloc;
            inner.Map(addr, bytes);
            nextAlloc += (ulong)((bytes + 0xFFF) & ~0xFFF);
            return addr;
        }
    }

    static string TempPath() => Path.Combine(Path.GetTempPath(), "fm27-freeze-" + Guid.NewGuid().ToString("N") + ".json");

    static TestWorld WorldWithManagerAndPlayer(int playerId = 2000123586)
    {
        var w = new TestWorld();
        Assert.True(w.Memory.TryWrite(TestWorld.Mainoo + 0x294, BitConverter.GetBytes(playerId)));
        return w;
    }

    static StaffRecord[] HumanManagerStaff(int managerId = 42) =>
    [
        new StaffRecord
        {
            Address = 0x6001_0100,
            StaffAddress = 0x6001_0000,
            Id = managerId,
            Attributes = [],
            Personality = [],
            Kind = new StaffKind(0, 0, 0, null, Manager: true),
        }
    ];

    static GameSession WritableSession(TestWorld w)
    {
        var proc = new GameProcess(1, TestWorld.ModuleBase, 0x1000_0000, "27", null);
        return new GameSession(new WritableFakeMemory(w.Memory), proc, w.Profile, ownMemory: false);
    }

    [Fact]
    public void FreezeRunner_starts_with_valid_entries_when_store_has_missing_or_duplicate_ids()
    {
        var w = WorldWithManagerAndPlayer();
        string path = TempPath();
        try
        {
            using var session = WritableSession(w);
            var players = session.Players.LoadAll();
            var staff = HumanManagerStaff();
            string key = FreezeStore.SaveKey(session.Profile, staff);

            FreezeStore.Save(path, key, new SavedFreezes(
                [
                    new SavedFrozenPlayer(2000123586, [new FrozenAttribute(PlayerAttribute.Crossing, 45, FreezeMode.Fixed)]),
                    new SavedFrozenPlayer(2000123586, [new FrozenAttribute(PlayerAttribute.Crossing, 50, FreezeMode.Fixed)]),
                    new SavedFrozenPlayer(99999999, [new FrozenAttribute(PlayerAttribute.Pace, 80, FreezeMode.Fixed)]),
                ],
                []));

            var runner = new FreezeRunner(session, path, players, [], staff);

            Assert.Single(runner.Players);
            Assert.Equal(2000123586, runner.Players[0].Id);
            Assert.Single(runner.UnresolvedPlayers);
            Assert.Equal(99999999, runner.UnresolvedPlayers[0].Id);
            Assert.Equal(1, runner.UnresolvedCount);

            // Corrupt in-memory Crossing value and run Tick(); valid player is restored and missing entry stays preserved.
            Assert.True(w.Memory.TryWrite(TestWorld.Mainoo + 0x15F, [20]));
            Assert.Equal(1, runner.Tick());
            Assert.Equal(50, w.Bytes(TestWorld.Mainoo + 0x15F, 1)[0]);

            int pruned = runner.PruneUnresolved();
            Assert.Equal(1, pruned);
            Assert.Equal(0, runner.UnresolvedCount);

            var reloaded = FreezeStore.Load(path, key);
            Assert.Single(reloaded.Players);
            Assert.Equal(2000123586, reloaded.Players[0].Id);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void FreezeRunner_still_throws_if_save_root_changes()
    {
        var w = WorldWithManagerAndPlayer();
        string path = TempPath();
        try
        {
            using var session = WritableSession(w);
            var players = session.Players.LoadAll();
            var staff = HumanManagerStaff();
            var runner = new FreezeRunner(session, path, players, [], staff);

            Assert.True(w.Memory.TryWrite(
                TestWorld.ModuleBase + w.Profile.PlayerListRootRva + (ulong)w.Profile.PlayerListBeginOffset,
                BitConverter.GetBytes(0x7000_0000UL)));

            Assert.Throws<StaleObjectException>(() => runner.Tick());
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
