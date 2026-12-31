using System.Text;
using Microsoft.Windows.Storage.Pickers;
using Granary.App.Controls;
using Granary.Core.Api.Home;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Settings;

public sealed partial class HomeScreenSettingsView
{
    private static bool FileError(Exception ex) => ex is IOException or UnauthorizedAccessException or ArgumentException or
        NotSupportedException or System.Runtime.InteropServices.COMException;

    private async Task ExportAsync()
    {
        int visit = _visit;
        await ViewModel.ExportAsync();
        if (visit != _visit || ViewModel.ExportData is not { } bytes || XamlRoot is null)
        {
            return;
        }
        try
        {
            var picker = new FileSavePicker(XamlRoot.ContentIslandEnvironment.AppWindowId)
            {
                SuggestedStartLocation = PickerLocationId.Downloads,
                SuggestedFileName = "silo-home-layout.json",
            };
            picker.FileTypeChoices.Add("JSON", [".json"]);
            var file = await picker.PickSaveFileAsync();
            if (file is null || visit != _visit || !ReferenceEquals(bytes, ViewModel.ExportData) || !ViewModel.Active)
            {
                return;
            }
            string part = file.Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(part, bytes);
                if (visit == _visit && ViewModel.Active && ReferenceEquals(bytes, ViewModel.ExportData))
                {
                    File.Move(part, file.Path, overwrite: true);
                    await DialogAsync(Settings("export"), Text(Layout("transfer.exported")), readOnly: true);
                }
            }
            finally
            {
                File.Delete(part);
            }
        }
        catch (Exception ex) when (FileError(ex))
        {
            if (visit == _visit && ViewModel.Ready)
            {
                await DialogAsync(Settings("export"), Text(Layout("transfer.exportFailed",
                    ("reason", Layout("transfer.requestFailed")))), readOnly: true);
            }
        }
    }

    private async Task ImportAsync()
    {
        int visit = _visit;
        var paste = new TextBox
        {
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = HomeScreenViewModel.MaxFileBytes,
            Height = 140, Header = Layout("fileLabel"), PlaceholderText = Layout("pastePlaceholder"),
            IsSpellCheckEnabled = false, IsTextPredictionEnabled = false,
        };
        var status = Text("", muted: true);
        string? fileText = null;
        bool reading = false;
        var choose = ButtonFor(Layout("chooseFile"), async () =>
        {
            if (reading || XamlRoot is null || _dialog is not { } current)
            {
                return;
            }
            reading = true;
            try
            {
                var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId)
                {
                    SuggestedStartLocation = PickerLocationId.Downloads,
                };
                picker.FileTypeFilter.Add(".json");
                if (await picker.PickSingleFileAsync() is not { } file || visit != _visit || _dialog != current)
                {
                    return;
                }
                fileText = null;
                paste.Text = "";
                using var stream = File.OpenRead(file.Path);
                if (stream.Length > HomeScreenViewModel.MaxFileBytes)
                {
                    status.Text = Layout("tooLarge");
                    return;
                }
                byte[] buffer = new byte[(int)stream.Length];
                await stream.ReadExactlyAsync(buffer);
                if (visit != _visit || _dialog != current)
                {
                    return;
                }
                fileText = new UTF8Encoding(false, true).GetString(buffer).TrimStart('\uFEFF');
                status.Text = Path.GetFileName(file.Path);
            }
            catch (Exception ex) when (FileError(ex))
            {
                status.Text = Layout("readFailed");
            }
            finally
            {
                reading = false;
            }
        });
        paste.TextChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(paste.Text))
            {
                fileText = null;
                status.Text = "";
            }
        };
        var content = Stack(Text(Layout("description")), choose, status, paste);
        if (!await DialogAsync(Layout("title"), content, Form("livePreview"), submit: async () =>
        {
            if (reading)
            {
                return false;
            }
            status.Text = Layout("checking");
            await ViewModel.PlanAsync(string.IsNullOrWhiteSpace(paste.Text) ? fileText ?? "" : paste.Text);
            status.Text = "";
            return ViewModel.Plan is not null && !ViewModel.IsError;
        }) || visit != _visit || ViewModel.Plan is not { } plan)
        {
            return;
        }

        var preview = Stack();
        if (plan.PageNames.Count != 0)
        {
            preview.Children.Add(Text(Layout(plan.SameServer ? "replacesOn" : "addsFromOtherServer",
                ("pages", string.Join(", ", plan.PageNames))), 14, bold: true));
        }
        if (plan.HideWatched is { } hide)
        {
            preview.Children.Add(Text(Layout(hide ? "hideWatchedOn" : "hideWatchedOff")));
        }
        var selected = new List<(ExtraHomeRow Row, CheckBox Control)>();
        if (plan.Added.Count > 0)
        {
            preview.Children.Add(Text(Layout("addedRowsHeading"), bold: true));
            foreach (var row in plan.Added)
            {
                var choice = new CheckBox { Content = Layout("rowWithPage", ("section", row.Title), ("page", row.Page)) };
                preview.Children.Add(choice);
                selected.Add((row, choice));
            }
        }
        if (plan.Skipped.Count > 0)
        {
            preview.Children.Add(Text(Layout("skippedHeading"), bold: true));
            foreach (string problem in plan.Skipped)
            {
                preview.Children.Add(Text(problem, muted: true));
            }
        }
        bool applicable = plan.PageNames.Count > 0 || plan.HideWatched.HasValue || selected.Count > 0;
        if (!applicable)
        {
            preview.Children.Add(Text(Layout("nothingApplies")));
        }
        if (await DialogAsync(Layout("title"), preview, applicable ? Layout("import") : null, width: 630, readOnly: !applicable)
            && visit == _visit)
        {
            await ViewModel.ApplyImportAsync(plan, selected.Where(s => s.Control.IsChecked == true).Select(s => s.Row).ToArray());
            Done();
        }
    }
}
