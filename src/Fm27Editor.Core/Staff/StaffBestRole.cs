namespace Fm27Editor.Core.Staff;

public sealed record StaffRoleScore(StaffRole Role, string Label, int Rating);

/// <summary>
/// Computes a staff member's best role(s) directly from their 15 role ratings (independent of current employment).
/// </summary>
public static class StaffBestRole
{
    static readonly StaffRole[] AllRoles = Enum.GetValues<StaffRole>();

    public static IReadOnlyList<StaffRoleScore> AllTiedBest(
        StaffRecord staff,
        IReadOnlyDictionary<StaffRole, int>? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(staff);
        var roles = staff.Roles;
        bool hasAnyBase = roles is { Length: > 0 };
        if (!hasAnyBase && (overrides is null || overrides.Count == 0))
            return [];

        var scores = new List<StaffRoleScore>(AllRoles.Length);
        int max = 0;
        foreach (var role in AllRoles)
        {
            int rating = 0;
            if (overrides is not null && overrides.TryGetValue(role, out int ov))
                rating = ov;
            else if (roles is not null && (int)role < roles.Length)
                rating = roles[(int)role];
            else if (overrides is not null && !hasAnyBase)
                continue;

            if (rating <= 0) continue;
            if (rating > max) max = rating;
            scores.Add(new StaffRoleScore(role, StaffDetailsMassEdit.RoleLabel(role), rating));
        }

        if (max <= 0) return [];
        return scores.Where(s => s.Rating == max).ToArray();
    }

    public static StaffRoleScore? Best(
        StaffRecord staff,
        IReadOnlyDictionary<StaffRole, int>? overrides = null) =>
        AllTiedBest(staff, overrides).FirstOrDefault();

    public static (int Mask, int MaxRating) ComputeBestMask(StaffRecord staff)
    {
        ArgumentNullException.ThrowIfNull(staff);
        if (staff.Roles is not { Length: > 0 } roles) return (0, 0);
        int max = 0;
        foreach (var role in AllRoles)
        {
            int idx = (int)role;
            if (idx < roles.Length && roles[idx] > max) max = roles[idx];
        }
        if (max <= 0) return (0, 0);
        int mask = 0;
        foreach (var role in AllRoles)
        {
            int idx = (int)role;
            if (idx < roles.Length && roles[idx] == max) mask |= 1 << idx;
        }
        return (mask, max);
    }

    public static bool MatchesBestRole(
        StaffRecord staff,
        StaffRole role,
        int? minRating = null,
        IReadOnlyDictionary<StaffRole, int>? overrides = null)
    {
        if (overrides is null)
        {
            ArgumentNullException.ThrowIfNull(staff);
            if (staff.Roles is not { Length: > 0 } roles) return false;
            int targetIdx = (int)role;
            if (targetIdx >= roles.Length) return false;
            int max = 0;
            foreach (var candidate in AllRoles)
            {
                int idx = (int)candidate;
                if (idx < roles.Length && roles[idx] > max) max = roles[idx];
            }
            int threshold = minRating ?? 1;
            return max > 0 && max >= threshold && roles[targetIdx] == max;
        }
        var tied = AllTiedBest(staff, overrides);
        int overrideThreshold = minRating ?? 1;
        return tied.Any(s => s.Role == role && s.Rating >= overrideThreshold);
    }

    public static string Format(
        StaffRecord staff,
        Func<string, string>? localize = null,
        IReadOnlyDictionary<StaffRole, int>? overrides = null)
    {
        var tied = AllTiedBest(staff, overrides);
        if (tied.Count == 0) return "";
        string L(string label) => localize is null ? label : localize(label);
        string names = tied.Count switch
        {
            1 => L(tied[0].Label),
            2 => $"{L(tied[0].Label)} / {L(tied[1].Label)}",
            _ => $"{L(tied[0].Label)} / {L(tied[1].Label)} +{tied.Count - 2}",
        };
        return $"{names} ({tied[0].Rating})";
    }
}
