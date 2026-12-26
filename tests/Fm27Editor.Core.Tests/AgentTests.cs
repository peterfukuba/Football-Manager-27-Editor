using Fm27Editor.Core.Agents;
using Fm27Editor.Core.Game;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;

namespace Fm27Editor.Core.Tests;

public class AgentTests
{
    const ulong Module = 0x7FF000000000, ModuleSize = 0x20000;
    const uint AgentVtableRva = 0x12000;
    const int PlayerAgentOffset = 0x398;

    sealed class World
    {
        public readonly FakeMemory Memory = new();
        public readonly OffsetProfile Profile;
        public readonly ulong ClubsSlot = Module + 0x10000;
        public readonly ulong AgentA = 0x20000000, AgentB = 0x20001000, PlayerAddr = 0x30000000, ManagerPerson = 0x40000000;
        public readonly PlayerRecord Player;
        ulong nextAlloc = 0x80000000;

        public World(string profileFile, int agentBClientsCount = 2, int agentBClientsCapacity = 4, bool playerStartsWithAgent = true)
        {
            Profile = OffsetProfile.LoadFile(Path.Combine(AppContext.BaseDirectory, "offsets", profileFile));

            // Map module with GlobalArrayFinder's x86-64 signature pointing at ClubsSlot.
            var mod = Memory.Map(Module, (int)ModuleSize);
            const int sigAt = 0x200;
            byte[] sig = [0xFF, 0xD7, 0x48, 0x8B, 0x1D, 0, 0, 0, 0, 0x4C, 0x8B, 0x35, 0, 0, 0, 0, 0x4C, 0x39, 0xF3];
            sig.CopyTo(mod, sigAt);
            BitConverter.GetBytes(0x10000 - (sigAt + 9)).CopyTo(mod, sigAt + 5);
            BitConverter.GetBytes(0x10008 - (sigAt + 16)).CopyTo(mod, sigAt + 12);

            const ulong agentsArray = 0x10000000;
            var arr = Memory.Map(agentsArray, 16);
            BitConverter.GetBytes(AgentA).CopyTo(arr, 0);
            BitConverter.GetBytes(AgentB).CopyTo(arr, 8);
            BitConverter.GetBytes(agentsArray).CopyTo(mod, 0x10000 - 32);
            BitConverter.GetBytes(agentsArray + 16).CopyTo(mod, 0x10000 - 24);

            // Name entries + nations
            Memory.MapNameEntry(0x11000000, 0x11001000, "Paul");
            Memory.MapNameEntry(0x11002000, 0x11003000, "Charlesworth");
            Memory.MapNameEntry(0x11004000, 0x11005000, "Eddie");
            Memory.MapNameEntry(0x11006000, 0x11007000, "Bird");
            Memory.MapNameEntry(0x11008000, 0x11009000, "Williams");
            Memory.MapNameEntry(0x1100A000, 0x1100B000, "Nguyen");

            // Player object (with Person sub-object at player + rel.PlayerPerson)
            ulong personAddr = PlayerAddr + (ulong)Profile.Relations!.PlayerPerson;
            var p = Memory.Map(PlayerAddr, 0x600);
            BitConverter.GetBytes(Module + Profile.PlayerVtableRvas[0]).CopyTo(p, 0);
            BitConverter.GetBytes(2002226879).CopyTo(p, Profile.Fields.Id!.Value);
            BitConverter.GetBytes(0x11008000UL).CopyTo(p, Profile.Fields.FirstName);
            BitConverter.GetBytes(0x1100A000UL).CopyTo(p, Profile.Fields.LastName);
            BitConverter.GetBytes(Module + Profile.Relations.PersonVtable).CopyTo(p, Profile.Relations.PlayerPerson);
            BitConverter.GetBytes(playerStartsWithAgent ? AgentA : 0UL).CopyTo(p, PlayerAgentOffset);

            // Agent A (Clients vector holds Player's Person pointer)
            MapAgent(AgentA, 0x11000000, 0x11002000, 12, 15, 16, 11, 1001,
                0x21000000, playerStartsWithAgent ? [personAddr] : [], 4, relHolderAddr: 0x22000000);

            // Agent B (Clients vector with configurable capacity so growth allocation is tested)
            var bClients = Enumerable.Range(0, agentBClientsCount).Select(i => 0x50000000UL + (ulong)i * 8).ToArray();
            MapAgent(AgentB, 0x11004000, 0x11006000, 15, 5, 5, 14, 1002,
                0x21001000, bClients, agentBClientsCapacity, relHolderAddr: 0x22001000);

            // Manager person object (target for Agent relationships)
            var mgr = Memory.Map(ManagerPerson, 0x80);
            BitConverter.GetBytes(Module + Profile.Relations.PersonVtable).CopyTo(mgr, 0);
            Memory.MapNameEntry(0x41002000, 0x41000000, "Boss");
            Memory.MapNameEntry(0x41004000, 0x41001000, "Manager");
            BitConverter.GetBytes(0x41002000UL).CopyTo(mgr, Profile.Relations.PersonFirstName);
            BitConverter.GetBytes(0x41004000UL).CopyTo(mgr, Profile.Relations.PersonLastName);

            Player = new PlayerReader(Memory, Profile).Decode(PlayerAddr, p, Profile.PlayerVtableRvas[0]);
        }

