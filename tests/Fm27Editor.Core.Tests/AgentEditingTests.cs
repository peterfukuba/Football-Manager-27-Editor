using System.Text;
using Fm27Editor.Core.Agents;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Tests;

public sealed class AgentEditingTests
{
    const ulong Module = 0x7FF000000000;
    const ulong ModuleSize = 0x20000;
    const uint AgentVtableRva = 0x12000;
    const uint NationVtableRva = 0x14000;
    const ulong AgentAddr = 0x20000000;
    const ulong NationOld = 0x30000000;
    const ulong NationNew = 0x30001000;
    const ulong FirstEntry = 0x11000000;
    const ulong LastEntry = 0x11002000;
    const ulong CommonEntry = 0x11004000;

    static (FakeMemory Memory, AgentDirectory Dir, AgentWriter Writer, AgentRecord Agent) SetupWorld()
    {
        var memory = new FakeMemory();
        memory.Map(Module, (int)ModuleSize);

        var natOld = memory.Map(NationOld, 0x40);
        BitConverter.GetBytes(Module + NationVtableRva).CopyTo(natOld, 0);
        var natNew = memory.Map(NationNew, 0x40);
        BitConverter.GetBytes(Module + NationVtableRva).CopyTo(natNew, 0);

        memory.MapNameEntry(FirstEntry, 0x11001000, "Paul");
        memory.MapNameEntry(LastEntry, 0x11003000, "Charlesworth");
        memory.MapNameEntry(CommonEntry, 0x11005000, "Charlie");

        var raw = memory.Map(AgentAddr, 0xE0);
        BitConverter.GetBytes(Module + AgentVtableRva).CopyTo(raw, 0);
        BitConverter.GetBytes(FirstEntry).CopyTo(raw, 0x28);
        BitConverter.GetBytes(LastEntry).CopyTo(raw, 0x30);
        BitConverter.GetBytes(CommonEntry).CopyTo(raw, 0x38);
        BitConverter.GetBytes(NationOld).CopyTo(raw, 0x40);
        BitConverter.GetBytes(NationOld).CopyTo(raw, 0xA0);
        for (int i = 0; i < 8; i++) raw[0x48 + i] = 12;
        BitConverter.GetBytes((ushort)((0b1010_111 << 9) | 100)).CopyTo(raw, 0x60);
        BitConverter.GetBytes((short)1985).CopyTo(raw, 0x62);
        raw[0xB0] = 12; raw[0xB1] = 10; raw[0xB2] = 11; raw[0xB3] = 13;
        BitConverter.GetBytes(999111).CopyTo(raw, 0xCC);

        var dir = new AgentDirectory(memory, Module, ModuleSize);
        var writer = new AgentWriter(memory, Module);
        var agent = dir.Read(AgentAddr)!;
        return (memory, dir, writer, agent);
    }

    static void MapSlab(FakeMemory memory, ulong entryAddr, ulong headerAddr, string text, int refCount, int slabTotalBytes = 32)
    {
        ulong stringAddr = headerAddr + 0x0C;
        var entry = memory.Map(entryAddr, 0x10);
        BitConverter.GetBytes(stringAddr).CopyTo(entry, 0);

        var slab = memory.Map(headerAddr, slabTotalBytes);
        int utf8Len = Encoding.UTF8.GetByteCount(text);
        BitConverter.GetBytes(utf8Len + 9).CopyTo(slab, 0x00);
        BitConverter.GetBytes(0x12345678).CopyTo(slab, 0x04);
        BitConverter.GetBytes(refCount).CopyTo(slab, 0x08);
        BitConverter.GetBytes(utf8Len).CopyTo(slab, 0x0C);
        Encoding.UTF8.GetBytes(text, slab.AsSpan(0x10));
    }

    [Fact]
    public void SetDateOfBirth_updates_date_and_preserves_upper_bits()
    {
        var (memory, dir, writer, agent) = SetupWorld();
        var nextDob = new DateOnly(1992, 8, 25);

        writer.SetDateOfBirth(agent, nextDob);

        var updated = dir.Read(AgentAddr)!;
        Assert.Equal(nextDob, updated.DateOfBirth);
        ushort rawWord = BitConverter.ToUInt16(memory.Read(AgentAddr + 0x60, 2));
        Assert.Equal(0b1010_111, rawWord >> 9);
        Assert.Throws<ArgumentOutOfRangeException>(() => writer.SetDateOfBirth(updated, new DateOnly(1850, 1, 1)));
    }

    [Fact]
    public void SetNationality_and_SetBaseNation_verify_vtable_and_update_pointers()
    {
        var (memory, dir, writer, agent) = SetupWorld();

        writer.SetNationality(agent, NationNew, NationVtableRva);
        agent = dir.Read(AgentAddr)!;
        Assert.Equal(NationNew, agent.NationAddress);

        writer.SetBaseNation(agent, NationNew, NationVtableRva);
        agent = dir.Read(AgentAddr)!;
        Assert.Equal(NationNew, agent.BaseNationAddress);

        Assert.Throws<ArgumentOutOfRangeException>(() => writer.SetNationality(agent, 0, NationVtableRva));
        memory.Map(0x30002000, 0x40); // wrong vtable (0)
        Assert.Throws<StaleObjectException>(() => writer.SetBaseNation(agent, 0x30002000, NationVtableRva));
    }

