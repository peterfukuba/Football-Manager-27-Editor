using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;
using Fm27Editor.Core.Transfer;

namespace Fm27Editor.Core.Tests;

public class LoanBuyOptionTests
{
    const ulong Module = 0x7FF000000000, Player = 0x10000000, Contract = 0x20000000,
        Holder = 0x21000000, Loan = 0x22000000, ParentClub = 0x30000000, BorrowClub = 0x31000000,
        OtherClub = 0x32000000, ParentTeam = 0x40000000, BorrowTeam = 0x41000000, OtherTeam = 0x42000000,
        ParentSquad = 0x50000000, BorrowSquad = 0x51000000,
        ParentFinance = 0x60000000, BorrowFinance = 0x61000000, Other = 0x70000000, Root = 0x72000000;

    // Based on Mark Shelton capture (0x100 bytes), modified to carry an optional buy agreed price.
    const string BaseLoanHex =
        "F8DC98F0FA7F0000C84B1E5EEF01000020C28854EF01000020C28854EF010000CA080000000001000000000000000000000000000000000000000000FFFFFFFFFFFFFFFFC21AEA079700EB07C21AEA0701006C070300030000000A3DF61D0000040000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFFFF0000008C0C0000000000008C0C00000000000006010000200000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFFAE080000AE080000CA0800000000000000000000FFFFFFFF000420000004000001006C0701006C07A4031DFE00070E0EFFFF0000";

    sealed class World
    {
        public readonly FakeMemory Memory = new();
        public readonly OffsetProfile Profile;
        public readonly PlayerRecord Record;
        public ClubEntry Parent, Borrower, OtherClubEntry;
        ulong nextAllocation = 0x80000000;

        public World(string profileFile, int agreedPrice = 5_000_000, int balance = 100_000_000, bool includeInParentSquad = true)
        {
            Profile = OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets", profileFile));
            var player = Memory.Map(Player, 0x700);
            Put(player, 0, Module + Profile.PlayerVtableRvas[0]);
            Put(player, Profile.Team!.PlayerTeam, BorrowTeam);
            if (Profile.Team.PlayerParentTeam is { } pt) Put(player, pt, ParentTeam);
            else Put(player, Profile.Team.PlayerTeam + 8, ParentTeam);
            Put(player, Profile.Contract!.PlayerContract, Contract);
            Put(player, Profile.FutureTransfers!.CurrentLoanHolder!.Value, Holder);

            var contract = Memory.Map(Contract, 200);
            Put(contract, 0, Module + Profile.Contract.ContractVtableRva);
            Put(contract, 8, Player + (ulong)Profile.Relations!.PlayerPerson);
            Put(contract, Profile.Contract.Team, ParentTeam);
            Put(contract, Profile.Contract.SeniorTeam!.Value, ParentTeam);
            BitConverter.GetBytes(3000).CopyTo(contract, Profile.Contract.Wage);

            Put(Memory.Map(Holder, 0x20), 0, Loan);
            var loan = Memory.Map(Loan, 0x100);
            Convert.FromHexString(BaseLoanHex).CopyTo(loan, 0);
            Put(loan, 0, Module + Profile.FutureTransfers.LoanContractVtable);
            Put(loan, 8, Player + (ulong)Profile.Relations.PlayerPerson);
            Put(loan, 0x10, BorrowTeam);
            Put(loan, 0x18, BorrowTeam);
            BitConverter.GetBytes(agreedPrice).CopyTo(loan, LoanEditor.AgreedPrice);

            MakeClub(ParentClub, ParentFinance, balance);
            MakeClub(BorrowClub, BorrowFinance, balance);
            MakeClub(OtherClub, 0, balance);
            MakeTeam(ParentTeam, ParentClub, ParentSquad, includeInParentSquad ? [Player, Other] : [Other]);
            MakeTeam(BorrowTeam, BorrowClub, BorrowSquad, [Other + 8, Player]);
            MakeTeam(OtherTeam, OtherClub, 0x52000000, []);

            Parent = new(ParentClub, 1, "Parent FC", null, ParentFinance,
                [new TeamEntry(ParentTeam, ParentClub, ParentSquad, 2, 4, true)]);
            Borrower = new(BorrowClub, 2, "Borrow FC", null, BorrowFinance,
                [new TeamEntry(BorrowTeam, BorrowClub, BorrowSquad, 2, 4, true)]);
            OtherClubEntry = new(OtherClub, 3, "Other FC", null, 0,
                [new TeamEntry(OtherTeam, OtherClub, 0x52000000, 0, 4, true)]);

            var rootPtr = Memory.Map(Module + Profile.Proposals!.ListRootRva, 8);
            Put(rootPtr, 0, Root);
            var root = Memory.Map(Root, 0x800);
            Put(root, 0, Profile.Proposals.ListIsIndexed ? Module + Profile.Proposals.ManagerVtable!.Value : 1UL);
            BitConverter.GetBytes(100).CopyTo(root, Profile.Proposals.OfferSerial);

            Record = new PlayerRecord
            {
                Address = LoanBuyOptionTests.Player,
                VtableRva = Profile.PlayerVtableRvas[0],
                Id = 215501,
                CurrentAbility = 120,
                PotentialAbility = 150,
                HomeReputation = 1,
                CurrentReputation = 1,
                WorldReputation = 1,
                Height = 180,
                RawAttributes = [],
                AttributeScale = 5,
                Positions = [],
                Personality = [],
                Contract = new ContractInfo(Contract, 3000, null, null, null),
            };
        }

