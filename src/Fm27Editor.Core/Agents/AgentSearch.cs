using System.Globalization;

namespace Fm27Editor.Core.Agents;

/// <summary>Criteria for the Agent scope of Advanced Search; every set value must match.</summary>
public sealed record AgentSearchCriteria(
    string? NameContains = null,
    string? Nationality = null,
    string? BaseNation = null,
    int? MinAge = null,
    int? MaxAge = null,
    int? MinClients = null,
    int? MaxClients = null,
    IReadOnlyDictionary<AgentField, (int Min, int Max)>? FieldRanges = null);

public static class AgentSearch
{
    public static int? AgeOn(AgentRecord agent, DateOnly today)
    {
        if (agent.DateOfBirth is not { } born) return null;
        int age = today.Year - born.Year;
        if (born.AddYears(age) > today) age--;
        return age;
    }

    public static bool Matches(
        AgentRecord agent,
        AgentSearchCriteria criteria,
        DateOnly today,
        IReadOnlyDictionary<ulong, string>? nationNames = null)
    {
        if (!string.IsNullOrWhiteSpace(criteria.NameContains))
        {
            string query = criteria.NameContains.Trim();
            bool nameHit =
                agent.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(agent.FirstName) && agent.FirstName.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(agent.LastName) && agent.LastName.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(agent.CommonName) && agent.CommonName.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                agent.UniqueId.ToString(CultureInfo.InvariantCulture).Contains(query, StringComparison.Ordinal);
            if (!nameHit) return false;
        }

        if (!string.IsNullOrWhiteSpace(criteria.Nationality) &&
            (!TryNationName(agent.NationAddress, nationNames, out string? nation) ||
             !string.Equals(nation, criteria.Nationality, StringComparison.OrdinalIgnoreCase)))
            return false;

        if (!string.IsNullOrWhiteSpace(criteria.BaseNation) &&
            (!TryNationName(agent.BaseNationAddress, nationNames, out string? baseNation) ||
             !string.Equals(baseNation, criteria.BaseNation, StringComparison.OrdinalIgnoreCase)))
            return false;

        if (criteria.MinAge is not null || criteria.MaxAge is not null)
        {
            if (AgeOn(agent, today) is not { } age) return false;
            if (criteria.MinAge is { } minAge && age < minAge) return false;
            if (criteria.MaxAge is { } maxAge && age > maxAge) return false;
        }

        if (criteria.MinClients is { } minClients && agent.ClientCount < minClients) return false;
        if (criteria.MaxClients is { } maxClients && agent.ClientCount > maxClients) return false;

        if (criteria.FieldRanges is { Count: > 0 } ranges)
        {
            foreach (var (field, (min, max)) in ranges)
            {
                int value = agent.Value(field);
                if (value < min || value > max) return false;
            }
        }

        return true;
    }

    public static IReadOnlyList<AgentRecord> Filter(
        IEnumerable<AgentRecord> agents,
        AgentSearchCriteria criteria,
        DateOnly today,
        IReadOnlyDictionary<ulong, string>? nationNames = null) =>
        agents
            .Where(a => Matches(a, criteria, today, nationNames))
            .OrderByDescending(a => a.ClientCount)
            .ThenBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    static bool TryNationName(ulong address, IReadOnlyDictionary<ulong, string>? nationNames, out string? name)
    {
        name = null;
        return address != 0 &&
               nationNames is not null &&
               nationNames.TryGetValue(address, out name) &&
               !string.IsNullOrWhiteSpace(name);
    }
}
