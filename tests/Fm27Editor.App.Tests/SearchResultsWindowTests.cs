using Fm27Editor.App;
using Fm27Editor.Core.Agents;
using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Nations;
using Fm27Editor.Core.Players;
using Fm27Editor.Core.Staff;

namespace Fm27Editor.App.Tests;

public sealed class SearchResultsWindowTests
{
    static readonly StaffKind CoachKind = new(0, 0, 0, 0, false);

    static StaffRecord MakeStaff(ulong addr, int id, string first, string last) => new()
    {
        Address = addr,
        StaffAddress = addr + 8,
        Id = id,
        FirstName = first,
        LastName = last,
        JobCode = 2,
        CurrentAbility = 150,
        PotentialAbility = 160,
        Attributes = new byte[Enum.GetValues<StaffAttribute>().Length],
        Personality = new byte[8],
        Roles = new byte[Enum.GetValues<StaffRole>().Length],
        Kind = CoachKind,
    };

    [Fact]
    public void TryOpenSelected_returns_false_when_no_row_is_selected()
    {
        AvaloniaTestThread.Run(() =>
        {
            StaffRecord? opened = null;
            var staff = MakeStaff(0x1000, 101, "Rene", "Meulensteen");
            var window = new SearchResultsWindow("Coach", [staff], [], new DateOnly(2026, 11, 10),
                onOpenStaff: s => opened = s);
            try
            {
                window.ResultsGrid.SelectedItem = null;
                Assert.False(window.TryOpenSelected());
                Assert.Null(opened);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void TryOpenSelected_invokes_matching_callback_for_staff_club_and_nation()
    {
        AvaloniaTestThread.Run(() =>
        {
            var staff = MakeStaff(0x1000, 101, "Rene", "Meulensteen");
            StaffRecord? openedStaff = null;
            var staffWin = new SearchResultsWindow("Coach", [staff], [], new DateOnly(2026, 11, 10),
                onOpenStaff: s => openedStaff = s);
            try
            {
                staffWin.ResultsGrid.SelectedIndex = 0;
                Assert.True(staffWin.TryOpenSelected());
                Assert.Same(staff, openedStaff);
            }
            finally { staffWin.Close(); }

            var club = new ClubEntry(0x2000, 602, "Arsenal", "ARS", 0, []);
            ClubEntry? openedClub = null;
            var clubWin = new SearchResultsWindow("Club", [], [club], new DateOnly(2026, 11, 10),
                onOpenClub: c => openedClub = c);
            try
            {
                clubWin.ResultsGrid.SelectedIndex = 0;
                Assert.True(clubWin.TryOpenSelected());
                Assert.Same(club, openedClub);
            }
            finally { clubWin.Close(); }

            var nation = new NationRecord(0x3000, 765, "England", "ENG");
            NationRecord? openedNation = null;
            var nationWin = new SearchResultsWindow("Nation", [], [], new DateOnly(2026, 11, 10),
                nations: [nation], onOpenNation: n => openedNation = n);
            try
            {
                nationWin.ResultsGrid.SelectedIndex = 0;
                Assert.True(nationWin.TryOpenSelected());
                Assert.Same(nation, openedNation);
            }
            finally { nationWin.Close(); }
        });
    }

    static AgentRecord MakeAgent(
        ulong addr,
        int id,
        string first,
        string last,
        ulong nationAddr = 0x100,
        ulong baseNationAddr = 0x200,
        DateOnly? dob = null,
        int patience = 12,
        int feeDemands = 10,
        int tout = 11,
        int ownership = 13,
        int clients = 5) =>
        new(
            Address: addr,
            VtableRva: 0x1234,
            FirstName: first,
            LastName: last,
            CommonName: null,
            NationAddress: nationAddr,
            BaseNationAddress: baseNationAddr,
            DateOfBirth: dob,
            Patience: patience,
            FeeDemands: feeDemands,
            WillingnessToTout: tout,
            PlayerOwnership: ownership,
            Personality: [10, 11, 12, 13, 14, 15, 16, 17],
            ClientPersonAddresses: Enumerable.Range(0, clients).Select(i => 0x5000UL + (ulong)(i * 8)).ToArray(),
            UniqueId: id,
            Snapshot: "");

    [Fact]
    public void TryOpenSelected_invokes_callback_and_populates_agent_rows()
    {
        AvaloniaTestThread.Run(() =>
        {
            var agent = MakeAgent(0x4000, 2000501, "Paul", "Charlesworth", dob: new DateOnly(1980, 5, 1), clients: 75);
            var nations = new Dictionary<ulong, string> { [0x100] = "England", [0x200] = "Spain" };
            AgentRecord? openedAgent = null;
            var win = new SearchResultsWindow(
                "Agent", [], [], new DateOnly(2026, 11, 10),
                totalCount: 2,
                agents: [agent],
                onOpenAgent: a => openedAgent = a,
                nationNames: nations);
            try
            {
                Assert.Single(win.ResultsGrid.ItemsSource.Cast<object>());
                Assert.Equal(10, win.ResultsGrid.Columns.Count);
                Assert.False(string.IsNullOrEmpty(win.StatusMessage));
                win.ResultsGrid.SelectedIndex = 0;
                Assert.True(win.TryOpenSelected());
                Assert.Same(agent, openedAgent);
            }
            finally { win.Close(); }
        });
    }

    [Fact]
    public void AgentFilterPanel_filters_summarizes_clears_and_validates_ranges()
    {
        AvaloniaTestThread.Run(() =>
        {
            var today = new DateOnly(2026, 11, 10);
            var paul = MakeAgent(0x4000, 101, "Paul", "Charlesworth", nationAddr: 0x100, baseNationAddr: 0x100, dob: new DateOnly(1980, 1, 1), patience: 16, clients: 75);
            var jorge = MakeAgent(0x4100, 102, "Jorge", "Mendes", nationAddr: 0x200, baseNationAddr: 0x200, dob: new DateOnly(1966, 1, 7), patience: 8, clients: 60);
            var nations = new Dictionary<ulong, string> { [0x100] = "England", [0x200] = "Portugal" };
            var rels = new Dictionary<ulong, IReadOnlyList<RelationEntry>>
            {
                [paul.Address] = [new RelationEntry(0x8000, RelationCatalog.All[0].Code, RelationTargetKind.Person, 0x9000, "Friend", 0, 90, 0, 0, "", 0, 0, 0)],
                [jorge.Address] = [new RelationEntry(0x8010, RelationCatalog.All[0].Code, RelationTargetKind.Person, 0x9000, "Acquaintance", 0, 30, 0, 0, "", 0, 0, 0)],
            };

            var panel = new AgentFilterPanel([paul, jorge], nations, today, a => rels[a.Address]);

            Assert.Equal(2, panel.TotalCount);
            Assert.NotNull(panel.Criteria());
            Assert.Equal(2, panel.Matched().Count);
            Assert.Contains("2", panel.SummaryStatus());

            var (patMin, _) = panel.FieldBoxes(AgentField.Patience);
            patMin.Text = "15";
            Assert.Equal([paul], panel.Matched());

            panel.MinAgeBox.Text = "50";
            panel.MaxAgeBox.Text = "40";
            Assert.Null(panel.Criteria());
            Assert.Empty(panel.Matched());

            panel.Clear();
            Assert.NotNull(panel.Criteria());
            Assert.Equal(2, panel.Matched().Count);

            panel.AddRelationRowForTest(RelationCatalog.All[0].Code, "80", "100");
            Assert.Equal([paul], panel.Matched());
        });
    }
}
