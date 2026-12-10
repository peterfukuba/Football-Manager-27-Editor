using System.Text;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Transfer;

namespace Fm27Editor.Core.Players;

public sealed record NameEntrySnapshot(ulong EntryAddress, ulong StringAddress, int EntryId, ushort LanguageId, string Text);

public sealed record SharedNameReplacement(ulong EntryAddress, string ExpectedCurrentText, ulong TargetStringAddress, string TargetText);

public sealed record SlabReuseReplacement(ulong EntryAddress, string ExpectedCurrentText, ulong SlabStringAddress, string ExpectedSlabText, string NewText);

public sealed record PlayerNameRepoint(PlayerRecord Player, ulong? NewFirstNameEntry, ulong? NewLastNameEntry);

public sealed record NameRepairPlan(IReadOnlyList<PlannedWrite> Guards, IReadOnlyList<PlannedWrite> Writes, IReadOnlyList<string> Summary);

/// <summary>
/// Safely repairs shared native name-pool entries (detaching overwritten strings, reusing 32-byte slabs
/// without leaking or underflowing refcounts, and repointing individual players without modifying shared entries).
/// </summary>
public sealed class NamePoolRepair(IProcessMemory memory, OffsetProfile profile, ulong moduleBase)
{
    const int MaxNameBytes = 256;
    const int MaxShortSlabUtf8Bytes = 15; // 32-byte slab: 12-byte header (size, tag, refcount) + 4-byte len + <=15 UTF-8 bytes + NUL
    const int ShortSlabPayloadBytes = 20; // 4-byte UTF-8 length + 16-byte padded UTF-8/NUL area

    public NameEntrySnapshot? ReadPlayerNameEntry(PlayerRecord player, bool isLastName)
    {
        ArgumentNullException.ThrowIfNull(player);
        var owner = PersonOwner.Of(player, profile);
        int fieldOffset = isLastName ? profile.Fields.LastName : profile.Fields.FirstName;
        if (fieldOffset < 0) return null;

        ulong entryAddress = memory.ReadUInt64(owner.At(fieldOffset));
        if (entryAddress == 0) return null;

        var entry = memory.Read(entryAddress, 0x10);
        ulong stringAddress = BitConverter.ToUInt64(entry, 0x00);
        if (stringAddress == 0) return null;
        string? text = ReadNativeString(stringAddress);
        if (text is null) return null;

        int entryId = BitConverter.ToInt32(entry, 0x08);
        ushort languageId = BitConverter.ToUInt16(entry, 0x0C);
        return new NameEntrySnapshot(entryAddress, stringAddress, entryId, languageId, text);
    }

