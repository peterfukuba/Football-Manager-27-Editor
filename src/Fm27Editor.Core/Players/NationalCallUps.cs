using System.Text.Json;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Transfer;

namespace Fm27Editor.Core.Players;

/// <summary>
/// National call-ups (FMRTE's Swap National Call Up). National teams are team objects with vtable <see cref="Vtable"/>,
/// listed among all teams at module + <see cref="ListRva"/> (begin/end right there); +<see cref="Nation"/> is the nation's
/// football object (<c>[nation+0x108]</c>) and +<see cref="Squad"/> the squad vector of player pointers. FMRTE 27 swapping
/// Bruno Fernandes with Fábio Vieira (2/11/2026) rewrote only Bruno's slot in Portugal's squad, with Vieira's pointer.
/// </summary>
public sealed record CallUpOffsets(uint ListRva, uint Vtable, int Nation, int Squad, uint? ContainerVtable = null, int? ContainerNation = null)
{
    static readonly string[] Keys = ["listRva", "vtable", "nation", "squad"];

    internal static CallUpOffsets Load(JsonElement e)
    {
        long[] v = Keys.Select(key => Convert.ToInt64(e.GetProperty(key).GetString() is { } s && s.StartsWith("0x")
            ? s[2..] : throw new FormatException($"player.callUps.{key}: expected hex"), 16)).ToArray();
        uint? containerVtable = e.TryGetProperty("containerVtable", out var cv) && cv.GetString() is { } cvs && cvs.StartsWith("0x")
            ? Convert.ToUInt32(cvs[2..], 16) : null;
        int? containerNation = e.TryGetProperty("containerNation", out var cn) && cn.GetString() is { } cns && cns.StartsWith("0x")
            ? Convert.ToInt32(cns[2..], 16) : null;
        if (containerVtable is null != containerNation is null)
            throw new FormatException("player.callUps: containerVtable and containerNation must be set together");
        return new((uint)v[0], (uint)v[1], (int)v[2], (int)v[3], containerVtable, containerNation);
    }

    internal void Write(Utf8JsonWriter w)
    {
        long[] v = [ListRva, Vtable, Nation, Squad];
        w.WriteStartObject("callUps");
        for (int i = 0; i < Keys.Length; i++) w.WriteString(Keys[i], $"0x{v[i]:X}");
        if (ContainerVtable is { } cvt) w.WriteString("containerVtable", $"0x{cvt:X}");
        if (ContainerNation is { } cn) w.WriteString("containerNation", $"0x{cn:X}");
        w.WriteEndObject();
    }
}

/// <summary>A player's place in a national squad: the team, its nation football object and the slot holding the player.</summary>
public sealed record NationalCallUp(ulong Team, ulong NationFootball, ulong Slot, ulong Player);

/// <summary>A national team squad vector discovered via <see cref="CallUpOffsets.ListRva"/>.</summary>
public sealed record NationalTeamSquad(
    ulong Team,
    ulong NationFootball,
    ulong SquadBegin,
    ulong SquadEnd,
    ulong SquadCapacity,
    byte? AgeLimit = null)
{
    public int Count => SquadBegin != 0 && SquadEnd >= SquadBegin ? (int)((SquadEnd - SquadBegin) / 8) : 0;
    public int Capacity => SquadBegin != 0 && SquadCapacity >= SquadBegin ? (int)((SquadCapacity - SquadBegin) / 8) : 0;
    public bool HasRoom => SquadBegin != 0 && SquadEnd >= SquadBegin && SquadEnd + 8 <= SquadCapacity;
}

public sealed class NationalCallUpReader(IProcessMemory memory, OffsetProfile profile, ulong moduleBase)
{
    const int MaxTeams = 200_000, MaxSquad = 100;

    IReadOnlyDictionary<ulong, NationalCallUp>? _all;
    IReadOnlyList<NationalTeamSquad>? _teams;
    readonly object _allLock = new();

    /// <summary>The national squad the player is in, or null.</summary>
    public NationalCallUp? Find(PlayerRecord player) => All().GetValueOrDefault(player.Address);

