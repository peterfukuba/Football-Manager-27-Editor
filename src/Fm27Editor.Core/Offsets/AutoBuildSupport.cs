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
        Func<string, string?>? resolveLayout = null)
    {
        var effectiveResolver = resolveLayout
            ?? (Directory.Exists(offsetsDirectory) ? ProfileJsonResolver.DirectoryLayoutResolver(offsetsDirectory) : null);
        var discovery = NewBuildDiscoverer.Discover(memory, game, null, effectiveResolver, log);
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

    public static AutoUnlockResult UnlockProfileIfVerified(string profilePath, VerificationReceipt receipt)
    {
        string receiptPath = Path.ChangeExtension(profilePath, ".verify.json");
        if (!string.IsNullOrEmpty(receipt.ReceiptJson))
            File.WriteAllText(receiptPath, receipt.ReceiptJson);

        if (receipt.PendingCrashGate)
            return new(false, receiptPath, "Verification still requires a crash gate pass; keeping read-only mode.");

        var failed = receipt.Checks.Where(c => !c.Passed).ToList();
        if (!receipt.OverallPassed || failed.Count > 0)
        {
            string reason = failed.Count > 0
                ? string.Join("; ", failed.Select(f => $"{f.Name}: {f.Detail}"))
                : "Overall verification did not pass";
            return new(false, receiptPath, $"Kept read-only mode ({reason}).");
        }

        var node = (JsonNode.Parse(File.ReadAllText(profilePath), null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }) as JsonObject)
            ?? throw new FormatException("Profile JSON must be an object");
        node.Remove("readOnly");
        string temp = profilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, node.ToJsonString(JsonOptions) + Environment.NewLine);
        File.Move(temp, profilePath, overwrite: true);
        return new(true, receiptPath, "Verification passed and writes were unlocked for this build.");
    }

    public static (VerificationReceipt Receipt, AutoUnlockResult Unlock) VerifyAndMaybeUnlock(
        IProcessMemory memory,
        GameProcess game,
        OffsetProfile profile,
        string profilePath,
        bool runWrites,
        Func<string, string?>? resolveLayout = null)
    {
        string raw = File.ReadAllText(profilePath);
        string dir = Path.GetDirectoryName(profilePath) ?? AppContext.BaseDirectory;
        var resolver = resolveLayout ?? ProfileJsonResolver.DirectoryLayoutResolver(dir);
        var options = new VerifyOptions(
            RunWrites: runWrites,
            RunNegativeSelfTest: true,
            KeepMutationsClean: true,
            ProfileRawJson: raw);
        var receipt = BuildVerifier.Verify(memory, game, profile, options, resolver);
        var unlock = UnlockProfileIfVerified(profilePath, receipt);
        return (receipt, unlock);
    }

    static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }
}
