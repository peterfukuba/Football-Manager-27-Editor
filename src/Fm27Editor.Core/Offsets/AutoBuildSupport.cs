using System.Text.Json;
using System.Text.Json.Nodes;
using Fm27Editor.Core.Game;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Verification;

namespace Fm27Editor.Core.Offsets;

public sealed record AutoDiscoveryReport(DiscoveryResult Discovery, string SavedPath, int PassCount, int WarnCount, int ManualCount);

public sealed record AutoUnlockResult(bool Unlocked, string? ReceiptPath, string Summary);

/// <summary>
/// Supports discovering and safely verifying/unlocking offset profiles for new FM27 game patches at runtime.
/// Discovered profiles are always saved with <c>readOnly: true</c> and unlocked only after <see cref="BuildVerifier"/> passes.
/// </summary>
public static class AutoBuildSupport
{
    static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string ProfileFileName(string build, string layout)
    {
        if (layout is "macos" or "touch-macos")
            return Sanitize($"{build}.json");

        bool gamePass = build.EndsWith(" Game Pass", StringComparison.OrdinalIgnoreCase);
        string core = gamePass ? build[..^" Game Pass".Length].TrimEnd() : build.Trim();
        string suffix = gamePass ? "-gamepass" : "-steam";
        return Sanitize($"{core}{suffix}.json");
    }

