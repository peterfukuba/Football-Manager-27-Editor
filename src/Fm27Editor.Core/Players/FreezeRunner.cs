using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Game;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Staff;

namespace Fm27Editor.Core.Players;

/// <summary>Freeze state for one attached save. The caller serializes this with other game edits.</summary>
public sealed class FreezeRunner
{
    readonly GameSession session;
    readonly string path;
    readonly string key;
    readonly ulong rootBegin;
    readonly List<FrozenPlayer> players;
    readonly List<ClubBalanceFreezer> clubs;
    readonly List<FrozenStaff> staff;
    readonly List<SavedFrozenPlayer> unresolvedPlayers;
    readonly List<SavedFrozenClub> unresolvedClubs;
    readonly List<SavedFrozenStaff> unresolvedStaff;

    public IReadOnlyList<FrozenPlayer> Players => players;
    public IReadOnlyList<ClubBalanceFreezer> Clubs => clubs;
    public IReadOnlyList<FrozenStaff> Staff => staff;
    public IReadOnlyList<SavedFrozenPlayer> UnresolvedPlayers => unresolvedPlayers;
    public IReadOnlyList<SavedFrozenClub> UnresolvedClubs => unresolvedClubs;
    public IReadOnlyList<SavedFrozenStaff> UnresolvedStaff => unresolvedStaff;
    public int UnresolvedCount => unresolvedPlayers.Count + unresolvedClubs.Count + unresolvedStaff.Count;

    public FreezeRunner(GameSession session, string path, IReadOnlyList<PlayerRecord>? loadedPlayers = null,
        IReadOnlyList<ClubEntry>? loadedClubs = null, IReadOnlyList<StaffRecord>? loadedStaff = null)
    {
        if (!session.CanWrite) throw new InvalidOperationException("Freeze requires a writable game connection");
        this.session = session;
        this.path = path;
        key = FreezeStore.SaveKey(session.Profile, loadedStaff ?? session.Staff.LoadAll());
        rootBegin = CurrentRoot();
        if (rootBegin == 0) throw new StaleObjectException("Player list is not available");
        var saved = FreezeStore.Load(path, key);
        if (saved.Players.Length == 0 && saved.Clubs.Length == 0 && saved.Staff is not { Length: > 0 })
        {
            // Nothing is frozen for this save: reading every player, club and staff member to resolve an empty store
            // made every attach wait for two extra loads.
            players = [];
            clubs = [];
            staff = [];
            unresolvedPlayers = [];
            unresolvedClubs = [];
            unresolvedStaff = [];
            CheckSave();
            return;
        }
        var all = loadedPlayers ?? session.Players.LoadAll();
        var allStaff = loadedStaff ?? (session.Profile.Staff is not null ? session.Staff.LoadAll() : []);
        var entries = FreezeStore.ResolveDetailed(saved, all, loadedClubs ?? session.LoadClubs(all), allStaff);
        players = entries.Players.ToList();
        clubs = entries.Clubs.ToList();
        staff = entries.Staff.ToList();
        unresolvedPlayers = entries.UnresolvedPlayers.ToList();
        unresolvedClubs = entries.UnresolvedClubs.ToList();
        unresolvedStaff = entries.UnresolvedStaff.ToList();
        CheckSave();
    }

    ulong CurrentRoot() => session.Memory.ReadUInt64(session.ModuleBase + session.Profile.PlayerListRootRva + (ulong)session.Profile.PlayerListBeginOffset);
    void CheckSave()
    {
        if (CurrentRoot() != rootBegin) throw new StaleObjectException("Save changed; reconnect before freezing");
    }

    SavedFreezes CurrentSnapshot()
    {
        var active = FreezeStore.Snapshot(players, clubs, staff);
        if (unresolvedPlayers.Count == 0 && unresolvedClubs.Count == 0 && unresolvedStaff.Count == 0)
            return active;

        var activePlayerIds = players.Select(p => p.Id).ToHashSet();
        var activeClubIds = clubs.Select(c => c.Id).ToHashSet();
        var activeStaffIds = staff.Select(s => s.Id).ToHashSet();

        return new SavedFreezes(
            active.Players.Concat(unresolvedPlayers.Where(u => !activePlayerIds.Contains(u.Id))).ToArray(),
            active.Clubs.Concat(unresolvedClubs.Where(u => !activeClubIds.Contains(u.Id))).ToArray(),
            (active.Staff ?? []).Concat(unresolvedStaff.Where(u => !activeStaffIds.Contains(u.Id))).ToArray());
    }

    void Persist() => FreezeStore.Save(path, key, CurrentSnapshot());

    public int PruneUnresolved()
    {
        CheckSave();
        int removed = UnresolvedCount;
        if (removed == 0) return 0;
        unresolvedPlayers.Clear();
        unresolvedClubs.Clear();
        unresolvedStaff.Clear();
        Persist();
        return removed;
    }

    public void SetPlayer(PlayerRecord player, IEnumerable<(PlayerAttribute Attribute, FreezeMode Mode)> attributes)
    {
        CheckSave();
        var current = session.Players.Reload(player.Address);
        if (current?.Id != player.Id || current?.Id is not > 0) throw new StaleObjectException("Player changed");
        var entry = FrozenPlayer.Capture(current, attributes);
        players.RemoveAll(p => p.Id == entry.Id);
        unresolvedPlayers.RemoveAll(p => p.Id == entry.Id);
        players.Add(entry);
        Persist();
    }

    public void RemovePlayer(int id)
    {
        CheckSave();
        players.RemoveAll(p => p.Id == id);
        unresolvedPlayers.RemoveAll(p => p.Id == id);
        Persist();
    }

