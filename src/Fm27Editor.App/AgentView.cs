using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Fm27Editor.Core.Agents;
using Fm27Editor.Core.Game;
using Fm27Editor.Core.History;
using Fm27Editor.Core.Nations;
using Fm27Editor.Core.Players;

namespace Fm27Editor.App;

internal sealed record AgentRow(AgentRecord Agent, string Name, int Clients, int Patience, int FeeDemands, int WillingnessToTout, int Id);

internal sealed class AgentDraft
{
    public Dictionary<AgentField, string> Fields { get; } = [];
    public string? DateOfBirth { get; set; }
    public ulong? NationAddress { get; set; }
    public ulong? BaseNationAddress { get; set; }
    public Dictionary<AgentNameSlot, ulong> NameEntries { get; } = [];
    public Dictionary<AgentNameSlot, string?> NameLabels { get; } = [];

    public bool HasChanges =>
        Fields.Count > 0 ||
        DateOfBirth is not null ||
        NationAddress is not null ||
        BaseNationAddress is not null ||
        NameEntries.Count > 0;
}

internal interface IAgentPanels
{
    Control Relationships(AgentRecord agent);
}

internal sealed class AgentScreen(IScreenHost host, IAgentPanels panels)
    : EntityScreen<AgentRecord, AgentRow, AgentDraft>(host, "agent", "Agents", "agents", "Search agent or ID...")
{
    static readonly AgentField[] Attributes =
        [AgentField.Patience, AgentField.FeeDemands, AgentField.WillingnessToTout, AgentField.PlayerOwnership];
    static readonly AgentField[] PersonalityFields =
    [
        AgentField.Adaptability, AgentField.Ambition, AgentField.Loyalty, AgentField.Pressure,
        AgentField.Professionalism, AgentField.Sportsmanship, AgentField.Temperament, AgentField.Controversy,
    ];
    readonly Dictionary<AgentNameSlot, IReadOnlyList<AgentNameEntry>> nameCache = [];
    string sectionKey = "Information";

    protected override void OnReconnected() => nameCache.Clear();

    protected override void ConfigureColumns(DataGrid grid)
    {
        grid.Columns.Add(new DataGridTextColumn { Header = Loc.S("Name"), Binding = new Binding(nameof(AgentRow.Name)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        foreach (var (title, property, width) in new[]
        {
            ("Clients", nameof(AgentRow.Clients), 78),
            ("Patience", nameof(AgentRow.Patience), 95),
            ("Fee Demands", nameof(AgentRow.FeeDemands), 105),
            ("Willingness to Tout", nameof(AgentRow.WillingnessToTout), 125),
            ("ID", nameof(AgentRow.Id), 105),
        })
        {
            var column = new DataGridTextColumn { Header = Loc.S(title), Binding = new Binding(property), Width = new DataGridLength(width) };
            column.CellStyleClasses.Add("numeric");
            grid.Columns.Add(column);
        }
    }

    static AgentRow Row(AgentRecord a) => new(a, a.DisplayName, a.ClientCount, a.Patience, a.FeeDemands, a.WillingnessToTout, a.UniqueId);
    protected override IReadOnlyList<AgentRow> LoadRows(GameSession session, LoadedGameData? data) =>
        (data?.Agents.Count > 0 ? data.Agents : session.ReadAgents(Host.Players()))
        .Select(Row)
        .OrderByDescending(x => x.Clients)
        .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
        .ToList();

    protected override bool Matches(AgentRow row, string q) =>
        Fold(row.Name).Contains(q, StringComparison.Ordinal) || row.Id.ToString(Inv).Contains(q, StringComparison.Ordinal);

    protected override AgentRecord RecordOf(AgentRow row) => row.Agent;
    protected override ulong AddressOf(AgentRecord a) => a.Address;
    protected override EntityTabIdentity IdentityOf(AgentRecord a) => EntityTabIdentity.Database(a.UniqueId);
    protected override string NameOf(AgentRecord a) => a.DisplayName;
    protected override Func<ulong, int, ChangeLabel?>? LabelsOf(AgentRecord a) => EntityChangeLabels.ForAgent(a.Address, Host.Backend.Session.Profile.Agents);
    protected override AgentDraft NewDraft() => new();
    protected override bool HasChanges(AgentRecord a, AgentDraft d) => d.HasChanges;
    protected override AgentRecord? Reload(AgentRecord a) => Host.Backend.Session.Agents.Read(a.Address);
    protected override AgentRow Refresh(AgentRow row, AgentRecord fresh) => Row(fresh);

    IReadOnlyList<AgentNameEntry> NameChoices(AgentNameSlot slot)
    {
        if (!nameCache.TryGetValue(slot, out var list))
        {
            var session = Host.Backend.Session;
            list = session.CollectAgentNameEntries(slot, Host.Players(), Host.Backend.Data?.Staff, Host.Backend.Data?.Agents);
            nameCache[slot] = list;
        }
        return list;
    }

    IReadOnlyList<NationRecord> NationChoices() =>
        Host.NationCatalogue.Count > 0 ? Host.NationCatalogue : Host.Backend.Session.Nations.LoadAll();

    protected override void BuildEditor(AgentRecord a, AgentDraft draft, Action changed)
    {
        var session = Host.Backend.Session;
        var nationList = NationChoices();
        var nationNames = new Dictionary<ulong, string>();
        foreach (var n in nationList)
            nationNames.TryAdd(n.Address, n.DisplayName);

        Control NationValue(bool isBase, ulong originalAddress, ulong? draftAddress, Action<ulong?> setDraft, string pickerTitle)
        {
            ulong currentAddr = draftAddress ?? originalAddress;
            string TextOf(ulong addr) => addr != 0 && nationNames.TryGetValue(addr, out string? name) && !string.IsNullOrEmpty(name) ? name : Loc.S("Unknown");

            var link = UiKit.MetaLinkButton(TextOf(currentAddr), highlight: currentAddr != 0);
            link.IsEnabled = currentAddr != 0;
            link.Click += async (_, _) => { if (currentAddr != 0) await Host.OpenNationAsync(currentAddr); };

            var changeBtn = new Button
            {
                Content = Loc.S("Change"),
                Padding = new Thickness(8, 2),
                MinHeight = 24,
                IsEnabled = session.CanWrite,
            };
            changeBtn.Click += async (_, _) =>
            {
                var choices = NationChoices();
                var picked = await PickerDialog.Show<NationRecord>(Host.Window, Loc.S(pickerTitle),
                    q => choices.Where(n => PickerSearch.Hit(q, n.DisplayName, n.ShortName)).Select(n => (n.DisplayName, n)).ToList());
                if (picked is null) return;
                setDraft(picked.Address == originalAddress ? null : picked.Address);
                currentAddr = picked.Address;
                link.Content = TextOf(currentAddr);
                link.IsEnabled = currentAddr != 0;
                changed();
            };

            return new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                HorizontalAlignment = HorizontalAlignment.Right,
                Children = { link, changeBtn },
            };
        }

        Control NameRow(AgentNameSlot slot, string? originalText, string pickerTitle, bool allowClear)
        {
            ulong originalEntry = session.Agents.ReadNameEntryAddress(a.Address, slot);
            string display = draft.NameLabels.TryGetValue(slot, out string? pending) ? (pending ?? Loc.S("None")) : (originalText is { Length: > 0 } s ? s : Loc.S("None"));
            var valueText = Label(display, draft.NameEntries.ContainsKey(slot) ? "#F8FAFC" : "#CBD5E1");
            valueText.Margin = new Thickness(0, 0, 4, 0);

            var changeBtn = new Button
            {
                Content = Loc.S("Change"),
                Padding = new Thickness(8, 2),
                MinHeight = 24,
                IsEnabled = session.CanWrite,
            };
            var clearBtn = allowClear ? new Button
            {
                Content = Loc.S("Clear"),
                Padding = new Thickness(8, 2),
                MinHeight = 24,
                IsEnabled = session.CanWrite && (draft.NameEntries.TryGetValue(slot, out ulong p) ? p != 0 : originalEntry != 0),
            } : null;

            void SyncUi(ulong nextEntry, string? nextLabel)
            {
                if (nextEntry == originalEntry)
                {
                    draft.NameEntries.Remove(slot);
                    draft.NameLabels.Remove(slot);
                }
                else
                {
                    draft.NameEntries[slot] = nextEntry;
                    draft.NameLabels[slot] = nextLabel;
                }
                valueText.Text = nextLabel is { Length: > 0 } ? nextLabel : Loc.S("None");
                valueText.Foreground = UiKit.Brush(draft.NameEntries.ContainsKey(slot) ? "#F8FAFC" : "#CBD5E1");
                if (clearBtn is not null) clearBtn.IsEnabled = session.CanWrite && nextEntry != 0;
                changed();
            }

            changeBtn.Click += async (_, _) =>
            {
                var entries = NameChoices(slot);
                var picked = await PickerDialog.Show<AgentNameEntry>(Host.Window, Loc.S(pickerTitle),
                    q => entries.Where(e => PickerSearch.Hit(q, e.Text)).Take(300).Select(e => (e.Text, e)).ToList());
                if (picked is null) return;
                SyncUi(picked.EntryAddress, picked.Text);
            };
            if (clearBtn is not null)
                clearBtn.Click += (_, _) => SyncUi(0, null);

            var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
            panel.Children.Add(valueText);
            panel.Children.Add(changeBtn);
            if (clearBtn is not null) panel.Children.Add(clearBtn);
            return panel;
        }

        string originalDob = DateSetting.Format(a.DateOfBirth);
        var dobBox = new TextBox
        {
            Text = draft.DateOfBirth ?? originalDob,
            Watermark = DateSetting.Hint,
            Width = 110,
            MinHeight = 24,
            Padding = new Thickness(5, 1),
            IsReadOnly = !session.CanWrite,
            HorizontalContentAlignment = HorizontalAlignment.Right,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        dobBox.TextChanged += (_, _) =>
        {
            string t = dobBox.Text ?? "";
            draft.DateOfBirth = t == originalDob ? null : t;
            changed();
        };

        var badges = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        badges.Children.Add(UiKit.MetaText($"ID {a.UniqueId.ToString(Inv)}"));
        badges.Children.Add(UiKit.MetaDot());
        badges.Children.Add(UiKit.MetaText(Loc.F("{0:N0} clients", a.ClientCount)));
        if (a.NationAddress != 0 && nationNames.TryGetValue(a.NationAddress, out string? badgeNation) && !string.IsNullOrEmpty(badgeNation))
        {
            badges.Children.Add(UiKit.MetaDot());
            var link = UiKit.MetaLinkButton(badgeNation);
            link.Click += async (_, _) => await Host.OpenNationAsync(a.NationAddress);
            badges.Children.Add(link);
        }
        HeaderHost.Content = UiKit.EntityBanner(a.DisplayName, badges, null, Host.Graphics.Image("person", a.UniqueId, 72));

        var info = CardRows("Information",
        [
            (Loc.S("ID"), Label(a.UniqueId.ToString(Inv), "#F1F5F9")),
            (Loc.S("First Name"), NameRow(AgentNameSlot.FirstName, a.FirstName, "Choose first name", allowClear: false)),
            (Loc.S("Last Name"), NameRow(AgentNameSlot.LastName, a.LastName, "Choose last name", allowClear: false)),
            (Loc.S("Common Name"), NameRow(AgentNameSlot.CommonName, a.CommonName, "Choose common name", allowClear: true)),
            (Loc.S("Date of Birth"), dobBox),
            (Loc.S("Nationality"), NationValue(false, a.NationAddress, draft.NationAddress, v => draft.NationAddress = v, "Choose nationality")),
            (Loc.S("Base Nation"), NationValue(true, a.BaseNationAddress, draft.BaseNationAddress, v => draft.BaseNationAddress = v, "Choose base nation")),
            (Loc.S("Clients"), Label(a.ClientCount.ToString(Inv), "#F1F5F9")),
        ]);

        Control Card(string title, AgentField[] fields) => CardRows(title, fields.Select(f =>
            (Loc.S(AgentDirectory.Label(f)), (Control)FieldBox(draft.Fields, f, a.Value(f).ToString(Inv), 84, changed))));

        var left = new StackPanel { Spacing = 8, Children = { info, Card("Agent Attributes", Attributes) } };
        var right = new StackPanel { Spacing = 8, Children = { Card("Personality", PersonalityFields) } };
        var information = TwoColumns(left, right);

        IReadOnlyList<PlayerRecord> ClientPlayers()
        {
            var profile = Host.Backend.Session.Profile;
            if (profile.Relations is not { } rel || a.ClientPersonAddresses.Count == 0) return [];
            var clientSet = a.ClientPersonAddresses.ToHashSet();
            return Host.Players()
                .Where(p => clientSet.Contains(PersonOwner.Of(p, profile).At(rel.PlayerPerson)))
                .ToList();
        }

        var clientsHost = new ContentControl();
        void EnsureClientsLoaded()
        {
            if (sectionKey == "Clients" && clientsHost.Content is null)
                clientsHost.Content = Host.BuildSquad(ClientPlayers);
        }

        var sections = new SectionHost.Section[]
        {
            new("Information", "Information", information),
            new("Clients", "Clients", clientsHost),
            new("Relationships", "Relationships", panels.Relationships(a)),
        };
        Editor.Children.Add(SectionHost.Build("agent", sections, sectionKey, key => { sectionKey = key; EnsureClientsLoaded(); }, RailHost, Host.Window));
        EnsureClientsLoaded();
    }

    protected override string? Validate(AgentRecord a, AgentDraft draft, out Func<int> write)
    {
        write = () => 0;
        DateOnly? parsedDob = null;
        if (draft.DateOfBirth is { } dobText)
        {
            if (!DateSetting.TryParse(dobText.Trim(), out var parsed) || parsed.Year is < 1901 or > 2299)
                return Loc.F("Date of Birth must be {0}", DateSetting.Hint);
            parsedDob = parsed;
        }

        var values = new Dictionary<AgentField, int>();
        foreach (var (field, text) in draft.Fields)
        {
            var (_, min, max) = AgentDirectory.Spec(field, Host.Backend.Session.Profile.Agents);
            if (!int.TryParse(text.Trim(), System.Globalization.NumberStyles.Integer, Inv, out int value) || value < min || value > max)
                return Loc.F("{0}: enter a whole number {1} to {2}", Loc.S(AgentDirectory.Label(field)), min, max);
            values[field] = value;
        }
        write = () =>
        {
            var session = Host.Backend.Session;
            var current = a;
            int changes = 0;
            void ReloadChecked()
            {
                current = session.Agents.Read(a.Address) ?? throw new StaleObjectException(Loc.S("The agent is no longer readable"));
                if (current.UniqueId != a.UniqueId || current.VtableRva != a.VtableRva)
                    throw new StaleObjectException(Loc.S("The agent changed while saving"));
            }
            foreach (var (slot, entryAddr) in draft.NameEntries)
            {
                session.SetAgentNameEntry(current, slot, entryAddr);
                changes++;
                ReloadChecked();
            }
            if (parsedDob is { } dob)
            {
                session.SetAgentDateOfBirth(current, dob);
                changes++;
                ReloadChecked();
            }
            if (draft.NationAddress is { } nationAddr)
            {
                session.SetAgentNationality(current, nationAddr);
                changes++;
                ReloadChecked();
            }
            if (draft.BaseNationAddress is { } baseNationAddr)
            {
                session.SetAgentBaseNation(current, baseNationAddr);
                changes++;
                ReloadChecked();
            }
            foreach (var (field, value) in values)
            {
                session.SetAgent(current, field, value);
                changes++;
                ReloadChecked();
            }
            return changes;
        };
        return null;
    }
}

public sealed partial class MainWindow : IAgentPanels
{
    internal AgentScreen AgentScreen => agentScreen;

    Control IAgentPanels.Relationships(AgentRecord a) =>
        RelationshipsPanel(backend.Session.Owner(a), () => agentScreen.Reopen());

    void OpenAgent(ulong address)
    {
        if (address == 0 || busy || backend.SaveChanged) return;
        try
        {
            var agent = backend.Session.Agents.Read(address);
            if (agent is null) { status.Text = Loc.S("Agent unavailable"); return; }
            openLinkedEntityInNewTab = true;
            agentScreen.Pick(agent);
        }
        catch (Exception ex) { status.Text = UserMessage.For(ex); }
    }
}
