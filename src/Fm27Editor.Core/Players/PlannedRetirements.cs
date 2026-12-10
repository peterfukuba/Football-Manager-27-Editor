using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;

namespace Fm27Editor.Core.Players;

public sealed record PlannedRetirement(uint PersonId, DateOnly? Date);
internal sealed record RetirementSnapshot(ulong Root, ulong Manager, byte[] ListHeader, byte[] IndexHeader,
    ulong ListBegin, ulong IndexBegin, byte[] Pointers, byte[] Index, IReadOnlyList<byte[]> Entries,
    IReadOnlyDictionary<uint, PlannedRetirement> ByPerson);

/// <summary>Read-only retirement index; the manager is named by the profile (measured on Game Pass and Steam 27.0.0+2493426).</summary>
public sealed class PlannedRetirements(IProcessMemory memory, OffsetProfile profile, ulong moduleBase)
{
    const int MaxEntries = 131072;

    /// <summary>True when the profile names the manager (slot and vtable); the structure checks below refuse anything that is not it.</summary>
    public bool IsSupported => profile.RetirementManagerRva is not null && profile.RetirementManagerVtable is not null;

    /// <summary>Person id of an entry FMRTE blanked (cancelled) in place.</summary>
    public const uint Blank = uint.MaxValue;

    internal uint ManagerVtable => profile.RetirementManagerVtable ?? throw new InvalidOperationException("Planned retirements are not available for this build");

    public IReadOnlyDictionary<uint, PlannedRetirement> ReadAll() => Snapshot().ByPerson;

    /// <summary>Looks up one person's planned retirement via binary search on the sorted index (~1 syscall instead of N entries).</summary>
    public PlannedRetirement? ReadForPerson(uint personId)
    {
        if (!IsSupported)
            throw new InvalidOperationException("Planned retirements are not available for this build");
        if (personId == 0 || personId == Blank) return null;
        ulong root = moduleBase + profile.RetirementManagerRva!.Value;
        ulong manager = memory.ReadUInt64(root);
        if (manager == 0 || memory.ReadUInt64(manager) != moduleBase + ManagerVtable)
            throw new StaleObjectException("Retirement manager is not available");
        var index = memory.Read(manager + 0x90, 24);
        var (indexBegin, count) = Header(index, 16);
        if (count == 0) return null;
        var indexed = memory.Read(indexBegin, checked(count * 16));

        ulong pointer = 0;
        int lo = 0, hi = count - 1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            uint midPerson = BitConverter.ToUInt32(indexed, mid * 16);
            if (midPerson == personId)
            {
                pointer = BitConverter.ToUInt64(indexed, mid * 16 + 8);
                break;
            }
            if (midPerson < personId) lo = mid + 1;
            else hi = mid - 1;
        }
        if (pointer == 0) return null;

