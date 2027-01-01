using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

public sealed partial class AdminLibrariesView
{
    private static string FolderText(string suffix, params (string Name, object? Value)[] values) =>
        AppText.Get($"web.admin.common.folderBrowser.{suffix}", values);

    private static HudIcon FolderIcon(double opacity)
    {
        var icon = Centred(AdminIcon.Draw("FolderOpen", 16, Paint("SiloMutedBrush")));
        icon.Opacity = opacity;
        return icon;
    }

    private void Folders(EditorForm form)
    {
        var draft = form.Draft;
        var rows = new StackPanel { Spacing = 8 };
        var fields = form.Content.Children;
        fields.Add(rows);
        var picker = new StackPanel { Spacing = 10, Visibility = Visibility.Collapsed };
        var address = Field(FolderText("currentFolder"), "/");
        address.FlowDirection = FlowDirection.LeftToRight;
        var prefix = Field(T("column.name"));
        var listing = new StackPanel { Spacing = 6 };
        var chosen = new HashSet<string>(StringComparer.Ordinal);
        var selection = new StackPanel { Spacing = 6 };
        var error = Label("", 12);
        error.Foreground = Amber;
        error.Visibility = Visibility.Collapsed;
        var commands = Strip();
        commands.Children.Add(Action(Editor("folders.browse"), () =>
        {
            if (picker.Visibility == Visibility.Visible)
            {
                picker.Visibility = Visibility.Collapsed;
                return Task.CompletedTask;
            }
            picker.Visibility = Visibility.Visible;
            return Browse("/");
        }, icon: "FolderSearch"));
        commands.Children.Add(Action(Editor("folders.addPath"), () =>
        {
            draft.Paths = [.. draft.Paths, ""];
            Paths();
            if (rows.Children.LastOrDefault() is Grid last && last.Children.OfType<TextBox>().FirstOrDefault() is { } path)
            {
                path.Focus(FocusState.Programmatic);
            }
            return Task.CompletedTask;
        }, icon: "Plus"));
        fields.Add(commands);
        fields.Add(picker);
        picker.Children.Add(Lines(FolderText("title"), FolderText("selectHint")));
        picker.Children.Add(Columns((2, address), (1, prefix)));
        var tools = Strip();
        tools.Children.Add(Action(FolderText("browse"), () => Browse(address.Text, prefix.Text)));
        tools.Children.Add(Action(FolderText("up"), () => Browse(ViewModel.Directory?.Parent is { Length: > 0 } parent ? parent : "/"), icon: "ArrowUp"));
        tools.Children.Add(Action(FolderText("useCurrent"), () =>
        {
            if (ViewModel.Directory?.Path is { Length: > 0 } path)
            {
                Add([path]);
            }
            return Task.CompletedTask;
        }));
        picker.Children.Add(tools);
        picker.Children.Add(error);
        picker.Children.Add(selection);
        picker.Children.Add(listing);
        Paths();

        if (ViewModel.Support?.RealtimeMonitoring != false)
        {
            bool off = ViewModel.MonitoringEnabled == false;
            var monitor = form.Library is null ? null : ViewModel.Monitor(form.Library.Id);
            string? state = monitor is null ? null : Editor("monitoringStatus.line", ("status", MonitorState(monitor.State)));
            var detail = Join(Editor("monitoring.description"), off ? Editor("monitoring.serverOff") : null, state, monitor?.Detail);
            fields.Add(Setting(Editor("monitoring.title"), detail, draft.RealtimeMonitoring, value => draft.RealtimeMonitoring = value, !off));
        }

        void Paths()
        {
            rows.Children.Clear();
            if (draft.Paths.Length == 0)
            {
                draft.Paths = [""];
            }
            for (int i = 0; i < draft.Paths.Length; i++)
            {
                int index = i;
                string[] paths = draft.Paths;
                var text = new TextBox
                {
                    Text = paths[i], PlaceholderText = "/mnt/media/movies", FlowDirection = FlowDirection.LeftToRight,
                };
                AutomationProperties.SetName(text, Editor("section.folders") + " " + AdminText.Count(i + 1));
                text.TextChanged += (_, _) =>
                {
                    if (!ReferenceEquals(paths, draft.Paths))
                    {
                        return;
                    }
                    paths[index] = text.Text;
                    if (picker.Visibility == Visibility.Visible)
                    {
                        chosen.ExceptWith(draft.CleanPaths);
                        Listing();
                    }
                };
                var remove = Named(Action("", () =>
                {
                    draft.Paths = draft.Paths.Where((_, j) => j != index).ToArray();
                    Paths();
                    if (picker.Visibility == Visibility.Visible)
                    {
                        Listing();
                    }
                    return Task.CompletedTask;
                }, style: "AdminGhostButtonStyle", icon: "Trash"), Editor("folders.remove"));
                remove.Visibility = Visible(paths.Length > 1);
                rows.Children.Add(Columns((0, FolderIcon(0.6)), (1, text), (0, remove)));
            }
        }

        void Add(IEnumerable<string> paths)
        {
            draft.Paths = draft.CleanPaths.Concat(paths).Distinct(StringComparer.Ordinal).ToArray();
            chosen.Clear();
            Paths();
            picker.Visibility = Visibility.Collapsed;
        }

        async Task Browse(string path, string filter = "", bool more = false)
        {
            if (!path.StartsWith("/", StringComparison.Ordinal))
            {
                error.Text = FolderText("absolutePath");
                error.Visibility = Visibility.Visible;
                return;
            }
            error.Visibility = Visibility.Collapsed;
            listing.Children.Clear();
            listing.Children.Add(Bar(null, FolderText("browse")));
            if (more)
            {
                await ViewModel.MoreFoldersAsync();
            }
            else
            {
                await ViewModel.BrowseAsync(path, filter);
            }
            if (!Editing(form))
            {
                return;
            }
            if (ViewModel.IsError)
            {
                error.Text = Join(FolderText("browseFailed"), ViewModel.Message);
                error.Visibility = Visibility.Visible;
            }
            else
            {
                address.Text = ViewModel.Directory?.Path ?? path;
                prefix.Text = filter;
            }
            Listing();
        }

        void Selection()
        {
            selection.Children.Clear();
            int n = chosen.Count;
            if (n == 0)
            {
                return;
            }
            string count = AdminText.Count(n);
            selection.Children.Add(Action(FolderText("addFolders", ("count", n), ("count_text", count)), () =>
            {
                Add(chosen);
                return Task.CompletedTask;
            }, style: "AdminSmallPrimaryButtonStyle"));
        }

        void Listing()
        {
            listing.Children.Clear();
            Selection();
            if (ViewModel.Directory is not { } directory)
            {
                return;
            }
            if (directory.Items.Count == 0)
            {
                listing.Children.Add(Label(FolderText("empty"), 12, true));
            }
            foreach (var entry in directory.Items)
            {
                bool added = draft.CleanPaths.Contains(entry.Path, StringComparer.Ordinal);
                var check = new CheckBox
                {
                    IsChecked = added || chosen.Contains(entry.Path), IsEnabled = !added, MinWidth = 30,
                    Content = added ? FolderText("alreadyAdded") : "",
                };
                AutomationProperties.SetName(check, Join(FolderText("select"), entry.Path));
                check.Click += (_, _) =>
                {
                    if (check.IsChecked == true)
                    {
                        chosen.Add(entry.Path);
                    }
                    else
                    {
                        chosen.Remove(entry.Path);
                    }
                    Selection();
                };
                string name = entry.Name ?? entry.Path;
                var browse = Action(name, () => Browse(entry.Path), style: "AdminGhostButtonStyle");
                browse.Content = AdminIcon.Line("FolderOpen", new TextBlock { Text = name }, 16, Paint("SiloMutedBrush"), 8);
                AutomationProperties.SetName(browse, name);
                browse.HorizontalContentAlignment = HorizontalAlignment.Left;
                browse.HorizontalAlignment = HorizontalAlignment.Stretch;
                listing.Children.Add(Pair(browse, check));
            }
            if (ViewModel.MoreFolders)
            {
                listing.Children.Add(Action(FolderText("loadMore"), () => Browse(directory.Path, prefix.Text, true)));
            }
        }
    }
}
