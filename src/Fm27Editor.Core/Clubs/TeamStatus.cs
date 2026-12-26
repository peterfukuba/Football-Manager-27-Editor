using Fm27Editor.Core.Competitions;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Clubs;

/// <summary>What needs attention, in the order the Team Status table lists it.</summary>
public enum TeamIssueKind { Injury, MatchBan, OtherBan, Unhappy, LowCondition, ContractExpiring, Retirement, Promise, LoanedIn, LoanedOut }

/// <summary>
/// One problem of one player. <see cref="Date"/> is the day it ends or falls due. <see cref="Amount"/> depends on the kind:
/// days until the earliest return (<see cref="AmountMax"/> the latest), matches or days left of a ban, condition (0-10000), or the
/// playing time a promise names.
/// <see cref="Code"/> is the ban scope, unhappiness motive or promise type; <see cref="Team"/> the other team of a loan.
/// </summary>
public sealed record TeamIssue(PlayerRecord Player, TeamIssueKind Kind, DateOnly? Date = null, int? Amount = null, int? AmountMax = null,
    int Code = 0, string? Text = null, ulong Team = 0);

/// <summary>Everything read about one squad member. A list the build does not have stays empty.</summary>
public sealed record TeamPlayerFacts(PlayerRecord Player)
{
    public IReadOnlyList<PlayerInjury> Injuries { get; init; } = [];
    public IReadOnlyList<PlayerBan> Bans { get; init; } = [];
    public IReadOnlyList<PlayerUnhappiness> Unhappiness { get; init; } = [];
    public IReadOnlyList<PromiseRecord> Promises { get; init; } = [];
    public PlannedRetirement? Retirement { get; init; }
    public CurrentLoanInspection Loan { get; init; } = new(CurrentLoanStatus.Unavailable, null, 0);
    /// <summary>The parent team when the player is here on loan, else 0.</summary>
    public ulong ParentTeam { get; init; }
    /// <summary>The team the player is loaned out to, else 0.</summary>
    public ulong LoanTeam { get; init; }
    public long? Condition { get; init; }
    public PlayerStatuses Statuses { get; init; } = PlayerStatuses.None;
}

/// <summary>A squad member whose data could not be read, with the reason.</summary>
public sealed record TeamUnreadPlayer(PlayerRecord Player, Exception Error);

public sealed record TeamStatusReport(DateOnly Today, IReadOnlyList<TeamPlayerFacts> Players, IReadOnlyList<TeamUnreadPlayer> Unread)
{
    public IReadOnlyList<TeamIssue> Issues { get; } = TeamIssues.Of(Players, Today);
    /// <summary>Open promises of a type nobody has named yet; they are counted, not guessed at.</summary>
    public int UnnamedPromises { get; } = Players.Sum(p => p.Promises.Count(x => x.Type is null && x.Deadline >= Today));
}

/// <summary>Turns what was read into the list of problems. No memory access, so every rule here is unit tested.</summary>
public static class TeamIssues
{
    /// <summary>Contracts ending within this many months are listed.</summary>
    public const int ContractMonths = 12;
    /// <summary>The editor's own threshold (80%), not one the game uses.</summary>
    public const int LowCondition = 8000;

