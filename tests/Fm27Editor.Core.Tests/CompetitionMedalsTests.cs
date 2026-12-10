using System.Text;
using Fm27Editor.Core.Competitions;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Tests;

public sealed class CompetitionMedalsTests
{
    [Fact]
    public void Read_decodes_explicit_values_and_defaults_correctly()
    {
        var world = new MedalWorld(minGames: 5, numMedals: 40);
        var access = new CompetitionMedalsAccess(world.Memory, world.Profile, MedalWorld.Module);

        var medals = access.Read(world.Comp);
        Assert.NotNull(medals);
        Assert.Equal(5, medals.MinGames);
        Assert.Equal(40, medals.NumberOfMedals);
        Assert.Equal(5, medals.EffectiveMinGames);
        Assert.Equal(40, medals.EffectiveNumberOfMedals);
        Assert.True(medals.CanWriteMinGames);
        Assert.True(medals.CanWriteNumberOfMedals);

        var defaultsWorld = new MedalWorld(minGames: null, numMedals: null);
        var defaults = new CompetitionMedalsAccess(defaultsWorld.Memory, defaultsWorld.Profile, MedalWorld.Module).Read(defaultsWorld.Comp);
        Assert.NotNull(defaults);
        Assert.Null(defaults.MinGames);
        Assert.Null(defaults.NumberOfMedals);
        Assert.Equal(1, defaults.EffectiveMinGames);
        Assert.Equal(-1, defaults.EffectiveNumberOfMedals);
        Assert.True(defaults.CanWriteMinGames);
        Assert.True(defaults.CanWriteNumberOfMedals);
    }

    [Fact]
    public void Set_updates_existing_mqgm_and_dMoN_in_place_on_both_dictionaries()
    {
        var world = new MedalWorld(minGames: 5, numMedals: 40);
        var access = new CompetitionMedalsAccess(world.Memory, world.Profile, MedalWorld.Module);

        var initial = access.Read(world.Comp)!;
        int allocCalls = 0;
        access.SetMinGames(initial, 0, size => { allocCalls++; return world.AllocRaw(size); });
        access.SetNumberOfMedals(initial, 50, size => { allocCalls++; return world.AllocRaw(size); });

        Assert.Equal(0, allocCalls);
        var after = access.Read(world.Comp)!;
        Assert.Equal(0, after.EffectiveMinGames);
        Assert.Equal(50, after.EffectiveNumberOfMedals);
        Assert.Equal(0, after.SecondaryMinGames!.Value);
        Assert.Equal(50, after.SecondaryNumMedals!.Value);
    }

    [Fact]
    public void SetMinGames_inserts_absent_mqgm_into_full_primary_and_secondary_vectors()
    {
        var world = new MedalWorld(minGames: null, numMedals: 40);
        var access = new CompetitionMedalsAccess(world.Memory, world.Profile, MedalWorld.Module);

        var initial = access.Read(world.Comp)!;
        Assert.Null(initial.MinGames);
        Assert.Equal(1, initial.EffectiveMinGames);

        access.SetMinGames(initial, 0, world.AllocRaw);

        var after = access.Read(world.Comp)!;
        Assert.Equal(0, after.MinGames);
        Assert.Equal(0, after.EffectiveMinGames);
        Assert.Equal(0, after.SecondaryMinGames!.Value);
        Assert.Equal(40, after.EffectiveNumberOfMedals);
    }

