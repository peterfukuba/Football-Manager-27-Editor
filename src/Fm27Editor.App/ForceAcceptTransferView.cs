using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Fm27Editor.Core.Game;
using Fm27Editor.Core.Presets;

namespace Fm27Editor.App;

/// <summary>Formatting and managed-club display helpers for the Force Accept Transfer hook card.</summary>
internal static class ForceAcceptTransferFormat
{
    public static string ActionLabel(ForceTransferOffersState? state) =>
        Loc.S(state?.Enabled == true ? "Turn off" : "Turn on");

    public static string StateSummary(ForceTransferOffersState? state, IReadOnlyList<(int Id, string Name)> clubs)
    {
        if (state is null)
        {
            return clubs.Count == 0
                ? Loc.S("Not installed · no managed club found")
                : Loc.F("Not installed · managed clubs: {0}", string.Join(", ", clubs.Select(c => $"{c.Name} ({c.Id})")));
        }

        var nameMap = clubs.ToDictionary(c => c.Id, c => c.Name);
        string clubLabel = state.ClubIds.Count == 0
            ? Loc.S("none")
            : string.Join(", ", state.ClubIds.Select(id => nameMap.TryGetValue(id, out var n) ? $"{n} ({id})" : $"club {id}"));
        return Loc.F("{0} · offers seen {1} · accepted {2} · clubs: {3}",
            Loc.S(state.Enabled ? "On" : "Off"), state.Calls, state.Forced, clubLabel);
    }
}

public sealed partial class MainWindow
{
    Control BuildForceAcceptTransferCard(GameSession session)
    {
        var hook = session.ForceTransferOffersHook;
        var data = backend.Data;
        var edits = backend.Edits;

        if (!hook.IsArchitectureSupported)
        {
            return UiKit.Card(
                "Force Accept Transfer",
                new TextBlock
                {
                    Text = Loc.S("This hook is verified only for x64 Windows game builds; it is disabled on this architecture."),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = UiKit.TextMuted,
                    Margin = new Thickness(10, 6),
                });
        }

        var stateText = new TextBlock
        {
            Text = Loc.S("Checking…"),
            Foreground = UiKit.TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var toggle = new Button { Content = Loc.S("Turn on"), IsEnabled = false, MinWidth = 86 };
        var refreshBtn = new Button { Content = Loc.S("Refresh") };
        var removeBtn = new Button { Content = Loc.S("Remove"), IsEnabled = false };
        ToolTip.SetTip(toggle, Loc.S("Clubs accept transfer offers made by the club you manage. Works while active without affecting offers made by AI clubs."));

        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { toggle, refreshBtn, removeBtn },
        };
        var row = UiKit.ActionRow(stateText, controls);
        var message = new TextBlock
        {
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap,
            Foreground = UiKit.Brush("#E06C75"),
        };
        var card = UiKit.Card("Force Accept Transfer", new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(10, 6),
            Children = { row, message },
        });

        ForceTransferOffersState? displayed = null;
        bool busy = false;

        bool CurrentSave() => data is not null && ReferenceEquals(backend.Data, data) &&
            ReferenceEquals(data.Session, session) && !backend.SaveChanged;

        IReadOnlyList<(int Id, string Name)> ReadManagedClubs()
        {
            if (session.Profile.Club?.Id is not { } idOff) return [];
            var result = new List<(int Id, string Name)>();
            var seen = new HashSet<int>();
            var managers = data?.HumanManagers ?? session.Staff.LoadAll().Where(s => s.Kind.Manager).ToArray();
            foreach (var staff in managers)
            {
                if (!staff.Kind.Manager || staff.ManagerAttributes is null || staff.Club is not { } club) continue;
                var raw = new byte[4];
                if (!session.Memory.TryRead(club.Address + (ulong)idOff, raw)) continue;
                int id = BitConverter.ToInt32(raw, 0);
                if (id is 0 or -1 || !seen.Add(id)) continue;
                result.Add((id, string.IsNullOrWhiteSpace(club.Name) ? $"club {id}" : club.Name));
            }
            return result;
        }

        void RenderState(ForceTransferOffersState? state, IReadOnlyList<(int Id, string Name)> clubs)
        {
            displayed = state;
            toggle.Content = ForceAcceptTransferFormat.ActionLabel(state);
            toggle.IsEnabled = session.CanWrite && CurrentSave();
            removeBtn.IsEnabled = state is not null && session.CanWrite && CurrentSave();
            stateText.Text = ForceAcceptTransferFormat.StateSummary(state, clubs);
        }

        async Task RefreshAsync()
        {
            if (busy || !CurrentSave()) return;
            busy = true;
            try
            {
                var (state, clubs) = await Task.Run(() => (hook.Read(), ReadManagedClubs()));
                if (CurrentSave()) RenderState(state, clubs);
            }
            catch (Exception ex)
            {
                toggle.IsEnabled = false;
                removeBtn.IsEnabled = false;
                message.Text = UserMessage.For(ex);
                message.IsVisible = true;
            }
            finally { busy = false; }
        }

        toggle.Click += async (_, _) =>
        {
            if (busy || !CurrentSave() || !session.CanWrite) return;
            bool enable = displayed?.Enabled != true;
            busy = true;
            toggle.IsEnabled = false;
            removeBtn.IsEnabled = false;
            message.IsVisible = false;
            try
            {
                var result = await Task.Run(() =>
                {
                    var clubs = ReadManagedClubs();
                    if (enable)
                    {
                        if (clubs.Count == 0)
                            throw new InvalidOperationException(Loc.S("No managed club found in the loaded save."));
                        ForceTransferOffersState? s = null;
                        edits.Execute("Hook", "Force Accept Transfer", "Configure",
                            () => s = hook.Configure(true, clubs.Select(c => c.Id)));
                        return (s, clubs);
                    }
                    else
                    {
                        var existing = hook.Read();
                        var ids = existing?.ClubIds ?? clubs.Select(c => c.Id).ToList();
                        ForceTransferOffersState? s = null;
                        if (existing is not null)
                            edits.Execute("Hook", "Force Accept Transfer", "Configure",
                                () => s = hook.Configure(false, ids));
                        return (s, clubs);
                    }
                });
                if (CurrentSave()) RenderState(result.s, result.clubs);
                status.Text = Loc.S(enable ? "Force Accept Transfer enabled." : "Force Accept Transfer turned off.");
            }
            catch (Exception ex)
            {
                message.Text = UserMessage.For(ex);
                message.IsVisible = true;
                if (CurrentSave()) toggle.IsEnabled = session.CanWrite;
            }
            finally { busy = false; }
        };

        removeBtn.Click += async (_, _) =>
        {
            if (busy || !CurrentSave() || !session.CanWrite) return;
            busy = true;
            toggle.IsEnabled = false;
            removeBtn.IsEnabled = false;
            message.IsVisible = false;
            try
            {
                var clubs = await Task.Run(() =>
                {
                    edits.Execute("Hook", "Force Accept Transfer", "Remove", hook.Uninstall);
                    return ReadManagedClubs();
                });
                if (CurrentSave()) RenderState(null, clubs);
                status.Text = Loc.S("Force Accept Transfer removed.");
            }
            catch (Exception ex)
            {
                message.Text = UserMessage.For(ex);
                message.IsVisible = true;
            }
            finally { busy = false; }
        };

        refreshBtn.Click += async (_, _) =>
        {
            message.IsVisible = false;
            await RefreshAsync();
        };

        card.AttachedToVisualTree += (_, _) => _ = RefreshAsync();
        return card;
    }
}
