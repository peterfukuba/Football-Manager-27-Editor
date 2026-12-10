using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Clubs;

public sealed record YouthCandidatePatch(
    int? CurrentAbility = null,
    int? PotentialAbility = null,
    int? Height = null,
    DateOnly? DateOfBirth = null,
    ulong? NationalityAddress = null,
    IReadOnlyDictionary<PlayerAttribute, int>? Attributes = null,
    IReadOnlyDictionary<PlayerPosition, int>? Positions = null);

public static class YouthIntakePresets
{
    public static Dictionary<ulong, YouthCandidatePatch> GoldenGeneration(
        IReadOnlyList<YouthCandidate> candidates,
        int targetCa = 135,
        int targetPa = 185,
        int spread = 5,
        Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (spread < 0) throw new ArgumentOutOfRangeException(nameof(spread));
        random ??= Random.Shared;

        var result = new Dictionary<ulong, YouthCandidatePatch>(candidates.Count);
        foreach (var c in candidates)
        {
            int caDelta = spread == 0 ? 0 : random.Next(-spread, spread + 1);
            int paDelta = spread == 0 ? 0 : random.Next(-spread, spread + 1);
            int ca = Math.Clamp(targetCa + caDelta, 1, 200);
            int pa = Math.Clamp(Math.Max(ca, targetPa + paDelta), 1, 200);
            result[c.Address] = new YouthCandidatePatch(
                CurrentAbility: ca,
                PotentialAbility: pa,
                Attributes: new Dictionary<PlayerAttribute, int>
                {
                    [PlayerAttribute.Determination] = 18,
                });
        }
        return result;
    }

    public static Dictionary<ulong, YouthCandidatePatch> TieredPotential(
        IReadOnlyList<YouthCandidate> candidates,
        int topCount = 3,
        int topPa = 185,
        int midPa = 160,
        int restPa = 135)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        topCount = Math.Max(0, topCount);

        var ranked = candidates
            .OrderByDescending(c => c.PotentialAbility)
            .ThenByDescending(c => c.CurrentAbility)
            .ThenBy(c => c.Address)
            .ToList();

        var result = new Dictionary<ulong, YouthCandidatePatch>(ranked.Count);
        for (int i = 0; i < ranked.Count; i++)
        {
            int rawPa = i < topCount ? topPa : i < topCount * 2 ? midPa : restPa;
            int pa = Math.Clamp(Math.Max(ranked[i].CurrentAbility, rawPa), 1, 200);
            result[ranked[i].Address] = new YouthCandidatePatch(PotentialAbility: pa);
        }
        return result;
    }

    public static YouthCandidatePatch ApplyLegendArchetype(
        YouthCandidate candidate,
        PlayerLegend legend,
        int? targetCa = null,
        int? targetPa = null,
        ulong? nationAddress = null)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(legend);

        int ca = Math.Clamp(targetCa ?? legend.CurrentAbility, 1, 200);
        int pa = Math.Clamp(Math.Max(ca, targetPa ?? legend.PotentialAbility), 1, 200);
        int? height = legend.Height is >= 100 and <= 250 ? legend.Height : null;

        var attrs = new Dictionary<PlayerAttribute, int>();
        foreach (var (attr, val) in legend.Attributes)
        {
            if (val is >= 1 and <= 20) attrs[attr] = val;
        }

        var pos = new Dictionary<PlayerPosition, int>();
        foreach (var (p, val) in legend.Positions)
        {
            if (val is >= 1 and <= 20) pos[p] = val;
        }

        return new YouthCandidatePatch(
            CurrentAbility: ca,
            PotentialAbility: pa,
            Height: height,
            NationalityAddress: nationAddress is > 0 ? nationAddress : null,
            Attributes: attrs.Count > 0 ? attrs : null,
            Positions: pos.Count > 0 ? pos : null);
    }

    public static Dictionary<ulong, YouthCandidatePatch> BulkAdjustAbility(
        IReadOnlyList<YouthCandidate> candidates,
        int caDelta = 0,
        int paDelta = 0,
        int? minCa = null,
        int? minPa = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var result = new Dictionary<ulong, YouthCandidatePatch>(candidates.Count);
        foreach (var c in candidates)
        {
            int ca = Math.Clamp(Math.Max(minCa ?? 1, c.CurrentAbility + caDelta), 1, 200);
            int pa = Math.Clamp(Math.Max(minPa ?? 1, Math.Max(ca, c.PotentialAbility + paDelta)), 1, 200);
            result[c.Address] = new YouthCandidatePatch(CurrentAbility: ca, PotentialAbility: pa);
        }
        return result;
    }

    public static void ApplyPatch(YouthCandidateWriter writer, YouthCandidate candidate, YouthCandidatePatch patch)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(patch);

        if (patch.CurrentAbility is { } ca && ca != candidate.CurrentAbility)
            writer.SetCurrentAbility(candidate, ca);
        if (patch.PotentialAbility is { } pa && pa != candidate.PotentialAbility)
            writer.SetPotentialAbility(candidate, pa);
        if (patch.Height is { } h && h != candidate.Height)
            writer.SetHeight(candidate, h);
        if (patch.DateOfBirth is { } dob && dob != candidate.DateOfBirth)
            writer.SetDateOfBirth(candidate, dob);
        if (patch.NationalityAddress is { } nat && nat != 0 && nat != candidate.NationalityAddress)
            writer.SetNationality(candidate, nat);

        if (patch.Attributes is not null)
        {
            foreach (var (attr, val) in patch.Attributes)
            {
                if (val is >= 1 and <= 20 && candidate.Attribute(attr) != val)
                    writer.SetAttribute(candidate, attr, val);
            }
        }

        if (patch.Positions is not null)
        {
            foreach (var (pos, val) in patch.Positions)
            {
                if (val is >= 1 and <= 20 && candidate.Positions[(int)pos] != val)
                    writer.SetPosition(candidate, pos, val);
            }
        }
    }
}