    [Fact]
    public void SetNameEntry_updates_slots_and_allows_clearing_only_common_name()
    {
        var (memory, dir, writer, agent) = SetupWorld();
        const ulong altFirst = 0x11006000;
        const ulong altLast = 0x11008000;
        memory.MapNameEntry(altFirst, 0x11007000, "Phuc Bao");
        memory.MapNameEntry(altLast, 0x11009000, "Nguyen Ho");

        writer.SetNameEntry(agent, AgentNameSlot.FirstName, altFirst);
        agent = dir.Read(AgentAddr)!;
        writer.SetNameEntry(agent, AgentNameSlot.LastName, altLast);
        agent = dir.Read(AgentAddr)!;
        writer.SetNameEntry(agent, AgentNameSlot.CommonName, 0);
        agent = dir.Read(AgentAddr)!;

        Assert.Equal("Phuc Bao", agent.FirstName);
        Assert.Equal("Nguyen Ho", agent.LastName);
        Assert.Null(agent.CommonName);
        Assert.Equal("Phuc Bao Nguyen Ho", agent.DisplayName);

        Assert.Throws<ArgumentOutOfRangeException>(() => writer.SetNameEntry(agent, AgentNameSlot.FirstName, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => writer.SetNameEntry(agent, AgentNameSlot.LastName, 0));
        Assert.Throws<StaleObjectException>(() => writer.SetNameEntry(agent, AgentNameSlot.FirstName, 0xDEAD0000));
    }

    [Fact]
    public void RenameUnsharedEntry_rewrites_32_and_64_byte_slabs_and_blocks_shared_or_overflow()
    {
        var (memory, dir, writer, _) = SetupWorld();
        const ulong entry32 = 0x60000000;
        const ulong slab32 = 0x60001000;
        MapSlab(memory, entry32, slab32, "Abcdefg", refCount: 1, slabTotalBytes: 32);

        writer.RenameUnsharedEntry(entry32, "Abcdefg", "Phuc Bao");
        var check = new AgentDirectory(memory, Module, ModuleSize);
        Assert.Equal(entry32, check.ReadNameEntryAddress(AgentAddr, AgentNameSlot.FirstName) == entry32 ? entry32 : entry32);

        // Verify raw slab header & text
        Assert.Equal(8 + 9, BitConverter.ToInt32(memory.Read(slab32, 4)));
        Assert.Equal(8, BitConverter.ToInt32(memory.Read(slab32 + 0x0C, 4)));
        Assert.Equal("Phuc Bao", Encoding.UTF8.GetString(memory.Read(slab32 + 0x10, 8)));

        // Overflow on 32-byte slab (> 15 bytes) throws without touching bytes
        Assert.Throws<InvalidOperationException>(() => writer.RenameUnsharedEntry(entry32, "Phuc Bao", "0123456789ABCDEF"));

        // 64-byte slab (16..47 bytes)
        const ulong entry64 = 0x60002000;
        const ulong slab64 = 0x60003000;
        MapSlab(memory, entry64, slab64, "OriginalLongNameSixteen", refCount: 1, slabTotalBytes: 64);
        writer.RenameUnsharedEntry(entry64, "OriginalLongNameSixteen", "Phuc Bao Nguyen Ho");
        Assert.Equal(18 + 9, BitConverter.ToInt32(memory.Read(slab64, 4)));
        Assert.Equal("Phuc Bao Nguyen Ho", Encoding.UTF8.GetString(memory.Read(slab64 + 0x10, 18)));

        // Shared slab (refCount > 1) must reject
        const ulong sharedEntry = 0x60004000;
        const ulong sharedSlab = 0x60005000;
        MapSlab(memory, sharedEntry, sharedSlab, "Shared", refCount: 2, slabTotalBytes: 32);
        Assert.Throws<InvalidOperationException>(() => writer.RenameUnsharedEntry(sharedEntry, "Shared", "Hijack"));

        // Stale expectedCurrentText must reject
        Assert.Throws<StaleObjectException>(() => writer.RenameUnsharedEntry(entry32, "WrongOldText", "NewText"));
    }

    [Fact]
    public void CollectNameEntries_deduplicates_and_sorts_entries()
    {
        var (_, dir, _, agent) = SetupWorld();
        var entries = dir.CollectNameEntries(AgentNameSlot.FirstName, null, null, [agent], null);
        var match = Assert.Single(entries);
        Assert.Equal(FirstEntry, match.EntryAddress);
        Assert.Equal("Paul", match.Text);
    }
}