        static void Put(byte[] bytes, int offset, ulong value) => BitConverter.GetBytes(value).CopyTo(bytes, offset);

        void MakeClub(ulong address, ulong finance, int balance)
        {
            var club = Memory.Map(address, 0x300);
            Put(club, 0, Module + Profile.Club!.ClubVtableRva);
            Put(club, 0x150, finance);
            if (finance == 0) return;
            var data = Memory.Map(finance, 0x900);
            Put(data, 0, Module + Profile.Club.Finance!.VtableRva!.Value);
            BitConverter.GetBytes(balance).CopyTo(data, Profile.Club.Finance.Balance!.Value);
            BitConverter.GetBytes(20_000_000).CopyTo(data, Profile.Club.Finance.TransferBudget!.Value);
            BitConverter.GetBytes(1_000_000).CopyTo(data, Profile.Club.Finance.WageBill!.Value);
        }

        public void MakeTeam(ulong address, ulong club, ulong squad, ulong[] members)
        {
            var team = Memory.Map(address, 0x100);
            Put(team, 0, Module + Profile.Team!.VtableRva);
            Put(team, 0x30, club);
            Put(team, 0x38, squad);
            Put(team, 0x40, squad + (ulong)members.Length * 8);
            Put(team, 0x48, squad + 32);
            var data = Memory.Map(squad, 32);
            for (int i = 0; i < members.Length; i++) Put(data, i * 8, members[i]);
        }

        public void SetupYouthTeams(ulong parentYouthTeam, ulong parentYouthSquad, ulong borrowYouthTeam, ulong borrowYouthSquad)
        {
            MakeTeam(parentYouthTeam, ParentClub, parentYouthSquad, [Player]);
            MakeTeam(borrowYouthTeam, BorrowClub, borrowYouthSquad, [Player]);
            MakeTeam(ParentTeam, ParentClub, ParentSquad, [Other]);
            MakeTeam(BorrowTeam, BorrowClub, BorrowSquad, [Other + 8]);

            // Youth contract on parent youth team with SeniorTeam pointing to parent's main team, loaned to borrower youth team.
            Assert.True(Memory.TryWrite(Player + (ulong)Profile.Team!.PlayerTeam, BitConverter.GetBytes(borrowYouthTeam)));
            if (Profile.Team.PlayerParentTeam is { } pt)
                Assert.True(Memory.TryWrite(Player + (ulong)pt, BitConverter.GetBytes(parentYouthTeam)));
            else
                Assert.True(Memory.TryWrite(Player + (ulong)Profile.Team.PlayerTeam + 8, BitConverter.GetBytes(parentYouthTeam)));
            Assert.True(Memory.TryWrite(Contract + (ulong)Profile.Contract!.Team, BitConverter.GetBytes(parentYouthTeam)));
            Assert.True(Memory.TryWrite(Contract + (ulong)Profile.Contract.SeniorTeam!.Value, BitConverter.GetBytes(ParentTeam)));
            Assert.True(Memory.TryWrite(Loan + 0x10, BitConverter.GetBytes(borrowYouthTeam)));
            Assert.True(Memory.TryWrite(Loan + 0x18, BitConverter.GetBytes(borrowYouthTeam)));

            Parent = new(ParentClub, 1, "Parent FC", null, ParentFinance,
                [
                    new TeamEntry(ParentTeam, ParentClub, ParentSquad, 1, 4, true),
                    new TeamEntry(parentYouthTeam, ParentClub, parentYouthSquad, 1, 4, false),
                ]);
            Borrower = new(BorrowClub, 2, "Borrow FC", null, BorrowFinance,
                [
                    new TeamEntry(BorrowTeam, BorrowClub, BorrowSquad, 1, 4, true),
                    new TeamEntry(borrowYouthTeam, BorrowClub, borrowYouthSquad, 1, 4, false),
                ]);
        }