        void MapAgent(ulong addr, ulong firstEntry, ulong lastEntry, byte pat, byte fee, byte tout, byte own, int id,
            ulong clientsBuf, ulong[] clients, int capacity, ulong relHolderAddr)
        {
            var a = Memory.Map(addr, 0xE0);
            BitConverter.GetBytes(Module + AgentVtableRva).CopyTo(a, 0);
            BitConverter.GetBytes(firstEntry).CopyTo(a, 0x28);
            BitConverter.GetBytes(lastEntry).CopyTo(a, 0x30);
            for (int i = 0; i < 8; i++) a[0x48 + i] = (byte)(10 + i);
            BitConverter.GetBytes(relHolderAddr).CopyTo(a, 0x50);
            BitConverter.GetBytes((short)100).CopyTo(a, 0x60);
            BitConverter.GetBytes((short)1985).CopyTo(a, 0x62);
            BitConverter.GetBytes(clientsBuf).CopyTo(a, 0x70);
            BitConverter.GetBytes(clientsBuf + (ulong)clients.Length * 8).CopyTo(a, 0x78);
            BitConverter.GetBytes(clientsBuf + (ulong)capacity * 8).CopyTo(a, 0x80);
            a[0xB0] = pat;
            a[0xB1] = fee;
            a[0xB2] = tout;
            a[0xB3] = own;
            BitConverter.GetBytes(id).CopyTo(a, 0xCC);

            var buf = Memory.Map(clientsBuf, Math.Max(1, capacity) * 8);
            for (int i = 0; i < clients.Length; i++)
                BitConverter.GetBytes(clients[i]).CopyTo(buf, i * 8);

            // Empty relations vector at relHolderAddr (begin, end, cap)
            var holder = Memory.Map(relHolderAddr, 24);
            ulong relVec = relHolderAddr + 0x100;
            Memory.Map(relVec, 64);
            BitConverter.GetBytes(relVec).CopyTo(holder, 0);
            BitConverter.GetBytes(relVec).CopyTo(holder, 8);
            BitConverter.GetBytes(relVec + 64).CopyTo(holder, 16);
        }

        public void CorruptGlobalAgentsSlotAndAddContiguousChunk(ulong adjacentAgent, ulong stringTarget)
        {
            // Simulate a build where clubs - 32 points to non-agent records, while contiguous 0xE0 agents sit in pool memory.
            var bogusPtrs = Memory.Map(0x10002000, 16);
            Memory.Map(stringTarget, 16);
            BitConverter.GetBytes(stringTarget).CopyTo(bogusPtrs, 0);
            BitConverter.GetBytes(stringTarget).CopyTo(bogusPtrs, 8);
            Assert.True(Memory.TryWrite(ClubsSlot - 32, BitConverter.GetBytes(0x10002000UL)));
            Assert.True(Memory.TryWrite(ClubsSlot - 24, BitConverter.GetBytes(0x10002010UL)));

            // Place a 0-client agent directly after AgentB (+0xE0) inside the same pool chunk.
            Memory.MapNameEntry(0x1100C000, 0x1100D000, "Solo");
            Memory.MapNameEntry(0x1100E000, 0x1100F000, "Agent");
            MapAgent(adjacentAgent, 0x1100C000, 0x1100E000, 18, 8, 9, 10, 1003,
                0x21002000, [], 2, relHolderAddr: 0x22002000);
        }

