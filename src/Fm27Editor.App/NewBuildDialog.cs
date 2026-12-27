using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Fm27Editor.Core.Game;
using Fm27Editor.Core.Memory;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Verification;

namespace Fm27Editor.App;

/// <summary>
/// In-app dialogs for discovering offsets on an unrecognized FM27 patch (always saved read-only)
/// and running <see cref="BuildVerifier"/> to unlock writes on a locally discovered profile.
/// </summary>
internal static class NewBuildDialog
{
    sealed record DiscoveryRow(string Status, string Key, string Value, string Detail);
    sealed record VerifyRow(string Status, string Check, string Detail);

    public static async Task<bool> ShowDiscoverNewBuildAsync(Window owner, string offsetsDirectory)
    {
        bool reconnect = false;
        using var cts = new CancellationTokenSource();

        var summary = new TextBlock
        {
            Text = Loc.S("Scan running FM27 memory for the new patch's offsets. Saved profiles always start in Read-Only mode until verified."),
            TextWrapping = TextWrapping.Wrap,
            Foreground = UiKit.TextSecondary,
        };
        var progress = new TextBlock
        {
            Text = Loc.S("Ready to scan."),
            Foreground = UiKit.TextMuted,
            TextWrapping = TextWrapping.Wrap,
        };

        var grid = ToolGrid.Create();
        grid.Columns.Add(ToolGrid.Text<DiscoveryRow>("Status", r => r.Status, 80, "Discovery status"));
        grid.Columns.Add(ToolGrid.StarText<DiscoveryRow>("Key", r => r.Key, 1.2, 180, "Profile key"));
        grid.Columns.Add(ToolGrid.Text<DiscoveryRow>("Value", r => r.Value, 120, "Resolved value"));
        grid.Columns.Add(ToolGrid.StarText<DiscoveryRow>("Detail", r => r.Detail, 1.5, 200, "Detail"));

        var scan = new Button { Content = Loc.S("Scan Now"), MinWidth = 100, Classes = { "accent" } };
        var connectReadOnly = new Button { Content = Loc.S("Connect (Read-Only)"), MinWidth = 140, IsVisible = false, Classes = { "accent" } };
        var cancel = new Button { Content = Loc.S("Cancel"), MinWidth = 80 };

        var bottom = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { scan, connectReadOnly, cancel },
        };

