using Granary.Core.Api.Images;
using Microsoft.Windows.Storage.Pickers;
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
    private Action? _translationChanged;

    private sealed class EditorForm(ManagedLibrary? source, string section)
    {
        public ManagedLibrary? Library { get; set; } = source;
        public LibraryDraft Draft { get; } = LibraryDraft.From(source);
        /// <summary>The fields of the section shown; each section gets a panel of its own.</summary>
        public StackPanel Content { get; set; } = new();
        public string Section { get; set; } = section;
        public bool IntroChanged { get; set; }
        public ContentDialog? Dialog { get; set; }
    }

    private async Task EditAsync(ManagedLibrary? library, string section)
    {
        if (!_active || !ViewModel.Ready || _dialog is not null)
        {
            return;
        }
        var form = new EditorForm(library, section);
        await ViewModel.EditorAsync(library, form.Draft);
        if (!ViewModel.Ready || !_active || ViewModel.IsError)
        {
            return;
        }
        var host = new StackPanel { Spacing = 12 };
        bool vertical = XamlRoot.Size.Width >= 640;
        var description = Label(library is null ? Editor("dialog.addDescription")
            : Editor("dialog.editDescription", ("name", library.Name)), 13, muted: true);
        var body = Stack(description, host);
        Show(section);
        try
        {
            var pending = DialogAsync(Editor(library is null ? "dialog.addTitle" : "dialog.editTitle"), body,
                Editor(library is null ? "dialog.create" : "dialog.saveChanges"), width: 896, submit: Submit, fixedBody: true);
            form.Dialog = _dialog;
            await pending;
        }
        finally
        {
            _translationChanged = null;
        }

        void Show(string next)
        {
            _translationChanged = null;
            form.Section = next;
            host.Children.Clear();
            // A new panel, not the last section's emptied: that one still belongs to the grid just cleared away, though its
            // Parent no longer says so, and adding it to another one ends the app.
            form.Content = new StackPanel { Spacing = 15 };
            Panel nav = vertical ? new StackPanel { Spacing = 6 } : Strip();
            foreach (string tab in new[] { "general", "folders", "metadata", "advanced" })
            {
                if (tab == "advanced" && !form.Draft.Video)
                {
                    continue;
                }
                string caption = Editor($"section.{tab}");
                string icon = AdminIcons.EditorSection(tab);
                var choice = Action(caption, () => { Show(tab); return Task.CompletedTask; },
                    style: tab == next ? "AdminSmallOutlineButtonStyle" : "AdminGhostButtonStyle", icon: icon, iconSize: 16);
                choice.HorizontalContentAlignment = HorizontalAlignment.Left;
                if (vertical)
                {
                    choice.Height = double.NaN;
                    var line = AdminIcon.Line(icon, Lines(caption, Editor($"section.{tab}Description")), 16, spacing: 10);
                    line.IconTop = 1;
                    choice.Content = line;
                    choice.HorizontalAlignment = HorizontalAlignment.Stretch;
                    choice.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    choice.Padding = new Thickness(10);
                }
                nav.Children.Add(choice);
            }
            if (vertical)
            {
                host.Children.Add(Columns((-186, nav), (1, form.Content)));
            }
            else
            {
                host.Children.Add(nav);
                host.Children.Add(form.Content);
            }
            switch (next)
            {
                case "general": General(form, () => Show("general")); break;
                case "folders": Folders(form); break;
                case "metadata": Metadata(form); break;
                case "advanced": Advanced(form); break;
            }
        }

        async Task<bool> Submit()
        {
            if (form.Draft.ValidationError is not null)
            {
                Show(string.IsNullOrWhiteSpace(form.Draft.Name) ? "general" : "folders");
            }
            await ViewModel.SaveAsync(form.Library, form.Draft);
            // The optional provider PUT is a second request. A successful PATCH must never be submitted again.
            return ViewModel.Saved is not null;
        }
    }

    private bool Editing(EditorForm form) => _active && ViewModel.Active && _dialog is not null &&
        ReferenceEquals(_dialog, form.Dialog);

    private static Border Setting(string label, string detail, bool value, Action<bool> changed, bool enabled = true)
    {
        var toggle = new ToggleSwitch
        {
            IsOn = value, OnContent = "", OffContent = "", MinWidth = 0, IsEnabled = enabled,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(toggle, label);
        toggle.Toggled += (_, _) => changed(toggle.IsOn);
        return Card(Pair(Lines(label, detail), toggle), 12);
    }

    private void General(EditorForm form, Action redraw)
    {
        var fields = form.Content.Children;
        var draft = form.Draft;
        var name = Field(Editor("general.name"), draft.Name, Editor("general.namePlaceholder"));
        name.TextChanged += (_, _) => draft.Name = name.Text;
        fields.Add(name);
        if (form.Library is { } library)
        {
            var poster = new StackPanel { Spacing = 9 };
            fields.Add(poster);
            RenderPoster(form, poster, library);
        }
        fields.Add(Label(Editor("general.type"), 13, bold: true));
        var kinds = Strip(8);
        AutomationProperties.SetName(kinds, Editor("general.typeGroup"));
        foreach (string kind in LibraryDraft.Kinds)
        {
            bool chosen = kind == draft.Kind;
            var button = Action(LibraryDraft.TypeLabel(kind), async () =>
            {
                if (draft.Kind == kind)
                {
                    return;
                }
                draft.Type = kind;
                if (form.Library is null && !form.IntroChanged)
                {
                    draft.IntroDetectionEnabled = kind is "series" or "mixed";
                }
                await ViewModel.ChangeTypeAsync(form.Library, draft);
                if (Editing(form))
                {
                    redraw();
                }
            }, style: chosen ? "AdminSmallPrimaryButtonStyle" : "AdminSmallOutlineButtonStyle");
            button.MinWidth = 104;
            button.Height = double.NaN;
            button.Padding = new Thickness(8, 12, 8, 12);
            var above = AdminIcon.Draw(AdminIcons.LibraryType(kind), 20, chosen ? null : Paint("SiloMutedBrush"));
            above.HorizontalAlignment = HorizontalAlignment.Center;
            var typeName = new TextBlock { Text = LibraryDraft.TypeLabel(kind), HorizontalAlignment = HorizontalAlignment.Center };
            button.Content = new StackPanel { Spacing = 6, Children = { above, typeName } };
            AutomationProperties.SetName(button, typeName.Text);
            kinds.Children.Add(button);
        }
        fields.Add(kinds);
        if (form.Library is { } previous && LibraryDraft.Canonical(previous.Type) != draft.Kind)
        {
            var warning = Label(Editor("general.typeChangeWarning"), 12);
            warning.Foreground = Amber;
            fields.Add(warning);
        }
        if (form.Library is not null)
        {
            fields.Add(Setting(Editor("general.enabled"), Editor("general.enabledDescription"), draft.Enabled, v => draft.Enabled = v));
        }
    }

    private void RenderPoster(EditorForm form, StackPanel host, ManagedLibrary library)
    {
        host.Children.Clear();
        var buttons = Strip();
        bool hasPoster = !string.IsNullOrWhiteSpace(library.PosterUrl);
        var preview = new Image { Width = 64, Height = 96, Stretch = Stretch.UniformToFill };
        if (ViewModel.Server is { } server)
        {
            preview.Source = AdminDashboardView.Poster(ArtworkUrl.Resolve(server, library.PosterUrl));
        }
        AutomationProperties.SetName(preview, Editor("poster.alt", ("name", library.Name)));
        var error = Label("", 12);
        error.Foreground = Amber;
        error.Visibility = Visibility.Collapsed;
        buttons.Children.Add(Action(Editor(hasPoster ? "poster.replace" : "poster.upload"), Pick));
        if (hasPoster)
        {
            buttons.Children.Add(Action(Editor("poster.remove"), () => Save(null, null), style: "AdminGhostButtonStyle",
                icon: "Trash", iconSize: 12));
        }
        var controls = Stack(Label(Editor("poster.label"), bold: true), buttons, error);
        host.Children.Add(hasPoster ? Columns((0, preview), (1, controls)) : controls);

        async Task Pick()
        {
            try
            {
                var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId)
                {
                    SuggestedStartLocation = PickerLocationId.PicturesLibrary,
                };
                foreach (string ext in new[] { ".jpg", ".jpeg", ".png", ".webp" })
                {
                    picker.FileTypeFilter.Add(ext);
                }
                if (await picker.PickSingleFileAsync() is not { } picked || !Editing(form))
                {
                    return;
                }
                var type = Path.GetExtension(picked.Path).ToLowerInvariant() switch
                {
                    ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp", _ => null,
                };
                using var file = File.OpenRead(picked.Path);
                if (type is null || file.Length is <= 0 or > AdminLibrariesViewModel.MaxPosterBytes)
                {
                    Failure();
                    return;
                }
                byte[] bytes = new byte[checked((int)file.Length)];
                await file.ReadExactlyAsync(bytes);
                if (Editing(form))
                {
                    await Save(bytes, type);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or
                System.Runtime.InteropServices.COMException or NotSupportedException)
            {
                Failure();
            }
        }

        void Failure()
        {
            error.Text = T("toast.posterUploadFailed");
            error.Visibility = Visibility.Visible;
        }

        async Task Save(byte[]? data, string? type)
        {
            if (!Editing(form) || !ViewModel.Ready)
            {
                return;
            }
            await ViewModel.SavePosterAsync(library, data, type);
            if (!Editing(form))
            {
                return;
            }
            if (ViewModel.IsError)
            {
                error.Text = ViewModel.Message;
                error.Visibility = Visibility.Visible;
                return;
            }
            if (ViewModel.Libraries.FirstOrDefault(l => l.Id == library.Id) is not { } updated)
            {
                return;
            }
            form.Library = updated;
            RenderPoster(form, host, updated);
        }
    }
}