        public void SeedOffers(int count)
        {
            ulong arr = 0x73000000;
            var vec = Memory.Map(arr, count * 8 + 0x100);
            int idOffset = Profile.Proposals!.Id;
            int offerSize = Math.Max(0x100, idOffset + 8);
            for (int i = 0; i < count; i++)
            {
                ulong offer = 0x74000000 + (ulong)i * (ulong)offerSize;
                var bytes = Memory.Map(offer, offerSize);
                BitConverter.GetBytes(i).CopyTo(bytes, idOffset);
                BitConverter.GetBytes(offer).CopyTo(vec, i * 8);
            }
            Assert.True(Memory.TryWrite(Root + (ulong)Profile.Proposals.ListOffset, BitConverter.GetBytes(arr)));
            Assert.True(Memory.TryWrite(Root + (ulong)Profile.Proposals.ListOffset + 8, BitConverter.GetBytes(arr + (ulong)count * 8)));
            Assert.True(Memory.TryWrite(Root + (ulong)Profile.Proposals.ListOffset + 16, BitConverter.GetBytes(arr + (ulong)count * 8 + 0x100)));

            ulong dateArr = 0x75000000;
            Memory.Map(dateArr, count * 8 + 0x100);
            Assert.True(Memory.TryWrite(Root + (ulong)Profile.FutureTransfers!.DateVector, BitConverter.GetBytes(dateArr)));
            Assert.True(Memory.TryWrite(Root + (ulong)Profile.FutureTransfers.DateVector + 8, BitConverter.GetBytes(dateArr + (ulong)count * 8)));
            Assert.True(Memory.TryWrite(Root + (ulong)Profile.FutureTransfers.DateVector + 16, BitConverter.GetBytes(dateArr + (ulong)count * 8 + 0x100)));
        }

        public ulong Q(ulong a) => Memory.ReadUInt64(a);
        public int I32(ulong a) => BitConverter.ToInt32(Memory.Read(a, 4));
        public ulong Allocate(int size) { ulong at = nextAllocation; nextAllocation += 0x1000; Memory.Map(at, size); return at; }
    }

