using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

public sealed record TaskGroup(string Title, string Hint, IReadOnlyList<AdminTaskRow> Rows)
{
    public bool HasHint => Hint.Length > 0;
}

/// <summary>The same task and Run/Stop control on the list and the detail page.</summary>
public sealed class AdminTaskRow : ObservableObject
{
    private DateTimeOffset _now;

    public AdminTaskRow(AdminTask task, DateTimeOffset now)
    {
        Task = task;
        _now = now;
    }

    public AdminTask Task { get; private set; }
    public string Key => Task.Key;
    public string Title => ServerActivityText.TaskName(Key, Task.Name.Length > 0 ? Task.Name : Key);

    public string Description => Key.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '-')
        ? AppText.ServerText($"web.admin.tasks.task.{Key.Replace('-', '_')}.description", null, Task.Description ?? "")
        : Task.Description ?? "";

    public bool Scheduled => !Task.ManualOnly;
    public bool Active => Task.State is "running" or "cancelling";
    public bool Idle => Task.State == "idle";
    private bool _busy;

    public bool CanRunOrStop => !_busy && (Idle || Task.IsRunning);

    internal void SetBusy(bool busy)
    {
        if (_busy != busy)
        {
            _busy = busy;
            OnPropertyChanged(nameof(CanRunOrStop));
        }
    }

    public string Action => AppText.Get(Task.State switch
    {
        "running" => "web.admin.tasks.row.stop",
        "cancelling" => "web.admin.tasks.row.stopping",
        _ => "web.admin.tasks.actions.runNow",
    });

    public string ActionGlyph => Active ? "\uE71A" : "\uE768";
    public double Progress => Math.Max(2, ServerActivityText.ClampPercent(Task.Progress));
    public string ProgressText => Task.State == "cancelling"
        ? AppText.Get("web.admin.tasks.progress.cancelling")
        : AppText.Get("web.admin.tasks.progress.running") + (Task.Progress > 0 ? "  " + ServerActivityText.TaskProgress(Task.Progress) : "");
    public bool HasStatus => Idle && Task.LastExecution is not null;
    public string Status => Task.LastExecution is { } last ? TaskWords.Status(last) : "";
    public bool Failed => Task.LastExecution is { } last && TaskWords.Failed(last);
    public bool Cancelled => Task.LastExecution is { Status: "cancelled" };
    public bool Overdue => Idle && Task.NextRunAt < _now;
    public string Schedule => Task.ManualOnly ? AppText.Get("web.admin.tasks.detail.manualOnly") : TaskWords.Schedule(Task.Triggers);

    public string Summary
    {
        get
        {
            string text = Task.Triggers.Count > 0 ? TaskWords.Schedule(Task.Triggers, brief: true) :
                AppText.Get(Task.ManualOnly ? "web.admin.tasks.row.manualOnly" : "web.admin.tasks.row.noSchedule");
            if (Task.LastExecution is { } last)
            {
                text += "  " + AppText.Get("web.admin.tasks.row.lastRunWithDuration",
                    ("time", last.CompletedAt is { } at ? AdminText.Ago(at, _now) : AdminText.None), ("duration", TaskWords.Duration(last.DurationMs)));
            }
            else if (Task.Triggers.Count == 0)
            {
                text += "  " + AppText.Get("web.admin.tasks.row.neverRun");
            }
            if (Task.NextRunAt is { } next && !Overdue)
            {
                var wait = next - _now;
                string relative = wait.TotalDays >= 1 ? AppText.Get("web.admin.tasks.nextRun.inDays", "days", wait.Days)
                    : wait.TotalHours >= 1 ? AppText.Get("web.admin.tasks.nextRun.inHours", "hours", wait.Hours)
                    : AppText.Get("web.admin.tasks.nextRun.inMinutes", "minutes", wait.Minutes);
                text += "  " + AppText.Get("web.admin.tasks.row.next", "next", relative);
            }
            return text;
        }
    }

    public TaskMetrics? Metrics { get; private set; }
    public bool HasMetrics => Metrics is not null;

    internal void Show(AdminTask task, DateTimeOffset now, TaskMetrics? metrics)
    {
        Task = task;
        _now = now;
        Metrics = metrics;
        OnPropertyChanged(string.Empty);
    }
}

/// <summary>Matches pages/AdminTasks.tsx, lib/taskTrigger.ts and TaskStatusBadge.</summary>
public static partial class TaskWords
{
    public static long? Milliseconds(string text, int unit)
    {
        if (unit is not (1000 or 60_000 or 3_600_000) ||
            !decimal.TryParse(text, NumberStyles.AllowDecimalPoint, AppText.Language.Culture, out decimal value)
            || value is <= 0 or > TaskTrigger.Maximum)
        {
            return null;
        }
        decimal ms = Math.Round(value * unit, MidpointRounding.AwayFromZero);
        return ms is >= 1 and <= TaskTrigger.Maximum ? (long)ms : null;
    }

