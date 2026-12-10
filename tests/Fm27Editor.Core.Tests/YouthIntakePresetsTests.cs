using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Tests;

public class YouthIntakePresetsTests
{
    static YouthCandidate MakeCandidate(ulong addr, short ca, short pa, short height = 178)
    {
        var raw = new byte[Enum.GetValues<PlayerAttribute>().Length];
        Array.Fill(raw, (byte)50);
        var pos = new byte[Enum.GetValues<PlayerPosition>().Length];
        Array.Fill(pos, (byte)1);
        pos[(int)PlayerPosition.Striker] = 20;
        return new YouthCandidate
        {
            Address = addr,
            ManagerAddress = 0x6000_0000,
            RecordVtable = TestWorld.ModuleBase + 0x51A1111,
            ClubAddress = 0x6000_7000,
            FirstName = "Youth",
            LastName = $"C{addr & 0xFF:X2}",
            NationalityName = "England",
            NationalityAddress = 0x6000_8000,
            DateOfBirth = new DateOnly(2011, 2, 10),
            CurrentAbility = ca,
            PotentialAbility = pa,
            Height = height,
            RawAttributes = raw,
            AttributeScale = 5,
            Positions = pos,
        };
    }

    [Fact]
    public void GoldenGeneration_generates_bounded_ca_pa_and_high_determination()
    {
        var list = new[]
        {
            MakeCandidate(0x1000, 60, 120),
            MakeCandidate(0x2000, 75, 145),
            MakeCandidate(0x3000, 90, 195),
        };

        var patches = YouthIntakePresets.GoldenGeneration(list, targetCa: 135, targetPa: 185, spread: 5, new Random(42));
        Assert.Equal(3, patches.Count);
        foreach (var c in list)
        {
            var p = patches[c.Address];
            Assert.InRange(p.CurrentAbility!.Value, 130, 140);
            Assert.InRange(p.PotentialAbility!.Value, 180, 190);
            Assert.True(p.PotentialAbility.Value >= p.CurrentAbility.Value);
            Assert.Equal(18, p.Attributes![PlayerAttribute.Determination]);
        }
    }

    [Fact]
    public void TieredPotential_ranks_highest_potential_candidates_into_tiers()
    {
        var list = new[]
        {
            MakeCandidate(0x1001, 55, 110),
            MakeCandidate(0x1002, 70, 160),
            MakeCandidate(0x1003, 65, 140),
            MakeCandidate(0x1004, 68, 150),
            MakeCandidate(0x1005, 62, 125),
        };

        var patches = YouthIntakePresets.TieredPotential(list, topCount: 2, topPa: 185, midPa: 165, restPa: 135);
        Assert.Equal(185, patches[0x1002].PotentialAbility);
        Assert.Equal(185, patches[0x1004].PotentialAbility);
        Assert.Equal(165, patches[0x1003].PotentialAbility);
        Assert.Equal(165, patches[0x1005].PotentialAbility);
        Assert.Equal(135, patches[0x1001].PotentialAbility);
    }

    [Fact]
    public void ApplyLegendArchetype_skips_zero_ratings_and_copies_valid_values()
    {
        var dida = PlayerLegends.All.First(l => l.Name.Contains("Dida", StringComparison.OrdinalIgnoreCase));
        var candidate = MakeCandidate(0x2001, 70, 140, height: 180);

        var patch = YouthIntakePresets.ApplyLegendArchetype(candidate, dida, targetCa: 120, targetPa: 185, nationAddress: 0x6000_9999);
        Assert.Equal(120, patch.CurrentAbility);
        Assert.Equal(185, patch.PotentialAbility);
        Assert.Equal(0x6000_9999u, patch.NationalityAddress);
        Assert.NotNull(patch.Attributes);
        Assert.All(patch.Attributes!.Values, v => Assert.InRange(v, 1, 20));
        if (patch.Positions is not null)
            Assert.All(patch.Positions.Values, v => Assert.InRange(v, 1, 20));
    }

    [Fact]
    public void BulkAdjustAbility_clamps_and_enforces_minimums()
    {
        var list = new[]
        {
            MakeCandidate(0x3001, 10, 20),
            MakeCandidate(0x3002, 195, 198),
        };

        var patches = YouthIntakePresets.BulkAdjustAbility(list, caDelta: 15, paDelta: 20, minCa: 80, minPa: 150);
        Assert.Equal(80, patches[0x3001].CurrentAbility);
        Assert.Equal(150, patches[0x3001].PotentialAbility);
        Assert.Equal(200, patches[0x3002].CurrentAbility);
        Assert.Equal(200, patches[0x3002].PotentialAbility);
    }
}
