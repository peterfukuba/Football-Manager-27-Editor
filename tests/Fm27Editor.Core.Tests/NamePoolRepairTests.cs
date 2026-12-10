using System.Text;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Tests;

public class NamePoolRepairTests
{
    const ulong Module = 0x7FF000000000;

    static ulong MapNativeString(FakeMemory mem, ulong stringAddr, int tag, int refCount, string text, int allocPayloadBytes = 16)
    {
        var utf8 = Encoding.UTF8.GetBytes(text);
        int sizeWord = utf8.Length + 9;
        var block = mem.Map(stringAddr - 0x0C, 0x10 + Math.Max(allocPayloadBytes, utf8.Length + 1));
        BitConverter.GetBytes(sizeWord).CopyTo(block, 0x00);
        BitConverter.GetBytes(tag).CopyTo(block, 0x04);
        BitConverter.GetBytes(refCount).CopyTo(block, 0x08);
        BitConverter.GetBytes(utf8.Length).CopyTo(block, 0x0C);
        utf8.CopyTo(block, 0x10);
        return stringAddr;
    }

    static void MapEntry(FakeMemory mem, ulong entryAddr, ulong stringAddr, int id, ushort lang)
    {
        var entry = mem.Map(entryAddr, 0x18);
        BitConverter.GetBytes(stringAddr).CopyTo(entry, 0x00);
        BitConverter.GetBytes(id).CopyTo(entry, 0x08);
        BitConverter.GetBytes(lang).CopyTo(entry, 0x0C);
        BitConverter.GetBytes((ushort)1).CopyTo(entry, 0x0E);
    }

    static PlayerRecord MapPlayer(FakeMemory mem, OffsetProfile profile, ulong addr, int id, ulong firstEntry, ulong lastEntry)
    {
        var obj = mem.Map(addr, 0x600);
        uint vt = profile.PlayerVtableRvas[0];
        BitConverter.GetBytes(Module + vt).CopyTo(obj, 0);
        BitConverter.GetBytes(id).CopyTo(obj, profile.Fields.Id!.Value);
        BitConverter.GetBytes(firstEntry).CopyTo(obj, profile.Fields.FirstName);
        BitConverter.GetBytes(lastEntry).CopyTo(obj, profile.Fields.LastName);
        return new PlayerReader(mem, profile).Decode(addr, obj, vt);
    }

