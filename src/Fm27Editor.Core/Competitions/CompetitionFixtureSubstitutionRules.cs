using Fm27Editor.Core.Game;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Competitions;

/// <summary>One upcoming scheduled fixture record (<c>sicomps::FIXTURE</c>) and its active substitution rule byte.</summary>
public sealed record ScheduledFixtureSubstitution(ulong Address, ulong NameAddress, DateOnly Date, byte CurrentRules);

/// <summary>
/// Scans and updates the per-match substitution rule byte (<c>sicomps::FIXTURE + 0x3E</c>) on scheduled matches of a competition
/// so mid-season rule changes take effect immediately on upcoming fixtures.
/// </summary>
public sealed class CompetitionFixtureSubstitutionAccess(IProcessMemory memory, OffsetProfile profile, ulong moduleBase)
{
    public bool IsSupported => profile.Competition?.Fixtures is { SubstitutionRules: not null };

    public IReadOnlyList<ScheduledFixtureSubstitution> ReadUpcoming(CompetitionRecord competition, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(competition);
        if (profile.Competition is not { Fixtures: { SubstitutionRules: { } subOff } layout })
            throw new NotSupportedException("Scheduled fixture substitution rules are unavailable on this build");

        var today = GameClock.Read(memory, profile, moduleBase);
        int fieldSize = new[] { layout.Name + 8, layout.Date + 4, subOff + 1 }.Max();
        var fields = new byte[fieldSize];
        var nameBuf = new byte[Math.Max(8, layout.Competition + 8)];
        var owners = new Dictionary<ulong, ulong>();
        var result = new List<ScheduledFixtureSubstitution>();

        foreach (var hit in HeapVtableScanner.ScanReadable(memory, moduleBase + layout.FixtureVtable, ct))
        {
            ct.ThrowIfCancellationRequested();
            if (!memory.TryRead(hit.Address, fields) || BitConverter.ToUInt64(fields) != hit.Vtable) continue;

            ulong name = BitConverter.ToUInt64(fields, layout.Name);
            if (name == 0) continue;
            if (!owners.TryGetValue(name, out ulong division))
            {
                division = memory.TryRead(name, nameBuf) && BitConverter.ToUInt64(nameBuf) == moduleBase + layout.NameVtable
                    ? BitConverter.ToUInt64(nameBuf, layout.Competition)
                    : 0;
                owners[name] = division;
            }
            if (division != competition.Address) continue;

            int year = BitConverter.ToUInt16(fields, layout.Date + 2);
            int day = BitConverter.ToUInt16(fields, layout.Date) & 0x1FF;
            if (year is < 1901 or > 2300 || day < 1 || day > (DateTime.IsLeapYear(year) ? 366 : 365)) continue;
            var date = new DateOnly(year, 1, 1).AddDays(day - 1);
            if (today is { } current && date < current) continue;

            result.Add(new(hit.Address, name, date, fields[subOff]));
        }

        return result.OrderBy(f => f.Date).ThenBy(f => f.Address).ToArray();
    }

    public int Apply(CompetitionRecord competition, IReadOnlyList<ScheduledFixtureSubstitution> fixtures, byte value,
        bool includeCompetition = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(competition);
        ArgumentNullException.ThrowIfNull(fixtures);
        if (value == CompetitionWriter.SubstitutionRulesNone)
            throw new ArgumentOutOfRangeException(nameof(value), "Choose a concrete substitution rule (not Do Not Override)");
        if (profile.Competition is not { Fixtures: { SubstitutionRules: { } subOff } layout })
            throw new NotSupportedException("Scheduled fixture substitution rules are unavailable on this build");

        int updated = 0;
        var today = GameClock.Read(memory, profile, moduleBase);
        MemoryWriteBatch.Run(memory, staged =>
        {
            if (includeCompetition)
                new CompetitionWriter(staged, profile, moduleBase).SetSubstitutionRules(competition, value);
            foreach (var fixture in fixtures)
            {
                ct.ThrowIfCancellationRequested();
                var date = staged.Read(fixture.Address + (ulong)layout.Date, 4);
                ulong target = fixture.Address + (ulong)subOff;
                if (staged.ReadUInt64(fixture.Address) != moduleBase + layout.FixtureVtable ||
                    staged.ReadUInt64(fixture.Address + (ulong)layout.Name) != fixture.NameAddress ||
                    staged.ReadUInt64(fixture.NameAddress) != moduleBase + layout.NameVtable ||
                    staged.ReadUInt64(fixture.NameAddress + (ulong)layout.Competition) != competition.Address ||
                    (BitConverter.ToUInt16(date) & 0x1FF) != fixture.Date.DayOfYear ||
                    BitConverter.ToUInt16(date, 2) != fixture.Date.Year || fixture.Date < today ||
                    staged.Read(target, 1)[0] != fixture.CurrentRules)
                    throw new StaleObjectException("Scheduled fixture changed since it was read");
                if (fixture.CurrentRules == value) continue;
                if (!staged.TryWrite(target, [value]))
                    throw new MemoryAccessException($"Could not stage fixture substitution rules at 0x{target:X}");
                updated++;
            }
            ct.ThrowIfCancellationRequested();
        });
        return updated;
    }
}