    /// <summary>Every called-up player, by player address.</summary>
    public IReadOnlyDictionary<ulong, NationalCallUp> All()
    {
        if (_all is { } cached) return cached;
        lock (_allLock)
        {
            if (_all is { } again) return again;
            var built = ReadAll();
            return _all = built;
        }
    }

    /// <summary>Every national team squad (including empty squads between international breaks).</summary>
    public IReadOnlyList<NationalTeamSquad> Teams()
    {
        if (_teams is { } cached) return cached;
        lock (_allLock)
        {
            if (_teams is { } again) return again;
            var built = ReadTeams();
            return _teams = built;
        }
    }

    /// <summary>Drops the cached squads; the next read walks the teams again.</summary>
    public void Invalidate()
    {
        lock (_allLock)
        {
            _all = null;
            _teams = null;
        }
    }

    IReadOnlyDictionary<ulong, NationalCallUp> ReadAll()
    {
        var map = new Dictionary<ulong, NationalCallUp>();
        WalkTeams((team, teamNation, sb, se, _, _) =>
        {
            if (sb == 0 || se <= sb || (se - sb) % 8 != 0 || (se - sb) / 8 > MaxSquad) return;
            var squad = memory.Read(sb, (int)(se - sb));
            for (int k = 0; k < squad.Length; k += 8)
            {
                ulong p = BitConverter.ToUInt64(squad, k);
                if (p != 0) map.TryAdd(p, new(team, teamNation, sb + (ulong)k, p));
            }
        });
        return map;
    }

    IReadOnlyList<NationalTeamSquad> ReadTeams()
    {
        var list = new List<NationalTeamSquad>();
        WalkTeams((team, teamNation, sb, se, scap, ageLimit) =>
        {
            if (teamNation == 0) return;
            bool unallocated = sb == 0 && se == 0 && scap == 0;
            bool allocated = sb != 0 && se >= sb && scap >= se
                && (se - sb) % 8 == 0 && (scap - sb) % 8 == 0 && (scap - sb) / 8 <= MaxSquad;
            if (unallocated || allocated)
                list.Add(new(team, teamNation, sb, se, scap, ageLimit));
        });
        return list;
    }

    void WalkTeams(Action<ulong, ulong, ulong, ulong, ulong, byte?> visit)
    {
        if (profile.CallUps is not { } o) return;
        ulong list = moduleBase + o.ListRva;
        if (!Q(list, out ulong begin) || !Q(list + 8, out ulong end) || begin == 0 || end < begin || (end - begin) / 8 > MaxTeams) return;
        var teams = memory.Read(begin, (int)(end - begin));
        var head = new byte[o.Squad + 24];
        int? ageOffset = profile.Team?.AgeLimit is { } al && al >= 0 && al < head.Length ? al : null;
        for (int i = 0; i < teams.Length; i += 8)
        {
            ulong team = BitConverter.ToUInt64(teams, i);
            if (team == 0 || !memory.TryRead(team, head) || BitConverter.ToUInt64(head, 0) != moduleBase + o.Vtable) continue;
            ulong sb = BitConverter.ToUInt64(head, o.Squad);
            ulong se = BitConverter.ToUInt64(head, o.Squad + 8);
            ulong scap = BitConverter.ToUInt64(head, o.Squad + 16);
            ulong teamNation = ResolveTeamNation(head, o);
            byte? ageLimit = ageOffset is { } off ? head[off] : null;
            visit(team, teamNation, sb, se, scap, ageLimit);
        }
    }

    ulong ResolveTeamNation(byte[] head, CallUpOffsets o)
    {
        ulong teamNation = BitConverter.ToUInt64(head, o.Nation);
        if (o.ContainerVtable is { } cvt && o.ContainerNation is { } cno
            && Q(teamNation, out ulong containerVt) && containerVt == moduleBase + cvt
            && Q(teamNation + (ulong)cno, out ulong nation) && nation != 0)
            return nation;
        return teamNation;
    }

