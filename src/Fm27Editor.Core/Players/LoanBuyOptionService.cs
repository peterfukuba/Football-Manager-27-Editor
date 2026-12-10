using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Transfer;

namespace Fm27Editor.Core.Players;

public sealed record LoanBuyOptionPlan(
    PlayerRecord Player,
    ClubEntry Seller,
    ClubEntry Buyer,
    ulong ContractAddress,
    ulong ParentTeam,
    ulong BorrowingTeam,
    ulong FirstTeam,
    ulong HolderSlot,
    int Fee,
    int Wage,
    IReadOnlyList<PlannedWrite> Guards,
    IReadOnlyList<PlannedWrite> Writes);

/// <summary>
/// Exercises an active loan's buy option permanently for the borrowing club (even for non-human clubs):
/// transfers finances and completed-transfer record, switches contract employer/senior team to the borrowing club's
/// first team, removes the player from the parent squad, clears the loan holder, and leaves the borrowing club's
/// existing squad membership intact without duplicating entries.
/// </summary>
public sealed class LoanBuyOptionService(IProcessMemory memory, OffsetProfile profile, ulong moduleBase)
{
    ContractOffsets C => profile.Contract ?? throw new InvalidOperationException("Profile has no contract offsets");
    TeamOffsets T => profile.Team ?? throw new InvalidOperationException("Profile has no team offsets");
    ClubFinanceOffsets F => profile.Club?.Finance ?? throw new InvalidOperationException("Profile has no club finance offsets");
    FutureTransferOffsets Ft => profile.FutureTransfers ?? throw new InvalidOperationException("Profile has no future transfer offsets");

    public LoanBuyOptionPlan Plan(PlayerRecord player, IReadOnlyList<ClubEntry> clubs, int? fee = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(clubs);

        var active = new LoanEditor(memory, profile, moduleBase).Read(player)
            ?? throw new InvalidOperationException("The player has no active loan");

        int resolvedFee = fee ?? active.Terms.AgreedPrice;
        if (resolvedFee < 0)
            throw new InvalidOperationException("No agreed buy price is set on this loan; enter a fee to buy now");

        var owner = PersonOwner.Of(player, profile);
        if (!owner.IsValid(memory, moduleBase))
            throw new StaleObjectException($"0x{player.Address:X} is no longer a player object");

        var seller = clubs.FirstOrDefault(c => c.Teams.Any(t => t.Address == active.ParentTeam))
            ?? throw new InvalidOperationException("Parent club not found for the loaned player");
        var buyer = clubs.FirstOrDefault(c => c.Teams.Any(t => t.Address == active.BorrowingTeam))
            ?? throw new InvalidOperationException("Borrowing club not found for the loaned player");
        if (seller.Address == buyer.Address)
            throw new InvalidOperationException("Borrowing and parent clubs cannot be the same");

        GenderGuard.EnsureMalePlayer(memory, profile, player);
        GenderGuard.EnsureMenClub(memory, profile, buyer.Address);
        GenderGuard.EnsureMenClub(memory, profile, seller.Address);

        var firstTeam = buyer.FirstTeam ?? throw new InvalidOperationException($"{buyer.DisplayName} has no first team");
        int seniorOffset = C.SeniorTeam ?? throw new InvalidOperationException("Profile has no contract senior team offset");

        var guards = new List<PlannedWrite>();
        var writes = new List<PlannedWrite>();

        byte[] Guard(ulong at, int len, string what)
        {
            var b = memory.Read(at, len);
            guards.Add(new(at, b, [], what));
            return b;
        }

        ulong contractPtr = BitConverter.ToUInt64(Guard(owner.At(C.PlayerContract), 8, "player contract pointer"));
        if (contractPtr != active.ContractAddress)
            throw new StaleObjectException("The player's contract changed while planning");
        if (BitConverter.ToUInt64(Guard(active.ContractAddress, 8, "contract vtable")) != moduleBase + C.ContractVtableRva)
            throw new StaleObjectException("The player's contract is no longer valid");
        ulong contractTeam = BitConverter.ToUInt64(Guard(active.ContractAddress + (ulong)C.Team, 8, "contract team"));
        ulong contractSenior = BitConverter.ToUInt64(Guard(active.ContractAddress + (ulong)seniorOffset, 8, "contract senior team"));
        if (!seller.Teams.Any(t => t.Address == contractTeam) || !seller.Teams.Any(t => t.Address == contractSenior))
            throw new StaleObjectException("The player's contract teams changed while planning");

        var holderBytes = Guard(active.HolderSlot, 8, "loan holder");
        if (BitConverter.ToUInt64(holderBytes) != active.Holder)
            throw new StaleObjectException("The active loan holder changed while planning");
        var loanPtr = BitConverter.ToUInt64(Guard(active.Holder, 8, "loan contract pointer"));
        if (loanPtr != active.LoanContractAddress)
            throw new StaleObjectException("The loan contract pointer changed while planning");
        if (BitConverter.ToUInt64(Guard(active.LoanContractAddress, 8, "loan vtable")) != moduleBase + Ft.LoanContractVtable)
            throw new StaleObjectException("The loan contract vtable changed while planning");

        var parentSquad = LoanTransferSafety.GuardSquad(memory, profile, moduleBase, guards, active.ParentTeam, "parent");
        var borrowSquad = LoanTransferSafety.GuardSquad(memory, profile, moduleBase, guards, active.BorrowingTeam, "borrowing");
        int parentCount = LoanTransferSafety.Count(parentSquad.Items, player.Address);
        int borrowCount = LoanTransferSafety.Count(borrowSquad.Items, player.Address);
        if (parentCount > 1 || borrowCount > 1)
            throw new StaleObjectException("The player is not uniquely present in both loan squads");

        int wage = BitConverter.ToInt32(Guard(active.ContractAddress + (ulong)C.Wage, 4, "contract wage"));
        AddMoney(writes, buyer, F.Balance, -resolvedFee, "buyer balance");
        AddMoney(writes, buyer, F.TransferSpendMonth, resolvedFee, "buyer transfer spend this month");
        AddMoney(writes, buyer, F.SpentThisSeason, resolvedFee, "buyer spent this season");
        AddMoney(writes, buyer, F.TransferBudget, -resolvedFee, "buyer transfer budget", floorAtZero: true);
        AddMoney(writes, buyer, F.WageBill, wage, "buyer wage bill");
        AddMoney(writes, seller, F.Balance, resolvedFee, "seller balance");
        AddMoney(writes, seller, F.PlayersSold, resolvedFee, "seller players sold");
        AddMoney(writes, seller, F.PlayersSoldSeason, resolvedFee, "seller players sold this season");
        AddMoney(writes, seller, F.TransferBudget, resolvedFee, "seller transfer budget");
        AddMoney(writes, seller, F.WageBill, -wage, "seller wage bill");

        writes.Add(Pointer(active.ContractAddress + (ulong)C.Team, firstTeam.Address, "contract team"));
        writes.Add(Pointer(active.ContractAddress + (ulong)seniorOffset, firstTeam.Address, "contract senior team"));
        if (T.WritePlayerParentTeam)
        {
            ulong parentSlot = owner.At(T.PlayerParentTeam ?? (T.PlayerTeam + 8));
            writes.Add(Pointer(parentSlot, firstTeam.Address, "player parent team"));
        }

        // Remove from parent squad if still listed there, and clear active loan holder.
        if (parentCount == 1)
        {
            var items = parentSquad.Items;
            int index = Enumerable.Range(0, items.Length / 8).Single(i => BitConverter.ToUInt64(items, i * 8) == player.Address);
            for (int i = index; i + 1 < items.Length / 8; i++)
                writes.Add(new(parentSquad.Begin + (ulong)i * 8, items[(i * 8)..(i * 8 + 8)], items[((i + 1) * 8)..((i + 2) * 8)], "parent squad shift"));
            writes.Add(new(active.ParentTeam + (ulong)T.Squad + 8,
                BitConverter.GetBytes(parentSquad.Begin + (ulong)items.Length),
                BitConverter.GetBytes(parentSquad.Begin + (ulong)items.Length - 8),
                "parent squad end"));
        }
        writes.Add(new(active.HolderSlot, holderBytes, BitConverter.GetBytes(0UL), "loan holder"));

        return new LoanBuyOptionPlan(
            player, seller, buyer, active.ContractAddress, active.ParentTeam, active.BorrowingTeam,
            firstTeam.Address, active.HolderSlot, resolvedFee, wage, guards, writes);
    }

