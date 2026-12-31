using System.ComponentModel;
using System.Numerics;
using Granary.App.Controls;
using Granary.Core.ViewModels;
using Microsoft.UI.Xaml;

namespace Granary.App.Views;

// While the stream is planned anew (PlayerViewModel.PlanChange): Granary's mark turns at the bottom right, where the skip
// pill sits, above the pill when it shows and above the bar while the controls show. The
// settings button says "…" meanwhile, where the player is wide enough for its label (PlayerHudLayout).
public sealed partial class PlayerPage
{
    // Between the mark and the pill or card under it.
    private const double PlanChangeMarkGap = 12;

    private void InitializePlanChange()
    {
        SkipPrompt.SizeChanged += (_, _) => PlaceSkipPrompt();
        // The view model is the page's own and goes with it.
        ViewModel.PropertyChanged += OnPlanChangePropertyChanged;
    }

    private void OnPlanChangePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PlayerViewModel.PlanChangeAnnouncement) when ViewModel.PlanChangeAnnouncement.Length > 0:
                // Once per change, as a notification only: the mark is no live region, so nothing says it twice. Also in
                // the mini view and the bar, which hide the mark, as the skip pill's caption is: the picture stops there too.
                Announcer.Announce(this, ViewModel.PlanChangeAnnouncement, "PlanChange");
                break;
            case nameof(PlayerViewModel.HasSkipPrompt):
                PlaceSkipPrompt();
                break;
        }
    }

    // As far up as the pill (lift), and above the pill when it shows: they share the corner.
    private void PlacePlanChangeMark(double lift)
    {
        double under = ViewModel.HasSkipPrompt && SkipPrompt.ActualHeight > 0 ? SkipPrompt.ActualHeight + PlanChangeMarkGap : 0;
        PlanChangeMark.Translation = new Vector3(0, -(float)(lift + under), 0);
    }

    // The mark's loop runs only where the mark shows: not in the mini view nor the bar.
    public bool RunsPlanChangeMark(bool isChangingPlan, bool isCompact) => isChangingPlan && !isCompact;
}