    bool Q(ulong address, out ulong value)
    {
        Span<byte> b = stackalloc byte[8];
        bool ok = address != 0 && memory.TryRead(address, b);
        value = ok ? BitConverter.ToUInt64(b) : 0;
        return ok;
    }
}

/// <summary>
/// Swaps two players' national call-ups like FMRTE 27: each one's slot gets the other's pointer; a player with no call-up just
/// gives up or takes the other's place. Guarded: both are players, each slot still holds its player, the team is still a
/// national team; read-back.
/// </summary>
public sealed class NationalCallUpWriter(IProcessMemory memory, OffsetProfile profile, ulong moduleBase)
{
    public void Swap(PlayerRecord a, NationalCallUp? aCallUp, PlayerRecord b, NationalCallUp? bCallUp)
    {
        var o = profile.CallUps ?? throw new InvalidOperationException("Profile has no call-up offsets");
        if (aCallUp is null && bCallUp is null) throw new InvalidOperationException("Neither player is in a national squad");
        if (a.Address == b.Address) throw new InvalidOperationException("Pick another player");
        if (aCallUp is not null && bCallUp is not null && aCallUp.Team == bCallUp.Team) throw new InvalidOperationException("Both players are already in that squad");
        foreach (var p in new[] { a, b })
            if (!profile.PlayerVtableRvas.Any(r => memory.ReadUInt64(p.Address) == moduleBase + r)) throw new StaleObjectException($"{p.DisplayName} changed since it was read");
        foreach (var (c, p) in new[] { (aCallUp, a), (bCallUp, b) })
            if (c is not null && (memory.ReadUInt64(c.Slot) != p.Address || memory.ReadUInt64(c.Team) != moduleBase + o.Vtable))
                throw new StaleObjectException("The national squads changed since they were read");
        if (aCallUp is not null) Write(aCallUp.Slot, b.Address);
        if (bCallUp is not null) Write(bCallUp.Slot, a.Address);
    }

    /// <summary>Calls <paramref name="player"/> up directly into <paramref name="squad"/>, growing the vector if full.</summary>
    public void CallUp(PlayerRecord player, NationalTeamSquad squad, Func<int, ulong>? allocate = null)
    {
        var o = profile.CallUps ?? throw new InvalidOperationException("Profile has no call-up offsets");
        ulong playerVt = EnsurePlayerAndTeam(player, squad.Team, o);

        ulong vecAddr = squad.Team + (ulong)o.Squad;
        var vecBytes = memory.Read(vecAddr, 24);
        ulong sb = BitConverter.ToUInt64(vecBytes, 0);
        ulong se = BitConverter.ToUInt64(vecBytes, 8);
        ulong scap = BitConverter.ToUInt64(vecBytes, 16);
        if (sb != squad.SquadBegin || se != squad.SquadEnd || scap != squad.SquadCapacity)
            throw new StaleObjectException("The national squad changed since it was read");

        int count = squad.Count;
        var existing = count > 0 ? memory.Read(sb, count * 8) : [];
        for (int i = 0; i < existing.Length; i += 8)
            if (BitConverter.ToUInt64(existing, i) == player.Address)
                throw new InvalidOperationException($"{player.DisplayName} is already in that national squad");

        var guards = new List<PlannedWrite>
        {
            new(player.Address, BitConverter.GetBytes(playerVt), [], player.DisplayName),
            new(squad.Team, BitConverter.GetBytes(moduleBase + o.Vtable), [], "National team"),
        };
        if (existing.Length > 0) guards.Add(new(sb, existing, [], "National squad entries"));

        var writes = new List<PlannedWrite>();
        if (squad.HasRoom)
        {
            guards.Add(new(vecAddr, vecBytes, [], "National squad vector"));
            writes.Add(new(se, memory.Read(se, 8), BitConverter.GetBytes(player.Address), "National squad slot"));
            writes.Add(new(vecAddr + 8, BitConverter.GetBytes(se), BitConverter.GetBytes(se + 8), "National squad end"));
        }
        else
        {
            if (allocate is null) throw new InvalidOperationException("No allocator available to grow the national squad");
            int newCapCount = Math.Max(32, count * 2);
            ulong newBuf = allocate(newCapCount * 8);
            var newEntries = new byte[(count + 1) * 8];
            if (existing.Length > 0) existing.CopyTo(newEntries, 0);
            BitConverter.GetBytes(player.Address).CopyTo(newEntries, count * 8);

            var newVec = new byte[24];
            BitConverter.GetBytes(newBuf).CopyTo(newVec, 0);
            BitConverter.GetBytes(newBuf + (ulong)(count + 1) * 8).CopyTo(newVec, 8);
            BitConverter.GetBytes(newBuf + (ulong)newCapCount * 8).CopyTo(newVec, 16);

            writes.Add(new(newBuf, memory.Read(newBuf, newEntries.Length), newEntries, "National squad buffer"));
            writes.Add(new(vecAddr, vecBytes, newVec, "National squad vector"));
        }

        FutureTransferTransaction.Apply(memory, guards, writes);
    }

