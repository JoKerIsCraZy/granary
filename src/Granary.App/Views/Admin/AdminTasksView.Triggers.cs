using System.Globalization;
using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views.Admin;

/// <summary>The web's AdminTaskTriggerForm. Each row keeps the units and text entered until Save.</summary>
public sealed partial class AdminTasksView
{
    private static readonly string[] Kinds = ["interval", "daily", "weekly", "startup"];
    private static readonly int[] Units = [1000, 60_000, 3_600_000];

    private async void OnEdit(object sender, RoutedEventArgs e)
    {
        await ApplyAsync(ViewModel.EditAsync);
        if (_active && ViewModel.Editing)
        {
            TriggerRows.Children.Clear();
            foreach (var trigger in ViewModel.Draft)
            {
                AddTrigger(trigger);
            }
            ValidateDraft();
        }
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (TriggerRows.Children.Count < 32)
        {
            AddTrigger(new TaskTrigger("interval", 3_600_000));
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        ViewModel.CancelEdit();
        TriggerRows.Children.Clear();
    }

    private async void OnReview(object sender, RoutedEventArgs e) => await ApplyAsync(ViewModel.ReviewAsync);

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        ViewModel.AcceptRevision();
        ValidateDraft();
    }

    private TaskTrigger[] ReadDraft() => TriggerRows.Children.OfType<WrapPanel>().Select(panel => ((Func<TaskTrigger>)panel.Tag)()).ToArray();

    private void ValidateDraft()
    {
        Save.IsEnabled = ViewModel.CanSubmit && ReadDraft().All(t => t.Valid);
        Add.IsEnabled = TriggerRows.Children.Count < 32;
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        await ApplyAsync(() => ViewModel.SaveAsync(ReadDraft()));
        if (_active)
        {
            if (!ViewModel.Editing)
            {
                TriggerRows.Children.Clear();
            }
            ValidateDraft();
        }
    }

    private static long? Milliseconds(string text, int unit)
    {
        if (decimal.TryParse(text, NumberStyles.AllowDecimalPoint, AppText.Language.Culture, out var value) &&
            value > 0 && value <= TaskTrigger.Maximum)
        {
            return (long)Math.Round(value * unit, MidpointRounding.AwayFromZero);
        }
        return null;
    }

    private void AddTrigger(TaskTrigger trigger)
    {
        var panel = new WrapPanel();
        var kind = Choice(Kinds.Select(k => AppText.Get("web.admin.tasks.detail.triggerType." + k)), Array.IndexOf(Kinds, trigger.Type),
            "web.admin.tasks.detail.schedule");
        var days = Choice(Enumerable.Range(0, 7).Select(TaskWords.Day), trigger.DayOfWeek ?? 0, "web.admin.tasks.detail.triggerType.weekly");
        var time = Box(trigger.TimeOfDay ?? "00:00", "web.admin.tasks.detail.triggerType.daily");
        long ms = trigger.IntervalMs ?? 3_600_000;
        int index = ms % Units[2] == 0 ? 2 : ms % Units[1] == 0 ? 1 : 0;
        var interval = Box(Amount(ms, Units[index]), "web.admin.tasks.detail.triggerType.interval");
        var units = Choice(new[] { "seconds", "minutes", "hours" }.Select(u => AppText.Get("web.admin.tasks.detail.intervalUnit." + u)),
            index, "web.admin.tasks.detail.triggerType.interval");
        var limit = Box(trigger.MaxRuntimeMs is > 0 and var max ? Amount(max, 60_000) : "", "web.admin.tasks.detail.maxRuntimeLabel");
        limit.PlaceholderText = AppText.Get("web.admin.tasks.detail.maxRuntimeNone");
        var remove = new Button { Style = (Style)Resources["AdminRowIconButtonStyle"], Content = new FontIcon { Glyph = "\uE74D", FontSize = 14 } };
        AutomationProperties.SetName(remove, AppText.Get("web.catalog.rules.remove"));

        TaskTrigger Read()
        {
            string type = Kinds[Math.Max(0, kind.SelectedIndex)];
            return new TaskTrigger(type,
                type == "interval" ? Milliseconds(interval.Text, Units[Math.Max(0, units.SelectedIndex)]) : null,
                type == "weekly" ? days.SelectedIndex : null,
                type is "weekly" or "daily" ? time.Text : null,
                string.IsNullOrWhiteSpace(limit.Text) ? null : Milliseconds(limit.Text, 60_000) ?? -1);
        }
        void Update()
        {
            interval.Visibility = units.Visibility = kind.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            time.Visibility = kind.SelectedIndex is 1 or 2 ? Visibility.Visible : Visibility.Collapsed;
            days.Visibility = kind.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
            ValidateDraft();
        }

        panel.Tag = (Func<TaskTrigger>)Read;
        panel.Children.Add(kind);
        panel.Children.Add(interval);
        panel.Children.Add(units);
        panel.Children.Add(days);
        panel.Children.Add(time);
        panel.Children.Add(new TextBlock { Text = AppText.Get("web.admin.tasks.detail.maxRuntimeLabel") });
        panel.Children.Add(limit);
        panel.Children.Add(new TextBlock { Text = AppText.Get("web.admin.tasks.detail.maxRuntimeUnit") });
        panel.Children.Add(remove);
        TriggerRows.Children.Add(panel);
        remove.Click += (_, _) =>
        {
            TriggerRows.Children.Remove(panel);
            ValidateDraft();
        };
        kind.SelectionChanged += (_, _) => Update();
        units.SelectionChanged += (_, _) => ValidateDraft();
        interval.TextChanged += (_, _) => ValidateDraft();
        time.TextChanged += (_, _) => ValidateDraft();
        limit.TextChanged += (_, _) => ValidateDraft();
        Update();
    }

    private static string Amount(long ms, int unit) => ((decimal)ms / unit).ToString("0.#####", AppText.Language.Culture);

    private ComboBox Choice(IEnumerable<string> items, int selected, string key)
    {
        var box = new ComboBox { Style = (Style)Resources["AdminSelectStyle"], ItemsSource = items.ToArray(), SelectedIndex = selected, MinWidth = 132 };
        AutomationProperties.SetName(box, AppText.Get(key));
        return box;
    }

    private TextBox Box(string text, string key)
    {
        var box = new TextBox { Style = (Style)Resources["AdminTextBoxStyle"], Text = text, Width = 96 };
        AutomationProperties.SetName(box, AppText.Get(key));
        return box;
    }
}