        byte[] entry = memory.Read(pointer, 24);
        uint entryPerson = BitConverter.ToUInt32(entry, 0);
        if (entryPerson == 0)
            throw new StaleObjectException("Retirement entry is invalid");
        if (entryPerson != Blank && entryPerson != personId)
            throw new StaleObjectException("Retirement index does not match its entry");
        if (memory.ReadUInt64(root) != manager || memory.ReadUInt64(manager) != moduleBase + ManagerVtable ||
            !memory.Read(manager + 0x90, 24).AsSpan().SequenceEqual(index))
            throw new StaleObjectException("Retirement index changed while reading");
        return entryPerson == Blank ? null : new PlannedRetirement(entryPerson, ReadDate(entry));
    }

    internal RetirementSnapshot Snapshot()
    {
        if (!IsSupported)
            throw new InvalidOperationException("Planned retirements are not available for this build");
        ulong root = moduleBase + profile.RetirementManagerRva!.Value;
        ulong manager = memory.ReadUInt64(root);
        if (manager == 0 || memory.ReadUInt64(manager) != moduleBase + ManagerVtable)
            throw new StaleObjectException("Retirement manager is not available");
        var lists = memory.Read(manager + 0x30, 24);
        var index = memory.Read(manager + 0x90, 24);
        var (begin, count) = Header(lists, 8);
        var (indexBegin, indexCount) = Header(index, 16);
        if (count != indexCount) throw new StaleObjectException("Retirement lists have different lengths");
        var pointers = count == 0 ? [] : memory.Read(begin, checked(count * 8));
        var indexed = count == 0 ? [] : memory.Read(indexBegin, checked(count * 16));
        using var reads = new BulkReadScope(memory);
        var entryAddrs = new ulong[count];
        for (int i = 0; i < count; i++)
        {
            ulong p = BitConverter.ToUInt64(pointers, i * 8);
            if (p == 0) throw new StaleObjectException("Retirement entry is null");
            entryAddrs[i] = p;
        }
        if (count > 0) reads.Prefetch(entryAddrs, 24);
        var byPointer = new Dictionary<ulong, PlannedRetirement>();
        var byPerson = new Dictionary<uint, PlannedRetirement>();
        var entries = new List<byte[]>(count);
        for (int i = 0; i < count; i++)
        {
            ulong pointer = entryAddrs[i];
            byte[] entry = reads.Memory.Read(pointer, 24);
            entries.Add(entry);
            uint person = BitConverter.ToUInt32(entry, 0);
            var record = new PlannedRetirement(person, ReadDate(entry));
            if (person == 0 || !byPointer.TryAdd(pointer, record))
                throw new StaleObjectException("Retirement list contains duplicate entries");
            // FMRTE cancels a retirement by blanking the entry in place (person -1, dates 1/1/1900) and leaves it listed:
            // it plans nothing, so it is kept out of the by-person map.
            if (person != Blank && !byPerson.TryAdd(person, record))
                throw new StaleObjectException("Retirement list contains duplicate entries");
        }
        uint previous = 0;
        for (int i = 0; i < count; i++)
        {
            uint person = BitConverter.ToUInt32(indexed, i * 16);
            ulong pointer = BitConverter.ToUInt64(indexed, i * 16 + 8);
            // A blanked entry still sits in the index under the person it belonged to.
            if (person <= previous || !byPointer.TryGetValue(pointer, out var record) || (record.PersonId != person && record.PersonId != Blank))
                throw new StaleObjectException("Retirement index does not match its entries");
            previous = person;
        }
        if (memory.ReadUInt64(root) != manager || memory.ReadUInt64(manager) != moduleBase + ManagerVtable ||
            !memory.Read(manager + 0x30, 24).AsSpan().SequenceEqual(lists) ||
            !memory.Read(manager + 0x90, 24).AsSpan().SequenceEqual(index) ||
            (count > 0 && (!memory.Read(begin, pointers.Length).AsSpan().SequenceEqual(pointers) ||
                           !memory.Read(indexBegin, indexed.Length).AsSpan().SequenceEqual(indexed))))
            throw new StaleObjectException("Retirement lists changed while reading");
        return new(root, manager, lists, index, begin, indexBegin, pointers, indexed, entries, byPerson);
    }

    public uint PersonId(PlayerRecord player)
    {
        var owner = PersonOwner.Of(player, profile);
        if (player.Id is not > 0 || profile.Fields.Id is not { } offset ||
            memory.ReadUInt64(player.Address) != moduleBase + player.VtableRva ||
            !profile.PlayerVtableRvas.Contains(player.VtableRva) ||
            BitConverter.ToInt32(memory.Read(owner.At(offset), 4)) != player.Id)
            throw new StaleObjectException("Player changed since it was read");
        return BitConverter.ToUInt32(memory.Read(owner.At(WorkPermitTable.PersonIndexFor(profile)), 4));
    }

    static (ulong Begin, int Count) Header(byte[] bytes, int width)
    {
        ulong begin = BitConverter.ToUInt64(bytes, 0), end = BitConverter.ToUInt64(bytes, 8), capacity = BitConverter.ToUInt64(bytes, 16);
        if (end < begin || capacity < end || (begin == 0 && (end != 0 || capacity != 0)) ||
            (end - begin) % (ulong)width != 0 || (capacity - begin) % (ulong)width != 0 ||
            (end - begin) / (ulong)width > MaxEntries || (capacity - begin) / (ulong)width > MaxEntries)
            throw new StaleObjectException("Retirement list header is invalid");
        return (begin, (int)((end - begin) / (ulong)width));
    }

    static DateOnly? ReadDate(byte[] entry)
    {
        int day = BitConverter.ToUInt16(entry, 12) & 0x1FF;
        int year = BitConverter.ToUInt16(entry, 14);
        if (year <= 1900 || year > 2300 || day < 1 || day > (DateTime.IsLeapYear(year) ? 366 : 365)) return null;
        return new DateOnly(year, 1, 1).AddDays(day - 1);
    }
}