        public ulong Allocate(int size)
        {
            ulong at = nextAlloc;
            nextAlloc += 0x1000;
            Memory.Map(at, size);
            return at;
        }
    }

    [Theory]
    [InlineData("27.0.1+2503222-steam.json")]
    [InlineData("27.0.1+2494687-gamepass.json")]
    public void AgentDirectory_reads_agents_and_AgentWriter_updates_attributes_and_personality(string profileFile)
    {
        var w = new World(profileFile);
        var dir = new AgentDirectory(w.Memory, Module, ModuleSize, w.Profile.Agents, w.Profile.GlobalArrays);
        var writer = new AgentWriter(w.Memory, Module, w.Profile.Agents);

        var all = dir.ReadAll();
        Assert.Equal(2, all.Count);
        Assert.Equal("Paul Charlesworth", all[0].DisplayName);
        Assert.Equal(12, all[0].Patience);
        Assert.Equal(15, all[0].FeeDemands);
        Assert.Equal(16, all[0].WillingnessToTout);
        Assert.Equal(11, all[0].PlayerOwnership);
        Assert.Equal(1, all[0].ClientCount);

        writer.Set(all[0], AgentField.FeeDemands, 1);
        writer.Set(dir.Read(w.AgentA)!, AgentField.Patience, 20);
        writer.Set(dir.Read(w.AgentA)!, AgentField.Controversy, 3);

        var updated = dir.Read(w.AgentA)!;
        Assert.Equal(1, updated.FeeDemands);
        Assert.Equal(20, updated.Patience);
        Assert.Equal(3, updated.Value(AgentField.Controversy));
    }

    [Theory]
    [InlineData("27.0.1+2503222-steam.json")]
    [InlineData("27.0.1+2494687-gamepass.json")]
    public void PlayerAgentService_assigns_swaps_and_removes_agent_with_two_way_clients_sync(string profileFile)
    {
        // Agent B starts full (count == 2, cap == 2) so swapping Player from A to B exercises allocator growth.
        var w = new World(profileFile, agentBClientsCount: 2, agentBClientsCapacity: 2, playerStartsWithAgent: true);
        var dir = new AgentDirectory(w.Memory, Module, ModuleSize, w.Profile.Agents, w.Profile.GlobalArrays);
        var svc = new PlayerAgentService(w.Memory, w.Profile, Module, ModuleSize);
        ulong personPtr = w.PlayerAddr + (ulong)w.Profile.Relations!.PlayerPerson;

        Assert.Equal(w.AgentA, dir.ReadPlayerAgentAddress(w.Player, w.Profile));

        // 1. Move player from Agent A to full Agent B
        var swapPlan = svc.Plan(w.Player, w.AgentB);
        Assert.True(swapPlan.NeedsAllocation);
        svc.Apply(swapPlan, w.Allocate);

        Assert.Equal(w.AgentB, dir.ReadPlayerAgentAddress(w.Player, w.Profile));
        Assert.Empty(dir.Read(w.AgentA)!.ClientPersonAddresses);
        Assert.Contains(personPtr, dir.Read(w.AgentB)!.ClientPersonAddresses);
        Assert.Equal(3, dir.Read(w.AgentB)!.ClientCount);

        // 2. Remove Agent (set to 0)
        var removePlan = svc.Plan(w.Player, 0);
        Assert.False(removePlan.NeedsAllocation);
        svc.Apply(removePlan, w.Allocate);

        Assert.Equal(0UL, dir.ReadPlayerAgentAddress(w.Player, w.Profile));
        Assert.DoesNotContain(personPtr, dir.Read(w.AgentB)!.ClientPersonAddresses);
        Assert.Equal(2, dir.Read(w.AgentB)!.ClientCount);

        // 3. Re-assign back to Agent A from 0
        var assignPlan = svc.Plan(w.Player, w.AgentA);
        svc.Apply(assignPlan, w.Allocate);

        Assert.Equal(w.AgentA, dir.ReadPlayerAgentAddress(w.Player, w.Profile));
        Assert.Equal([personPtr], dir.Read(w.AgentA)!.ClientPersonAddresses);
    }