    public static IReadOnlyList<TeamIssue> Of(IEnumerable<TeamPlayerFacts> players, DateOnly today) =>
        players.SelectMany(p => Of(p, today)).OrderBy(i => i.Kind).ThenBy(i => i.Date ?? DateOnly.MaxValue)
            .ThenBy(i => i.Player.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();

    public static IEnumerable<TeamIssue> Of(TeamPlayerFacts facts, DateOnly today)
    {
        var player = facts.Player;
        foreach (var injury in facts.Injuries)
        {
            var earliest = injury.Start?.AddDays(injury.MinimumDays);
            var latest = earliest?.AddDays(injury.ExtraDays);
            yield return new(player, TeamIssueKind.Injury, earliest, DaysLeft(earliest, today), DaysLeft(latest, today), injury.TypeId, injury.Name);
        }
        foreach (var ban in facts.Bans)
        {
            if (BanWriter.IsMatchBan(ban))
            {
                if (ban.Matches > ban.MatchesFulfilled)
                    yield return new(player, TeamIssueKind.MatchBan, null, ban.Matches - ban.MatchesFulfilled, Code: ban.Scope);
                continue;
            }
            var end = ban.Days >= 0 ? ban.Start?.AddDays(ban.Days) : null;
            if (end is { } over && over <= today) continue;
            yield return new(player, TeamIssueKind.OtherBan, end, DaysLeft(end, today), Code: ban.Scope);
        }
        foreach (var motive in facts.Unhappiness)
            if (motive.IsActive(today)) yield return new(player, TeamIssueKind.Unhappy, motive.End, Code: motive.Motive);
        // Healing an injury restores condition too, so an injured player is listed once.
        if (facts.Injuries.Count == 0 && facts.Condition is >= 0 and < LowCondition)
            yield return new(player, TeamIssueKind.LowCondition, Amount: (int)facts.Condition);
        // The contract of a borrowed player is with the parent club, so it is not this club's to renew.
        if (facts.ParentTeam == 0 && player.Contract?.Expires is { } expires && expires <= today.AddMonths(ContractMonths))
            yield return new(player, TeamIssueKind.ContractExpiring, expires);
        if (facts.Retirement is { } retirement)
            yield return new(player, TeamIssueKind.Retirement, retirement.Date);
        foreach (var promise in facts.Promises)
            if (promise.Type is { } type && promise.Deadline >= today)
                yield return new(player, TeamIssueKind.Promise, promise.Deadline,
                    type.Parameter == PromiseParameter.PlayingTime ? promise.Parameter0 : null, Code: type.Id, Text: type.Text);
        if (facts.ParentTeam != 0)
            yield return new(player, TeamIssueKind.LoanedIn, facts.Loan.Contract?.Expires, Team: facts.ParentTeam);
        else if (facts.LoanTeam != 0)
            yield return new(player, TeamIssueKind.LoanedOut, facts.Loan.Contract?.Expires, Team: facts.LoanTeam);
    }

    static int? DaysLeft(DateOnly? until, DateOnly today) => until is { } day ? Math.Max(0, day.DayNumber - today.DayNumber) : null;
}

/// <summary>
/// One league rule against the squad that plays here. <see cref="Count"/> is null when a player's training history could not be
/// read in full. <see cref="Young"/> counts players aged 21 or under among them: many leagues leave them out of the limit, but the
/// rule record does not say so, so the number is given instead of a verdict.
/// </summary>
public sealed record TeamRuleCheck(int Code, bool IsMinimum, int Limit, int? Count, int Young)
{
    /// <summary>How many players are missing (minimum) or too many (maximum); 0 when the rule is met, null when unknown.</summary>
    public int? Gap => Count is { } count ? Math.Max(0, IsMinimum ? Limit - count : count - Limit) : null;
}

public static class TeamRuleChecks
{
    const byte ThreeYears = 1;
    const int YoungAge = 21, NaturalPosition = 15;

