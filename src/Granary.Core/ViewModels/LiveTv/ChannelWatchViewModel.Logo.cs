using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Images;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv.Watch;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>A channel's logo as it stands over the picture, and its image.</summary>
public sealed record ChannelScreenLogo(TvOnScreenLogo Logo, Uri Url);

// The channel's logo over its picture, as the web's ChannelScreenLogo.tsx: at its times in the program, and once as the viewer comes
// to the channel. The player's controls stand in the same corners, so it goes while they show.
public sealed partial class ChannelWatchViewModel
{
    private bool _areControlsShown = true;

    // When the showing for coming to the channel ends; null until it began. It belongs to the visit: the next program and a
    // retry go on with it.
    private DateTimeOffset? _arrivalShownUntil;

    /// <summary>The logo of the channel whose picture shows; null without one, and while the profile does not want any.</summary>
    [ObservableProperty]
    public partial ChannelScreenLogo? ScreenLogo { get; private set; }

    /// <summary>The logo can be seen now.</summary>
    [ObservableProperty]
    public partial bool IsScreenLogoUp { get; private set; }

    /// <summary>How far the logo stands off its place now, which spares the screen.</summary>
    [ObservableProperty]
    public partial ScreenLogoStep ScreenLogoStep { get; private set; }

    /// <summary>The player's controls came or went.</summary>
    public void ControlsShown(bool areShown)
    {
        _areControlsShown = areShown;
        FollowLogo();
    }

    private void OnScreenLogosChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => FollowLogo();

    private void FollowLogo()
    {
        if (_isClosed)
        {
            return;
        }
        ScreenLogoStep = ScreenLogos.StepAt(Now);
        ScreenLogo = _program is { HasPicture: true } && _screenLogos.AreShown ? LogoOfChannel() : null;
        IsScreenLogoUp = ScreenLogo is { } shown && _program is { HasPosition: true } play && IsUp(shown.Logo, play);
    }

    // The channel's own read is made again all through a long visit, so its signed address still works for a later program.
    private ChannelScreenLogo? LogoOfChannel()
    {
        var channel = _onNow is { Channel: { OnScreenLogoUrl: not null } own } ? own : Channel;
        return channel is { OnScreenLogo: { } logo } && ScreenLogos.CanDraw(logo) && ArtworkUrl.Resolve(_server, channel.OnScreenLogoUrl) is { } url
            ? new ChannelScreenLogo(logo, url) : null;
    }

    private bool IsUp(TvOnScreenLogo logo, ProgramPlay play)
    {
        var quiet = logo.AvoidCredits && play.Playback is { } playback ? playback.Markers : [];
        if (_areControlsShown || ScreenLogos.IsQuiet(play.Position, quiet))
        {
            return false;
        }
        if (logo.ShowOnTune && play.IsPlaying)
        {
            // It begins once the logo can be seen: the controls that open with a channel would otherwise use it up.
            _arrivalShownUntil ??= Now + TimeSpan.FromSeconds(logo.ShowSeconds);
            if (Now < _arrivalShownUntil)
            {
                return true;
            }
        }
        return ScreenLogos.IsUp(logo, play.Position, quiet);
    }
}