    [Fact]
    public void Agent_PersonOwner_reads_and_writes_relationships()
    {
        var w = new World("27.0.1+2494687-gamepass.json");
        var dir = new AgentDirectory(w.Memory, Module, ModuleSize, w.Profile.Agents, w.Profile.GlobalArrays);
        var agent = dir.Read(w.AgentB)!;
        var agentOwner = new PersonOwner(agent.Address, w.Profile.Fields.FirstName - dir.FirstNameOffset, [agent.VtableRva], "agent");

        var reader = new PlayerStatusReader(w.Memory, w.Profile, Module);
        var relWriter = new RelationshipWriter(w.Memory, w.Profile, Module);

        var statusesBefore = reader.Read(agentOwner);
        Assert.Empty(statusesBefore.Relationships);

        relWriter.Add(agentOwner, statusesBefore, RelationshipKind.LikesPerson, w.ManagerPerson, value: 100, reason: 0, permanent: true, w.Allocate);

        var statusesAfter = reader.Read(agentOwner);
        var row = Assert.Single(statusesAfter.Relationships);
        Assert.Equal(RelationshipKind.LikesPerson, row.Kind);
        Assert.Equal(100, row.Value);
        Assert.Equal(w.ManagerPerson, row.TargetAddress);
        Assert.Equal("Boss Manager", row.Name);
    }

    [Fact]
    public void AgentDirectory_discovers_agents_via_player_seeds_and_chunk_expansion_when_global_slot_is_not_agents()
    {
        var w = new World("27.0.1+2494687-gamepass.json", playerStartsWithAgent: false);
        ulong adjacentZeroClientAgent = w.AgentB + 0xE0;
        w.CorruptGlobalAgentsSlotAndAddContiguousChunk(adjacentZeroClientAgent, 0x12000000);

        var svc = new PlayerAgentService(w.Memory, w.Profile, Module, ModuleSize);
        // Assigning an agentless player when global agents slot doesn't hold db::AGENT pointers must succeed.
        var plan = svc.Plan(w.Player, w.AgentB);
        svc.Apply(plan, w.Allocate);

        var dir = new AgentDirectory(w.Memory, Module, ModuleSize, w.Profile.Agents, w.Profile.GlobalArrays);
        var freshPlayer = new PlayerRepository(w.Memory, w.Profile, Module).Reload(w.PlayerAddr)!;
        var all = dir.ReadAll([freshPlayer], w.Profile);
        Assert.Contains(all, a => a.Address == w.AgentB && a.DisplayName == "Eddie Bird");
        Assert.Contains(all, a => a.Address == adjacentZeroClientAgent && a.DisplayName == "Solo Agent" && a.ClientCount == 0);
    }

    [Fact]
    public void AgentDirectory_uses_cached_player_AgentAddress_without_reading_player_slot()
    {
        var w = new World("27.0.1+2494687-gamepass.json", playerStartsWithAgent: false);
        w.CorruptGlobalAgentsSlotAndAddContiguousChunk(w.AgentB + 0xE0, 0x12000000);
        var probe = new CountingReadMemory(w.Memory);
        var dir = new AgentDirectory(probe, Module, ModuleSize, w.Profile.Agents, w.Profile.GlobalArrays);
        var slot = PersonOwner.Of(w.Player, w.Profile).At(dir.PlayerAgentOffset);
        var cachedPlayer = new PlayerRecord
        {
            Address = w.Player.Address,
            VtableRva = w.Player.VtableRva,
            Id = w.Player.Id,
            CurrentAbility = w.Player.CurrentAbility,
            PotentialAbility = w.Player.PotentialAbility,
            HomeReputation = w.Player.HomeReputation,
            CurrentReputation = w.Player.CurrentReputation,
            WorldReputation = w.Player.WorldReputation,
            Height = w.Player.Height,
            RawAttributes = w.Player.RawAttributes,
            AttributeScale = w.Player.AttributeScale,
            Positions = w.Player.Positions,
            Personality = w.Player.Personality,
            AgentAddress = w.AgentB,
        };
        var all = dir.ReadAll([cachedPlayer], w.Profile);
        Assert.Contains(all, a => a.Address == w.AgentB);
        Assert.DoesNotContain(slot, probe.ReadAddresses);
    }

    sealed class CountingReadMemory(IProcessMemory inner) : IProcessMemory
    {
        public HashSet<ulong> ReadAddresses { get; } = [];
        public bool TryRead(ulong address, Span<byte> buffer) { ReadAddresses.Add(address); return inner.TryRead(address, buffer); }
        public bool TryWrite(ulong address, ReadOnlySpan<byte> data) => inner.TryWrite(address, data);
    }
}
