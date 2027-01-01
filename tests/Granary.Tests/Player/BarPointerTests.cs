namespace Granary.Tests.Player;

/// <summary>
/// The line and the bubble of the player's bars do not wait for WinUI's PointerExited alone, which goes missing now and then
/// and left them on the bar for good.
/// </summary>
public sealed class BarPointerTests
{
    [Theory]
    [InlineData("SeekBar", "SeekBar")]
    [InlineData("LiveTimelineBar", "LiveTimeline")]
    public void ABar_ForgetsAMouseThatIsElsewhere(string control, string onThePage)
    {
        string bar = Code("src/Granary.App/Controls", $"{control}.xaml.cs");
        string page = Code("src/Granary.App/Views", "PlayerPage.AutoHide.cs");

        // Windows is asked where the mouse is, from the moment it counts as over the bar.
        Assert.Contains("new MouseWatch(this, ForgetPointer)", bar, StringComparison.Ordinal);
        Assert.Contains("_mouse.Start(e.Pointer);", bar, StringComparison.Ordinal);
        // Controls that hide around the mouse take its place on the bar with them.
        Assert.Contains($"{onThePage}.ForgetPointer();", page, StringComparison.Ordinal);
    }

    private static string Code(string folder, string file) => File.ReadAllText(RepositoryFiles.Under(folder, file).Single());
}
