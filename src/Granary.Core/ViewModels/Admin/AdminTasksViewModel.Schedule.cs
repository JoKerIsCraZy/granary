using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

public sealed partial class AdminTasksViewModel
{
    private string? _version;
    private Versioned<TaskSchedule>? _candidate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Reading))]
    public partial bool Editing { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSubmit))]
    public partial bool NeedsReview { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCandidate))]
    public partial string Candidate { get; private set; } = "";

    public bool HasCandidate => Candidate.Length != 0;
    public bool Reading => !Editing;
    public bool CanSubmit => !NeedsReview;

    public IReadOnlyList<TaskTrigger> Draft { get; private set; } = [];

    public Task EditAsync() => Selected is { Scheduled: true } row && !Editing ? ExecuteAsync(async (actor, token) =>
    {
        var snapshot = await api.ScheduleAsync(actor, row.Key, token);
        if (Live(token))
        {
            _version = snapshot.Version;
            Draft = snapshot.Value.Triggers;
            Editing = true;
        }
    }) : Task.CompletedTask;

    public void CancelEdit()
    {
        _version = null;
        _candidate = null;
        Candidate = "";
        NeedsReview = false;
        Editing = false;
        Draft = [];
    }

    public Task SaveAsync(IReadOnlyList<TaskTrigger> triggers)
    {
        if (!Editing || NeedsReview || Selected is not { Scheduled: true } row || _version is not { } version ||
            triggers.Count > 32 || triggers.Any(trigger => !trigger.Valid))
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (actor, token) =>
        {
            Draft = triggers.ToArray();
            try
            {
                var saved = await api.SaveAsync(actor, row.Key, version, Draft, token);
                if (Live(token) && Editing && _version == version)
                {
                    row.Show(row.Task with { Triggers = saved.Triggers ?? Draft }, clock.GetUtcNow(), row.Metrics);
                    CancelEdit();
                    Message = AppText.Get("web.admin.tasks.hooks.tasks.scheduleSaved");
                }
            }
            catch (SiloApiException ex) when (ex.Status == 412 && Live(token) && Editing)
            {
                // Keep the edited rows in place. A refresh alone must never authorise replacing another admin's edit.
                NeedsReview = true;
                IsError = true;
                Message = AppText.Get("web.admin.tasks.hooks.tasks.scheduleChanged");
            }
        }, write: true);
    }

    public Task ReviewAsync() => NeedsReview && Selected is { } row ? ExecuteAsync(async (actor, token) =>
    {
        _candidate = null;
        Candidate = "";
        var current = await api.ScheduleAsync(actor, row.Key, token);
        if (Live(token) && NeedsReview)
        {
            _candidate = current;
            Candidate = TaskWords.Schedule(current.Value.Triggers);
        }
    }) : Task.CompletedTask;

    public void AcceptRevision()
    {
        if (!Busy && Current && NeedsReview && _candidate is { } reviewed)
        {
            _version = reviewed.Version;
            _candidate = null;
            Candidate = "";
            NeedsReview = false;
            Message = "";
        }
    }
}