    public void SetStaff(StaffRecord staffMember, IEnumerable<(StaffAttribute Attribute, FreezeMode Mode)> attributes)
    {
        CheckSave();
        var current = session.Staff.Reload(staffMember.Address);
        if (current?.Id != staffMember.Id || current?.Id is not > 0) throw new StaleObjectException("Staff changed");
        var entry = FrozenStaff.Capture(current, attributes);
        staff.RemoveAll(s => s.Id == entry.Id);
        unresolvedStaff.RemoveAll(s => s.Id == entry.Id);
        staff.Add(entry);
        Persist();
    }

    public void RemoveStaff(int id)
    {
        CheckSave();
        staff.RemoveAll(s => s.Id == id);
        unresolvedStaff.RemoveAll(s => s.Id == id);
        Persist();
    }

    /// <summary>A deliberate editor change becomes the new frozen value for that attribute.</summary>
    public void AcceptPlayerEdit(PlayerRecord player, PlayerAttribute attribute)
    {
        CheckSave();
        var old = players.FirstOrDefault(p => p.Id == player.Id);
        if (old is not null && old.AcceptEdit(player, attribute)) Persist();
    }

    public void AcceptStaffEdit(StaffRecord staffMember, StaffAttribute attribute)
    {
        CheckSave();
        var old = staff.FirstOrDefault(s => s.Id == staffMember.Id);
        if (old is not null && old.AcceptEdit(staffMember, attribute)) Persist();
    }

    /// <summary>A deliberate editor change becomes the new frozen CA.</summary>
    public void AcceptStaffAbilityEdit(StaffRecord staffMember)
    {
        CheckSave();
        var old = staff.FirstOrDefault(s => s.Id == staffMember.Id);
        if (old is not null && old.AcceptAbilityEdit(staffMember)) Persist();
    }

    public void SetClub(ClubEntry club, FreezeMode mode)
    {
        CheckSave();
        int idOffset = session.Profile.Club?.Id ?? throw new InvalidOperationException("Profile has no club ID");
        if (club.Id is not > 0 || BitConverter.ToInt32(session.Memory.Read(club.Address + (ulong)idOffset, 4)) != club.Id)
            throw new StaleObjectException("Club changed");
        var entry = ClubBalanceFreezer.Capture(club, session.ClubFields, mode);
        clubs.RemoveAll(c => c.Id == entry.Id);
        unresolvedClubs.RemoveAll(c => c.Id == entry.Id);
        clubs.Add(entry);
        Persist();
    }

    public void RemoveClub(int id)
    {
        CheckSave();
        clubs.RemoveAll(c => c.Id == id);
        unresolvedClubs.RemoveAll(c => c.Id == id);
        Persist();
    }

    /// <summary>Applies one pass. A changed save stops the pass immediately; individual stale records are moved aside so valid freezes keep running.</summary>
    public int Tick()
    {
        CheckSave();
        var before = CurrentSnapshot();
        int writes = 0;

        foreach (var player in players.ToArray())
        {
            CheckSave();
            try { writes += player.Reconcile(session.Players, session.Writer); }
            catch (StaleObjectException)
            {
                CheckSave();
                players.Remove(player);
                unresolvedPlayers.RemoveAll(u => u.Id == player.Id);
                unresolvedPlayers.Add(new SavedFrozenPlayer(player.Id, player.Fields.ToArray()));
            }
        }

        foreach (var club in clubs.ToArray())
        {
            CheckSave();
            try { if (club.Reconcile(session.Memory, session.Profile, session.ClubFields)) writes++; }
            catch (StaleObjectException)
            {
                CheckSave();
                clubs.Remove(club);
                unresolvedClubs.RemoveAll(u => u.Id == club.Id);
                unresolvedClubs.Add(new SavedFrozenClub(club.Id, club.Value, club.Mode));
            }
        }

        foreach (var member in staff.ToArray())
        {
            CheckSave();
            try { writes += member.Reconcile(session.Staff, session.StaffWriter); }
            catch (StaleObjectException)
            {
                CheckSave();
                staff.Remove(member);
                unresolvedStaff.RemoveAll(u => u.Id == member.Id);
                unresolvedStaff.Add(new SavedFrozenStaff(member.Id, member.Fields.ToArray(), member.CurrentAbility));
            }
        }

        var after = CurrentSnapshot();
        if (!SameSnapshot(before, after)) FreezeStore.Save(path, key, after);
        return writes;
    }

    static bool SameSnapshot(SavedFreezes a, SavedFreezes b) =>
        SameValues(a, b) && (a.Staff ?? []).Length == (b.Staff ?? []).Length && (a.Clubs ?? []).Length == (b.Clubs ?? []).Length;

    static bool SameValues(SavedFreezes a, SavedFreezes b) =>
        a.Players.Length == b.Players.Length && a.Clubs.SequenceEqual(b.Clubs) &&
        SameStaff(a.Staff ?? [], b.Staff ?? []) &&
        a.Players.Zip(b.Players).All(pair => pair.First.Id == pair.Second.Id && pair.First.Fields.SequenceEqual(pair.Second.Fields));

    static bool SameStaff(SavedFrozenStaff[] a, SavedFrozenStaff[] b) =>
        a.Length == b.Length && a.Zip(b).All(pair => pair.First.Id == pair.Second.Id &&
            pair.First.CurrentAbility == pair.Second.CurrentAbility && pair.First.Fields.SequenceEqual(pair.Second.Fields));
}
