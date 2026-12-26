using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Competitions;

/// <summary>One match still to be played. The two sides are team objects; <see cref="Competition"/> is 0 when it cannot be resolved.</summary>
public sealed record ScheduledMatch(DateOnly Date, ulong HomeTeam, ulong AwayTeam, ulong Competition);

/// <summary>
/// Reads every scheduled match of the save. The game keeps no list the editor knows, so this is one scan of the heap by class:
/// callers run it in the background and keep the result for every team.
/// </summary>
public sealed class ScheduledMatchReader(IProcessMemory memory, OffsetProfile profile, ulong moduleBase)
{
    public bool IsSupported => profile.Competition?.Fixtures is not null;

    /// <summary>Matches on or after <paramref name="today"/>, by date. A match held by two records is listed once.</summary>
    public IReadOnlyList<ScheduledMatch> ReadUpcoming(DateOnly today, CancellationToken ct = default)
    {
        if (profile.Competition?.Fixtures is not { } layout)
            throw new NotSupportedException("Scheduled matches are not available for this build");
        var fields = new byte[new[] { layout.Home + 8, layout.Away + 8, layout.Name + 8, layout.Date + 4 }.Max()];
        var name = new byte[Math.Max(8, layout.Competition + 8)];
        var competitions = new Dictionary<ulong, ulong>();
        var matches = new HashSet<ScheduledMatch>();
        foreach (var hit in HeapVtableScanner.ScanReadable(memory, [moduleBase + layout.FixtureVtable], ct))
        {
            ct.ThrowIfCancellationRequested();
            if (!memory.TryRead(hit.Address, fields) || BitConverter.ToUInt64(fields) != hit.Vtable) continue;
            if (FutureTransferReader.DateAt(fields, layout.Date) is not { } date || date < today) continue;
            ulong home = BitConverter.ToUInt64(fields, layout.Home), away = BitConverter.ToUInt64(fields, layout.Away);
            if (home == 0 && away == 0) continue;
            matches.Add(new(date, home, away, CompetitionOf(BitConverter.ToUInt64(fields, layout.Name))));
        }
        return matches.OrderBy(m => m.Date).ThenBy(m => m.HomeTeam).ThenBy(m => m.AwayTeam).ToArray();

        ulong CompetitionOf(ulong record)
        {
            if (record == 0) return 0;
            if (competitions.TryGetValue(record, out ulong known)) return known;
            return competitions[record] = memory.TryRead(record, name) && BitConverter.ToUInt64(name) == moduleBase + layout.NameVtable
                ? BitConverter.ToUInt64(name, layout.Competition) : 0;
        }
    }
}
