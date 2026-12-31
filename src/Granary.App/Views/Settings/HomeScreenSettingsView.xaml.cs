using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Granary.App.Controls;
using Granary.Core.Api.Home;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Settings;

public sealed partial class HomeScreenSettingsView : UserControl
{
    private readonly HashSet<string> _selection = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Control> _focus = new(StringComparer.Ordinal);
    private ContentDialog? _dialog;
    private HomeSection? _drag;
    private bool _select;
    private bool _narrow;
    private bool _drawing;
    private int _visit;
    private string? _focusKey;
    private string? _lifted;

    public HomeScreenSettingsView()
    {
        ViewModel = App.Services.GetRequiredService<HomeScreenViewModel>();
        InitializeComponent();
    }

    public HomeScreenViewModel ViewModel { get; }
    public InfoBarSeverity Severity(bool error) => error ? InfoBarSeverity.Error : InfoBarSeverity.Success;
    private string PageLabel => ViewModel.Libraries.FirstOrDefault(l => l.Id == ViewModel.LibraryId)?.Name ?? Rows("pages.home");
    private string PageKind => ViewModel.LibraryId is null ? "home" : "library";

    private async void OnLoaded(object sender, RoutedEventArgs args)
    {
        ++_visit;
        Bindings.Update();
        ViewModel.PropertyChanged += Changed;
        await ViewModel.ActivateAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        ++_visit;
        ViewModel.PropertyChanged -= Changed;
        ViewModel.Deactivate();
        Clear();
        Bindings.StopTracking();
    }

    private void Clear()
    {
        _dialog?.Hide();
        _drag = null;
        _select = false;
        _selection.Clear();
        _lifted = _focusKey = null;
        _focus.Clear();
        Pages.Children.Clear();
        RowList.Children.Clear();
        Preferences.Children.Clear();
        Bulk.Children.Clear();
        Note.Text = "";
        Note.Visibility = ListCard.Visibility = PreferencesCard.Visibility = Bulk.Visibility = Retry.Visibility = Visibility.Collapsed;
        More.Flyout = null;
        Add.IsEnabled = false;
    }

    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ViewModel.Active) && !ViewModel.Active)
        {
            Clear();
        }
        if (args.PropertyName != nameof(ViewModel.Ready))
        {
            return;
        }
        Add.IsEnabled = ViewModel.CanAdd || (ViewModel.CanEdit && ViewModel.HasLive);
        if (ViewModel.Ready && _dialog is null)
        {
            Draw();
        }
    }

    private void OnWidth(object sender, SizeChangedEventArgs args)
    {
        bool narrow = args.NewSize.Width < 640;
        Grid.SetRow(Actions, narrow ? 1 : 0);
        Grid.SetColumn(Actions, narrow ? 0 : 1);
        Grid.SetColumnSpan(Actions, narrow ? 2 : 1);
        Grid.SetColumnSpan(Heading, narrow ? 2 : 1);
        if (_narrow != narrow)
        {
            _narrow = narrow;
            Draw();
        }
    }

    private void Draw()
    {
        if (_drawing || !ViewModel.Ready || _dialog is not null || !IsLoaded)
        {
            return;
        }
        _drawing = true;
        try
        {
            _focus.Clear();
            _selection.IntersectWith(ViewModel.Rows.Select(r => r.Id));
            _drag = null;
            DrawMenu();
            DrawPages();
            DrawSelection();
            RowList.Children.Clear();
            Retry.Visibility = Show(!ViewModel.CanEdit);
            ListCard.Visibility = Show(ViewModel.CanEdit);
            if (ViewModel.CanEdit)
            {
                AutomationProperties.SetName(RowList, Rows("page.listLabel", ("page", PageLabel)));
                if (ViewModel.Rows.Count == 0)
                {
                    var empty = Text(Rows("page.empty", ("page", PageLabel)), muted: true);
                    empty.Margin = new Thickness(18, 32, 18, 32);
                    empty.HorizontalAlignment = HorizontalAlignment.Center;
                    RowList.Children.Add(empty);
                }
                for (int index = 0; index < ViewModel.Rows.Count; index++)
                {
                    RowList.Children.Add(Row(ViewModel.Rows[index], index));
                }
            }
            DrawPreferences();
            if (_focusKey is { } key && _focus.TryGetValue(key, out var target))
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (target.IsLoaded && ViewModel.Ready && _dialog is null)
                    {
                        target.Focus(FocusState.Keyboard);
                        target.StartBringIntoView();
                    }
                });
            }
            _focusKey = null;
        }
        finally
        {
            _drawing = false;
        }
    }

    private void DrawPages()
    {
        Pages.Children.Clear();
        void PageButton(string? id, string name)
        {
            bool current = ViewModel.LibraryId == id;
            var button = ButtonFor(name, async () =>
            {
                if (!ViewModel.Ready || current)
                {
                    return;
                }
                _select = false;
                _selection.Clear();
                _lifted = null;
                _focusKey = "page:" + id;
                await ViewModel.OpenPageAsync(id);
            }, current ? "AdminSmallPrimaryButtonStyle" : "AdminGhostButtonStyle");
            if (id is null)
            {
                var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
                label.Children.Add(Icon("\uE80F"));
                label.Children.Add(Text(name, 13, bold: true));
                button.Content = label;
            }
            button.CornerRadius = new CornerRadius(20);
            AutomationProperties.SetName(button, name);
            _focus["page:" + id] = button;
            Pages.Children.Add(button);
        }
        if (ViewModel.Libraries.Count > 0)
        {
            PageButton(null, Rows("pages.home"));
            foreach (var library in ViewModel.Libraries)
            {
                PageButton(library.Id, library.Name);
            }
        }
        if (ViewModel.CanEdit)
        {
            var summary = Text(Rows("page.summaryProfile", ("row_count", ViewModel.Rows.Count),
                ("shown_count", ViewModel.Rows.Count(r => !r.Hidden))), muted: true);
            summary.Margin = new Thickness(8, 0, 0, 0);
            Pages.Children.Add(summary);
        }
        Note.Visibility = Show(ViewModel.LibraryId is not null);
        Note.Text = ViewModel.LibraryId is null ? "" : Rows("notes.libraryPage", ("library", PageLabel));
    }

    private void DrawMenu()
    {
        var menu = new MenuFlyout();
        Menu(menu, AppText.Get("web.catalog.page.select"), () =>
        {
            _select = !_select;
            _selection.Clear();
            _lifted = null;
            Draw();
            return Task.CompletedTask;
        }, ViewModel.CanEdit && ViewModel.Rows.Count > 0);
        Menu(menu, Settings("reloadRows"), ViewModel.RefreshAsync);
        menu.Items.Add(new MenuFlyoutSeparator());
        Menu(menu, Settings("export"), ExportAsync, ViewModel.CanTransfer);
        Menu(menu, Settings("import"), ImportAsync, ViewModel.CanTransfer);
        menu.Items.Add(new MenuFlyoutSeparator());
        Menu(menu, ViewModel.LibraryId is null ? Settings("resetHome") : Settings("resetLibrary", ("page", PageLabel)),
            ResetAsync, ViewModel.CanEdit, true);
        More.Flyout = menu;
    }

    private async void OnRetry(object sender, RoutedEventArgs args) => await ViewModel.RefreshAsync();
    private async void OnAdd(object sender, RoutedEventArgs args) => await PickAsync();
}
