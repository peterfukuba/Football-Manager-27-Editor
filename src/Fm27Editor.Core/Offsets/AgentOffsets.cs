using System.Text.Json;

namespace Fm27Editor.Core.Offsets;

/// <summary>
/// The game-wide agent array and <c>db::AGENT</c> layout (profile <c>agents</c>). Null on Windows uses the measured
/// x86-64 defaults (<c>GlobalArrays.AgentsBegin..AgentsEnd</c> and 0xE0-byte <c>db::AGENT</c> record).
/// </summary>
public sealed class AgentOffsets
{
    public uint? VtableRva { get; init; }
    public uint? ListRootRva { get; init; }
    public required int FirstName { get; init; }
    public required int LastName { get; init; }
    public required int CommonName { get; init; }
    public required int Nation { get; init; }
    public required int Personality { get; init; }
    public required int Relations { get; init; }
    public required int BirthDay { get; init; }
    public required int BirthYear { get; init; }
    public required int Clients { get; init; }
    public required int BaseNation { get; init; }
    public required int Patience { get; init; }
    public required int FeeDemands { get; init; }
    public required int WillingnessToTout { get; init; }
    public required int PlayerOwnership { get; init; }
    public required int UniqueId { get; init; }
    public int SnapshotSize { get; init; } = 0xE0;
    public required int PlayerAgent { get; init; }

    static int Hex(JsonElement e, string key) => e.GetProperty(key).GetString() is { } s && s.StartsWith("0x")
        ? Convert.ToInt32(s[2..], 16) : throw new FormatException($"agents.{key}: expected hex");

    static uint? OptUint(JsonElement e, string key) => e.TryGetProperty(key, out _) ? (uint)Hex(e, key) : null;

    internal static AgentOffsets Load(JsonElement e) => new()
    {
        VtableRva = OptUint(e, "vtable"),
        ListRootRva = OptUint(e, "listRootRva"),
        FirstName = Hex(e, "firstName"),
        LastName = Hex(e, "lastName"),
        CommonName = Hex(e, "commonName"),
        Nation = Hex(e, "nation"),
        Personality = Hex(e, "personality"),
        Relations = Hex(e, "relations"),
        BirthDay = Hex(e, "birthDay"),
        BirthYear = Hex(e, "birthYear"),
        Clients = Hex(e, "clients"),
        BaseNation = Hex(e, "baseNation"),
        Patience = Hex(e, "patience"),
        FeeDemands = Hex(e, "feeDemands"),
        WillingnessToTout = Hex(e, "willingnessToTout"),
        PlayerOwnership = Hex(e, "playerOwnership"),
        UniqueId = Hex(e, "uniqueId"),
        SnapshotSize = e.TryGetProperty("snapshotSize", out _) ? Hex(e, "snapshotSize") : 0xE0,
        PlayerAgent = Hex(e, "playerAgent"),
    };

    internal void Write(Utf8JsonWriter w)
    {
        void H(string k, long v) => w.WriteString(k, $"0x{v:X}");
        w.WriteStartObject("agents");
        if (VtableRva is { } vt) H("vtable", vt);
        if (ListRootRva is { } lr) H("listRootRva", lr);
        H("firstName", FirstName); H("lastName", LastName); H("commonName", CommonName);
        H("nation", Nation); H("personality", Personality); H("relations", Relations);
        H("birthDay", BirthDay); H("birthYear", BirthYear); H("clients", Clients); H("baseNation", BaseNation);
        H("patience", Patience); H("feeDemands", FeeDemands);
        H("willingnessToTout", WillingnessToTout); H("playerOwnership", PlayerOwnership);
        H("uniqueId", UniqueId); H("snapshotSize", SnapshotSize); H("playerAgent", PlayerAgent);
        w.WriteEndObject();
    }
}
