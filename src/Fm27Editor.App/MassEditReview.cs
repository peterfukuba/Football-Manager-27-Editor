using Fm27Editor.Core.History;

namespace Fm27Editor.App;

internal sealed record MassApplyResult(int Written, Func<CancellationToken, Task<int>>? Undo = null, string? Error = null);

internal sealed partial class MassEditWindow
{
    /// <summary>Builds what each scope would change and opens the review tables; nothing is written until an Apply there.</summary>
    async Task ReviewAsync()
    {
        if (backend.State.Status != ConnectionStatus.Connected) { status.Text = Loc.S("Not connected"); return; }
        var session = backend.Session;
        var edits = backend.Edits;
        bool Current() => backend.State.Status == ConnectionStatus.Connected && !backend.SaveChanged
            && ReferenceEquals(backend.Session, session) && ReferenceEquals(backend.Edits, edits);
        apply.IsEnabled = false;
        try
        {
            // The form's values are copied here, on the window thread; building every plan (one read per
            // target per field) then runs in the background so the window stays responsive.
            SnapshotPlanInputs();
            List<MassPlan> plans;
            try
            {
                plans = await Task.Run(() => new[] { PlayerPlan(), CoachPlan(), ClubPlan(), NationPlan() }.Where(p => p.Rows.Count > 0).ToList());
            }
            finally { ClearPlanSnapshot(); }
            if (plans.Count == 0) { status.Text = Loc.S("Nothing would change"); return; }
            if (!Current()) throw new SaveChangedException();
            await new MassEditReviewWindow(plans, (chosen, progress, ct) =>
                WriteAsync(chosen, progress, ct, edits, Current)).ShowDialog(this);
        }
        catch (Exception ex) { status.Text = UserMessage.For(ex); }
        finally { MarkDirty(); }
    }

    /// <summary>Writes the ticked lines of the given tables as one history group, then reloads their screens.</summary>
    async Task<MassApplyResult> WriteAsync(IReadOnlyList<MassPlan> plans, IProgress<(int Done, int Total)>? progress,
        CancellationToken ct, IEditService edits, Func<bool> current)
    {
        if (!current()) throw new SaveChangedException();
        var memory = backend.Session.Memory;
        var journal = edits.Journal ?? throw new InvalidOperationException("Session history is unavailable");
        ChangeGroup? batch = null;
        string? error = null;
        int written = 0;
        int done = 0;
        int total = plans.Sum(p => p.Rows.Count(r => r.Include && r.CanApply));
        progress?.Report((0, total));
        string scopes = string.Join(", ", plans.Select(p => p.Scope));
        try
        {
            await Task.Run(() =>
            {
                edits.ExecuteUnrecorded(() =>
                {
                    if (!current()) throw new SaveChangedException();
                    using var scope = journal.BeginBatch("Mass edit", scopes, $"Mass edit: {scopes}", out batch);
                    foreach (var plan in plans)
                        foreach (var row in plan.Rows.Where(r => r.Include && r.CanApply))
                        {
                            ct.ThrowIfCancellationRequested();
                            written += row.Apply!();
                            row.Include = false;
                            done++;
                            if (done % 200 == 0) progress?.Report((done, total));
                        }
                });
            }, ct);
        }
        catch (OperationCanceledException) { /* what was written stays in the history group; the caller reports it */ }
        catch (Exception ex) { error = UserMessage.For(ex); }
        try { await ReloadAsync(); }
        catch (Exception ex) { error ??= UserMessage.For(ex); }
        return new(written, batch is { Entries.Count: > 0 } ? UndoAsync : null, error);

        async Task ReloadAsync()
        {
            if (!current()) return;
            cachedPlayers = null;
            cachedStaff = null;
            cachedClubs = null;
            cachedNations = null;
            foreach (var plan in plans)
                if (current()) await host.MassEditReloadAsync(plan.Scope);
            if (current()) searchData = Task.Run(LoadSearchData);
        }

        async Task<int> UndoAsync(CancellationToken token)
        {
            int restored = 0;
            await Task.Run(() => edits.ExecuteUnrecorded(() =>
            {
                token.ThrowIfCancellationRequested();
                if (!current()) throw new SaveChangedException();
                var result = journal.Undo(batch!, memory, token);
                if (result.Errors.Count > 0) throw new InvalidOperationException(result.Errors[0]);
                restored = result.Restored;
            }), token);
            await ReloadAsync();
            return restored;
        }
    }
}