    public NameRepairPlan Plan(
        IReadOnlyList<SharedNameReplacement> sharedReplacements,
        IReadOnlyList<SlabReuseReplacement> slabReuses,
        IReadOnlyList<PlayerNameRepoint> playerRepoints)
    {
        ArgumentNullException.ThrowIfNull(sharedReplacements);
        ArgumentNullException.ThrowIfNull(slabReuses);
        ArgumentNullException.ThrowIfNull(playerRepoints);

        var guards = new List<PlannedWrite>();
        var entryWrites = new List<PlannedWrite>();
        var slabWrites = new List<PlannedWrite>();
        var slabEntryWrites = new List<PlannedWrite>();
        var repointWrites = new List<PlannedWrite>();
        var summary = new List<string>();

        var seenEntries = new HashSet<ulong>();
        var detachedSlabs = new Dictionary<ulong, (string Text, int SizeWord, int RefCount)>();
        var refDeltas = new Dictionary<ulong, int>();
        var originalRefCounts = new Dictionary<ulong, int>();

        void AddRefDelta(ulong stringAddr, int delta, int currentRefCount)
        {
            originalRefCounts.TryAdd(stringAddr, currentRefCount);
            refDeltas[stringAddr] = refDeltas.GetValueOrDefault(stringAddr) + delta;
        }

        // 1. Plan shared entry restorations (restoring corrupted entry -> good native string).
        foreach (var rep in sharedReplacements)
        {
            if (rep.EntryAddress == 0 || rep.TargetStringAddress == 0)
                throw new InvalidOperationException("Shared replacement addresses must be non-zero");
            if (!seenEntries.Add(rep.EntryAddress))
                throw new InvalidOperationException($"Duplicate NameEntry 0x{rep.EntryAddress:X} in repair plan");

            var entryPtrBytes = memory.Read(rep.EntryAddress, 8);
            ulong oldStr = BitConverter.ToUInt64(entryPtrBytes);
            string oldText = ReadNativeString(oldStr)
                ?? throw new StaleObjectException($"Cannot read current string at 0x{oldStr:X} for entry 0x{rep.EntryAddress:X}");
            if (!string.Equals(oldText, rep.ExpectedCurrentText, StringComparison.Ordinal))
                throw new StaleObjectException($"Entry 0x{rep.EntryAddress:X} holds '{oldText}' instead of expected '{rep.ExpectedCurrentText}'");

            var (oldSizeWord, oldRefCount) = ReadStringHeader(oldStr);
            if (oldRefCount <= 0)
                throw new StaleObjectException($"Unexpected refCount {oldRefCount} on 0x{oldStr:X}");

            string targetText = ReadNativeString(rep.TargetStringAddress)
                ?? throw new StaleObjectException($"Cannot read target string at 0x{rep.TargetStringAddress:X}");
            if (!string.Equals(targetText, rep.TargetText, StringComparison.Ordinal))
                throw new StaleObjectException($"Target string at 0x{rep.TargetStringAddress:X} is '{targetText}', expected '{rep.TargetText}'");

            int targetUtf8Len = Encoding.UTF8.GetByteCount(rep.TargetText);
            var (targetSizeWord, targetRefCount) = ReadStringHeader(rep.TargetStringAddress);
            if (targetSizeWord != targetUtf8Len + 9)
                throw new StaleObjectException($"Unexpected native header size {targetSizeWord} at 0x{rep.TargetStringAddress:X} (expected {targetUtf8Len + 9})");
            if (targetRefCount <= 0)
                throw new StaleObjectException($"Target string at 0x{rep.TargetStringAddress:X} has non-positive refCount {targetRefCount}");

            AddRefDelta(rep.TargetStringAddress, +1, targetRefCount);
            if (oldRefCount == 1)
                detachedSlabs[oldStr] = (oldText, oldSizeWord, oldRefCount);
            else
                AddRefDelta(oldStr, -1, oldRefCount);

            entryWrites.Add(new(rep.EntryAddress, entryPtrBytes, BitConverter.GetBytes(rep.TargetStringAddress),
                $"NameEntry 0x{rep.EntryAddress:X}: '{oldText}' -> '{rep.TargetText}'"));
            summary.Add($"Restore NameEntry 0x{rep.EntryAddress:X}: '{oldText}' -> '{rep.TargetText}' (0x{rep.TargetStringAddress:X}, ref {targetRefCount}->{targetRefCount + 1})");
        }

        // 2. Plan slab reuses (rewrite newly detached refCount==1 slabs to new short UTF-8 names and repoint corrupted entries).
        var usedSlabs = new HashSet<ulong>();
        foreach (var reuse in slabReuses)
        {
            if (reuse.EntryAddress == 0 || reuse.SlabStringAddress == 0)
                throw new InvalidOperationException("Slab reuse addresses must be non-zero");
            if (!seenEntries.Add(reuse.EntryAddress))
                throw new InvalidOperationException($"Duplicate NameEntry 0x{reuse.EntryAddress:X} in repair plan");
            if (!usedSlabs.Add(reuse.SlabStringAddress))
                throw new InvalidOperationException($"Slab 0x{reuse.SlabStringAddress:X} cannot be reused more than once");
            if (!detachedSlabs.ContainsKey(reuse.SlabStringAddress))
                throw new InvalidOperationException($"Slab 0x{reuse.SlabStringAddress:X} was not detached by a shared replacement in this plan");

            int expectedUtf8Len = Encoding.UTF8.GetByteCount(reuse.ExpectedSlabText);
            int newUtf8Len = Encoding.UTF8.GetByteCount(reuse.NewText);
            if (expectedUtf8Len > MaxShortSlabUtf8Bytes || newUtf8Len <= 0 || newUtf8Len > MaxShortSlabUtf8Bytes)
                throw new InvalidOperationException($"Slab text '{reuse.NewText}' exceeds 32-byte short slab limit ({MaxShortSlabUtf8Bytes} UTF-8 bytes)");

            string currentSlabText = ReadNativeString(reuse.SlabStringAddress)
                ?? throw new StaleObjectException($"Cannot read detached slab 0x{reuse.SlabStringAddress:X}");
            if (!string.Equals(currentSlabText, reuse.ExpectedSlabText, StringComparison.Ordinal))
                throw new StaleObjectException($"Detached slab 0x{reuse.SlabStringAddress:X} holds '{currentSlabText}', expected '{reuse.ExpectedSlabText}'");

            var slabHeader = memory.Read(reuse.SlabStringAddress - 0x0C, 12);
            int slabSizeWord = BitConverter.ToInt32(slabHeader, 0);
            int slabRefCount = BitConverter.ToInt32(slabHeader, 8);
            if (slabSizeWord != expectedUtf8Len + 9 || slabRefCount != 1)
                throw new StaleObjectException($"Detached slab header at 0x{reuse.SlabStringAddress:X} is invalid (size={slabSizeWord}, ref={slabRefCount})");
            guards.Add(new(reuse.SlabStringAddress - 0x08, slabHeader[4..12], [], $"slab tag and refCount at 0x{reuse.SlabStringAddress:X}"));

            var expectedPayload = memory.Read(reuse.SlabStringAddress, ShortSlabPayloadBytes);
            var newPayload = new byte[ShortSlabPayloadBytes];
            BitConverter.GetBytes(newUtf8Len).CopyTo(newPayload, 0);
            Encoding.UTF8.GetBytes(reuse.NewText, newPayload.AsSpan(4));

            slabWrites.Add(new(reuse.SlabStringAddress - 0x0C, slabHeader[0..4], BitConverter.GetBytes(newUtf8Len + 9),
                $"slab header size for '{reuse.NewText}'"));
            slabWrites.Add(new(reuse.SlabStringAddress, expectedPayload, newPayload,
                $"slab string payload '{reuse.ExpectedSlabText}' -> '{reuse.NewText}'"));

            var entryPtrBytes = memory.Read(reuse.EntryAddress, 8);
            ulong oldStr = BitConverter.ToUInt64(entryPtrBytes);
            string oldText = ReadNativeString(oldStr)
                ?? throw new StaleObjectException($"Cannot read current string at 0x{oldStr:X} for entry 0x{reuse.EntryAddress:X}");
            if (!string.Equals(oldText, reuse.ExpectedCurrentText, StringComparison.Ordinal))
                throw new StaleObjectException($"Entry 0x{reuse.EntryAddress:X} holds '{oldText}' instead of expected '{reuse.ExpectedCurrentText}'");
            var (_, oldRefCount) = ReadStringHeader(oldStr);
            if (oldRefCount <= 1)
                throw new StaleObjectException($"Expected shared string 0x{oldStr:X} ('{oldText}') to have refCount > 1 before replacement, found {oldRefCount}");
            AddRefDelta(oldStr, -1, oldRefCount);

            slabEntryWrites.Add(new(reuse.EntryAddress, entryPtrBytes, BitConverter.GetBytes(reuse.SlabStringAddress),
                $"NameEntry 0x{reuse.EntryAddress:X}: '{oldText}' -> '{reuse.NewText}' (slab 0x{reuse.SlabStringAddress:X})"));
            summary.Add($"Reuse detached slab 0x{reuse.SlabStringAddress:X} ('{reuse.ExpectedSlabText}' -> '{reuse.NewText}') for NameEntry 0x{reuse.EntryAddress:X} (was '{oldText}')");
        }

        // 3. Plan individual player pointer repoints.
        var seenPlayerSlots = new HashSet<ulong>();
        foreach (var rp in playerRepoints)
        {
            ArgumentNullException.ThrowIfNull(rp.Player);
            var owner = PersonOwner.Of(rp.Player, profile);
            if (!owner.IsValid(memory, moduleBase))
                throw new StaleObjectException($"Player 0x{rp.Player.Address:X} is no longer valid");
            guards.Add(new(owner.Address, memory.Read(owner.Address, 8), [], $"player vtable 0x{rp.Player.Address:X}"));

            if (rp.NewFirstNameEntry is { } newFirst)
                PlanSlotRepoint(rp.Player, owner.At(profile.Fields.FirstName), newFirst, "FirstName");
            if (rp.NewLastNameEntry is { } newLast)
                PlanSlotRepoint(rp.Player, owner.At(profile.Fields.LastName), newLast, "LastName");
        }

        void PlanSlotRepoint(PlayerRecord player, ulong slot, ulong targetEntry, string kind)
        {
            if (targetEntry == 0) throw new InvalidOperationException($"Target {kind} entry cannot be zero");
            if (!seenPlayerSlots.Add(slot))
                throw new InvalidOperationException($"Duplicate player slot 0x{slot:X} in repair plan");
            var targetPtrBytes = memory.Read(targetEntry, 8);
            string targetText = ReadNativeString(BitConverter.ToUInt64(targetPtrBytes))
                ?? throw new StaleObjectException($"Target {kind} NameEntry 0x{targetEntry:X} has invalid string pointer");
            if (targetText.Length == 0)
                throw new StaleObjectException($"Target {kind} NameEntry 0x{targetEntry:X} has empty string");
            guards.Add(new(targetEntry, targetPtrBytes, [], $"target {kind} entry 0x{targetEntry:X}"));

            var currentSlotBytes = memory.Read(slot, 8);
            repointWrites.Add(new(slot, currentSlotBytes, BitConverter.GetBytes(targetEntry),
                $"Player ID {player.Id} {kind} -> '{targetText}' (0x{targetEntry:X})"));
            summary.Add($"Repoint Player {player.DisplayName} (ID {player.Id}) {kind} -> '{targetText}' (NameEntry 0x{targetEntry:X})");
        }

        // 4. Materialize refcount updates in safe order: positive increments before pointer flips, decrements after.
        var refIncrements = new List<PlannedWrite>();
        var refDecrements = new List<PlannedWrite>();
        foreach (var (strAddr, delta) in refDeltas.OrderBy(kv => kv.Key))
        {
            if (delta == 0) continue;
            int current = originalRefCounts[strAddr];
            int next = current + delta;
            if (next <= 0)
                throw new StaleObjectException($"RefCount underflow at 0x{strAddr:X}: {current} + ({delta}) = {next}");
            var write = new PlannedWrite(strAddr - 0x04, BitConverter.GetBytes(current), BitConverter.GetBytes(next),
                $"refCount at 0x{strAddr:X} ({current} -> {next})");
            if (delta > 0) refIncrements.Add(write);
            else refDecrements.Add(write);
            summary.Add($"Update string refCount at 0x{strAddr:X}: {current} -> {next}");
        }

        var orderedWrites = new List<PlannedWrite>(
            refIncrements.Count + entryWrites.Count + slabWrites.Count + slabEntryWrites.Count + refDecrements.Count + repointWrites.Count);
        orderedWrites.AddRange(refIncrements);
        orderedWrites.AddRange(entryWrites);
        orderedWrites.AddRange(slabWrites);
        orderedWrites.AddRange(slabEntryWrites);
        orderedWrites.AddRange(refDecrements);
        orderedWrites.AddRange(repointWrites);

        return new NameRepairPlan(guards, orderedWrites, summary);
    }

    public void Apply(NameRepairPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        FutureTransferTransaction.Apply(memory, plan.Guards, plan.Writes);
    }

    (int SizeWord, int RefCount) ReadStringHeader(ulong stringAddress)
    {
        var header = memory.Read(stringAddress - 0x0C, 12);
        return (BitConverter.ToInt32(header, 0), BitConverter.ToInt32(header, 8));
    }

    string? ReadNativeString(ulong stringAddress)
    {
        if (stringAddress == 0) return null;
        Span<byte> lenBytes = stackalloc byte[4];
        if (!memory.TryRead(stringAddress, lenBytes)) return null;
        int len = BitConverter.ToInt32(lenBytes);
        if (len is < 0 or > MaxNameBytes) return null;
        if (len == 0) return "";
        var utf8 = new byte[len];
        return memory.TryRead(stringAddress + 4, utf8) ? Encoding.UTF8.GetString(utf8) : null;
    }
}