    [Theory]
    [InlineData("27.0.1+2503222-steam.json")]
    [InlineData("27.0.1+2494687-gamepass.json")]
    public void Plan_and_apply_restores_shared_entries_reuses_slabs_and_repoints_players(string profileFile)
    {
        var mem = new FakeMemory();
        var profile = OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets", profileFile));

        // Good shared strings still referenced elsewhere
        ulong strJakub = MapNativeString(mem, 0x20001000, 0x260, 16, "Jakub");
        ulong strElvis = MapNativeString(mem, 0x20002000, 0x25F, 90, "Elvis");
        ulong strNguyen = MapNativeString(mem, 0x20003000, 0x25F, 51, "Nguyen");
        ulong strWilliams = MapNativeString(mem, 0x20004000, 0x25F, 5, "Williams");
        ulong strAllen = MapNativeString(mem, 0x20005000, 0x25F, 5, "Allen");

        // Detached 32-byte slabs written by FM Studio 27 (refCount = 1)
        ulong slabWilliamsPhuc = MapNativeString(mem, 0x20006000, 0x261, 1, "Williams Phuc");
        ulong slabAllenBao = MapNativeString(mem, 0x20007000, 0x25F, 1, "Allen Bao");

        // 4 corrupted shared entries + 3 clean target entries for the 2 regen sons
        const ulong entryPolishFirst = 0x30001000, entryAlbanianFirst = 0x30002000,
            entryPolishLast = 0x30003000, entryAlbanianLast = 0x30004000,
            entryVnNguyen = 0x30005000, entryWilliams = 0x30006000, entryAllen = 0x30007000;

        MapEntry(mem, entryPolishFirst, slabWilliamsPhuc, 35850, 0xA1);
        MapEntry(mem, entryAlbanianFirst, slabAllenBao, 6742, 0x7E);
        MapEntry(mem, entryPolishLast, strNguyen, 7166, 0xA1);
        MapEntry(mem, entryAlbanianLast, strNguyen, 46596, 0x7E);
        MapEntry(mem, entryVnNguyen, strNguyen, 317528, 0x5A);
        MapEntry(mem, entryWilliams, strWilliams, 1001, 0x02);
        MapEntry(mem, entryAllen, strAllen, 1002, 0x02);

        var kiwior = MapPlayer(mem, profile, 0x40001000, 96070584, entryPolishFirst, entryPolishLast);
        var kabashi = MapPlayer(mem, profile, 0x40002000, 43050241, entryAlbanianFirst, entryAlbanianLast);
        var son1 = MapPlayer(mem, profile, 0x40003000, 2002226879, entryPolishFirst, entryPolishLast);
        var son2 = MapPlayer(mem, profile, 0x40004000, 2002226876, entryAlbanianFirst, entryAlbanianLast);
        var vnPlayer = MapPlayer(mem, profile, 0x40005000, 123456, entryWilliams, entryVnNguyen);

        var repair = new NamePoolRepair(mem, profile, Module);
        Assert.Equal("Williams Phuc", repair.ReadPlayerNameEntry(kiwior, false)?.Text);
        Assert.Equal("Nguyen", repair.ReadPlayerNameEntry(kiwior, true)?.Text);

        var plan = repair.Plan(
            [
                new(entryPolishFirst, "Williams Phuc", strJakub, "Jakub"),
                new(entryAlbanianFirst, "Allen Bao", strElvis, "Elvis"),
            ],
            [
                new(entryPolishLast, "Nguyen", slabWilliamsPhuc, "Williams Phuc", "Głogowski"),
                new(entryAlbanianLast, "Nguyen", slabAllenBao, "Allen Bao", "Sulejmani"),
            ],
            [
                new(son1, entryWilliams, entryVnNguyen),
                new(son2, entryAllen, entryVnNguyen),
            ]);

        repair.Apply(plan);

        uint vt = profile.PlayerVtableRvas[0];
        var reader = new PlayerReader(mem, profile);
        var kiwiorAfter = reader.Decode(kiwior.Address, mem.Read(kiwior.Address, 0x600), vt);
        var kabashiAfter = reader.Decode(kabashi.Address, mem.Read(kabashi.Address, 0x600), vt);
        var son1After = reader.Decode(son1.Address, mem.Read(son1.Address, 0x600), vt);
        var son2After = reader.Decode(son2.Address, mem.Read(son2.Address, 0x600), vt);
        var vnAfter = reader.Decode(vnPlayer.Address, mem.Read(vnPlayer.Address, 0x600), vt);

        Assert.Equal("Jakub", kiwiorAfter.FirstName);
        Assert.Equal("Głogowski", kiwiorAfter.LastName);
        Assert.Equal("Elvis", kabashiAfter.FirstName);
        Assert.Equal("Sulejmani", kabashiAfter.LastName);
        Assert.Equal("Williams", son1After.FirstName);
        Assert.Equal("Nguyen", son1After.LastName);
        Assert.Equal("Allen", son2After.FirstName);
        Assert.Equal("Nguyen", son2After.LastName);
        Assert.Equal("Nguyen", vnAfter.LastName);

        // Verify slab headers (sizeWord = utf8Len + 9, tag preserved, refCount == 1) and shared refCounts
        Assert.Equal(17, BitConverter.ToInt32(mem.Read(strJakub - 0x04, 4)));
        Assert.Equal(91, BitConverter.ToInt32(mem.Read(strElvis - 0x04, 4)));
        Assert.Equal(49, BitConverter.ToInt32(mem.Read(strNguyen - 0x04, 4)));
        Assert.Equal(19, BitConverter.ToInt32(mem.Read(slabWilliamsPhuc - 0x0C, 4)));
        Assert.Equal(0x261, BitConverter.ToInt32(mem.Read(slabWilliamsPhuc - 0x08, 4)));
        Assert.Equal(1, BitConverter.ToInt32(mem.Read(slabWilliamsPhuc - 0x04, 4)));
        Assert.Equal(18, BitConverter.ToInt32(mem.Read(slabAllenBao - 0x0C, 4)));
        Assert.Equal(0x25F, BitConverter.ToInt32(mem.Read(slabAllenBao - 0x08, 4)));
        Assert.Equal(1, BitConverter.ToInt32(mem.Read(slabAllenBao - 0x04, 4)));
    }

    [Fact]
    public void Plan_refuses_unsafe_slab_reuse()
    {
        var mem = new FakeMemory();
        var profile = OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets", "27.0.1+2503222-steam.json"));

        ulong strJakub = MapNativeString(mem, 0x20001000, 0x260, 16, "Jakub");
        ulong strNguyen = MapNativeString(mem, 0x20003000, 0x25F, 51, "Nguyen");
        ulong slabUsedByTwo = MapNativeString(mem, 0x20006000, 0x261, 2, "Williams Phuc");
        ulong slabDetached = MapNativeString(mem, 0x20007000, 0x25F, 1, "Allen Bao");
        ulong strNotDetached = MapNativeString(mem, 0x20008000, 0x25F, 1, "OtherOne");

        MapEntry(mem, 0x30001000, slabUsedByTwo, 1, 0xA1);
        MapEntry(mem, 0x30002000, slabDetached, 2, 0x7E);
        MapEntry(mem, 0x30003000, strNguyen, 3, 0xA1);

        var repair = new NamePoolRepair(mem, profile, Module);

        // Slab refCount > 1 cannot be reused even after detaching entry 0x30001000.
        Assert.Throws<InvalidOperationException>(() => repair.Plan(
            [new(0x30001000, "Williams Phuc", strJakub, "Jakub")],
            [new(0x30003000, "Nguyen", slabUsedByTwo, "Williams Phuc", "Głogowski")],
            []));

        // Slab not detached by sharedReplacements cannot be reused.
        Assert.Throws<InvalidOperationException>(() => repair.Plan(
            [],
            [new(0x30003000, "Nguyen", strNotDetached, "OtherOne", "Głogowski")],
            []));

        // Replacement string > 15 UTF-8 bytes does not fit 32-byte short slab.
        Assert.Throws<InvalidOperationException>(() => repair.Plan(
            [new(0x30002000, "Allen Bao", strJakub, "Jakub")],
            [new(0x30003000, "Nguyen", slabDetached, "Allen Bao", "VeryLongLastNameOver15Bytes")],
            []));
    }
}
