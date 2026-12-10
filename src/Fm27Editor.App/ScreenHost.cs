using Avalonia.Controls;
using Fm27Editor.Core.Nations;

namespace Fm27Editor.App;

/// <summary>The window as the entity screens see it.</summary>
public sealed partial class MainWindow : IScreenHost
{
    readonly List<IEntityScreen> screens = [];
    AwardScreen awardScreen = null!;
    CityScreen cityScreen = null!;
    RefereeScreen refereeScreen = null!;
    AgentScreen agentScreen = null!;
    StadiumScreen stadiumScreen = null!;
    NationScreen nationScreen = null!;
    CompetitionScreen competitionScreen = null!;

    /// <summary>Creates a screen, remembers it, and lets it add itself to the module row. Call in the order the modules should appear.</summary>
    T AddScreen<T>(Func<IScreenHost, T> create) where T : class, IEntityScreen, IRegisterable
    {
        var screen = create(this);
        screens.Add(screen);
        screen.Register();
        return screen;
    }

    internal static string Fold(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        bool allAscii = true, hasUpper = false;
        foreach (char c in s)
        {
            if (c > 0x7F) { allAscii = false; break; }
            if ((uint)(c - 'A') <= ('Z' - 'A')) hasUpper = true;
        }
        if (allAscii)
        {
            if (!hasUpper) return s;
            return string.Create(s.Length, s, static (dst, src) =>
            {
                for (int i = 0; i < src.Length; i++)
                {
                    char c = src[i];
                    dst[i] = (uint)(c - 'A') <= ('Z' - 'A') ? (char)(c | 0x20) : c;
                }
            });
        }
        var d = s.Normalize(System.Text.NormalizationForm.FormD);
        Span<char> buf = d.Length <= 256 ? stackalloc char[d.Length] : new char[d.Length];
        int len = 0;
        foreach (char c in d)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                buf[len++] = char.ToLowerInvariant(c);
        }
        return new string(buf[..len]);
    }

    EditorBackend IScreenHost.Backend => backend;
    bool IScreenHost.IsLoading => busy;
    GraphicsCatalog IScreenHost.Graphics => graphics;
    void IScreenHost.SetStatus(string text) => status.Text = text;
    void IScreenHost.SetUnsaved(bool dirty) => SetActiveTabDirty(dirty);

    void IScreenHost.AddModule(string title, Control root, object navItem)
    {
        AddModuleTab(title, root, navItem);
        modules.ItemsSource = (object[])[.. modules.ItemsSource!.Cast<object>(), navItem];
    }

    object? IScreenHost.SelectedNav => modules.SelectedItem;

    event EventHandler IScreenHost.NavChanged
    {
        add => modules.SelectionChanged += (s, _) => value(s, EventArgs.Empty);
        remove { }
    }

    bool IScreenHost.IsShowing(Control body) => ReferenceEquals(bodyHost.Content, body);
    void IScreenHost.OpenTab(string kind, EntityTabIdentity identity, EntityTabContent content) => OpenKindTab(kind, identity, content);
    void IScreenHost.SwitchModule(string title) => SwitchModule(title);

    IReadOnlyList<NationRecord> IScreenHost.NationCatalogue =>
        nationCatalogue ??= backend.Session.Nations.LoadAll().Where(n => n.DisplayName.Length > 0).OrderBy(n => n.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();

    Task IScreenHost.OpenNationAsync(ulong address) => OpenPlayerNationAsync(address);
    Task IScreenHost.OpenClubAsync(ulong address) => OpenPlayerClubAsync(address);
    void IScreenHost.OpenCity(ulong address)
    {
        if (backend.Session.Cities.Read(address) is { } city) { openLinkedEntityInNewTab = true; cityScreen.Pick(city); } else status.Text = Loc.S("City unavailable");
    }
    void IScreenHost.OpenStadium(ulong address)
    {
        if (backend.Session.Stadiums.Reload(address) is { } stadium) { openLinkedEntityInNewTab = true; stadiumScreen.Pick(stadium); } else status.Text = Loc.S("Stadium unavailable");
    }
    Avalonia.Controls.Window IScreenHost.Window => this;
    internal void ShowUiError(Exception error) => status.Text = UserMessage.For(error);
    void IScreenHost.OpenStaff(Fm27Editor.Core.Staff.StaffRecord staff) { openLinkedEntityInNewTab = true; OpenClubStaff(staff); }
    void IScreenHost.OpenAgent(ulong address) => OpenAgent(address);
    IReadOnlyList<Fm27Editor.Core.Players.PlayerRecord> IScreenHost.Players() => Players();
    IReadOnlyList<Fm27Editor.Core.Clubs.ClubEntry> IScreenHost.Clubs() => clubCache ??= backend.Session.LoadClubs(Players());
    Control IScreenHost.BuildKits(ulong owner, IReadOnlyList<Fm27Editor.Core.Clubs.ClubKitItem> items, Action changed) => BuildKitsControl(owner, items, changed);
    IReadOnlyDictionary<ulong, KitDraft>? IScreenHost.KitDraftOf(ulong owner) => kitDrafts.GetValueOrDefault(owner);
    void IScreenHost.ClearKitDraft(ulong owner) => kitDrafts.Remove(owner);
    Control IScreenHost.BuildSquad(Func<IReadOnlyList<Fm27Editor.Core.Players.PlayerRecord>> getSquad) => BuildSquadGridAndActions(getSquad, isNation: true, out _);

    /// <summary>The thing being edited, from the screen showing it.</summary>
    (string Kind, string Entity)? ScreenEditContext() => screens.Select(s => s.EditContext).FirstOrDefault(c => c is not null);
}