    [Theory]
    [InlineData("27.0.1+2503222-steam.json")]
    [InlineData("27.0.1+2494687-gamepass.json")]
    public void Immediate_buy_moves_contract_updates_finances_clears_loan_and_keeps_borrower_squad(string profileFile)
    {
        var w = new World(profileFile, agreedPrice: 5_000_000);
        var service = new LoanBuyOptionService(w.Memory, w.Profile, Module);
        var plan = service.Plan(w.Record, [w.Parent, w.Borrower, w.OtherClubEntry]);

        Assert.Equal(5_000_000, plan.Fee);
        Assert.Equal(BorrowClub, plan.Buyer.Address);
        Assert.Equal(ParentClub, plan.Seller.Address);

        service.Apply(plan, new DateOnly(2026, 11, 20), w.Allocate);

        // Contract belongs to borrower's first team; playing team stays BorrowTeam.
        Assert.Equal(BorrowTeam, w.Q(Contract + (ulong)w.Profile.Contract!.Team));
        Assert.Equal(BorrowTeam, w.Q(Contract + (ulong)w.Profile.Contract.SeniorTeam!.Value));
        Assert.Equal(BorrowTeam, w.Q(Player + (ulong)w.Profile.Team!.PlayerTeam));
        // Loan holder cleared; parent squad loses player; borrower squad keeps single copy.
        Assert.Equal(0UL, w.Q(Player + (ulong)w.Profile.FutureTransfers!.CurrentLoanHolder!.Value));
        Assert.Equal(ParentSquad + 8, w.Q(ParentTeam + (ulong)w.Profile.Team.Squad + 8));
        Assert.Equal(Other, w.Q(ParentSquad));
        Assert.Equal(BorrowSquad + 16, w.Q(BorrowTeam + (ulong)w.Profile.Team.Squad + 8));
        Assert.Equal([Other + 8, Player], new[] { w.Q(BorrowSquad), w.Q(BorrowSquad + 8) });

        // Finances updated for buyer and seller.
        var fin = w.Profile.Club!.Finance!;
        Assert.Equal(95_000_000, w.I32(BorrowFinance + (ulong)fin.Balance!.Value));
        Assert.Equal(15_000_000, w.I32(BorrowFinance + (ulong)fin.TransferBudget!.Value));
        Assert.Equal(1_003_000, w.I32(BorrowFinance + (ulong)fin.WageBill!.Value));
        Assert.Equal(105_000_000, w.I32(ParentFinance + (ulong)fin.Balance!.Value));
        Assert.Equal(25_000_000, w.I32(ParentFinance + (ulong)fin.TransferBudget!.Value));
        Assert.Equal(997_000, w.I32(ParentFinance + (ulong)fin.WageBill!.Value));

        // Completed transfer offer exists.
        var offers = new TransferProposalReader(w.Memory, w.Profile, Module).Read(w.Record);
        Assert.Single(offers);
        Assert.Equal(5_000_000, offers[0].Value);
    }

    [Fact]
    public void Immediate_buy_requires_agreed_price_or_explicit_fee_and_active_loan()
    {
        var w = new World("27.0.1+2503222-steam.json", agreedPrice: -1);
        var service = new LoanBuyOptionService(w.Memory, w.Profile, Module);
        Assert.Throws<InvalidOperationException>(() => service.Plan(w.Record, [w.Parent, w.Borrower]));

        // Explicit fee override works even without an agreed price.
        var plan = service.Plan(w.Record, [w.Parent, w.Borrower], fee: 2_500_000);
        Assert.Equal(2_500_000, plan.Fee);
    }

    [Fact]
    public void Scheduled_buy_keeps_active_loan_for_borrowing_club_and_rejects_other_clubs()
    {
        var w = new World("27.0.1+2503222-steam.json", agreedPrice: 4_000_000);
        var creator = new FutureTransferCreator(w.Memory, w.Profile, Module);

        Assert.Throws<InvalidOperationException>(() =>
            creator.Prepare(w.Record, OtherTeam, 4_000_000, new DateOnly(2026, 11, 20), new DateOnly(2027, 5, 31),
                keepActiveLoanForBorrower: true));

        var plan = creator.Prepare(w.Record, BorrowTeam, 4_000_000, new DateOnly(2026, 11, 20), new DateOnly(2027, 5, 31),
            keepActiveLoanForBorrower: true);
        int id = creator.Apply(plan, w.Allocate);

        // Active loan holder and borrower squad remain untouched while scheduled transfer exists.
        Assert.Equal(Holder, w.Q(Player + (ulong)w.Profile.FutureTransfers!.CurrentLoanHolder!.Value));
        Assert.Equal(BorrowTeam, w.Q(Player + (ulong)w.Profile.Team!.PlayerTeam));
        var offers = new TransferProposalReader(w.Memory, w.Profile, Module).Read(w.Record);
        var future = new FutureTransferReader(w.Memory, w.Profile, Module).Read(w.Record, offers);
        var ft = Assert.Single(future);
        Assert.Equal(id, ft.Offer.Id);
        Assert.Equal(4_000_000, ft.Offer.Value);
        Assert.Equal(new DateOnly(2027, 5, 31), ft.Date);
    }

