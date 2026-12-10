using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Offsets;
using Fm27Editor.Core.Players;
using Fm27Editor.Core.Settings;

namespace Fm27Editor.App;

public sealed partial class MainWindow
{
    /// <summary>The Loan tab of a player on loan: the terms are editable and Recall/Buy options act on the active loan.</summary>
    Control LoanEditorPanel(PlayerRecord player, ActiveLoan loan, string borrowingClub)
    {
        var terms = loan.Terms;
        var session = backend.Session;
        var panel = new StackPanel { Spacing = 10, Margin = new Thickness(0, 6), MaxWidth = 880, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(new TextBlock
        {
            Text = Loc.F("Amounts in {0} ({1}), wages per week", CurrencySetting.Current.Code, CurrencySetting.Current.Symbol),
            Foreground = UiKit.TextMuted,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });
        var form = new UiKit.TwoColumnFormBuilder();
        var fields = new List<(TextBox Box, string Original)>();
        var save = new Button { IsVisible = false, Content = Loc.S("Save loan"), IsEnabled = false, Classes = { "accent" } };

        string Day(DateOnly? d) => DateSetting.Format(d);
        string Money(int v) => v < 0 ? "" : CurrencySetting.FormatEditable(v);

        CheckBox recallCheck = null!, cupCheck = null!;
        void UpdateDirty()
        {
            bool textChanged = fields.Any(f => (f.Box.Text ?? "") != f.Original);
            bool boolChanged = (recallCheck is not null && (recallCheck.IsChecked == true) != terms.CanBeRecalled)
                || (cupCheck is not null && (cupCheck.IsChecked == true) != terms.PlaysInCupMatches);
            save.IsEnabled = textChanged || boolChanged;
        }

        TextBox Field(string original, bool right, bool date = false, bool verifiedFee = false)
        {
            var box = date
                ? new DateBox { Text = original, Width = 140, HorizontalContentAlignment = HorizontalAlignment.Right }
                : new TextBox { Text = original, Width = 140, HorizontalContentAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            box.IsReadOnly = !(session.CanWrite || verifiedFee && session.CanEdit(VerifiedWrite.LoanPlayingMonthlyFee));
            box.TextChanged += (_, _) => UpdateDirty();
            fields.Add((box, original));
            return box;
        }

        form.AddRow(0, "Borrowing Club", new TextBox { Text = borrowingClub, Width = 196, IsReadOnly = true });
        var wage = Field(CurrencySetting.FormatEditable(terms.Wage), true);
        var started = Field(Day(terms.Started), false, date: true);
        var signed = Field(Day(terms.Signed), false, date: true);
        var expires = Field(Day(terms.Expires), false, date: true);
        recallCheck = new CheckBox { IsChecked = terms.CanBeRecalled, IsEnabled = session.CanWrite };
        cupCheck = new CheckBox { IsChecked = terms.PlaysInCupMatches, IsEnabled = session.CanWrite };
        recallCheck.IsCheckedChanged += (_, _) => UpdateDirty();
        cupCheck.IsCheckedChanged += (_, _) => UpdateDirty();
        form.AddRow(0, "Wages (per week)", wage);
        form.AddRow(0, "Started", started);
        form.AddRow(0, "Signed", signed);
        form.AddRow(0, "Expires", expires);
        form.AddRow(0, "Can be recalled", recallCheck);
        var price = Field(Money(terms.AgreedPrice), true);
        var buyBack = Field(Money(terms.BuyBackFee), true);
        var monthly = Field(Money(terms.MonthlyFee), true, verifiedFee: true);
        var unused = Field(Money(terms.UnusedMonthlyFee), true);
        var matchesAfter = Field(terms.PurchaseAfterMatches?.ToString(Inv) ?? "", true);
        form.AddRow(1, "Agreed Price", price);
        form.AddRow(1, "Buy Back Fee", buyBack);
        form.AddRow(1, "Monthly Fee", monthly);
        form.AddRow(1, "Unused Monthly Fee", unused);
        form.AddRow(1, "Buy after matches", matchesAfter);
        form.AddRow(1, "Plays in cup matches", cupCheck);
        panel.Children.Add(form.BuildCard("Loan Details"));

        bool Changed(TextBox box) => (box.Text ?? "") != fields.First(f => ReferenceEquals(f.Box, box)).Original;

        save.Click += (_, _) =>
        {
            try
            {
                DateOnly? Date(TextBox box, string label)
                {
                    if (!Changed(box)) return null;
                    if (!DateSetting.TryParse((box.Text ?? "").Trim(), out var d))
                        throw new FormatException(Loc.F("{0}: enter a date like {1}", label, DateSetting.Hint));
                    return d;
                }
                int? Amount(TextBox box, string label, bool none, long originalPounds)
                {
                    if (!Changed(box)) return null;
                    if (!CurrencySetting.TryParseDisplay(box.Text, out long pounds, originalPounds >= 0 ? originalPounds : null, allowNone: none)
                        || pounds > int.MaxValue || (!none && pounds < 0) || (none && pounds < -1))
                    {
                        throw new FormatException(string.IsNullOrWhiteSpace(box.Text) && !none
                            ? Loc.F("{0}: enter an amount", label)
                            : Loc.F("{0}: enter a whole number of 0 or more", label));
                    }
                    return (int)pounds;
                }

                int? purchaseMatches = null;
                bool clearMatches = false;
                if (Changed(matchesAfter))
                {
                    string mText = (matchesAfter.Text ?? "").Trim();
                    if (mText.Length == 0) clearMatches = true;
                    else if (int.TryParse(mText, NumberStyles.Integer, Inv, out int mv) && mv is >= 1 and <= 100)
                        purchaseMatches = mv;
                    else
                        throw new FormatException(Loc.S("Buy after matches: leave blank for none or enter 1 to 100"));
                }

                bool? nextRecall = (recallCheck.IsChecked == true) != terms.CanBeRecalled ? recallCheck.IsChecked == true : null;
                bool? nextCup = (cupCheck.IsChecked == true) != terms.PlaysInCupMatches ? cupCheck.IsChecked == true : null;

                var edit = new LoanTermsEdit(
                    Wage: Amount(wage, Loc.S("Wages"), false, terms.Wage),
                    Started: Date(started, Loc.S("Started")),
                    Expires: Date(expires, Loc.S("Expires")),
                    Signed: Date(signed, Loc.S("Signed")),
                    AgreedPrice: Amount(price, Loc.S("Agreed Buy Price"), true, terms.AgreedPrice),
                    BuyBackFee: Amount(buyBack, Loc.S("Buy-Back Fee"), true, terms.BuyBackFee),
                    MonthlyFee: Amount(monthly, Loc.S("Monthly Fee"), true, terms.MonthlyFee),
                    UnusedMonthlyFee: Amount(unused, Loc.S("Unused Monthly Fee"), true, terms.UnusedMonthlyFee),
                    CanBeRecalled: nextRecall,
                    PlaysInCupMatches: nextCup,
                    PurchaseAfterMatches: purchaseMatches,
                    ClearPurchaseAfterMatches: clearMatches);
                backend.Edits.Execute("Player", player.DisplayName, "Loan", () => backend.Session.SetLoanTerms(loan, edit));
                status.Text = Loc.F("Saved {0}'s loan. Continue in FM to see updates.", player.DisplayName);
                RenderEditor();
            }
            catch (Exception ex) { status.Text = UserMessage.For(ex); }
        };

        string parent = backend.Session.TransferDeals.TeamName(loan.ParentTeam) ?? Loc.S("contract club");
        var recall = new Button { Content = Loc.F("Recall to {0}", parent), IsEnabled = session.CanWrite };
        recall.Click += (_, _) =>
        {
            try
            {
                backend.Edits.Execute("Player", player.DisplayName, "Loan: Recall", () => backend.Session.RecallLoan(player));
                clubCache = null;
                selected = backend.Players.Reload(player.Address);
                if (selected is not null) { selected.GameDate = backend.GameDate; ReplaceRow(selected); }
                status.Text = Loc.F("Recalled {0} to {1}. Continue in FM to see updates.", player.DisplayName, parent);
                RenderEditor();
            }
            catch (Exception ex) { status.Text = UserMessage.For(ex); }
        };

        var buyNowBtn = new Button
        {
            Content = Loc.S("Exercise buy option now"),
            IsEnabled = session.CanWrite && session.CanExerciseLoanBuyOption,
        };

        var scheduleBuyBtn = new Button
        {
            Content = Loc.S("Schedule buy at loan end"),
            IsEnabled = session.CanWrite && session.CanCreateFutureTransfer,
        };

        Button[] actionButtons = [save, recall, buyNowBtn, scheduleBuyBtn];
        buyNowBtn.Click += async (_, _) => await HandleLoanBuyNowAsync(player, loan, borrowingClub, actionButtons);
        scheduleBuyBtn.Click += async (_, _) => await HandleScheduleLoanBuyAsync(player, loan, borrowingClub, actionButtons);

        panel.Children.Add(new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            ItemSpacing = 8,
            LineSpacing = 6,
            Children = { save, recall, buyNowBtn, scheduleBuyBtn },
        });
        return panel;
    }

    async Task ExecuteLoanBuyAsync(Button[] buttons, PlayerRecord player, string statusSuccess, bool clearClubCache, Action<IReadOnlyList<ClubEntry>> run)
    {
        bool[] wasEnabled = Array.ConvertAll(buttons, b => b.IsEnabled);
        foreach (var b in buttons) b.IsEnabled = false;
        try
        {
            var cached = clubCache;
            var (clubs, fresh) = await Task.Run(() =>
            {
                var resolved = cached ?? backend.Data?.Clubs ?? backend.Session.LoadClubs(backend.Data?.Players ?? backend.Session.Players.LoadAll());
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        run(resolved);
                        break;
                    }
                    catch (StaleObjectException) when (attempt == 0)
                    {
                        // Re-plan once when game memory advances between Plan and Apply.
                    }
                }
                return (resolved, backend.Players.Reload(player.Address));
            });
            clubCache = clearClubCache ? null : clubs;
            if (fresh is not null) { fresh.GameDate = backend.GameDate; selected = fresh; ReplaceRow(fresh); }
            status.Text = statusSuccess;
            RenderEditor();
        }
        catch (Exception ex)
        {
            status.Text = UserMessage.For(ex);
            for (int i = 0; i < buttons.Length; i++) buttons[i].IsEnabled = wasEnabled[i];
        }
    }

    async Task HandleLoanBuyNowAsync(PlayerRecord player, ActiveLoan loan, string borrowingClub, Button[] buttons)
    {
        int defaultFee = loan.Terms.AgreedPrice >= 0 ? loan.Terms.AgreedPrice : 0;
        var feeBox = new TextBox { Text = CurrencySetting.FormatEditable(defaultFee), Width = 180, HorizontalContentAlignment = HorizontalAlignment.Right };
        int? confirmed = await PromptLoanBuyDialogAsync(
            Loc.F("Exercise buy option: {0}", player.DisplayName),
            Loc.F("Transfer {0} permanently to {1}.", player.DisplayName, borrowingClub),
            Loc.F("Fee ({0})", CurrencySetting.Current.Symbol), feeBox, null, null,
            loan.Terms.AgreedPrice >= 0 ? loan.Terms.AgreedPrice : null);
        if (confirmed is not { } fee) return;

        await ExecuteLoanBuyAsync(buttons, player,
            Loc.F("Completed permanent buy for {0}. Continue in FM to see updates.", player.DisplayName),
            clearClubCache: true,
            clubs =>
            {
                var plan = backend.Session.PlanLoanBuyOption(player, clubs, fee);
                backend.Edits.Execute("Player", player.DisplayName, "Loan: Exercise buy option", () => backend.Session.ApplyLoanBuyOption(plan));
            });
    }

    async Task HandleScheduleLoanBuyAsync(PlayerRecord player, ActiveLoan loan, string borrowingClub, Button[] buttons)
    {
        int defaultFee = loan.Terms.AgreedPrice >= 0 ? loan.Terms.AgreedPrice : 0;
        DateOnly defaultDate = loan.Terms.Expires ?? (backend.GameDate ?? new DateOnly(2026, 7, 1)).AddMonths(1);
        var feeBox = new TextBox { Text = CurrencySetting.FormatEditable(defaultFee), Width = 180, HorizontalContentAlignment = HorizontalAlignment.Right };
        var dateBox = new DateBox { Text = DateSetting.Format(defaultDate), Width = 180, HorizontalContentAlignment = HorizontalAlignment.Right };
        int? confirmed = await PromptLoanBuyDialogAsync(
            Loc.F("Schedule buy option: {0}", player.DisplayName),
            Loc.F("Schedule a future transfer for {0} to join {1} at loan end.", player.DisplayName, borrowingClub),
            Loc.F("Fee ({0})", CurrencySetting.Current.Symbol), feeBox, Loc.S("Transfer date"), dateBox,
            loan.Terms.AgreedPrice >= 0 ? loan.Terms.AgreedPrice : null);
        if (confirmed is not { } fee) return;

        if (!DateSetting.TryParse((dateBox.Text ?? "").Trim(), out var transferDate))
        {
            status.Text = Loc.F("{0}: enter a date like {1}", Loc.S("Transfer date"), DateSetting.Hint);
            return;
        }

        await ExecuteLoanBuyAsync(buttons, player,
            Loc.F("Scheduled buy transfer for {0}. Continue in FM to see updates.", player.DisplayName),
            clearClubCache: false,
            clubs =>
            {
                var buyerClub = clubs.FirstOrDefault(c => c.Teams.Any(t => t.Address == loan.BorrowingTeam));
                ulong buyingTeam = buyerClub?.FirstTeam?.Address ?? loan.BorrowingTeam;
                var plan = backend.Session.PlanScheduledLoanBuyOption(player, buyingTeam, fee, transferDate);
                backend.Edits.Execute("Player", player.DisplayName, "Loan: Schedule buy option", () => backend.Session.ApplyFutureTransfer(plan));
            });
    }

    async Task<int?> PromptLoanBuyDialogAsync(string title, string summary, string feeLabel, TextBox feeBox, string? dateLabel, TextBox? dateBox, long? originalFee = null)
    {
        int? result = null;
        var win = new Window
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush("#161B26"),
        };
        var err = new TextBlock { Foreground = Brush("#F87171"), FontSize = 12, IsVisible = false };
        var body = new StackPanel { Spacing = 10, Margin = new Thickness(16) };
        body.Children.Add(new TextBlock { Text = summary, Foreground = Brush("#CBD5E1"), FontSize = 12.5, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = feeLabel, Foreground = Brush("#94A3B8"), FontSize = 12 });
        body.Children.Add(feeBox);
        if (dateLabel is not null && dateBox is not null)
        {
            body.Children.Add(new TextBlock { Text = dateLabel, Foreground = Brush("#94A3B8"), FontSize = 12 });
            body.Children.Add(dateBox);
        }
        body.Children.Add(err);
        var confirmBtn = new Button { Content = Loc.S("Confirm"), Classes = { "accent" }, Padding = new Thickness(12, 5) };
        var cancelBtn = new Button { Content = Loc.S("Cancel"), Padding = new Thickness(12, 5) };
        confirmBtn.Click += (_, _) =>
        {
            if (CurrencySetting.TryParseDisplay(feeBox.Text, out long pounds, originalFee) && pounds is >= 0 and <= int.MaxValue)
            {
                result = (int)pounds;
                win.Close();
            }
            else
            {
                err.Text = Loc.F("{0}: enter a whole number of 0 or more", feeLabel);
                err.IsVisible = true;
            }
        };
        cancelBtn.Click += (_, _) => win.Close();
        body.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { cancelBtn, confirmBtn },
        });
        win.Content = body;
        await win.ShowDialog(this);
        return result;
    }
}
