using System.Text;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Competitions;

/// <summary>Snapshot of one 4CC key lookup in an <c>sicomps::ACTUAL_COMP</c> rule dictionary vector.</summary>
public sealed record CompetitionRuleDictEntry(
    ulong HeaderAddress,
    ulong Begin,
    ulong End,
    ulong Capacity,
    ulong? ValueNodeAddress,
    int? Value,
    ulong IntTraitsAddress);

/// <summary>
/// Competition medal eligibility and award counts from <c>sicomps::ACTUAL_COMP</c> dictionaries (<c>+0x38</c> primary, <c>+0x80</c> template copy):
/// <c>mqgm</c> (<c>minimum_games_to_qualify_for_medal</c>, default 1) and <c>dMoN</c> (<c>number_of_medals</c>, default -1 unlimited).
/// </summary>
public sealed record CompetitionMedals(
    CompetitionRecord Competition,
    ulong Holder,
    int? MinGames,
    int? NumberOfMedals,
    CompetitionRuleDictEntry PrimaryMinGames,
    CompetitionRuleDictEntry? SecondaryMinGames,
    CompetitionRuleDictEntry PrimaryNumMedals,
    CompetitionRuleDictEntry? SecondaryNumMedals)
{
    public int EffectiveMinGames => MinGames ?? 1;
    public int EffectiveNumberOfMedals => NumberOfMedals ?? -1;
    public bool CanWriteMinGames => PrimaryMinGames.ValueNodeAddress is not null || PrimaryMinGames.IntTraitsAddress != 0;
    public bool CanWriteNumberOfMedals => PrimaryNumMedals.ValueNodeAddress is not null || PrimaryNumMedals.IntTraitsAddress != 0;
}

public sealed class CompetitionMedalsAccess(IProcessMemory memory, OffsetProfile profile, ulong moduleBase)
{
    public const int PrimaryDictOffset = 0x38;
    public const int SecondaryDictOffset = 0x80;
    public const string MinGamesKey = "mqgm";
    public const string NumberOfMedalsKey = "dMoN";
    public const int MaxMinGames = 100;
    public const int MaxNumberOfMedals = 200;

    static readonly string[] KnownIntKeys = [MinGamesKey, NumberOfMedalsKey, "srev", "raey"];

    public CompetitionMedals? Read(CompetitionRecord competition)
    {
        ArgumentNullException.ThrowIfNull(competition);
        var c = profile.Competition;
        if (c?.PrizeMoney is not { } p || c.Id is not { } idOff || competition.Id <= 0)
            return null;

        try
        {
            if (memory.ReadUInt64(competition.Address) != moduleBase + c.VtableRva ||
                BitConverter.ToInt32(memory.Read(competition.Address + (ulong)idOff, 4)) != competition.Id)
                return null;

            ulong holder = memory.ReadUInt64(competition.Address + (ulong)p.Holder);
            if (holder < 0x10000 || memory.ReadUInt64(holder) != moduleBase + p.HolderVtableRva)
                return null;

            if (!TryReadDict(holder + PrimaryDictOffset, out var primaryEntries, out var primMin, out var primNum))
                return null;

            CompetitionRuleDictEntry? secMin = null, secNum = null;
            if (TryReadDict(holder + SecondaryDictOffset, out _, out var secMinCandidate, out var secNumCandidate) &&
                secMinCandidate.Begin != primMin.Begin)
            {
                secMin = secMinCandidate;
                secNum = secNumCandidate;
            }

            _ = primaryEntries;
            return new(
                competition,
                holder,
                primMin.Value,
                primNum.Value,
                primMin,
                secMin,
                primNum,
                secNum);
        }
        catch (MemoryAccessException) { return null; }
    }

    public void SetMinGames(CompetitionMedals snapshot, int value, Func<int, ulong> allocate)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(allocate);
        if (value is < 0 or > MaxMinGames)
            throw new ArgumentOutOfRangeException(nameof(value), $"Min appearances for medal must be 0 to {MaxMinGames}");
        if (!snapshot.CanWriteMinGames)
            throw new InvalidOperationException("Min appearances for medal is unavailable for editing on this competition");