    [Fact]
    public void Immediate_buy_succeeds_when_loaned_player_is_absent_from_parent_squad()
    {
        var w = new World("27.0.1+2503222-steam.json", agreedPrice: 5_000_000, includeInParentSquad: false);
        var service = new LoanBuyOptionService(w.Memory, w.Profile, Module);
        var plan = service.Plan(w.Record, [w.Parent, w.Borrower, w.OtherClubEntry]);

        service.Apply(plan, new DateOnly(2026, 11, 20), w.Allocate);

        Assert.Equal(BorrowTeam, w.Q(Contract + (ulong)w.Profile.Contract!.Team));
        Assert.Equal(BorrowTeam, w.Q(Contract + (ulong)w.Profile.Contract.SeniorTeam!.Value));
        Assert.Equal(0UL, w.Q(Player + (ulong)w.Profile.FutureTransfers!.CurrentLoanHolder!.Value));
        Assert.Equal(ParentSquad + 8, w.Q(ParentTeam + (ulong)w.Profile.Team!.Squad + 8));
        Assert.Equal(Other, w.Q(ParentSquad));
        Assert.Equal(BorrowSquad + 16, w.Q(BorrowTeam + (ulong)w.Profile.Team.Squad + 8));
        var fin = w.Profile.Club!.Finance!;
        Assert.Equal(95_000_000, w.I32(BorrowFinance + (ulong)fin.Balance!.Value));
        Assert.Equal(105_000_000, w.I32(ParentFinance + (ulong)fin.Balance!.Value));
        var offers = new TransferProposalReader(w.Memory, w.Profile, Module).Read(w.Record);
        Assert.Single(offers);
        Assert.Equal(5_000_000, offers[0].Value);
    }

    [Fact]
    public void Immediate_buy_succeeds_for_youth_parent_contract_and_borrowing_youth_team()
    {
        var w = new World("27.0.1+2494687-gamepass.json", agreedPrice: 3_000_000);
        const ulong parentYouthTeam = 0x43000000, parentYouthSquad = 0x53000000,
            borrowYouthTeam = 0x44000000, borrowYouthSquad = 0x54000000;
        w.SetupYouthTeams(parentYouthTeam, parentYouthSquad, borrowYouthTeam, borrowYouthSquad);

        var service = new LoanBuyOptionService(w.Memory, w.Profile, Module);
        var plan = service.Plan(w.Record, [w.Parent, w.Borrower]);
        service.Apply(plan, new DateOnly(2026, 11, 20), w.Allocate);

        Assert.Equal(BorrowTeam, w.Q(Contract + (ulong)w.Profile.Contract!.Team));
        Assert.Equal(BorrowTeam, w.Q(Contract + (ulong)w.Profile.Contract.SeniorTeam!.Value));
        Assert.Equal(borrowYouthTeam, w.Q(Player + (ulong)w.Profile.Team!.PlayerTeam));
        Assert.Equal(0UL, w.Q(Player + (ulong)w.Profile.FutureTransfers!.CurrentLoanHolder!.Value));
        Assert.Equal(parentYouthSquad, w.Q(parentYouthTeam + (ulong)w.Profile.Team.Squad + 8));
    }

    [Fact]
    public void Scheduled_buy_with_large_offer_list_bounds_per_offer_guards()
    {
        var w = new World("27.0.1+2503222-steam.json", agreedPrice: 4_000_000);
        w.SeedOffers(400);
        var creator = new FutureTransferCreator(w.Memory, w.Profile, Module);

        var plan = creator.Prepare(w.Record, BorrowTeam, 4_000_000, new DateOnly(2026, 11, 20), new DateOnly(2027, 5, 31),
            keepActiveLoanForBorrower: true);
        Assert.True(plan.Guards.Count < 100, $"Expected bounded guard count, got {plan.Guards.Count}");

        int id = creator.Apply(plan, w.Allocate);
        Assert.Equal(400, id);
    }
}
