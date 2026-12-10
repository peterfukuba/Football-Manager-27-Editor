using Fm27Editor.Core.Agents;

namespace Fm27Editor.Core.Tests;

public sealed class AgentSearchTests
{
    static readonly DateOnly Today = new(2026, 11, 10);

    static AgentRecord MakeAgent(
        ulong address,
        int id,
        string first,
        string last,
        string? common = null,
        ulong nationAddress = 0x100,
        ulong baseNationAddress = 0x200,
        DateOnly? dob = null,
        int patience = 12,
        int feeDemands = 10,
        int tout = 11,
        int ownership = 13,
        byte[]? personality = null,
        int clients = 5) =>
        new(
            Address: address,
            VtableRva: 0x1234,
            FirstName: first,
            LastName: last,
            CommonName: common,
            NationAddress: nationAddress,
            BaseNationAddress: baseNationAddress,
            DateOfBirth: dob,
            Patience: patience,
            FeeDemands: feeDemands,
            WillingnessToTout: tout,
            PlayerOwnership: ownership,
            Personality: personality ?? [10, 11, 12, 13, 14, 15, 16, 17],
            ClientPersonAddresses: Enumerable.Range(0, clients).Select(i => 0x5000UL + (ulong)(i * 8)).ToArray(),
            UniqueId: id,
            Snapshot: "");

    [Fact]
    public void Matches_empty_criteria_returns_true()
    {
        var agent = MakeAgent(0x1000, 101, "Paul", "Charlesworth");
        Assert.True(AgentSearch.Matches(agent, new AgentSearchCriteria(), Today));
    }

    [Fact]
    public void Matches_name_and_unique_id_case_insensitively()
    {
        var agent = MakeAgent(0x1000, 2000123, "Paul", "Charlesworth", common: "Charlie");
        Assert.True(AgentSearch.Matches(agent, new AgentSearchCriteria(NameContains: "  charlie "), Today));
        Assert.True(AgentSearch.Matches(agent, new AgentSearchCriteria(NameContains: "PAUL"), Today));
        Assert.True(AgentSearch.Matches(agent, new AgentSearchCriteria(NameContains: "charlesworth"), Today));
        Assert.True(AgentSearch.Matches(agent, new AgentSearchCriteria(NameContains: "2000123"), Today));
        Assert.False(AgentSearch.Matches(agent, new AgentSearchCriteria(NameContains: "Mendes"), Today));
    }

    [Fact]
    public void Matches_nationality_and_base_nation()
    {
        var nations = new Dictionary<ulong, string>
        {
            [0x100] = "England",
            [0x200] = "Spain",
        };
        var agent = MakeAgent(0x1000, 101, "Eddie", "Bird", nationAddress: 0x100, baseNationAddress: 0x200);
        var unknownNationAgent = MakeAgent(0x1100, 102, "No", "Nation", nationAddress: 0, baseNationAddress: 0x999);

        Assert.True(AgentSearch.Matches(agent, new AgentSearchCriteria(Nationality: "england", BaseNation: "SPAIN"), Today, nations));
        Assert.False(AgentSearch.Matches(agent, new AgentSearchCriteria(Nationality: "France"), Today, nations));
        Assert.False(AgentSearch.Matches(agent, new AgentSearchCriteria(BaseNation: "France"), Today, nations));
        Assert.False(AgentSearch.Matches(unknownNationAgent, new AgentSearchCriteria(Nationality: "England"), Today, nations));
        Assert.False(AgentSearch.Matches(unknownNationAgent, new AgentSearchCriteria(BaseNation: "Spain"), Today, nations));
    }

    [Fact]
    public void Matches_age_respecting_birthday_and_missing_dob()
    {
        var alreadyHadBirthday = MakeAgent(0x1000, 1, "A", "One", dob: new DateOnly(1986, 11, 10));
        var birthdayTomorrow = MakeAgent(0x1100, 2, "B", "Two", dob: new DateOnly(1986, 11, 11));
        var missingDob = MakeAgent(0x1200, 3, "C", "Three", dob: null);

        Assert.Equal(40, AgentSearch.AgeOn(alreadyHadBirthday, Today));
        Assert.Equal(39, AgentSearch.AgeOn(birthdayTomorrow, Today));
        Assert.Null(AgentSearch.AgeOn(missingDob, Today));

        var age40 = new AgentSearchCriteria(MinAge: 40, MaxAge: 40);
        Assert.True(AgentSearch.Matches(alreadyHadBirthday, age40, Today));
        Assert.False(AgentSearch.Matches(birthdayTomorrow, age40, Today));
        Assert.False(AgentSearch.Matches(missingDob, new AgentSearchCriteria(MinAge: 20), Today));
        Assert.False(AgentSearch.Matches(missingDob, new AgentSearchCriteria(MaxAge: 80), Today));
    }

    [Fact]
    public void Matches_client_count_bounds()
    {
        var agent = MakeAgent(0x1000, 1, "Jorge", "Mendes", clients: 12);
        Assert.True(AgentSearch.Matches(agent, new AgentSearchCriteria(MinClients: 12, MaxClients: 12), Today));
        Assert.False(AgentSearch.Matches(agent, new AgentSearchCriteria(MinClients: 13), Today));
        Assert.False(AgentSearch.Matches(agent, new AgentSearchCriteria(MaxClients: 11), Today));
    }

    [Fact]
    public void Matches_all_agent_attributes_and_personality_ranges()
    {
        var agent = MakeAgent(
            0x1000, 1, "Mino", "Raiola",
            patience: 5, feeDemands: 19, tout: 18, ownership: 16,
            personality: [4, 17, 6, 14, 15, 8, 9, 20]);

        foreach (var field in Enum.GetValues<AgentField>())
        {
            int value = agent.Value(field);
            var exact = new AgentSearchCriteria(FieldRanges: new Dictionary<AgentField, (int, int)> { [field] = (value, value) });
            Assert.True(AgentSearch.Matches(agent, exact, Today));

            if (value > 1)
            {
                var tooHigh = new AgentSearchCriteria(FieldRanges: new Dictionary<AgentField, (int, int)> { [field] = (value + 1, 20) });
                Assert.False(AgentSearch.Matches(agent, tooHigh, Today));
            }
            if (value < 20)
            {
                var tooLow = new AgentSearchCriteria(FieldRanges: new Dictionary<AgentField, (int, int)> { [field] = (1, value - 1) });
                Assert.False(AgentSearch.Matches(agent, tooLow, Today));
            }
        }
    }

    [Fact]
    public void Filter_sorts_by_client_count_descending_then_display_name()
    {
        var alpha = MakeAgent(0x1000, 1, "Aaron", "Agent", clients: 10);
        var zed = MakeAgent(0x1100, 2, "Zed", "Agent", clients: 10);
        var top = MakeAgent(0x1200, 3, "Top", "Agent", clients: 25);
        var excluded = MakeAgent(0x1300, 4, "Low", "Client", clients: 1);

        var results = AgentSearch.Filter(
            [zed, excluded, alpha, top],
            new AgentSearchCriteria(MinClients: 5),
            Today);

        Assert.Equal([top, alpha, zed], results);
    }
}