        var root = new DockPanel { Margin = new Thickness(14), LastChildFill = true };
        var top = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 10), Children = { summary, progress } };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        bottom.Margin = new Thickness(0, 10, 0, 0);
        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(UiKit.Card("Discovery Results", grid));

        var window = new Window
        {
            Title = Loc.S("Discover new build"),
            Width = 860,
            Height = 540,
            CanResize = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = UiKit.WindowBg,
            Foreground = UiKit.TextPrimary,
            FontSize = 13,
            Content = root,
        };

        bool scanning = false;
        scan.Click += async (_, _) =>
        {
            if (scanning) return;
            scanning = true;
            scan.IsEnabled = false;
            connectReadOnly.IsVisible = false;
            progress.Text = Loc.S("Scanning game binary (~30s)…");
            try
            {
                var report = await Task.Run(() =>
                {
                    cts.Token.ThrowIfCancellationRequested();
                    var moduleName = OperatingSystem.IsMacOS() ? "game_plugin" : GameProcess.DefaultModule;
                    var game = GameProcess.LocateAll(moduleName)[0];
                    using var mem = OperatingSystem.IsMacOS()
                        ? (IDisposable)MacMemory.Open(game.ProcessId, writable: false)
                        : new WindowsProcessMemory(game.ProcessId, writable: false);
                    var procMem = (IProcessMemory)mem;
                    return AutoBuildSupport.DiscoverAndSave(
                        procMem, game, offsetsDirectory,
                        msg => { cts.Token.ThrowIfCancellationRequested(); Dispatcher.UIThread.Post(() => progress.Text = msg); },
                        ct: cts.Token);
                }, cts.Token);

                grid.ItemsSource = report.Discovery.Items
                    .Select(i => new DiscoveryRow(i.Status.ToString().ToUpperInvariant(), i.Key, i.Value, i.Detail))
                    .ToArray();
                progress.Text = Loc.F("Saved {0} ({1} PASS, {2} WARN, {3} MANUAL) · Read-Only.",
                    Path.GetFileName(report.SavedPath), report.PassCount, report.WarnCount, report.ManualCount);
                connectReadOnly.IsVisible = true;
            }
            catch (OperationCanceledException)
            {
                progress.Text = Loc.S("Discovery cancelled.");
                scan.IsEnabled = true;
            }
            catch (Exception ex)
            {
                progress.Text = UserMessage.For(ex);
                scan.IsEnabled = true;
            }
            finally { scanning = false; }
        };

        connectReadOnly.Click += (_, _) =>
        {
            reconnect = true;
            window.Close();
        };
        cancel.Click += (_, _) =>
        {
            cts.Cancel();
            window.Close();
        };
        window.Closed += (_, _) => cts.Cancel();

        await window.ShowDialog(owner);
        return reconnect;
    }

    public static async Task<bool> ShowVerifyAndUnlockAsync(Window owner, GameSession session, string profilePath)
    {
        bool unlocked = false;
        using var cts = new CancellationTokenSource();

        AutoBuildSupport.Verification? verification = null;
        var warning = new TextBlock
        {
            Text = Loc.S("Use a throwaway save. The first step writes test data. Reload the original save without saving these changes, even after cancellation."),
            TextWrapping = TextWrapping.Wrap,
            Foreground = UiKit.Brush("#F59E0B"),
        };
        var progress = new TextBlock
        {
            Text = Path.GetFileName(profilePath),
            Foreground = UiKit.TextMuted,
            TextWrapping = TextWrapping.Wrap,
        };

        var grid = ToolGrid.Create();
        grid.Columns.Add(ToolGrid.Text<VerifyRow>("Result", r => r.Status, 80, "Verification result"));
        grid.Columns.Add(ToolGrid.StarText<VerifyRow>("Check", r => r.Check, 1.0, 180, "Verification check"));
        grid.Columns.Add(ToolGrid.StarText<VerifyRow>("Detail", r => r.Detail, 1.8, 240, "Verification detail"));

        var players = new TextBox { Width = 98 };
        var staff = new TextBox { Width = 98 };
        var humans = new TextBox { Width = 66 };
        var counts = new WrapPanel();
        foreach (var (label, input) in new[] { ("Players", players), ("Staff", staff), ("Human managers", humans) })
        {
            counts.Children.Add(new TextBlock { Text = Loc.S(label), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            input.Margin = new Thickness(0, 0, 12, 0);
            counts.Children.Add(input);
        }
        var runBtn = new Button { Content = Loc.S("Run checks"), MinWidth = 130, Classes = { "accent" } };
        var closeBtn = new Button { Content = Loc.S("Close"), MinWidth = 80 };

        var bottom = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { runBtn, closeBtn },
        };

        var root = new DockPanel { Margin = new Thickness(14), LastChildFill = true };
        var top = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 10), Children = { warning, counts, progress } };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        bottom.Margin = new Thickness(0, 10, 0, 0);
        root.Children.Add(top);
        root.Children.Add(bottom);
        root.Children.Add(UiKit.Card("Verification Gate", grid, fill: true));

        var window = new Window
        {
            Title = Loc.S("Verify & Unlock"),
            Width = 860,
            Height = 520,
            CanResize = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = UiKit.WindowBg,
            Foreground = UiKit.TextPrimary,
            FontSize = 13,
            Content = root,
        };

        bool running = false;
        runBtn.Click += async (_, _) =>
        {
            if (running || unlocked || cts.IsCancellationRequested) return;
            if (verification is null)
            {
                if (!int.TryParse(players.Text, out int np) || !int.TryParse(staff.Text, out int ns) ||
                    !int.TryParse(humans.Text, out int nh) || np <= 0 || ns <= 0 || nh <= 0)
                {
                    progress.Text = Loc.S("Enter the player, staff and human manager counts from the game.");
                    return;
                }
                if (!await UiKit.ConfirmAsync(window, Loc.S("Run write tests on this throwaway save?"))) return;
                try { verification = new(session.Game, session.Profile, profilePath, new(np, ns, ExpectedHumans: nh)); }
                catch (Exception ex) { progress.Text = UserMessage.For(ex); return; }
            }
            running = true;
            counts.IsEnabled = runBtn.IsEnabled = false;
            closeBtn.Content = Loc.S("Cancel");
            progress.Text = Loc.S("Running verification checks…");
            try
            {
                var check = verification;
                var receipt = await Task.Run(() =>
                {
                    cts.Token.ThrowIfCancellationRequested();
                    bool write = !check.AwaitingReload;
                    using var mem = OperatingSystem.IsMacOS()
                        ? (IDisposable)MacMemory.Open(session.Game.ProcessId, writable: write)
                        : new WindowsProcessMemory(session.Game.ProcessId, writable: write);
                    return check.Run((IProcessMemory)mem, cts.Token);
                }, cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                grid.ItemsSource = receipt.Checks.Select(c => new VerifyRow(c.Passed ? "PASS" : "FAIL", c.Name, c.Detail)).ToArray();
                if (!receipt.OverallPassed)
                {
                    progress.Text = Loc.S("Verification incomplete. The profile remains read-only.");
                    if (!check.AwaitingReload)
                    {
                        verification = null;
                        check.Dispose();
                        counts.IsEnabled = true;
                    }
                }
                else if (receipt.PendingCrashGate)
                {
                    progress.Text = Loc.S("In FM press Continue, then Load Game without saving. Return here to verify the reload.");
                    runBtn.Content = Loc.S("Verify reload & unlock");
                }
                else
                {
                    var result = check.Finish(cts.Token);
                    unlocked = result.Unlocked;
                    progress.Text = Loc.S(result.Summary);
                }
            }
            catch (OperationCanceledException) { progress.Text = Loc.S("Verification cancelled."); }
            catch (Exception ex) { progress.Text = UserMessage.For(ex); }
            finally
            {
                running = false;
                runBtn.IsEnabled = !unlocked && !cts.IsCancellationRequested;
                closeBtn.IsEnabled = true;
                closeBtn.Content = Loc.S(unlocked ? "Done" : "Close");
                if (cts.IsCancellationRequested) progress.Text = Loc.S("Verification cancelled.");
            }
        };
        closeBtn.Click += (_, _) => window.Close();
        window.Closing += (_, e) =>
        {
            if (!running) return;
            e.Cancel = true;
            cts.Cancel();
            closeBtn.IsEnabled = false;
            progress.Text = Loc.S("Stopping after the current check…");
        };

        try { await window.ShowDialog(owner); }
        finally { verification?.Dispose(); }
        return unlocked;
    }
}
