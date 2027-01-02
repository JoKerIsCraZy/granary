using System.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Navigation;
using Granary.Core.Reader;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Granary.Core.ViewModels.Reader;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Windows.Storage.Pickers;
using Windows.System;

namespace Granary.App.Views;

/// <summary>Silo's two reader toolbars, reading surface and four-tab inspector. The page owns every native renderer.</summary>
public sealed partial class ReaderPage : Page, IArrivalFocus
{
    private readonly INavigationService _navigation = App.Services.GetRequiredService<INavigationService>();
    private readonly ReaderViewModel _vm = App.Services.GetRequiredService<ReaderViewModel>();
    private readonly ServerActivityViewModel _activity = App.Services.GetRequiredService<ServerActivityViewModel>();
    private string _id = "";
    private int _visit;
    private bool _active;
    private bool _setting;
    private bool _working;
    private bool _panelOpen = true;
    private CancellationTokenSource? _render;
    private int _chapter;
    private int _displayedPage;
    private int _requestedPage;
    private int _pages;

    public ReaderPage()
    {
        InitializeComponent();
        Loaded += Arrived;
        Unloaded += Departed;
    }

    public ReaderViewModel ViewModel => _vm;
    public FlowDirection ReadingDirection(bool rtl) => rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    Control? IArrivalFocus.ArrivalFocus => Leave;
    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    private static string T(string key) => AppText.Get($"web.reader.{key}");

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _id = e.Parameter as string ?? "";
        if (IsLoaded)
        {
            Start();
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        End();
        base.OnNavigatedFrom(e);
    }

    private void Arrived(object sender, RoutedEventArgs e) => Start();
    private void Departed(object sender, RoutedEventArgs e) => End();

    private void Start()
    {
        if (_active)
        {
            return;
        }
        _active = true;
        _vm.PropertyChanged += Changed;
        _activity.PropertyChanged += ActivityChanged;
        KeepTopBarClear();
        _ = OpenAsync(_id);
    }

    private void End()
    {
        if (!_active)
        {
            return;
        }
        _active = false;
        ++_visit;
        _working = false;
        _vm.PropertyChanged -= Changed;
        _activity.PropertyChanged -= ActivityChanged;
        StopContent();
        _ = _vm.CloseAsync();
    }

