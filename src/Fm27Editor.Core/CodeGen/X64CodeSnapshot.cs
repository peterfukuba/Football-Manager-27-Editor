using Fm27Editor.Core.Memory;

namespace Fm27Editor.Core.CodeGen;

/// <summary>
/// Read-only snapshot of a PE module's primary executable section (typically RVA 0x1000),
/// captured once so multiple x64 hook scanners search the same in-memory copy instead of re-reading it.
/// </summary>
public sealed class X64CodeSnapshot(ulong baseAddress, byte[] bytes)
{
    public ulong BaseAddress { get; } = baseAddress;
    public byte[] Bytes { get; } = bytes;

    public static X64CodeSnapshot? TryCapturePrimary(IProcessMemory memory, ulong moduleBase, ulong moduleSize)
    {
        if (moduleSize < 0x1000) return null;
        Span<byte> dosPtr = stackalloc byte[4];
        if (!memory.TryRead(moduleBase + 0x3C, dosPtr)) return null;
        int peOffset = BitConverter.ToInt32(dosPtr);
        if (peOffset <= 0 || (ulong)peOffset + 24 > moduleSize) return null;
        Span<byte> header = stackalloc byte[24];
        if (!memory.TryRead(moduleBase + (ulong)peOffset, header)) return null;
        if (BitConverter.ToUInt32(header) != 0x00004550u) return null;
        int sections = BitConverter.ToUInt16(header[6..]);
        int optional = BitConverter.ToUInt16(header[20..]);
        ulong tableAddr = moduleBase + (ulong)peOffset + 24 + (ulong)optional;
        if (sections <= 0 || sections > 128 || tableAddr - moduleBase + (ulong)(sections * 40) > moduleSize) return null;
        var table = new byte[sections * 40];
        if (!memory.TryRead(tableAddr, table)) return null;

        for (int i = 0; i < sections; i++)
        {
            uint size = BitConverter.ToUInt32(table, i * 40 + 8);
            uint rva = BitConverter.ToUInt32(table, i * 40 + 12);
            uint flags = BitConverter.ToUInt32(table, i * 40 + 36);
            if ((flags & 0x20000000u) == 0 || rva != 0x1000 || size <= 0x100000 || size > 128u * 1024u * 1024u) continue;
            if (rva + (ulong)size > moduleSize) continue;
            var code = new byte[size];
            const int Chunk = 1 << 20;
            for (int off = 0; off < code.Length; off += Chunk)
            {
                int n = Math.Min(Chunk, code.Length - off);
                if (!memory.TryRead(moduleBase + rva + (ulong)off, code.AsSpan(off, n)))
                    return null;
            }
            return new X64CodeSnapshot(moduleBase + rva, code);
        }
        return null;
    }
}
