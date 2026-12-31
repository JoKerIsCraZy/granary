using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.LiveTv;

/// <summary>The content of the collections' dialog (<see cref="LiveTvDialogs"/>).</summary>
public sealed partial class LiveTvCollectionsPanel : UserControl
{
    public LiveTvCollectionsPanel(LiveTvCollectionsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public LiveTvCollectionsViewModel ViewModel { get; }
}