    /// <summary>Removes <paramref name="player"/> from <paramref name="callUp"/>'s national squad by shifting remaining pointers.</summary>
    public void Remove(PlayerRecord player, NationalCallUp callUp)
    {
        var o = profile.CallUps ?? throw new InvalidOperationException("Profile has no call-up offsets");
        if (callUp.Player != player.Address) throw new InvalidOperationException("Call-up record does not match player");
        ulong playerVt = EnsurePlayerAndTeam(player, callUp.Team, o);

        ulong vecAddr = callUp.Team + (ulong)o.Squad;
        var vecBytes = memory.Read(vecAddr, 24);
        ulong sb = BitConverter.ToUInt64(vecBytes, 0);
        ulong se = BitConverter.ToUInt64(vecBytes, 8);
        if (sb == 0 || se <= sb || (se - sb) % 8 != 0 || (se - sb) / 8 > 100
            || callUp.Slot < sb || callUp.Slot >= se || (callUp.Slot - sb) % 8 != 0)
            throw new StaleObjectException("The national squad changed since it was read");

        int totalBytes = (int)(se - sb);
        var current = memory.Read(sb, totalBytes);
        int idx = (int)(callUp.Slot - sb);
        if (BitConverter.ToUInt64(current, idx) != player.Address)
            throw new StaleObjectException("The national squad changed since it was read");

        int tailLen = totalBytes - idx;
        var oldTail = current.AsSpan(idx, tailLen).ToArray();
        var newTail = new byte[tailLen];
        if (tailLen > 8) current.AsSpan(idx + 8, tailLen - 8).CopyTo(newTail);

        var guards = new PlannedWrite[]
        {
            new(player.Address, BitConverter.GetBytes(playerVt), [], player.DisplayName),
            new(callUp.Team, BitConverter.GetBytes(moduleBase + o.Vtable), [], "National team"),
            new(vecAddr, vecBytes, [], "National squad vector"),
        };
        var writes = new PlannedWrite[]
        {
            new(callUp.Slot, oldTail, newTail, "National squad entries"),
            new(vecAddr + 8, BitConverter.GetBytes(se), BitConverter.GetBytes(se - 8), "National squad end"),
        };

        FutureTransferTransaction.Apply(memory, guards, writes);
    }

    ulong EnsurePlayerAndTeam(PlayerRecord player, ulong team, CallUpOffsets o)
    {
        ulong vt = memory.ReadUInt64(player.Address);
        if (!profile.PlayerVtableRvas.Any(r => vt == moduleBase + r))
            throw new StaleObjectException($"{player.DisplayName} changed since it was read");
        if (memory.ReadUInt64(team) != moduleBase + o.Vtable)
            throw new StaleObjectException("The national squad changed since it was read");
        return vt;
    }

    void Write(ulong at, ulong value)
    {
        var data = BitConverter.GetBytes(value);
        if (!memory.TryWrite(at, data) || memory.ReadUInt64(at) != value) throw new MemoryAccessException($"Could not write 0x{at:X}");
    }
}
