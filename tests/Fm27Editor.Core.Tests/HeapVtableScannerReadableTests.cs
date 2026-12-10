using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;

namespace Fm27Editor.Core.Tests;

public sealed class HeapVtableScannerReadableTests
{
    const ulong Module = 0x7FF000000000;
    const ulong HeapStart = 0x60000000;

    [Fact]
    public void ScanReadable_skips_unreadable_page_and_returns_matches_across_multiple_vtables()
    {
        var raw = new FakeMemory();
        raw.Map(HeapStart, 4096);
        // Leave HeapStart + 4096..8192 unmapped so TryRead fails on that single page.
        raw.Map(HeapStart + 8192, 4096);

        const uint vt1 = 0x123400;
        const uint vt2 = 0x234500;
        Assert.True(raw.TryWrite(HeapStart + 16, BitConverter.GetBytes(Module + vt1)));
        Assert.True(raw.TryWrite(HeapStart + 8192 + 32, BitConverter.GetBytes(Module + vt2)));

        var memory = new RegionMemory(raw, [new(HeapStart, 12288, false)]);

        var strictEx = Assert.Throws<MemoryAccessException>(() => HeapVtableScanner.Scan(memory, Module + vt1, Module + vt2));
        Assert.Contains("incomplete", strictEx.Message, StringComparison.OrdinalIgnoreCase);

        var hits = HeapVtableScanner.ScanReadable(memory, [Module + vt1, Module + vt2]);
        Assert.Equal(
            [new HeapVtableMatch(HeapStart + 16, Module + vt1), new HeapVtableMatch(HeapStart + 8192 + 32, Module + vt2)],
            hits);
    }

    [Fact]
    public void TransferDealReader_ScanReadable_recovers_deals_when_adjacent_heap_page_is_unreadable()
    {
        var profile = OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets", "27.0.0+2493426-gamepass.json"));
        var raw = new FakeMemory();
        raw.Map(HeapStart, 4096);
        raw.Map(HeapStart + 8192, 4096);

        var reader = new TransferDealReader(raw, profile, Module);
        ulong dealVt = reader.VtableAddresses[0];
        Assert.True(raw.TryWrite(HeapStart + 8192 + 64, BitConverter.GetBytes(dealVt)));

        var memory = new RegionMemory(raw, [new(HeapStart, 12288, false)]);

        Assert.Throws<MemoryAccessException>(() => new TransferDealReader(memory, profile, Module).Scan());
        Assert.Equal([HeapStart + 8192 + 64], new TransferDealReader(memory, profile, Module).ScanReadable());
    }

    sealed class RegionMemory(IProcessMemory source, IReadOnlyList<MemoryRegion> regions) : IProcessMemory, IMemoryRegions
    {
        public IEnumerable<MemoryRegion> EnumerateWritableRegions(ulong imageStart = 0, ulong imageEnd = 0) => regions;
        public bool TryRead(ulong address, Span<byte> buffer) => source.TryRead(address, buffer);
        public bool TryWrite(ulong address, ReadOnlySpan<byte> data) => throw new NotSupportedException();
    }
}
