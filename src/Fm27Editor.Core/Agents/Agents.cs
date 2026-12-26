using System.Text;
using Fm27Editor.Core.Game;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;
using Fm27Editor.Core.Transfer;

namespace Fm27Editor.Core.Agents;

/// <summary>Editable 1..20 byte fields on a <c>db::AGENT</c> record: agent negotiation traits and person personality.</summary>
public enum AgentField
{
    Patience, FeeDemands, WillingnessToTout, PlayerOwnership,
    Adaptability, Ambition, Loyalty, Pressure, Professionalism, Sportsmanship, Temperament, Controversy,
}

public enum AgentNameSlot { FirstName, LastName, CommonName }

public sealed record AgentNameEntry(ulong EntryAddress, ulong StringAddress, string Text);

public sealed record AgentRecord(
    ulong Address,
    uint VtableRva,
    string? FirstName,
    string? LastName,
    string? CommonName,
    ulong NationAddress,
    ulong BaseNationAddress,
    DateOnly? DateOfBirth,
    int Patience,
    int FeeDemands,
    int WillingnessToTout,
    int PlayerOwnership,
    byte[] Personality,
    IReadOnlyList<ulong> ClientPersonAddresses,
    int UniqueId,
    string Snapshot)
{
    public string DisplayName => string.IsNullOrWhiteSpace(CommonName) ? $"{FirstName} {LastName}".Trim() : CommonName;
    public int ClientCount => ClientPersonAddresses.Count;

    public int Value(AgentField field) => field switch
    {
        AgentField.Patience => Patience,
        AgentField.FeeDemands => FeeDemands,
        AgentField.WillingnessToTout => WillingnessToTout,
        AgentField.PlayerOwnership => PlayerOwnership,
        AgentField.Adaptability => Personality[0],
        AgentField.Ambition => Personality[1],
        AgentField.Loyalty => Personality[2],
        AgentField.Pressure => Personality[3],
        AgentField.Professionalism => Personality[4],
        AgentField.Sportsmanship => Personality[5],
        AgentField.Temperament => Personality[6],
        AgentField.Controversy => Personality[7],
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };
}

