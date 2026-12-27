using Fm27Editor.Core.Game;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Verification;

namespace Fm27Editor.Core.Tests;

public sealed class AutoBuildSupportTests : IDisposable
{
    readonly string tempDir = Path.Combine(Path.GetTempPath(), "fm27-autobuild-test-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Reconnecting_ignores_verification_receipts()
    {
        Directory.CreateDirectory(tempDir);
        File.WriteAllText(Path.Combine(tempDir, "patch.verify.json"), """{"verdict":"FAIL"}""");
        Assert.NotEmpty(GameSession.LoadProfiles(tempDir));
    }

    public void Dispose()
    {
        if (Directory.Exists(tempDir))
            Directory.Delete(tempDir, recursive: true);
    }

    [Fact]
    public void IsGamePassInstall_detects_store_xboxgames_and_custom_folder_with_manifest()
    {
        Assert.True(GameProcess.IsGamePassInstall(@"C:\Program Files\WindowsApps\SportsInteractive.FM27\fm.exe"));
        Assert.True(GameProcess.IsGamePassInstall(@"D:\XboxGames\Football Manager 27\Content\fm.exe"));
        Assert.False(GameProcess.IsGamePassInstall(@"D:\SteamLibrary\steamapps\common\Football Manager 27\fm.exe"));

        string custom = Path.Combine(tempDir, "Content");
        Directory.CreateDirectory(custom);
        string exe = Path.Combine(custom, "fm.exe");
        File.WriteAllText(exe, "");
        Assert.False(GameProcess.IsGamePassInstall(exe));

        File.WriteAllText(Path.Combine(custom, "MicrosoftGame.Config"), "<Game />");
        Assert.True(GameProcess.IsGamePassInstall(exe));
    }

    [Fact]
    public void ProfileFileName_formats_clean_names_per_platform()
    {
        Assert.Equal("27.2.0+2520000-gamepass.json", AutoBuildSupport.ProfileFileName("27.2.0+2520000 Game Pass", "windows"));
        Assert.Equal("27.2.0+2520000-steam.json", AutoBuildSupport.ProfileFileName("27.2.0+2520000", "windows"));
        Assert.Equal("27.2.0+2520000-mac.json", AutoBuildSupport.ProfileFileName("27.2.0+2520000-mac", "macos"));
    }

    [Fact]
    public void SaveDiscoveredProfile_enforces_readOnly_and_reloads_through_GameSession()
    {
        string srcJson = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "offsets", "27.1.1+2511875-gamepass.json"));
        var unlockedProfile = OffsetProfile.Load(srcJson);
        string nonReadOnlyCompact = srcJson.Replace("\"27.1.1\\u002B2511875 Game Pass\"", "\"27.9.9+9999999 Game Pass\"");
        var result = new DiscoveryResult("windows", "27.9.9+9999999 Game Pass", nonReadOnlyCompact, nonReadOnlyCompact, unlockedProfile, []);

        string savedPath = AutoBuildSupport.SaveDiscoveredProfile(result, tempDir);
        Assert.True(File.Exists(savedPath));
        string savedText = File.ReadAllText(savedPath);
        Assert.Contains("\"readOnly\": true", savedText);

        // Copy base layout so standalone LoadFile/LoadProfiles resolves "layouts/windows.json".
        string layoutDest = Path.Combine(tempDir, "layouts");
        Directory.CreateDirectory(layoutDest);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "offsets", "layouts", "windows.json"), Path.Combine(layoutDest, "windows.json"));

        var loaded = GameSession.LoadProfiles(tempDir).FirstOrDefault(p => p.Build == "27.9.9+9999999 Game Pass");
        Assert.NotNull(loaded);
        Assert.True(loaded!.ReadOnly);
    }

    [Fact]
    public void UnlockProfileIfVerified_unlocks_only_when_receipt_passed_without_pending_crash_gate()
    {
        Directory.CreateDirectory(tempDir);
        string layoutDest = Path.Combine(tempDir, "layouts");
        Directory.CreateDirectory(layoutDest);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "offsets", "layouts", "windows.json"), Path.Combine(layoutDest, "windows.json"));

        string profilePath = Path.Combine(tempDir, "27.9.9+9999999-gamepass.json");
        string srcJson = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "offsets", "27.1.1+2511875-gamepass.json"));
        var node = System.Text.Json.Nodes.JsonNode.Parse(srcJson)!.AsObject();
        node["readOnly"] = true;
        File.WriteAllText(profilePath, node.ToJsonString());

        var failed = new VerificationReceipt(false, false, "27.9.9+9999999 Game Pass", DateTimeOffset.UtcNow,
            [new GateCheckResult("writes", false, "write failed")], ReceiptJson: "{}");
        var r1 = AutoBuildSupport.UnlockProfileIfVerified(profilePath, failed);
        Assert.False(r1.Unlocked);
        Assert.True(OffsetProfile.LoadFile(profilePath).ReadOnly);

        var pending = new VerificationReceipt(true, true, "27.9.9+9999999 Game Pass", DateTimeOffset.UtcNow,
            [new GateCheckResult("crash-gate", true, "pending")], ReceiptJson: "{}");
        var r2 = AutoBuildSupport.UnlockProfileIfVerified(profilePath, pending);
        Assert.False(r2.Unlocked);
        Assert.True(OffsetProfile.LoadFile(profilePath).ReadOnly);

        var passed = new VerificationReceipt(true, false, "27.9.9+2520000 Game Pass", DateTimeOffset.UtcNow,
            [new GateCheckResult("rtti", true, "ok"), new GateCheckResult("writes", true, "ok")], ReceiptJson: "{\"verdict\":\"PASS\"}");
        Assert.False(AutoBuildSupport.UnlockProfileIfVerified(profilePath, passed).Unlocked);
        string build = OffsetProfile.LoadFile(profilePath).Build;
        Assert.False(AutoBuildSupport.UnlockProfileIfVerified(profilePath, passed with { Build = build }).Unlocked);
        var verified = passed with
        {
            Build = build,
            Checks = [
                new("groundTruth.players", true, ""), new("groundTruth.staff", true, ""), new("groundTruth.humans", true, ""),
                new("release.groundTruthSupplied", true, ""), new("release.writesOrCrashVerify", true, ""),
                new("release.crashGateVerified", true, ""), new("crashGate.verify", true, ""), new("crashGate.prepare", true, ""),
                new("writes.playerScalarAudit", true, ""), new("writes.heapGate", true, ""), new("negativeSelfTest", true, ""),
            ],
        };
        Assert.False(AutoBuildSupport.UnlockProfileIfVerified(profilePath, verified with { Build = "another build" }).Unlocked);
        foreach (var required in verified.Checks)
        {
            var incomplete = verified with { Checks = verified.Checks.Where(x => x != required).ToArray() };
            Assert.False(AutoBuildSupport.UnlockProfileIfVerified(profilePath, incomplete).Unlocked);
            Assert.True(OffsetProfile.LoadFile(profilePath).ReadOnly);
        }
        Assert.Throws<OperationCanceledException>(() =>
            AutoBuildSupport.UnlockProfileIfVerified(profilePath, verified, new CancellationToken(true)));
        Assert.True(OffsetProfile.LoadFile(profilePath).ReadOnly);
        var r3 = AutoBuildSupport.UnlockProfileIfVerified(profilePath, verified);
        Assert.True(r3.Unlocked);
        Assert.False(OffsetProfile.LoadFile(profilePath).ReadOnly);
        Assert.True(File.Exists(Path.ChangeExtension(profilePath, ".verify.json")));
    }
}
