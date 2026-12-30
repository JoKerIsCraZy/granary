using Granary.Core.Controller;

namespace Granary.Tests.Controller;

/// <summary>The controller across an open playback menu or a change of stream.</summary>
public sealed class PadPlayerFocusTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private readonly PadBench _bench = new(new PadContext(PadMode.Player, CanSeek: true, PositionSeconds: 60));

    private void Focus(PadFocus focus) => _bench.Context = _bench.Context with { Focus = focus };

    [Theory]
    [InlineData(PadFocus.Controls, PadFocus.Menu)]
    [InlineData(PadFocus.Menu, PadFocus.Controls)]
    public void ALeftStickOrDPadHold_DoesNotMoveFocusAcrossAMenu(PadFocus from, PadFocus to)
    {
        foreach (var left in new[] { new PadReading(PadButtons.DPadLeft), new PadReading(PadButtons.None, LeftX: -1) })
        {
            Focus(from);
            Assert.Equal([PadAction.Move(PadDirection.Left)], _bench.Read(left));

            Focus(to);
            Assert.Empty(_bench.Hold(left, Second));
            _bench.Read(default);
            Assert.Equal([PadAction.Move(PadDirection.Left)], _bench.Read(left));
            _bench.Read(default);
        }
    }

    [Fact]
    public void ANewDirectionWithTheFirstReadingAfterAMenu_MovesAtOnce()
    {
        Focus(PadFocus.Menu);
        _bench.Read(PadButtons.DPadLeft);
        Focus(PadFocus.Controls);

        Assert.Equal([PadAction.Move(PadDirection.Right)], _bench.Read(PadButtons.DPadRight));
    }

    [Fact]
    public void AStickHeldThroughAMenu_CannotChangeTheVolumeUntilCentred()
    {
        var up = new PadReading(PadButtons.None, RightY: 1);
        _bench.Read(up);
        Focus(PadFocus.Menu);
        _bench.Hold(up, Second);
        Focus(PadFocus.Picture);

        Assert.Empty(_bench.Hold(up, Second));
        _bench.Read(default);
        Assert.Equal([PadAction.Of(PadActionKind.Volume, PadTuning.VolumeStep)], _bench.Read(up));
    }

    [Fact]
    public void ATriggerReleasedInTheMenu_IsReadyForTheFirstPressAfterIt()
    {
        Focus(PadFocus.Menu);
        _bench.Tap(PadButtons.LeftTrigger);
        Focus(PadFocus.Picture);

        var preview = Assert.Single(_bench.Read(PadButtons.LeftTrigger));
        Assert.Equal(PadActionKind.SeekPreview, preview.Kind);
        Assert.True(preview.Amount < 0);
    }

    [Fact]
    public void LosingTheStreamAfterAStepWasReleased_DropsTheDelayedSeek()
    {
        _bench.Tap(PadButtons.DPadRight);
        _bench.Context = _bench.Context with { CanSeek = false };

        Assert.Equal([new PadAction(PadActionKind.SeekCancel)], _bench.Read(default));
        _bench.Context = _bench.Context with { CanSeek = true, PositionSeconds = 0 };
        Assert.Empty(_bench.Rest(Second));
    }

    [Fact]
    public void ATriggerPressedDuringLoading_WaitsForAnotherPressWhenPlaybackStarts()
    {
        _bench.Context = _bench.Context with { CanSeek = false };
        Assert.Empty(_bench.Read(PadButtons.RightTrigger));
        _bench.Context = _bench.Context with { CanSeek = true };

        Assert.Empty(_bench.Hold(PadButtons.RightTrigger, Second));
        Assert.Empty(_bench.Read(default));
        Assert.Equal(PadActionKind.SeekPreview, Assert.Single(_bench.Read(PadButtons.RightTrigger)).Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATriggerHeldInAMenu_DoesNotStartAnotherSeekWhenItCloses(bool startedBeforeMenu)
    {
        var trigger = new PadReading(PadButtons.None, RightTrigger: 1);
        if (startedBeforeMenu)
        {
            _bench.Hold(trigger, Second);
        }
        Focus(PadFocus.Menu);
        var inMenu = _bench.Hold(trigger, Second);
        Focus(PadFocus.Controls);

        if (startedBeforeMenu)
        {
            Assert.Equal(PadActionKind.SeekCommit, Assert.Single(inMenu).Kind);
        }
        else
        {
            Assert.Empty(inMenu);
        }
        Assert.Empty(_bench.Hold(trigger, Second));
        Assert.Empty(_bench.Read(default));
        Assert.Equal(PadActionKind.SeekPreview, Assert.Single(_bench.Read(trigger)).Kind);
    }

    [Theory]
    [InlineData(PadButtons.RightTrigger)]
    [InlineData(PadButtons.DPadRight)]
    public void LosingTheSeekableStream_ClearsThePreviewAndNeverSeeksTheReplacement(PadButtons button)
    {
        Assert.Equal(PadActionKind.SeekPreview, Assert.Single(_bench.Read(button)).Kind);
        _bench.Context = _bench.Context with { CanSeek = false };
        var stopped = _bench.Read(button);
        _bench.Context = _bench.Context with { CanSeek = true };

        Assert.Equal([new PadAction(PadActionKind.SeekCancel)], stopped);
        Assert.Empty(_bench.Hold(button, Second));
        Assert.Empty(_bench.Rest(Second));
        Assert.Equal(PadActionKind.SeekPreview, Assert.Single(_bench.Read(button)).Kind);
    }
}