    /// <summary>
    /// Checks the rules whose players can be counted from what the editor reads. <c>Others</c> is how many more rules the league
    /// has: conditional ones, match-day ones and those that need data the editor does not have.
    /// </summary>
    public static (IReadOnlyList<TeamRuleCheck> Checks, int Others) Of(IReadOnlyList<CompetitionRuleVariant> rules,
        IReadOnlyList<TeamPlayerFacts> players, ulong club, ulong nation)
    {
        var squad = players.Where(p => p.LoanTeam == 0).ToArray();
        bool trainingKnown = squad.All(p => p.Statuses.TrainingComplete);
        var checks = new List<TeamRuleCheck>();
        foreach (var rule in rules)
        {
            if (rule.Condition.Length > 0 || rule.IsMinimum is not { } minimum || Counter(rule.Code) is not { } counts) continue;
            bool known = trainingKnown || !counts.NeedsTraining;
            var counted = squad.Where(counts.Match).ToArray();
            checks.Add(new(rule.Code, minimum, rule.Value, known ? counted.Length : null, counted.Count(p => p.Player.Age <= YoungAge)));
        }
        return (checks, rules.Count - checks.Count);

        (Func<TeamPlayerFacts, bool> Match, bool NeedsTraining)? Counter(int code) => code switch
        {
            0x09 or 0xA5 => (_ => true, false),
            0x57 => (IsGoalkeeper, false),
            0xA9 => (p => !IsGoalkeeper(p), false),
            0x0D => (p => p.ParentTeam != 0, false),
            0x27 or 0x92 when nation != 0 => (InNation, true),
            0x0B or 0x26 when club != 0 => (AtClub, true),
            0xFD when nation != 0 && club != 0 => (p => InNation(p) || AtClub(p), true),
            _ => null,
        };
        bool InNation(TeamPlayerFacts p) => p.Statuses.TrainedAtNations.Any(t => t.Period == ThreeYears && t.Nation?.Address == nation);
        bool AtClub(TeamPlayerFacts p) => p.Statuses.TrainedAtClubs.Any(t => t.Period == ThreeYears && t.Club?.Address == club);
        static bool IsGoalkeeper(TeamPlayerFacts p) => p.Player.Position(PlayerPosition.Goalkeeper) >= NaturalPosition;
    }
}

/// <summary>Reads the status of a team's players with the readers their own pages use. Read only.</summary>
public sealed class TeamStatusReader(IProcessMemory memory, OffsetProfile profile, ulong moduleBase)
{
    /// <summary>A player who cannot be read is reported and does not stop the others.</summary>
    public TeamStatusReport Read(ulong team, IReadOnlyList<PlayerRecord> squad, DateOnly today, CancellationToken ct = default)
    {
        ulong club = new TransferDealReader(memory, profile, moduleBase).ClubOf(team);
        var players = new List<TeamPlayerFacts>();
        var unread = new List<TeamUnreadPlayer>();
        foreach (var player in squad)
        {
            ct.ThrowIfCancellationRequested();
            try { players.Add(ReadPlayer(player, club)); }
            catch (Exception ex) when (ex is MemoryAccessException or StaleObjectException) { unread.Add(new(player, ex)); }
        }
        return new(today, players, unread);
    }

    TeamPlayerFacts ReadPlayer(PlayerRecord player, ulong club)
    {
        // The readers below answer "nothing" for an object that is gone, which would read as a player without problems.
        if (memory.ReadUInt64(player.Address) != moduleBase + player.VtableRva) throw new StaleObjectException("Player changed since it was read");
        var retirements = new PlannedRetirements(memory, profile, moduleBase);
        var loan = new CurrentLoanReader(memory, profile, moduleBase).Read(player);
        bool onLoan = loan.Status == CurrentLoanStatus.Present;
        bool borrowed = onLoan && club != 0 && player.Club is { } contractClub && contractClub.Address != club;
        return new(player)
        {
            Injuries = new InjuryReader(memory, profile, moduleBase).Read(player),
            Bans = new BanReader(memory, profile, moduleBase).Read(player),
            Unhappiness = new UnhappinessReader(memory, profile, moduleBase).Read(player),
            Promises = new PromiseStore(memory, profile, moduleBase).Read(PersonOwner.Of(player, profile)),
            Retirement = retirements.IsSupported && player.PersonIndex is { } person ? retirements.ReadForPerson((uint)person) : null,
            Loan = loan,
            ParentTeam = borrowed ? player.ContractTeamAddress ?? 0 : 0,
            LoanTeam = onLoan && !borrowed ? loan.BorrowingTeamAddress : 0,
            Condition = new PlayerFieldAccess(memory, profile, moduleBase).Read(player, PlayerField.Condition),
            Statuses = new PlayerStatusReader(memory, profile, moduleBase).Read(player),
        };
    }

    /// <summary>The nation whose training counts for a league's rules: the league's own when the build names it, else the club's.</summary>
    public ulong RuleNation(CompetitionRecord league, ulong clubNation)
    {
        if (profile.Competition?.SquadRulesRuntime?.Detail is not { } detail || profile.Nation is not { } nation) return clubNation;
        var buffer = new byte[8];
        if (!memory.TryRead(league.Address + (ulong)detail, buffer) || BitConverter.ToUInt64(buffer) is var address && address == 0) return clubNation;
        return memory.TryRead(address, buffer) && BitConverter.ToUInt64(buffer) == moduleBase + nation.VtableRva ? address : clubNation;
    }
}
