using Granary.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>The seasons of a series to request, each with its switch; empty until it has a <see cref="Picker"/>.</summary>
public sealed partial class RequestSeasonsPanel : UserControl
{
    public static readonly DependencyProperty PickerProperty =
        DependencyProperty.Register(nameof(Picker), typeof(RequestSeasonsViewModel), typeof(RequestSeasonsPanel), new PropertyMetadata(null));

    public RequestSeasonsPanel()
    {
        InitializeComponent();
    }

    public RequestSeasonsViewModel? Picker
    {
        get => (RequestSeasonsViewModel?)GetValue(PickerProperty);
        set => SetValue(PickerProperty, value);
    }

    // Instance helpers because x:Bind function bindings call them on the control.
    public Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowAny(bool first, bool second) => Show(first || second);
}
