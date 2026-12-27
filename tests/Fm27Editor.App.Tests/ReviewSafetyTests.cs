using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Fm27Editor.Core.Clubs;
using Fm27Editor.Core.Players;
using Fm27Editor.Core.Settings;

namespace Fm27Editor.App.Tests;

public class ReviewSafetyTests
{
    [Fact]
    public void Every_known_vision_objective_has_a_Vietnamese_translation()
    {
        LanguageSetting.Set(AppLanguage.Vietnamese);
        try
        {
            foreach (var name in ClubVisionTypes.All.Values.Concat(ContractLabels.Terms.Values).Concat(RelationCatalog.All.Select(t => t.Name)))
                Assert.True(name != Loc.S(name), $"Missing Vietnamese: {name}");
            foreach (var value in Enum.GetValues<PlayingTime>())
            {
                string translated = ContractLabels.Of(value);
                LanguageSetting.Set(AppLanguage.English);
                string english = ContractLabels.Of(value);
                LanguageSetting.Set(AppLanguage.Vietnamese);
                Assert.True(english != translated, $"Missing Vietnamese: {english}");
            }
            Assert.NotEqual("Connect to the game to search nations.", Loc.S("Connect to the game to search nations."));
            Assert.Equal("Bảng Anh", Loc.S("Pound Sterling"));
            Assert.DoesNotContain("InvalidOperationException", UserMessage.For(new InvalidOperationException("unmapped internal detail")));
        }
        finally { LanguageSetting.Set(AppLanguage.English); }
    }

    [Fact]
    public void Large_term_amounts_cannot_overflow_the_move_now_restriction()
    {
        var terms = new TransferTerms(1_000_000_000, 12, 1_000_000_000, 1, 1_000_000_000, 1, 0, 0, 0, 0, 0, 0, false, 0);
        Assert.True(terms.RequiresScheduledTransfer);
        Assert.False((terms with { Instalments = 0, LeagueApps = 0, InternationalApps = 0, SellOn = 20 }).RequiresScheduledTransfer);
    }

    [Fact]
    public void Unrecorded_undo_path_refuses_a_changed_save()
    {
        var edits = new EditService(null!, null!) { Blocked = () => true };
        bool ran = false;
        Assert.Throws<SaveChangedException>(() => edits.ExecuteUnrecorded(() => ran = true));
        Assert.False(ran);
    }

    [Fact]
    public void Percentage_editor_shows_the_value_not_the_unused_parameter()
    {
        Assert.True(ContractLabels.TermHasValue(3));
        Assert.Null(ContractLabels.TermParameter(3));
        Assert.False(ContractTermRules.IsMoney(3));
    }

    [Fact]
    public void A_finished_mass_edit_keeps_the_review_open_for_undo()
    {
        AvaloniaTestThread.Run(() =>
        {
            var plan = new MassPlan("Nation", 1, [MassRow.Change("England", "Youth Rating", 100, 90, () => 1)]);
            int restored = 0;
            var window = new MassEditReviewWindow([plan], (_, _, _) =>
                Task.FromResult(new MassApplyResult(1, _ => Task.FromResult(++restored))));
            window.Show();
            try
            {
                var apply = window.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, Loc.S("Apply all")));
                apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(window.IsVisible);
                var undo = window.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, Loc.S("Undo")) && b.IsVisible);
                undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(1, restored);
                Assert.False(undo.IsVisible);
                Assert.False(apply.IsEnabled);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void Cancelled_mass_edit_can_undo_just_the_completed_rows()
    {
        AvaloniaTestThread.Run(() =>
        {
            int rating = 100;
            var plan = new MassPlan("Nation", 2, [
                MassRow.Change("England", "Youth Rating", 100, 90, () => { rating = 90; return 1; }),
                MassRow.Change("Spain", "Youth Rating", 120, 110, () => throw new InvalidOperationException()),
            ]);
            MassEditReviewWindow? window = null;
            void Click(string name) => window!.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, Loc.S(name)))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window = new MassEditReviewWindow([plan], (chosen, _, token) =>
            {
                var row = chosen.Single().Rows[0];
                int written = row.Apply!();
                row.Include = false;
                Click("Cancel");
                Assert.True(token.IsCancellationRequested);
                return Task.FromResult(new MassApplyResult(written, _ => { rating = 100; return Task.FromResult(1); }));
            });
            window.Show();
            try
            {
                Click("Apply all");
                Assert.Equal(90, rating);
                Assert.Equal(1, plan.Selected);
                Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), b => b.Text ==
                    Loc.F("Stopped. {0:N0} value(s) written, {1:N0} row(s) remaining. Continue in FM to see updates.", 1, 1));
                Click("Undo");
                Assert.Equal(100, rating);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void Changing_selection_cannot_start_a_second_mass_edit_while_writing()
    {
        var completion = new TaskCompletionSource<MassApplyResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        MassEditReviewWindow? window = null;
        int calls = 0;
        AvaloniaTestThread.Run(() =>
        {
            var plan = new MassPlan("Nation", 1, [MassRow.Change("England", "Youth Rating", 100, 90, () => 1)]);
            window = new MassEditReviewWindow([plan], (_, _, _) => { calls++; return completion.Task; });
            window.Show();
            var buttons = window.GetLogicalDescendants().OfType<Button>().ToArray();
            var apply = buttons.Single(b => Equals(b.Content, Loc.F("Apply {0}", Loc.S("Nation"))));
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1, calls);
            var confirm = window.GetLogicalDescendants().OfType<CheckBox>().First();
            confirm.IsChecked = true; // Previously Refresh re-enabled Apply here.
            Assert.False(apply.IsEnabled);
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); // Reentry guard must also protect programmatic events.
            Assert.Equal(1, calls);
        });
        completion.SetResult(new(1));
        AvaloniaTestThread.Run(() => window!.Close());
    }
}