    public void Apply(LoanBuyOptionPlan plan, DateOnly today, Func<int, ulong> allocate)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(allocate);

        foreach (var guard in plan.Guards)
            if (!memory.Read(guard.Address, guard.Expected.Length).AsSpan().SequenceEqual(guard.Expected))
                throw new StaleObjectException($"{guard.What} changed since the plan was made; nothing written");
        foreach (var write in plan.Writes)
            if (!memory.Read(write.Address, write.Expected.Length).AsSpan().SequenceEqual(write.Expected))
                throw new StaleObjectException($"{write.What} changed since the plan was made; nothing written");

        var record = new CompletedTransferRecord(memory, profile, moduleBase);
        var sellerFirstTeam = plan.Seller.FirstTeam?.Address ?? plan.ParentTeam;
        var recordPlan = record.Plan(plan.Player.Address, plan.FirstTeam, sellerFirstTeam, plan.Fee, today);
        var completed = record.Prepare(recordPlan, allocate);
        FutureTransferTransaction.Apply(
            memory,
            [.. plan.Guards, .. completed.Guards],
            [.. plan.Writes, .. completed.Writes]);
    }

    void AddMoney(List<PlannedWrite> writes, ClubEntry club, int? offset, long delta, string what, bool floorAtZero = false)
    {
        if (offset is not { } o) throw new InvalidOperationException($"Profile has no offset for {what}");
        if (club.Finance == 0)
        {
            if (delta == 0) return;
            throw new InvalidOperationException($"{club.DisplayName} has no finance object");
        }
        uint vt = (uint)(memory.ReadUInt64(club.Finance) - moduleBase);
        switch (F.Holds(vt, o, 4))
        {
            case null: throw new StaleObjectException($"{club.DisplayName}'s finance object has an unknown layout");
            case false: return;
        }
        ulong a = club.Finance + (ulong)o;
        var current = memory.Read(a, 4);
        long v = BitConverter.ToInt32(current) + delta;
        if (floorAtZero && v < 0) v = 0;
        v = Math.Clamp(v, int.MinValue, int.MaxValue);
        writes.Add(new PlannedWrite(a, current, BitConverter.GetBytes((int)v), what));
    }

    PlannedWrite Pointer(ulong address, ulong value, string what) =>
        new(address, memory.Read(address, 8), BitConverter.GetBytes(value), what);
}