/// <summary>
/// Reads the game-wide agents array (<see cref="GlobalArrays.AgentsBegin"/>..<see cref="GlobalArrays.AgentsEnd"/>) and
/// individual <c>db::AGENT</c> objects. Measured on Windows 27.1.1+2511875 (24/11/2026) via <c>db::AGENT</c> property getters.
/// </summary>
public sealed class AgentDirectory(
    IProcessMemory memory,
    ulong moduleBase,
    ulong moduleSize,
    AgentOffsets? offsets = null,
    GlobalArrayOffsets? globals = null)
{
    public static bool Supported(AgentOffsets? offsets) => offsets is not null || OperatingSystem.IsWindows();

    const int FirstNameDefault = 0x28, LastNameDefault = 0x30, CommonNameDefault = 0x38, NationDefault = 0x40;
    const int PersonalityDefault = 0x48, RelationsDefault = 0x50, BirthDayDefault = 0x60, BirthYearDefault = 0x62;
    const int ClientsDefault = 0x70, BaseNationDefault = 0xA0;
    const int PatienceDefault = 0xB0, FeeDemandsDefault = 0xB1, WillingnessToToutDefault = 0xB2, PlayerOwnershipDefault = 0xB3;
    const int UniqueIdDefault = 0xCC, SnapshotSizeDefault = 0xE0, PlayerAgentDefault = 0x398;
    const int MaxAgents = 20_000, MaxClients = 4_000;

    public int FirstNameOffset => offsets?.FirstName ?? FirstNameDefault;
    internal int LastNameOffset => offsets?.LastName ?? LastNameDefault;
    internal int CommonNameOffset => offsets?.CommonName ?? CommonNameDefault;
    internal int NationOffset => offsets?.Nation ?? NationDefault;
    int PersonalityOffset => offsets?.Personality ?? PersonalityDefault;
    internal int BirthDayOffset => offsets?.BirthDay ?? BirthDayDefault;
    internal int BirthYearOffset => offsets?.BirthYear ?? BirthYearDefault;
    public int ClientsOffset => offsets?.Clients ?? ClientsDefault;
    internal int BaseNationOffset => offsets?.BaseNation ?? BaseNationDefault;
    int UniqueIdOffset => offsets?.UniqueId ?? UniqueIdDefault;
    internal int Window => offsets?.SnapshotSize ?? SnapshotSizeDefault;
    public int PlayerAgentOffset => offsets?.PlayerAgent ?? PlayerAgentDefault;

    internal int NameSlotOffset(AgentNameSlot slot) => slot switch
    {
        AgentNameSlot.FirstName => FirstNameOffset,
        AgentNameSlot.LastName => LastNameOffset,
        AgentNameSlot.CommonName => CommonNameOffset,
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };

    readonly Dictionary<ulong, string?> stringCache = [];
    readonly Dictionary<ulong, string?> entryCache = [];

    public static (int Offset, int Min, int Max) Spec(AgentField field, AgentOffsets? offsets = null)
    {
        int p = offsets?.Personality ?? PersonalityDefault;
        int offset = field switch
        {
            AgentField.Patience => offsets?.Patience ?? PatienceDefault,
            AgentField.FeeDemands => offsets?.FeeDemands ?? FeeDemandsDefault,
            AgentField.WillingnessToTout => offsets?.WillingnessToTout ?? WillingnessToToutDefault,
            AgentField.PlayerOwnership => offsets?.PlayerOwnership ?? PlayerOwnershipDefault,
            AgentField.Adaptability => p + 0,
            AgentField.Ambition => p + 1,
            AgentField.Loyalty => p + 2,
            AgentField.Pressure => p + 3,
            AgentField.Professionalism => p + 4,
            AgentField.Sportsmanship => p + 5,
            AgentField.Temperament => p + 6,
            AgentField.Controversy => p + 7,
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };
        return (offset, 1, 20);
    }

    public static string Label(AgentField field) => field switch
    {
        AgentField.FeeDemands => "Fee Demands",
        AgentField.WillingnessToTout => "Willingness to Tout",
        AgentField.PlayerOwnership => "Player Ownership",
        _ => field.ToString(),
    };

    public static IReadOnlyList<(int Offset, string Name)> FieldOffsets(AgentOffsets? offsets = null) =>
        Enum.GetValues<AgentField>().Select(f => (Spec(f, offsets).Offset, Label(f))).ToList();

    public static IReadOnlyList<(int Offset, string Name)> AllFieldOffsets(AgentOffsets? offsets = null) =>
    [
        .. FieldOffsets(offsets),
        (offsets?.FirstName ?? FirstNameDefault, "First Name"),
        (offsets?.LastName ?? LastNameDefault, "Last Name"),
        (offsets?.CommonName ?? CommonNameDefault, "Common Name"),
        (offsets?.Nation ?? NationDefault, "Nationality"),
        (offsets?.BaseNation ?? BaseNationDefault, "Base Nation"),
        (offsets?.BirthDay ?? BirthDayDefault, "Date of Birth"),
        (offsets?.BirthYear ?? BirthYearDefault, "Birth Year"),
    ];

    public IReadOnlyList<AgentRecord> ReadAll(IEnumerable<PlayerRecord>? players = null, OffsetProfile? profile = null)
    {
        using var reads = new BulkReadScope(memory);
        return new AgentDirectory(reads.Memory, moduleBase, moduleSize, offsets, globals).ReadAllCore(players, profile);
    }

    IReadOnlyList<AgentRecord> ReadAllCore(IEnumerable<PlayerRecord>? players, OffsetProfile? profile)
    {
        if (TryGetArrayRange(out ulong begin, out ulong end))
        {
            int count = GlobalArrays.Count(begin, end);
            if (count is > 0 and <= MaxAgents)
            {
                var pointers = new byte[count * 8];
                if (memory.TryRead(begin, pointers))
                {
                    var fromArray = new List<AgentRecord>(count);
                    for (int i = 0; i < count; i++)
                        if (Read(BitConverter.ToUInt64(pointers, i * 8)) is { } agent) fromArray.Add(agent);
                    if (fromArray.Count > 0) return fromArray;
                }
            }
        }

        if (players is null || profile is null) return [];

        // Some builds leave clubs - 32 pointing at a different list; discover agent pool chunks via player pointers.
        Span<byte> ptrBuf = stackalloc byte[8];
        var seeds = new HashSet<ulong>();
        foreach (var player in players)
        {
            ulong addr;
            if (player.AgentAddress is { } cached) addr = cached;
            else
            {
                ulong slot = PersonOwner.Of(player, profile).At(PlayerAgentOffset);
                if (!memory.TryRead(slot, ptrBuf)) continue;
                addr = BitConverter.ToUInt64(ptrBuf);
            }
            if (addr != 0) seeds.Add(addr);
        }
        if (seeds.Count == 0) return [];

        uint? agentVtableRva = offsets?.VtableRva;
        var visited = new HashSet<ulong>();
        var result = new List<AgentRecord>(Math.Max(seeds.Count, 1024));

        foreach (ulong seed in seeds)
        {
            if (visited.Contains(seed)) continue;
            if (Read(seed) is not { } first || (agentVtableRva is { } expectedVt && first.VtableRva != expectedVt)) continue;
            if (!PlausibleAgent(first)) continue;
            agentVtableRva ??= first.VtableRva;
            if (!visited.Add(seed)) continue;
            result.Add(first);
            if (result.Count >= MaxAgents) break;

            // Walk backwards and forwards across contiguous 0xE0 pool chunks so 0-client agents are included too.
            for (long dir = -1; dir <= 1; dir += 2)
            {
                ulong cursor = seed;
                while (result.Count < MaxAgents)
                {
                    long next = unchecked((long)cursor + dir * Window);
                    if (next <= 0x10000) break;
                    cursor = (ulong)next;
                    if (visited.Contains(cursor)) break;
                    if (Read(cursor) is not { } rec || rec.VtableRva != agentVtableRva.Value) break;
                    visited.Add(cursor);
                    result.Add(rec);
                }
            }
        }
        return result;
    }

    static bool PlausibleAgent(AgentRecord a) =>
        a.Patience is >= 1 and <= 20 && a.FeeDemands is >= 1 and <= 20 &&
        a.WillingnessToTout is >= 1 and <= 20 && a.PlayerOwnership is >= 1 and <= 20;

    internal bool TryGetArrayRange(out ulong begin, out ulong end)
    {
        begin = 0; end = 0;
        if (offsets?.ListRootRva is { } rva)
        {
            Span<byte> buf = stackalloc byte[16];
            if (!memory.TryRead(moduleBase + rva, buf)) return false;
            begin = BitConverter.ToUInt64(buf);
            end = BitConverter.ToUInt64(buf[8..]);
            return begin != 0;
        }
        if (GlobalArrayFinder.Read(memory, moduleBase, moduleSize, globals?.ClubsSlotRva) is { } arrays)
        {
            begin = arrays.AgentsBegin;
            end = arrays.AgentsEnd;
            return begin != 0;
        }
        return false;
    }

    public AgentRecord? Read(ulong address)
    {
        if (address == 0) return null;
        var bytes = new byte[Window];
        if (!memory.TryRead(address, bytes)) return null;
        ulong vtable = BitConverter.ToUInt64(bytes);
        if (offsets?.VtableRva is { } vt ? vtable != moduleBase + vt : vtable < moduleBase || vtable >= moduleBase + moduleSize)
            return null;

        int day = BitConverter.ToUInt16(bytes, BirthDayOffset) & 0x1FF, year = BitConverter.ToInt16(bytes, BirthYearOffset);
        DateOnly? born = year is >= 1900 and <= 2100 && day is >= 1 and <= 366
            ? DateOnly.FromDayNumber(new DateOnly(year, 1, 1).DayNumber + day - 1) : null;

        var clients = ReadClients(bytes);
        var personality = bytes.AsSpan(PersonalityOffset, 8).ToArray();
        return new(
            address,
            (uint)(vtable - moduleBase),
            EntryString(bytes, FirstNameOffset),
            EntryString(bytes, LastNameOffset),
            EntryString(bytes, CommonNameOffset),
            BitConverter.ToUInt64(bytes, NationOffset),
            BitConverter.ToUInt64(bytes, BaseNationOffset),
            born,
            bytes[Spec(AgentField.Patience, offsets).Offset],
            bytes[Spec(AgentField.FeeDemands, offsets).Offset],
            bytes[Spec(AgentField.WillingnessToTout, offsets).Offset],
            bytes[Spec(AgentField.PlayerOwnership, offsets).Offset],
            personality,
            clients,
            BitConverter.ToInt32(bytes, UniqueIdOffset),
            Convert.ToHexString(bytes));
    }

    public ulong ReadPlayerAgentAddress(PlayerRecord player, OffsetProfile profile)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(profile);
        var owner = PersonOwner.Of(player, profile);
        Span<byte> buf = stackalloc byte[8];
        return memory.TryRead(owner.At(PlayerAgentOffset), buf) ? BitConverter.ToUInt64(buf) : 0;
    }

    ulong[] ReadClients(byte[] bytes)
    {
        ulong begin = BitConverter.ToUInt64(bytes, ClientsOffset);
        ulong end = BitConverter.ToUInt64(bytes, ClientsOffset + 8);
        int count = GlobalArrays.Count(begin, end);
        if (count is 0 or > MaxClients) return [];
        var raw = new byte[count * 8];
        if (!memory.TryRead(begin, raw)) return [];
        var result = new ulong[count];
        for (int i = 0; i < count; i++) result[i] = BitConverter.ToUInt64(raw, i * 8);
        return result;
    }

    public ulong ReadNameEntryAddress(ulong agentAddress, AgentNameSlot slot)
    {
        if (agentAddress == 0) return 0;
        Span<byte> buf = stackalloc byte[8];
        return memory.TryRead(agentAddress + (ulong)NameSlotOffset(slot), buf) ? BitConverter.ToUInt64(buf) : 0;
    }

    public IReadOnlyList<AgentNameEntry> CollectNameEntries(
        AgentNameSlot slot,
        IEnumerable<PlayerRecord>? players,
        IEnumerable<Staff.StaffRecord>? staff,
        IEnumerable<AgentRecord>? agents,
        OffsetProfile? profile)
    {
        using var reads = new BulkReadScope(memory);
        return new AgentDirectory(reads.Memory, moduleBase, moduleSize, offsets, globals)
            .CollectNameEntriesCore(slot, players, staff, agents, profile);
    }

    IReadOnlyList<AgentNameEntry> CollectNameEntriesCore(
        AgentNameSlot slot,
        IEnumerable<PlayerRecord>? players,
        IEnumerable<Staff.StaffRecord>? staff,
        IEnumerable<AgentRecord>? agents,
        OffsetProfile? profile)
    {
        var seen = new Dictionary<ulong, AgentNameEntry>();
        var ptr = new byte[8];

        void TryAddSlot(ulong slotAddress)
        {
            if (!memory.TryRead(slotAddress, ptr)) return;
            ulong entryAddr = BitConverter.ToUInt64(ptr);
            if (entryAddr == 0 || seen.ContainsKey(entryAddr)) return;
            if (!memory.TryRead(entryAddr, ptr)) return;
            ulong strAddr = BitConverter.ToUInt64(ptr);
            if (strAddr == 0) return;
            string? text = StringAt(strAddr);
            if (string.IsNullOrWhiteSpace(text)) return;
            seen[entryAddr] = new AgentNameEntry(entryAddr, strAddr, text);
        }

        if (agents is not null)
        {
            int agentOff = NameSlotOffset(slot);
            foreach (var agent in agents)
                if (agent.Address != 0) TryAddSlot(agent.Address + (ulong)agentOff);
        }

        if (players is not null && profile is not null)
        {
            int playerOff = slot switch
            {
                AgentNameSlot.FirstName => profile.Fields.FirstName,
                AgentNameSlot.LastName => profile.Fields.LastName,
                _ => profile.Fields.CommonName,
            };
            if (playerOff >= 0)
                foreach (var player in players)
                    TryAddSlot(PersonOwner.Of(player, profile).At(playerOff));
        }

        if (staff is not null && profile?.Staff is { } sOff)
        {
            int staffOff = slot switch
            {
                AgentNameSlot.FirstName => sOff.FirstName,
                AgentNameSlot.LastName => sOff.LastName,
                _ => sOff.CommonName,
            };
            if (staffOff >= 0)
                foreach (var member in staff)
                    if (member.Address != 0) TryAddSlot(member.Address + (ulong)staffOff);
        }

        return seen.Values.OrderBy(e => e.Text, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    string? EntryString(byte[] objectBytes, int offset)
    {
        ulong entry = BitConverter.ToUInt64(objectBytes, offset);
        if (entry == 0) return null;
        if (entryCache.TryGetValue(entry, out var cached)) return cached;
        Span<byte> b = stackalloc byte[8];
        string? result = memory.TryRead(entry, b) ? StringAt(BitConverter.ToUInt64(b)) : null;
        entryCache[entry] = result;
        return result;
    }

    string? StringAt(ulong address)
    {
        if (address == 0) return null;
        if (stringCache.TryGetValue(address, out var cached)) return cached;
        Span<byte> len = stackalloc byte[4];
        string? result = null;
        if (memory.TryRead(address, len))
        {
            int n = BitConverter.ToInt32(len);
            if (n is > 0 and <= 200)
            {
                var text = new byte[n];
                if (memory.TryRead(address + 4, text)) result = Encoding.UTF8.GetString(text);
            }
        }
        stringCache[address] = result;
        return result;
    }
}

/// <summary>Guarded writes to an <c>AgentRecord</c>: verifies full object snapshot before &amp; after.</summary>
public sealed class AgentWriter(IProcessMemory memory, ulong moduleBase, AgentOffsets? offsets = null)
{
    public void Set(AgentRecord agent, AgentField field, int value)
    {
        ArgumentNullException.ThrowIfNull(agent);
        var (offset, min, max) = AgentDirectory.Spec(field, offsets);
        if (value < min || value > max)
            throw new ArgumentOutOfRangeException(nameof(value), $"{AgentDirectory.Label(field)} must be {min}..{max}");
        WriteGuarded(agent, (offset, [(byte)value]));
    }

    /// <summary>Updates day of year in the low 9 bits (preserving upper flag bits) and birth year.</summary>
    public void SetDateOfBirth(AgentRecord agent, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(agent);
        if (date.Year is < 1901 or > 2299)
            throw new ArgumentOutOfRangeException(nameof(date), "Birth year must be 1901..2299");
        var dir = new AgentDirectory(memory, moduleBase, 0, offsets);
        var before = Convert.FromHexString(agent.Snapshot);
        if (before.Length != dir.Window)
            throw new StaleObjectException("The agent snapshot has an invalid size");
        ushort word = (ushort)((BitConverter.ToUInt16(before, dir.BirthDayOffset) & ~0x1FF) | date.DayOfYear);
        byte[] dayBytes = BitConverter.GetBytes(word);
        byte[] yearBytes = BitConverter.GetBytes((short)date.Year);
        if (dir.BirthYearOffset == dir.BirthDayOffset + 2)
            WriteGuarded(agent, (dir.BirthDayOffset, [.. dayBytes, .. yearBytes]));
        else
            WriteGuarded(agent, (dir.BirthDayOffset, dayBytes), (dir.BirthYearOffset, yearBytes));
    }

    public void SetNationality(AgentRecord agent, ulong nationAddress, uint nationVtableRva) =>
        SetNationSlot(agent, new AgentDirectory(memory, moduleBase, 0, offsets).NationOffset, nationAddress, nationVtableRva);

    public void SetBaseNation(AgentRecord agent, ulong nationAddress, uint nationVtableRva) =>
        SetNationSlot(agent, new AgentDirectory(memory, moduleBase, 0, offsets).BaseNationOffset, nationAddress, nationVtableRva);

    void SetNationSlot(AgentRecord agent, int offset, ulong nationAddress, uint nationVtableRva)
    {
        ArgumentNullException.ThrowIfNull(agent);
        if (nationAddress == 0) throw new ArgumentOutOfRangeException(nameof(nationAddress));
        if (memory.ReadUInt64(nationAddress) != moduleBase + nationVtableRva)
            throw new StaleObjectException("The nation object changed since it was read");
        WriteGuarded(agent, (offset, BitConverter.GetBytes(nationAddress)));
    }

    public void SetNameEntry(AgentRecord agent, AgentNameSlot slot, ulong nameEntryAddress)
    {
        ArgumentNullException.ThrowIfNull(agent);
        if (nameEntryAddress == 0)
        {
            if (slot != AgentNameSlot.CommonName)
                throw new ArgumentOutOfRangeException(nameof(nameEntryAddress), $"{slot} cannot be cleared");
        }
        else if (ReadEntryText(nameEntryAddress) is null)
        {
            throw new StaleObjectException($"NameEntry 0x{nameEntryAddress:X} has no readable string");
        }
        int offset = new AgentDirectory(memory, moduleBase, 0, offsets).NameSlotOffset(slot);
        WriteGuarded(agent, (offset, BitConverter.GetBytes(nameEntryAddress)));
    }

    /// <summary>
    /// Rewrites an unshared (<c>refCount == 1</c>) native string slab backing a <c>NameEntry</c> in place,
    /// enforcing slab capacity (32-byte slab &lt;= 15 UTF-8 bytes; 64-byte slab &lt;= 47 UTF-8 bytes).
    /// </summary>
    public void RenameUnsharedEntry(ulong entryAddress, string expectedCurrentText, string newText)
    {
        if (entryAddress == 0) throw new ArgumentOutOfRangeException(nameof(entryAddress));
        ArgumentException.ThrowIfNullOrEmpty(expectedCurrentText);
        ArgumentException.ThrowIfNullOrEmpty(newText);

        var entryPtrBytes = memory.Read(entryAddress, 8);
        ulong stringAddress = BitConverter.ToUInt64(entryPtrBytes);
        string currentText = ReadStringAt(stringAddress)
            ?? throw new StaleObjectException($"NameEntry 0x{entryAddress:X} has unreadable string 0x{stringAddress:X}");
        if (!string.Equals(currentText, expectedCurrentText, StringComparison.Ordinal))
            throw new StaleObjectException($"NameEntry 0x{entryAddress:X} holds '{currentText}', expected '{expectedCurrentText}'");

        var header = memory.Read(stringAddress - 0x0C, 12);
        int sizeWord = BitConverter.ToInt32(header, 0);
        int refCount = BitConverter.ToInt32(header, 8);
        int oldUtf8Len = Encoding.UTF8.GetByteCount(currentText);
        if (refCount != 1)
            throw new InvalidOperationException($"Name string 0x{stringAddress:X} ('{currentText}') is shared (refCount={refCount})");
        if (sizeWord != oldUtf8Len + 9)
            throw new StaleObjectException($"Unexpected native slab header size {sizeWord} at 0x{stringAddress:X} (expected {oldUtf8Len + 9})");

        int slabPayloadBytes = oldUtf8Len <= 15 ? 20
            : oldUtf8Len <= 47 ? 52
            : throw new InvalidOperationException($"Unsupported slab size for '{currentText}' ({oldUtf8Len} UTF-8 bytes)");
        int newUtf8Len = Encoding.UTF8.GetByteCount(newText);
        if (newUtf8Len <= 0 || newUtf8Len > slabPayloadBytes - 5)
            throw new InvalidOperationException($"'{newText}' ({newUtf8Len} UTF-8 bytes) exceeds {slabPayloadBytes - 5}-byte slab capacity");

        var expectedPayload = memory.Read(stringAddress, slabPayloadBytes);
        var newPayload = new byte[slabPayloadBytes];
        BitConverter.GetBytes(newUtf8Len).CopyTo(newPayload, 0);
        Encoding.UTF8.GetBytes(newText, newPayload.AsSpan(4));

        var guards = new PlannedWrite[]
        {
            new(entryAddress, entryPtrBytes, [], $"NameEntry 0x{entryAddress:X} pointer"),
            new(stringAddress - 0x08, header[4..12], [], $"slab tag and refCount at 0x{stringAddress:X}"),
        };
        var writes = new PlannedWrite[]
        {
            new(stringAddress - 0x0C, header[0..4], BitConverter.GetBytes(newUtf8Len + 9), $"slab header size for '{newText}'"),
            new(stringAddress, expectedPayload, newPayload, $"slab string '{currentText}' -> '{newText}'"),
        };
        FutureTransferTransaction.Apply(memory, guards, writes);
    }

    string? ReadEntryText(ulong entryAddress)
    {
        Span<byte> ptr = stackalloc byte[8];
        return memory.TryRead(entryAddress, ptr) ? ReadStringAt(BitConverter.ToUInt64(ptr)) : null;
    }

    string? ReadStringAt(ulong stringAddress)
    {
        if (stringAddress == 0) return null;
        Span<byte> lenBytes = stackalloc byte[4];
        if (!memory.TryRead(stringAddress, lenBytes)) return null;
        int len = BitConverter.ToInt32(lenBytes);
        if (len is <= 0 or > 200) return null;
        var text = new byte[len];
        return memory.TryRead(stringAddress + 4, text) ? Encoding.UTF8.GetString(text) : null;
    }

    void WriteGuarded(AgentRecord agent, params (int Offset, byte[] Bytes)[] edits)
    {
        var before = Convert.FromHexString(agent.Snapshot);
        int window = new AgentDirectory(memory, moduleBase, 0, offsets).Window;
        if (before.Length != window || BitConverter.ToUInt64(before) != moduleBase + agent.VtableRva)
            throw new StaleObjectException("The agent snapshot has an invalid vtable");
        var now = memory.Read(agent.Address, before.Length);
        if (!now.AsSpan().SequenceEqual(before))
            throw new StaleObjectException("The agent changed since it was read; nothing written");

        var after = (byte[])before.Clone();
        foreach (var (offset, bytes) in edits)
            bytes.CopyTo(after, offset);

        foreach (var (offset, bytes) in edits)
            if (!memory.TryWrite(agent.Address + (ulong)offset, bytes))
                throw new InvalidOperationException($"Could not write the agent at 0x{agent.Address:X}");

        if (!memory.Read(agent.Address, after.Length).AsSpan().SequenceEqual(after))
            throw new InvalidOperationException($"Could not verify agent write at 0x{agent.Address:X}");
    }
}

/// <summary>
/// Atomically assigns, replaces, or clears a player's Agent while keeping both <c>player.Agent</c> and each affected
/// <c>agent.Clients</c> vector synchronized (allocating a new vector buffer in the game process when needed).
/// </summary>
public sealed class PlayerAgentService(IProcessMemory memory, OffsetProfile profile, ulong moduleBase, ulong moduleSize)
{
    const int MaxClients = 4_000;

    public sealed record ChangePlan(
        PlayerRecord Player,
        ulong PersonAddress,
        ulong OldAgentAddress,
        ulong NewAgentAddress,
        IReadOnlyList<PlannedWrite> Guards,
        IReadOnlyList<PlannedWrite> Writes,
        FutureTransferVectorSnapshot? NewClientsAppend,
        bool NeedsAllocation);

    public ChangePlan Plan(PlayerRecord player, ulong newAgentAddress)
    {
        ArgumentNullException.ThrowIfNull(player);
        var rel = profile.Relations ?? throw new InvalidOperationException("Profile has no relations section");
        var owner = PersonOwner.Of(player, profile);
        if (!owner.IsValid(memory, moduleBase))
            throw new StaleObjectException($"0x{player.Address:X} is no longer a player object");

        var dir = new AgentDirectory(memory, moduleBase, moduleSize, profile.Agents, profile.GlobalArrays);
        ulong slot = owner.At(dir.PlayerAgentOffset);
        var oldBytes = memory.Read(slot, 8);
        ulong oldAgent = BitConverter.ToUInt64(oldBytes);
        ulong personPtr = owner.At(rel.PlayerPerson);
        if (oldAgent == newAgentAddress)
            return new(player, personPtr, oldAgent, newAgentAddress, [], [], null, false);

        var guards = new List<PlannedWrite> { new(owner.Address, memory.Read(owner.Address, 8), [], "player vtable") };
        var writes = new List<PlannedWrite> { new(slot, oldBytes, BitConverter.GetBytes(newAgentAddress), "player agent pointer") };

        ulong? expectedAgentVtable = profile.Agents?.VtableRva is { } vt ? moduleBase + vt : null;
        ulong ResolveValidAgentVtable(ulong addr, string who)
        {
            var vtBytes = memory.Read(addr, 8);
            ulong actual = BitConverter.ToUInt64(vtBytes);
            if (expectedAgentVtable is { } exp)
            {
                if (actual != exp) throw new StaleObjectException($"{who} agent has unexpected vtable");
            }
            else if (actual < moduleBase || actual >= moduleBase + moduleSize)
            {
                throw new StaleObjectException($"{who} agent vtable is outside module");
            }
            guards.Add(new(addr, vtBytes, [], $"{who} agent vtable"));
            return actual;
        }

        ulong? oldVt = null;
        if (oldAgent != 0)
        {
            oldVt = ResolveValidAgentVtable(oldAgent, "current");
            var oldClients = FutureTransferVectorSnapshot.Capture(memory, oldAgent + (ulong)dir.ClientsOffset, 8, MaxClients);
            guards.AddRange(oldClients.Guards);
            int matches = oldClients.CountOf(s => BitConverter.ToUInt64(s) == personPtr);
            if (matches > 1)
                throw new StaleObjectException("Player appears multiple times in current agent's client list");
            if (matches == 1)
            {
                int index = oldClients.IndexOf(s => BitConverter.ToUInt64(s) == personPtr);
                writes.AddRange(oldClients.RemoveAt(memory, index));
            }
        }

        FutureTransferVectorSnapshot? appendVec = null;
        bool needsAlloc = false;
        if (newAgentAddress != 0)
        {
            ulong newVt = ResolveValidAgentVtable(newAgentAddress, "target");
            if (dir.Read(newAgentAddress) is null || (oldVt is { } ovt && newVt != ovt))
                throw new StaleObjectException("Target object is not a valid agent");
            var newClients = FutureTransferVectorSnapshot.Capture(memory, newAgentAddress + (ulong)dir.ClientsOffset, 8, MaxClients);
            guards.AddRange(newClients.Guards);
            int matches = newClients.CountOf(s => BitConverter.ToUInt64(s) == personPtr);
            if (matches > 1)
                throw new StaleObjectException("Player appears multiple times in target agent's client list");
            if (matches == 0)
            {
                appendVec = newClients;
                needsAlloc = newClients.IsFull;
            }
        }

        return new(player, personPtr, oldAgent, newAgentAddress, guards, writes, appendVec, needsAlloc);
    }

    public void Apply(ChangePlan plan, Func<int, ulong> allocate)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(allocate);
        if (plan.Writes.Count == 0 && plan.NewClientsAppend is null) return;

        foreach (var g in plan.Guards)
            if (!memory.Read(g.Address, g.Expected.Length).AsSpan().SequenceEqual(g.Expected))
                throw new StaleObjectException($"{g.What} changed since the plan was made; nothing written");

        var writes = new List<PlannedWrite>(plan.Writes);
        if (plan.NewClientsAppend is { } vec)
            writes.AddRange(vec.Append(memory, BitConverter.GetBytes(plan.PersonAddress), allocate));

        FutureTransferTransaction.Apply(memory, plan.Guards, writes);
    }
}