        WriteIntKey(snapshot.Competition, snapshot.Holder, MinGamesKey, value, snapshot.PrimaryMinGames, snapshot.SecondaryMinGames, allocate);
    }

    public void SetNumberOfMedals(CompetitionMedals snapshot, int value, Func<int, ulong> allocate)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(allocate);
        if (value is < -1 or > MaxNumberOfMedals)
            throw new ArgumentOutOfRangeException(nameof(value), $"Number of medals must be -1 or 0 to {MaxNumberOfMedals}");
        if (!snapshot.CanWriteNumberOfMedals)
            throw new InvalidOperationException("Number of medals is unavailable for editing on this competition");

        WriteIntKey(snapshot.Competition, snapshot.Holder, NumberOfMedalsKey, value, snapshot.PrimaryNumMedals, snapshot.SecondaryNumMedals, allocate);
    }

    bool TryReadDict(
        ulong headerAddress,
        out byte[] entriesBytes,
        out CompetitionRuleDictEntry minGamesEntry,
        out CompetitionRuleDictEntry numMedalsEntry)
    {
        entriesBytes = [];
        minGamesEntry = new(headerAddress, 0, 0, 0, null, null, 0);
        numMedalsEntry = new(headerAddress, 0, 0, 0, null, null, 0);

        byte[] header = new byte[24];
        if (!memory.TryRead(headerAddress, header)) return false;
        ulong begin = BitConverter.ToUInt64(header, 0);
        ulong end = BitConverter.ToUInt64(header, 8);
        ulong capacity = BitConverter.ToUInt64(header, 16);
        if (begin < 0x10000 || end < begin || (end - begin) % 16 != 0 || (end - begin) / 16 > 512 || capacity < end)
            return false;

        int byteCount = (int)(end - begin);
        entriesBytes = new byte[byteCount];
        if (byteCount > 0 && !memory.TryRead(begin, entriesBytes))
            return false;

        var intTraits = new List<ulong>();
        ulong? minNode = null, numNode = null;
        int? minVal = null, numVal = null;

        for (int off = 0; off < byteCount; off += 16)
        {
            string key = Encoding.ASCII.GetString(entriesBytes, off, 4);
            ulong node = BitConverter.ToUInt64(entriesBytes, off + 8);
            if (!KnownIntKeys.Contains(key, StringComparer.Ordinal) || node < 0x10000)
                continue;

            byte[] nodeBytes = new byte[16];
            if (!memory.TryRead(node, nodeBytes))
                continue;

            ulong traits = BitConverter.ToUInt64(nodeBytes, 0);
            int val = BitConverter.ToInt32(nodeBytes, 8);
            if (traits >= 0x10000)
                intTraits.Add(traits);

            if (key == MinGamesKey && minNode is null)
            {
                minNode = node;
                minVal = val;
            }
            else if (key == NumberOfMedalsKey && numNode is null)
            {
                numNode = node;
                numVal = val;
            }
        }

        ulong resolvedTraits = intTraits.Count > 0 && intTraits.Distinct().Count() == 1 ? intTraits[0] : 0;
        minGamesEntry = new(headerAddress, begin, end, capacity, minNode, minVal, resolvedTraits);
        numMedalsEntry = new(headerAddress, begin, end, capacity, numNode, numVal, resolvedTraits);
        return true;
    }

    void WriteIntKey(
        CompetitionRecord competition,
        ulong holder,
        string key4cc,
        int value,
        CompetitionRuleDictEntry primary,
        CompetitionRuleDictEntry? secondary,
        Func<int, ulong> allocate)
    {
        var c = profile.Competition ?? throw new InvalidOperationException("Profile has no competition offsets");
        var p = c.PrizeMoney ?? throw new InvalidOperationException("Profile has no competition holder offsets");

        if (memory.ReadUInt64(competition.Address) != moduleBase + c.VtableRva)
            throw new StaleObjectException("The competition object changed since it was read");
        if (memory.ReadUInt64(holder) != moduleBase + p.HolderVtableRva)
            throw new StaleObjectException("The competition rules holder changed since it was read");

        WriteDictTarget(primary, key4cc, value, allocate);
        if (secondary is not null)
            WriteDictTarget(secondary, key4cc, value, allocate);
    }

    void WriteDictTarget(CompetitionRuleDictEntry target, string key4cc, int value, Func<int, ulong> allocate)
    {
        if (target.ValueNodeAddress is { } node)
        {
            if (target.IntTraitsAddress != 0 && memory.ReadUInt64(node) != target.IntTraitsAddress)
                throw new StaleObjectException("Medal rule node changed since it was read");
            if (BitConverter.ToInt32(memory.Read(node + 8, 4)) != target.Value)
                throw new StaleObjectException("Medal rule value changed since it was read");

            byte[] after = BitConverter.GetBytes(value);
            if (!memory.TryWrite(node + 8, after) || !memory.Read(node + 8, 4).AsSpan().SequenceEqual(after))
                throw new MemoryAccessException($"Could not write medal rule value at 0x{node + 8:X}");
            return;
        }

        if (target.IntTraitsAddress == 0)
            throw new InvalidOperationException("Medal rule snapshot lacks integer type traits");

        byte[] headerNow = memory.Read(target.HeaderAddress, 24);
        ulong beginNow = BitConverter.ToUInt64(headerNow, 0);
        ulong endNow = BitConverter.ToUInt64(headerNow, 8);
        ulong capNow = BitConverter.ToUInt64(headerNow, 16);
        if (beginNow != target.Begin || endNow != target.End || capNow != target.Capacity)
            throw new StaleObjectException("Medal rule dictionary changed since it was read");

        int oldLen = (int)(target.End - target.Begin);
        byte[] oldEntries = oldLen > 0 ? memory.Read(target.Begin, oldLen) : [];
        for (int off = 0; off < oldEntries.Length; off += 16)
        {
            if (Encoding.ASCII.GetString(oldEntries, off, 4) == key4cc)
                throw new StaleObjectException($"Medal rule key '{key4cc}' already exists");
        }

        ulong newNode = allocate(16);
        byte[] nodeBytes = new byte[16];
        BitConverter.GetBytes(target.IntTraitsAddress).CopyTo(nodeBytes, 0);
        BitConverter.GetBytes(value).CopyTo(nodeBytes, 8);
        if (!memory.TryWrite(newNode, nodeBytes) || !memory.Read(newNode, 16).AsSpan().SequenceEqual(nodeBytes))
            throw new MemoryAccessException($"Could not write new medal rule node at 0x{newNode:X}");

        byte[] entry = new byte[16];
        Encoding.ASCII.GetBytes(key4cc).CopyTo(entry, 0);
        BitConverter.GetBytes(newNode).CopyTo(entry, 8);

        if (target.Capacity - target.End >= 16)
        {
            if (!memory.TryWrite(target.End, entry) || !memory.Read(target.End, 16).AsSpan().SequenceEqual(entry))
                throw new MemoryAccessException($"Could not append medal rule entry at 0x{target.End:X}");
            byte[] newEndBytes = BitConverter.GetBytes(target.End + 16);
            if (!memory.TryWrite(target.HeaderAddress + 8, newEndBytes) ||
                !memory.Read(target.HeaderAddress + 8, 8).AsSpan().SequenceEqual(newEndBytes))
                throw new MemoryAccessException($"Could not update medal rule dictionary end at 0x{target.HeaderAddress + 8:X}");
            return;
        }

        int newLen = oldLen + 16;
        ulong newBuf = allocate(newLen);
        byte[] merged = new byte[newLen];
        if (oldEntries.Length > 0)
            oldEntries.CopyTo(merged, 0);
        entry.CopyTo(merged, oldLen);
        if (!memory.TryWrite(newBuf, merged) || !memory.Read(newBuf, newLen).AsSpan().SequenceEqual(merged))
            throw new MemoryAccessException($"Could not write expanded medal rule dictionary at 0x{newBuf:X}");

        byte[] newHeader = new byte[24];
        BitConverter.GetBytes(newBuf).CopyTo(newHeader, 0);
        BitConverter.GetBytes(newBuf + (ulong)newLen).CopyTo(newHeader, 8);
        BitConverter.GetBytes(newBuf + (ulong)newLen).CopyTo(newHeader, 16);
        if (!memory.TryWrite(target.HeaderAddress, newHeader) || !memory.Read(target.HeaderAddress, 24).AsSpan().SequenceEqual(newHeader))
            throw new MemoryAccessException($"Could not update medal rule dictionary header at 0x{target.HeaderAddress:X}");
    }
}