    [Fact]
    public void Set_guards_stale_values_and_out_of_range_inputs()
    {
        var world = new MedalWorld(minGames: 5, numMedals: 40);
        var access = new CompetitionMedalsAccess(world.Memory, world.Profile, MedalWorld.Module);
        var snap = access.Read(world.Comp)!;

        Assert.Throws<ArgumentOutOfRangeException>(() => access.SetMinGames(snap, -1, world.AllocRaw));
        Assert.Throws<ArgumentOutOfRangeException>(() => access.SetMinGames(snap, CompetitionMedalsAccess.MaxMinGames + 1, world.AllocRaw));
        Assert.Throws<ArgumentOutOfRangeException>(() => access.SetNumberOfMedals(snap, -2, world.AllocRaw));
        Assert.Throws<ArgumentOutOfRangeException>(() => access.SetNumberOfMedals(snap, CompetitionMedalsAccess.MaxNumberOfMedals + 1, world.AllocRaw));

        world.Memory.TryWrite(snap.PrimaryMinGames.ValueNodeAddress!.Value + 8, BitConverter.GetBytes(3));
        Assert.Throws<StaleObjectException>(() => access.SetMinGames(snap, 0, world.AllocRaw));

        var missingWorld = new MedalWorld(minGames: null, numMedals: null);
        var missingAccess = new CompetitionMedalsAccess(missingWorld.Memory, missingWorld.Profile, MedalWorld.Module);
        var missingSnap = missingAccess.Read(missingWorld.Comp)!;
        missingWorld.Memory.TryWrite(missingSnap.PrimaryMinGames.HeaderAddress + 8, BitConverter.GetBytes(missingSnap.PrimaryMinGames.End + 16));
        Assert.Throws<StaleObjectException>(() => missingAccess.SetMinGames(missingSnap, 0, missingWorld.AllocRaw));
    }

    sealed class MedalWorld
    {
        public const ulong Module = 0x1000_0000_0000;
        public OffsetProfile Profile { get; } = OffsetProfile.LoadFile(
            Path.Combine(AppContext.BaseDirectory, "offsets", "27.1.1+2511875-gamepass.json"));
        public FakeMemory Memory { get; } = new();
        public CompetitionRecord Comp { get; }

        readonly ulong intTraits;
        ulong next = 0x3000_0000;

        public MedalWorld(int? minGames, int? numMedals)
        {
            var c = Profile.Competition!;
            var p = c.PrizeMoney!;

            intTraits = AllocRaw(0x20);
            ulong compAddr = Alloc(0x1B0, out var compBytes);
            ulong holderAddr = Alloc(0x100, out var holderBytes);

            TestWorld.Set64(compBytes, 0, Module + c.VtableRva);
            BitConverter.GetBytes(1301397).CopyTo(compBytes, c.Id!.Value);
            TestWorld.Set64(compBytes, p.Holder, holderAddr);
            TestWorld.Set64(holderBytes, 0, Module + p.HolderVtableRva);

            BuildDict(holderAddr + CompetitionMedalsAccess.PrimaryDictOffset, minGames, numMedals);
            BuildDict(holderAddr + CompetitionMedalsAccess.SecondaryDictOffset, minGames, numMedals);

            Comp = new(compAddr, 640, 1301397, "UEFA Super Cup", "UEFA Super Cup", 150, 0, 0, 0, 0, null, null, 0x12);
        }

        void BuildDict(ulong headerAddr, int? minGames, int? numMedals)
        {
            var items = new List<(string Key, int Value)> { ("srev", 1), ("raey", 2000) };
            if (minGames is { } mg) items.Add((CompetitionMedalsAccess.MinGamesKey, mg));
            if (numMedals is { } nm) items.Add((CompetitionMedalsAccess.NumberOfMedalsKey, nm));

            ulong buf = Alloc(items.Count * 16, out var bufBytes);
            for (int i = 0; i < items.Count; i++)
            {
                ulong node = Alloc(16, out var nodeBytes);
                TestWorld.Set64(nodeBytes, 0, intTraits);
                BitConverter.GetBytes(items[i].Value).CopyTo(nodeBytes, 8);

                Encoding.ASCII.GetBytes(items[i].Key).CopyTo(bufBytes, i * 16);
                TestWorld.Set64(bufBytes, i * 16 + 8, node);
            }

            byte[] header = new byte[24];
            TestWorld.Set64(header, 0, buf);
            TestWorld.Set64(header, 8, buf + (ulong)(items.Count * 16));
            TestWorld.Set64(header, 16, buf + (ulong)(items.Count * 16));
            Memory.TryWrite(headerAddr, header);
        }

        public ulong AllocRaw(int length)
        {
            ulong addr = next;
            next += 0x1000;
            Memory.Map(addr, length);
            return addr;
        }

        ulong Alloc(int length, out byte[] bytes)
        {
            ulong addr = next;
            next += 0x1000;
            bytes = Memory.Map(addr, length);
            return addr;
        }
    }
}