    public static string SaveDiscoveredProfile(DiscoveryResult result, string offsetsDirectory)
    {
        Directory.CreateDirectory(offsetsDirectory);
        string path = Path.Combine(offsetsDirectory, ProfileFileName(result.Build, result.LayoutName));
        var node = (JsonNode.Parse(result.CompactJson, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }) as JsonObject)
            ?? throw new FormatException("Discovered profile JSON must be an object");
        node["readOnly"] = true;
        string content = node.ToJsonString(JsonOptions) + Environment.NewLine;
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, content);
        File.Move(temp, path, overwrite: true);
        return path;
    }

    public static AutoDiscoveryReport DiscoverAndSave(
        IProcessMemory memory,
        GameProcess game,
        string offsetsDirectory,
        Action<string>? log = null,
        Func<string, string?>? resolveLayout = null, CancellationToken ct = default)
    {
        var effectiveResolver = resolveLayout
            ?? (Directory.Exists(offsetsDirectory) ? ProfileJsonResolver.DirectoryLayoutResolver(offsetsDirectory) : null);
        var discovery = NewBuildDiscoverer.Discover(memory, game, null, effectiveResolver, log);
        ct.ThrowIfCancellationRequested();
        string savedPath = SaveDiscoveredProfile(discovery, offsetsDirectory);
        int pass = discovery.Items.Count(i => i.Status == DiscoveryStatus.Pass);
        int warn = discovery.Items.Count(i => i.Status == DiscoveryStatus.Warn);
        int manual = discovery.Items.Count(i => i.Status == DiscoveryStatus.Manual);
        return new(discovery, savedPath, pass, warn, manual);
    }

    /// <summary>Finds an on-disk profile JSON inside <paramref name="offsetsDirectory"/> matching the attached profile.</summary>
    public static string? FindSavedProfilePath(OffsetProfile profile, string offsetsDirectory)
    {
        if (!Directory.Exists(offsetsDirectory)) return null;
        foreach (var path in Directory.EnumerateFiles(offsetsDirectory, "*.json"))
        {
            if (path.EndsWith(".verify.json", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var loaded = OffsetProfile.LoadFile(path);
                if (string.Equals(loaded.Build, profile.Build, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(loaded.Variant ?? "", profile.Variant ?? "", StringComparison.OrdinalIgnoreCase))
                    return path;
            }
            catch { }
        }
        return null;
    }

    static readonly string[] RequiredChecks =
    [
        "groundTruth.players", "groundTruth.staff", "groundTruth.humans", "negativeSelfTest",
        "writes.playerScalarAudit", "writes.heapGate", "crashGate.prepare", "crashGate.verify",
        "release.groundTruthSupplied", "release.writesOrCrashVerify", "release.crashGateVerified",
    ];

    public static AutoUnlockResult UnlockProfileIfVerified(string profilePath, VerificationReceipt receipt,
        CancellationToken ct = default, string? expectedJson = null)
    {
        ct.ThrowIfCancellationRequested();
        string raw = File.ReadAllText(profilePath);
        var node = JsonNode.Parse(raw, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }) as JsonObject
            ?? throw new FormatException("Profile JSON must be an object");
        if ((expectedJson is not null && raw != expectedJson) || node["build"]?.GetValue<string>() != receipt.Build ||
            node["readOnly"]?.GetValue<bool>() != true)
            return new(false, null, "The profile changed. Reconnect before verifying.");
        string receiptPath = Path.ChangeExtension(profilePath, ".verify.json");
        var missing = RequiredChecks.Where(name => !receipt.Checks.Any(c => c.Passed && c.Name == name)).ToArray();
        if (receipt.PendingCrashGate || !receipt.OverallPassed || receipt.Checks.Any(c => !c.Passed) || missing.Length > 0)
            return new(false, null, "Verification incomplete. The profile remains read-only.");

        ct.ThrowIfCancellationRequested();
        File.WriteAllText(receiptPath, BuildVerifier.FormatReceiptJson(receipt));
        node.Remove("readOnly");
        string temp = profilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, node.ToJsonString(JsonOptions) + Environment.NewLine);
            ct.ThrowIfCancellationRequested();
            if (File.ReadAllText(profilePath) != raw)
                return new(false, null, "The profile changed. Reconnect before verifying.");
            File.Move(temp, profilePath, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return new(true, receiptPath, "Verification passed and writes were unlocked for this build.");
    }

    /// <summary>The dialog owns both steps. A reload must refer to the same process and the same read-only profile.</summary>
    public sealed class Verification(GameProcess game, OffsetProfile profile, string path, GroundTruthCounts counts) : IDisposable
    {
        readonly string raw = File.ReadAllText(path);
        readonly string state = Path.Combine(Path.GetTempPath(), $"fm27-crash-{Guid.NewGuid():N}.json");
        readonly Func<string, string?> resolve = ProfileJsonResolver.DirectoryLayoutResolver(Path.GetDirectoryName(path) ?? AppContext.BaseDirectory);
        VerificationReceipt? prepared;
        VerificationReceipt? completed;
        public bool AwaitingReload => prepared is not null;

        void CheckProfile()
        {
            if (!profile.ReadOnly || File.ReadAllText(path) != raw || OffsetProfile.Load(raw, resolve).ToJson() != profile.ToJson())
                throw new InvalidOperationException("The profile changed. Reconnect before verifying.");
        }

        public VerificationReceipt Run(IProcessMemory memory, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            CheckProfile();
            if (completed is { OverallPassed: true }) throw new InvalidOperationException("Verification already completed");
            if (counts.ExpectedPlayers is not > 0 || counts.ExpectedStaff is not > 0 || counts.ExpectedHumans is not > 0)
                throw new ArgumentException("Enter the player, staff and human manager counts from the game.");
            completed = null;
            if (prepared is null)
            {
                var options = new VerifyOptions(GroundTruth: counts, RunWrites: true, RunNegativeSelfTest: true,
                    CrashGateWritePath: state, ProfileRawJson: raw);
                var first = BuildVerifier.Verify(memory, game, profile, options, resolve, ct);
                ct.ThrowIfCancellationRequested();
                if (first.OverallPassed && first.PendingCrashGate) prepared = first;
                return first;
            }

            // The second pass is strictly read-only, even after loading a fresh save.
            var final = BuildVerifier.Verify(memory, game, profile, new VerifyOptions(GroundTruth: counts,
                ReleaseGate: true, CrashGateVerifyPath: state, ProfileRawJson: raw), resolve, ct);
            ct.ThrowIfCancellationRequested();
            var result = final with
            {
                Checks = [.. prepared.Checks.Where(c => c.Name.StartsWith("writes.", StringComparison.Ordinal)
                    || c.Name is "negativeSelfTest" or "crashGate.prepare"), .. final.Checks],
                HeapGate = prepared.HeapGate,
            };
            completed = result with { ReceiptJson = BuildVerifier.FormatReceiptJson(result) };
            return completed;
        }

        // Called on the dialog thread after the worker returns, so Cancel and committing the profile are ordered.
        public AutoUnlockResult Finish(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            CheckProfile();
            if (completed is null) return new(false, null, "Verification incomplete. The profile remains read-only.");
            return UnlockProfileIfVerified(path, completed, ct, raw);
        }

        public void Dispose() { if (File.Exists(state)) File.Delete(state); }
    }

    static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }
}