    private void ActivityChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ServerActivityViewModel.IsVisible))
        {
            KeepTopBarClear();
        }
    }

    // The administrator's activity indicator floats over the page's top right corner (MainWindow.Activity.cs): while it shows,
    // the bar ends where its room begins, or "File" lies under it.
    private void KeepTopBarClear()
    {
        double edge = TopBar.Padding.Left;
        double inset = _activity.IsVisible ? ActivityIndicatorPlace.InsetFor(ActualWidth, ActualWidth - edge) : 0;
        TopBar.Padding = new Thickness(edge, 0, edge + inset, 0);
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ReaderViewModel.Warning):
                Warn(_vm.Warning);
                break;
            case nameof(ReaderViewModel.Book) when _vm.Book is null:
                StopContent();
                break;
            case nameof(ReaderViewModel.Error) when _vm.Error.Length > 0:
                Failed(_vm.Error);
                break;
            case nameof(ReaderViewModel.Progress):
                ShowProgress();
                break;
            case nameof(ReaderViewModel.Settings):
                ApplySettings();
                break;
            case nameof(ReaderViewModel.Notes):
                SendMarks();
                if (_tab == NotesTab)
                {
                    DrawPanel();
                }
                break;
        }
    }

    private void StopContent()
    {
        _render?.Cancel();
        _render?.Dispose();
        _render = null;
        _dialog?.Hide();
        _dialog = null;
        _query = "";
        CancelSearch();
        StopAudio();
        ReleaseDisplay();
        CloseText();
        ClosePictures();
        _pageNumber = null;
        PanelBody.Children.Clear();
        Files.Items.Clear();
        Files.Visibility = Visibility.Collapsed;
        Advance.Visibility = Visibility.Collapsed;
        Band.Visibility = Visibility.Collapsed;
        Highlight.Visibility = Visibility.Collapsed;
        FileFormat.Text = Upcoming.Text = Percent.Text = TopPercent.Text = "";
        PanelToggle.IsEnabled = Ruler.IsEnabled = Highlight.IsEnabled = Bookmark.IsEnabled = false;
        Previous.IsEnabled = Next.IsEnabled = SaveFile.IsEnabled = Scrub.IsEnabled = false;
        _selection = null;
        _displayedPage = _requestedPage = _pages = _chapter = 0;
    }

    private async Task OpenAsync(string id, string? fileId = null, bool switching = false)
    {
        if (_working || !_active)
        {
            return;
        }
        int visit = ++_visit;
        _working = true;
        Files.IsEnabled = Advance.IsEnabled = false;
        try
        {
            StopContent();
            Notice.IsOpen = false;
            StatusStack.Visibility = Visibility.Visible;
            Spinner.IsActive = true;
            Retry.Visibility = Visibility.Collapsed;
            Message.Text = T("loading");
            if (switching && fileId is not null)
            {
                await _vm.SwitchFileAsync(fileId);
            }
            else
            {
                _id = id;
                await _vm.OpenAsync(id, fileId);
            }
            if (!_active || visit != _visit)
            {
                return;
            }

            FillFiles(fileId);
            if (!_vm.Ready || _vm.Book is not { } book)
            {
                Failed(_vm.Error);
                return;
            }
            _render = new CancellationTokenSource();
            var ct = _render.Token;
            FileFormat.Text = (_vm.File?.Format ?? book.Format).ToUpperInvariant();
            bool comic = book.Format is "cbz" or "cbr";
            Ruler.Visibility = Show(!comic);
            _panelOpen = !comic && ActualWidth >= 1024;
            _tab = ContentsTab;
            Adapt();
            ApplySettings();
            ShowProgress();
            if (book.IsText)
            {
                await StartTextAsync(book, ct);
            }
            else
            {
                await StartPicturesAsync(book, ct);
            }
            if (!ct.IsCancellationRequested && ReferenceEquals(book, _vm.Book))
            {
                DrawPanel();
            }
        }
        catch (Exception) when (visit != _visit || !_active)
        {
            // Navigation cancelled an outstanding native load.
        }
        catch (Exception)
        {
            Failed(T("error.openFailed"));
        }
        finally
        {
            if (visit == _visit)
            {
                _working = false;
                Files.IsEnabled = Advance.IsEnabled = true;
            }
        }
    }

    private void FillFiles(string? selected)
    {
        _setting = true;
        try
        {
            foreach (var file in _vm.Files)
            {
                Files.Items.Add(new ComboBoxItem { Tag = file.Id, Content = file.Name });
                if (file.Id == (_vm.File?.Id ?? selected))
                {
                    Files.SelectedIndex = Files.Items.Count - 1;
                }
            }
        }
        finally
        {
            _setting = false;
        }
        Adapt();
    }

    private void Ready()
    {
        if (!_active || !_vm.Ready)
        {
            return;
        }
        Spinner.IsActive = false;
        StatusStack.Visibility = Visibility.Collapsed;
        PanelToggle.IsEnabled = Ruler.IsEnabled = SaveFile.IsEnabled = Scrub.IsEnabled = true;
        Highlight.IsEnabled = Bookmark.IsEnabled = _vm.CanAnnotate;
        if (_vm.Book?.IsText == true)
        {
            Previous.IsEnabled = Next.IsEnabled = true;
        }
    }

    private void Failed(string error)
    {
        Spinner.IsActive = false;
        StatusStack.Visibility = Visibility.Visible;
        Retry.Visibility = Visibility.Visible;
        Message.Text = string.IsNullOrWhiteSpace(error) ? T("error.openFailed") : error;
    }

    private void Warn(string message)
    {
        Notice.Message = message;
        Notice.IsOpen = message.Length != 0;
    }

    private void ShowProgress()
    {
        _setting = true;
        try
        {
            Scrub.Value = _vm.Progress * 1000;
            Percent.Text = TopPercent.Text = _vm.Progress.ToString("P0", AppText.Language.Culture);
            AutomationProperties.SetHelpText(Scrub, Percent.Text);
        }
        finally
        {
            _setting = false;
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Side is not null)
        {
            KeepTopBarClear();
            Adapt();
        }
    }

    private void Adapt()
    {
        bool narrow = ActualWidth < 1024;
        Grid.SetColumn(Side, narrow ? 0 : 1);
        Side.Width = Math.Min(320, Math.Max(1, ActualWidth));
        Side.Visibility = Show(_panelOpen && _vm.Ready);
        FileLabel.Visibility = Show(ActualWidth >= 610);
        Files.Visibility = Show(Files.Items.Count > 1 && ActualWidth >= 700);
        TopPercent.Visibility = Show(ActualWidth >= 770);
        Advance.Visibility = Show(_vm.NextChapter is not null && ActualWidth >= 960);
        if (_vm.NextChapter is { } next)
        {
            Upcoming.Text = ChapterName(next);
            LabelControl(Advance, AppText.Get("web.reader.toolbar.nextChapterTitle", "chapter", Upcoming.Text));
        }
        PanelGlyph.Glyph = _panelOpen ? "\uE89F" : "\uE8A0";
        LabelControl(PanelToggle, T(_panelOpen ? "toolbar.closePanel" : "toolbar.openPanel"));
    }

    private static string ChapterName(MangaChapter item) => !string.IsNullOrWhiteSpace(item.Title) ? item.Title :
        item.ChapterIndex is { } number ? AppText.Get("web.common.format.manga.chapter", "number", number) :
            AppText.Get("web.common.format.manga.chapterFallback");

    private void OnTogglePanel(object sender, RoutedEventArgs e)
    {
        _panelOpen = !_panelOpen;
        Adapt();
        if (_panelOpen)
        {
            DrawPanel();
        }
    }

    private void OnFile(object sender, SelectionChangedEventArgs e)
    {
        if (!_setting && Files.SelectedItem is ComboBoxItem { Tag: string id } && id != _vm.File?.Id)
        {
            _ = OpenAsync(_id, id, switching: true);
        }
    }

    private void OnRetry(object sender, RoutedEventArgs e) =>
        _ = OpenAsync(_id, (Files.SelectedItem as ComboBoxItem)?.Tag as string);

    private void OnAdvance(object sender, RoutedEventArgs e)
    {
        if (_vm.NextChapter is { } next)
        {
            _ = OpenAsync(next.ContentId);
        }
    }

    private void OnLeave(object sender, RoutedEventArgs e) => Back();

    private void Back()
    {
        if (_navigation.CanGoBack)
        {
            _navigation.GoBack();
        }
        else
        {
            _navigation.ResetTo(AppRoute.Item, _id);
        }
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || e.OriginalSource is TextBox or ComboBox or Slider or NumberBox || !_vm.Ready)
        {
            return;
        }
        switch (e.Key)
        {
            case VirtualKey.Escape:
                if (_panelOpen && ActualWidth < 1024)
                {
                    _panelOpen = false;
                    Adapt();
                }
                else
                {
                    Back();
                }
                break;
            case VirtualKey.PageUp: Turn(-1); break;
            case VirtualKey.PageDown: Turn(1); break;
            case VirtualKey.Left: Turn(_vm.TurnsRightToLeft ? 1 : -1); break;
            case VirtualKey.Right: Turn(_vm.TurnsRightToLeft ? -1 : 1); break;
            default: return;
        }
        e.Handled = true;
    }

    private void OnPrevious(object sender, RoutedEventArgs e) => Turn(-1);
    private void OnNext(object sender, RoutedEventArgs e) => Turn(1);

    private void Turn(int direction)
    {
        if (_vm.Book?.IsText == true)
        {
            SendTurn(direction);
        }
        else if (_pages > 0)
        {
            _ = PictureAsync(Math.Clamp(_requestedPage + direction, 0, _pages - 1), move: true);
        }
    }

    private void OnScrub(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_setting && Scrub.IsEnabled)
        {
            Seek(e.NewValue / 1000);
        }
    }

    private void Seek(double fraction, ReaderHit? find = null)
    {
        if (!_vm.Ready || _vm.Book is not { } book)
        {
            return;
        }
        if (book.IsText)
        {
            var target = book.Locate(fraction);
            ShowChapter(target.Chapter, target.Offset, find);
            _vm.Move(fraction);
        }
        else if (_pages > 0)
        {
            _ = PictureAsync(Math.Clamp((int)(fraction * _pages), 0, _pages - 1), move: true);
        }
    }

    private async void OnSaveFile(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is null || _vm.Book is not { } book || _render is null)
        {
            return;
        }
        var ct = _render.Token;
        SaveFile.IsEnabled = false;
        try
        {
            string extension = "." + book.Format;
            string name = Path.GetFileNameWithoutExtension(_vm.File?.Name) ?? "";
            name = string.Concat(name.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim().Trim('.');
            var picker = new FileSavePicker(XamlRoot.ContentIslandEnvironment.AppWindowId)
            {
                SuggestedStartLocation = PickerLocationId.Downloads,
                SuggestedFileName = (name.Length == 0 ? "book" : name[..Math.Min(100, name.Length)]) + extension,
            };
            picker.FileTypeChoices.Add(book.Format.ToUpperInvariant(), [extension]);
            var file = await picker.PickSaveFileAsync();
            if (file is null || ct.IsCancellationRequested || !_vm.Ready || !ReferenceEquals(book, _vm.Book))
            {
                return;
            }
            string part = file.Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using var source = book.OpenStream();
                await using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    await source.CopyToAsync(output, ct);
                }
                if (!ct.IsCancellationRequested && ReferenceEquals(book, _vm.Book))
                {
                    File.Move(part, file.Path, overwrite: true);
                }
            }
            finally
            {
                File.Delete(part);
            }
        }
        catch (Exception)
        {
            if (!ct.IsCancellationRequested)
            {
                Warn(AppText.Get("granary.reader.saveFailed"));
            }
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                SaveFile.IsEnabled = true;
            }
        }
    }
}