    public static string ItemType(string? type) => type switch
    {
        "movie" => AppText.Get("web.search.typeMovie"),
        "series" => AppText.Get("web.search.typeSeries"),
        "season" => AppText.Get("web.search.typeSeason"),
        "episode" => AppText.Get("web.search.typeEpisode"),
        "ebook" => AppText.Get("web.search.typeEbook"),
        "audiobook" => AppText.Get("web.search.typeAudiobook"),
        "manga" => AppText.Get("web.search.typeManga"),
        "podcast" => AppText.Get("web.search.typePodcast"),
        null or "" => AppText.Get("web.admin.tasks.detail.itemFallback"),
        _ => type,
    };

    public static string At(DateTimeOffset? value) => value is { } instant ? DateText.DateTime(instant.LocalDateTime) : AdminText.None;

    public static string Duration(long ms) => ms switch
    {
        <= 0 => AppText.Get("web.admin.tasks.duration.underOneMs"),
        < 1000 => AppText.Get("web.admin.tasks.duration.milliseconds", "ms", ms),
        < 60_000 => AppText.Get("web.admin.tasks.duration.seconds", "seconds", ms / 1000),
        < 3_600_000 => AppText.Get("web.admin.tasks.duration.minutesSeconds", ("minutes", ms / 60_000), ("seconds", ms / 1000 % 60)),
        _ => AppText.Get("web.admin.tasks.duration.hoursMinutes", ("hours", ms / 3_600_000), ("minutes", ms / 60_000 % 60)),
    };

    public static bool Failed(TaskExecution execution) => execution.Status == "failed" ||
        execution is { Status: "completed", TaskKey: "contribute_markers", ResultData.Failed: > 0 };

    public static string Status(TaskExecution execution) => execution.Status switch
    {
        "failed" => AppText.Get("web.admin.common.taskStatus.failed"),
        "cancelled" => AppText.Get("web.admin.common.taskStatus.cancelled"),
        "completed" => AppText.Get(Failed(execution) ? "web.admin.common.taskStatus.completedWithErrors" : "web.admin.common.taskStatus.completed"),
        _ => execution.Status ?? AdminText.None,
    };

    public static string Details(TaskExecution execution)
    {
        var failed = execution.Steps?.Where(s => s.Status == "failed").Select(s => s.Name).ToArray();
        if (failed is { Length: > 0 })
        {
            return AppText.Get("web.admin.tasks.detail.history.failedSteps", "steps", string.Join(", ", failed));
        }
        return execution.StopReason == "max_runtime" && execution.MaxRuntimeMs is { } limit
            ? AppText.Get("web.admin.tasks.detail.maxRuntimeLabel") + " " + Duration(limit)
            : Failed(execution) ? AppText.Get("web.admin.common.taskStatus.failedDetails") : AdminText.None;
    }

    public static string Schedule(IReadOnlyList<TaskTrigger> triggers, bool brief = false) => triggers.Count == 0
        ? AppText.Get("web.admin.tasks.detail.noTriggers")
        : string.Join(brief ? ", " : "\n", triggers.Select(t => Trigger(t, brief)));

    public static string Day(int day) => AppText.Language.Culture.DateTimeFormat.GetDayName((DayOfWeek)Math.Clamp(day, 0, 6));

    private static string Trigger(TaskTrigger trigger, bool brief)
    {
        string when = trigger.Type switch
        {
            "daily" => AppText.Get("web.admin.tasks.triggerText.daily", "time", trigger.TimeOfDay),
            "weekly" => AppText.Get(brief ? "web.admin.tasks.triggerText.weeklyShort" : "web.admin.tasks.triggerText.weekly",
                ("day", Day(trigger.DayOfWeek ?? 0)), ("time", trigger.TimeOfDay)),
            "startup" => AppText.Get(brief ? "web.admin.tasks.triggerText.startupShort" : "web.admin.tasks.triggerText.startup"),
            "interval" => Every(trigger.IntervalMs ?? 0, brief),
            _ => trigger.Type,
        };
        return !brief && trigger.MaxRuntimeMs is > 0 and var ms
            ? when + " · " + AppText.Get("web.admin.tasks.detail.maxRuntimeLabel") + " " + Duration(ms)
            : when;
    }

    private static string Every(long ms, bool brief)
    {
        var (unit, scale) = ms switch
        {
            _ when ms % 86_400_000 == 0 => ("Days", 86_400_000),
            _ when ms % 3_600_000 == 0 => ("Hours", 3_600_000),
            _ when ms % 60_000 == 0 => ("Minutes", 60_000),
            _ when ms % 1000 == 0 => ("Seconds", 1000),
            _ => ("Milliseconds", 1),
        };
        return AppText.Get($"web.admin.tasks.triggerText.every{unit}{(brief ? "Short" : "")}",
            ("count", ms / scale), ("count_text", AdminText.Count(ms / scale)));
    }
}
