using Granary.Core.Api.Ebooks;
using Granary.Core.Reader;
using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Granary.App.Views;

public sealed partial class ReaderPage
{
    private Button? _tab;
    private NumberBox? _pageNumber;
    private CancellationTokenSource? _search;
    private string _query = "";
    private ContentDialog? _dialog;

    private static void LabelControl(FrameworkElement control, string text)
    {
        AutomationProperties.SetName(control, text);
        ToolTipService.SetToolTip(control, text);
    }

    private TextBlock Label(string text, bool muted = false, bool bold = false) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = muted ? 12 : 14,
        Foreground = (Brush)Application.Current.Resources[muted ? "SiloMutedBrush" : "SiloForegroundBrush"],
        FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        FontFamily = (FontFamily)Application.Current.Resources[bold ? "SiloFontSemiBold" : "SiloFontRegular"],
    };

    private Button ActionButton(string label, Action click, string? icon = null, bool outline = false)
    {
        var button = new Button
        {
            Style = (Style)Resources[outline ? "SiloSettingsOutlineButtonStyle" : "SiloSettingsGhostButtonStyle"],
            HorizontalAlignment = icon is null ? HorizontalAlignment.Stretch : HorizontalAlignment.Center,
            HorizontalContentAlignment = icon is null ? HorizontalAlignment.Left : HorizontalAlignment.Center,
            Padding = new Thickness(8, 6, 8, 6), MinWidth = 32, MinHeight = 32,
            Content = icon is null ? Label(label) : new FontIcon { Glyph = icon, FontSize = 15 },
        };
        LabelControl(button, label);
        button.Click += (_, _) => click();
        return button;
    }

    private static Grid Line(FrameworkElement first, params FrameworkElement[] rest)
    {
        var line = new Grid { ColumnSpacing = 5 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.Children.Add(first);
        foreach (var part in rest)
        {
            Grid.SetColumn(part, line.ColumnDefinitions.Count);
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(part);
        }
        return line;
    }

    private void OnTab(object sender, RoutedEventArgs e)
    {
        _tab = (Button)sender;
        DrawPanel();
    }

    private void DrawPanel()
    {
        CancelSearch();
        _pageNumber = null;
        PanelBody.Children.Clear();
        if (!_panelOpen || _vm.Book is not { } book)
        {
            return;
        }
        PanelScroll.ChangeView(null, 0, null, disableAnimation: true);
        foreach (var button in new[] { ContentsTab, SearchTab, NotesTab, SettingsTab })
        {
            if (_tab == button)
            {
                button.Background = (Brush)Application.Current.Resources["SiloSurfaceBrush"];
            }
            else
            {
                button.ClearValue(BackgroundProperty);
            }
            button.Foreground = (Brush)Application.Current.Resources[_tab == button ? "SiloForegroundBrush" : "SiloMutedBrush"];
        }
        if (_tab == SettingsTab)
        {
            DrawSettings();
        }
        else if (_tab == SearchTab)
        {
            DrawSearch(book);
        }
        else if (_tab == NotesTab)
        {
            DrawNotes(book);
        }
        else
        {
            DrawContents(book);
        }
    }

    private void DismissNarrowPanel()
    {
        if (ActualWidth < 1024)
        {
            _panelOpen = false;
            Adapt();
        }
    }

    private void Batch<TItem>(StackPanel panel, IReadOnlyList<TItem> items, Func<TItem, FrameworkElement> render)
    {
        int count = 0;
        Button more = null!;
        more = ActionButton(AppText.Get("web.collections.page.loadMore"), NextBatch);
        NextBatch();

        void NextBatch()
        {
            if (more.Parent is not null)
            {
                panel.Children.Remove(more);
            }
            int end = Math.Min(count + 60, items.Count);
            while (count < end)
            {
                panel.Children.Add(render(items[count++]));
            }
            if (count < items.Count)
            {
                panel.Children.Add(more);
            }
        }
    }

    private void DrawContents(ReaderBook book)
    {
        if (_vm.Files.Count > 1 && ActualWidth < 700)
        {
            PanelBody.Children.Add(Label(T("toolbar.fileSelect"), bold: true));
            foreach (var file in _vm.Files)
            {
                var pick = ActionButton(file.Name, () => _ = OpenAsync(_id, file.Id, switching: true));
                pick.IsEnabled = file.Id != _vm.File?.Id;
                PanelBody.Children.Add(pick);
            }
        }

        if (_vm.Series.Count > 0)
        {
            Batch(PanelBody, _vm.Series, chapter =>
            {
                var jump = ActionButton(ChapterName(chapter), () => _ = OpenAsync(chapter.ContentId));
                jump.IsEnabled = chapter.ContentId != _vm.ContentId;
                return jump;
            });
        }

        if (book.IsText)
        {
            var contents = new StackPanel { Spacing = 4 };
            Batch(contents, Enumerable.Range(0, book.Chapters.Count).ToArray(), index =>
                ActionButton(book.Chapters[index].Title, () =>
                {
                    Seek(book.Fraction(index, 0));
                    DismissNarrowPanel();
                }));
            PanelBody.Children.Add(contents);
        }
        else if (_pages > 0)
        {
            var page = _pageNumber = new NumberBox { Minimum = 1, Maximum = _pages, Value = _displayedPage + 1, SmallChange = 1,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
            AutomationProperties.SetName(page, T("toolbar.progress"));
            page.ValueChanged += OnPageNumberChanged;
            PanelBody.Children.Add(Line(page, Label("/ " + AppText.Number(_pages), muted: true)));
        }
        else
        {
            PanelBody.Children.Add(Label(T("toc.empty"), muted: true));
        }
    }

    private void OnPageNumberChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (sender == _pageNumber && double.IsFinite(e.NewValue))
        {
            _ = PictureAsync((int)Math.Round(e.NewValue) - 1, move: true);
        }
    }

    private void UpdatePageNumber()
    {
        if (_pageNumber is { } page)
        {
            page.ValueChanged -= OnPageNumberChanged;
            page.Value = _displayedPage + 1;
            page.ValueChanged += OnPageNumberChanged;
        }
    }

    private void CancelSearch()
    {
        var search = _search;
        _search = null;
        search?.Cancel();
        search?.Dispose();
    }

    private void DrawSearch(ReaderBook book)
    {
        if (!book.IsText)
        {
            PanelBody.Children.Add(Label(AppText.Get("granary.reader.noText"), muted: true));
            return;
        }
        var results = new StackPanel { Spacing = 4 };
        var input = new TextBox { Text = _query, PlaceholderText = T("search.input"), MaxLength = 512 };
        AutomationProperties.SetName(input, T("search.input"));
        Button run = null!;
        run = ActionButton(T("search.run"), () => _ = SearchAsync(), "\uE721", outline: true);
        input.KeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Enter)
            {
                args.Handled = true;
                _ = SearchAsync();
            }
        };
        PanelBody.Children.Add(Line(input, run));
        PanelBody.Children.Add(results);
        if (_query.Length != 0)
        {
            _ = SearchAsync();
        }

        async Task SearchAsync()
        {
            CancelSearch();
            _query = input.Text.Trim();
            results.Children.Clear();
            if (_query.Length == 0)
            {
                run.IsEnabled = true;
                return;
            }
            var request = _search = new CancellationTokenSource();
            var token = request.Token;
            string phrase = _query;
            try
            {
                run.IsEnabled = false;
                var hits = await Task.Run(() => book.Search(phrase, token), token);
                if (token.IsCancellationRequested || !ReferenceEquals(book, _vm.Book))
                {
                    return;
                }
                if (hits.Count >= 1000)
                {
                    results.Children.Add(Label(AppText.Get("web.reader.search.truncated", "count", 1000), muted: true));
                }
                if (hits.Count == 0)
                {
                    results.Children.Add(Label(AppText.Get("granary.reader.noMatches"), muted: true));
                }
                Batch(results, hits, hit =>
                {
                    var jump = ActionButton(hit.Excerpt, () =>
                    {
                        Seek(hit.Fraction, hit);
                        DismissNarrowPanel();
                    });
                    var lines = new StackPanel { Spacing = 2 };
                    lines.Children.Add(Label(book.Chapters[hit.Chapter].Title, muted: true));
                    lines.Children.Add(Label(hit.Excerpt));
                    jump.Content = lines;
                    return jump;
                });
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            finally
            {
                if (ReferenceEquals(request, _search))
                {
                    run.IsEnabled = true;
                }
            }
        }
    }

    private void DrawNotes(ReaderBook book)
    {
        if (_vm.CanAnnotate)
        {
            PanelBody.Children.Add(ActionButton(AppText.Get("granary.reader.note"), () => _ = NoteDialogAsync(null), outline: true));
        }
        if (_vm.Notes.Count == 0)
        {
            PanelBody.Children.Add(Label(T("notes.empty"), muted: true));
        }
        Batch(PanelBody, _vm.Notes, note =>
        {
            string title = !string.IsNullOrWhiteSpace(note.Note) ? note.Note : note.SelectedText ?? note.Location ?? "";
            var jump = ActionButton(title, () =>
            {
                if (NoteLocation(note, book) is { } place)
                {
                    Seek(place);
                    DismissNarrowPanel();
                }
            });
            jump.IsEnabled = NoteLocation(note, book).HasValue;
            var edit = ActionButton(AppText.Get("granary.reader.note"), () => _ = NoteDialogAsync(note), "\uE70F");
            var delete = ActionButton(T("notes.delete"), () => _ = _vm.DeleteAsync(note), "\uE74D");
            edit.IsEnabled = delete.IsEnabled = note.CanEdit && _vm.CanAnnotate;
            var card = new StackPanel { Spacing = 3, Padding = new Thickness(8), BorderThickness = new Thickness(1),
                BorderBrush = (Brush)Application.Current.Resources["SiloBorderBrush"], CornerRadius = new CornerRadius(6) };
            card.Children.Add(Line(Label(AppText.Get("web.reader.notes.kind", "kind", note.Kind), muted: true), edit, delete));
            card.Children.Add(jump);
            return card;
        });
    }

    private double? NoteLocation(EbookNote note, ReaderBook book)
    {
        if (note.Location is { } location && (location.StartsWith("fraction:", StringComparison.Ordinal) ||
            location.StartsWith("page:", StringComparison.Ordinal)))
        {
            return ReadingPlace.Restore(location, 0, _pages);
        }
        if (_vm.File is { } file && book.IsText && !string.IsNullOrWhiteSpace(note.SelectedText))
        {
            var hits = book.Search(note.SelectedText, CancellationToken.None);
            if (hits.Count == 1 && ReaderSurface.Highlight(note, file, book, hits[0].Chapter) is not null)
            {
                return hits[0].Fraction;
            }
        }
        return null;
    }

    private async Task NoteDialogAsync(EbookNote? note)
    {
        if (_dialog is not null || XamlRoot is null || !_vm.CanAnnotate)
        {
            return;
        }
        int visit = _visit;
        string title = AppText.Get("granary.reader.note");
        var input = new TextBox { Text = note?.Note ?? "", MaxLength = 8192, TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true, MinHeight = 120, MaxHeight = 360 };
        AutomationProperties.SetName(input, title);
        var dialog = _dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = title, Content = input, PrimaryButtonText = AppText.Get("common.save"),
            CloseButtonText = AppText.Get("common.cancel"), RequestedTheme = ActualTheme,
        };
        try
        {
            if (await dialog.ShowLocalizedAsync() == ContentDialogResult.Primary && visit == _visit && _vm.CanAnnotate)
            {
                if (note is null)
                {
                    await _vm.AddNoteAsync(input.Text);
                }
                else
                {
                    await _vm.EditAsync(note, input.Text.Trim());
                }
            }
        }
        catch (Exception)
        {
            if (visit == _visit)
            {
                Warn(T("sync.annotationsFailed"));
            }
        }
        finally
        {
            if (ReferenceEquals(dialog, _dialog))
            {
                _dialog = null;
            }
        }
    }

    private async void OnBookmark(object sender, RoutedEventArgs e)
    {
        double? fraction = _pages > 0 ? (double)_displayedPage / _pages : null;
        if (await _vm.BookmarkAsync(fraction))
        {
            _tab = NotesTab;
            _panelOpen = true;
            Adapt();
            DrawPanel();
        }
    }

    private async void OnHighlight(object sender, RoutedEventArgs e)
    {
        if (_selection is not { } selected || _vm.Book is not { } book)
        {
            return;
        }
        string text = book.Chapters[_chapter].Text.Substring(selected.Start, selected.Length);
        if (await _vm.HighlightAsync(text, _chapter, selected.Start))
        {
            Post(new() { ["type"] = "unselect" });
            Highlight.Visibility = Visibility.Collapsed;
        }
    }
}
