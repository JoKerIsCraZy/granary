using Granary.Core.ViewModels.Settings;

namespace Granary.Tests.Settings;

public sealed class SettingsFitTests
{
    [Theory]
    [InlineData(1120, true)]
    [InlineData(832, true)]
    [InlineData(831, false)]
    [InlineData(447, false)]
    public void AGroupsTitleStandsBesideItsRows_FromTheWebsWidthOn(double width, bool beside) =>
        Assert.Equal(beside, SettingsFit.IsGroupBeside(width));

    [Theory]
    // A page's select of 220 px and a long description, in the widest column, in a narrow window and in a narrower one.
    [InlineData(816, 600, 220, true)]
    [InlineData(447, 600, 220, true)]
    [InlineData(440, 600, 220, false)]
    // A switch leaves room at nearly every width; a wide path leaves none.
    [InlineData(300, 600, 40, true)]
    [InlineData(447, 600, 360, false)]
    // A short label needs no more than it is wide.
    [InlineData(447, 90, 320, true)]
    [InlineData(447, 110, 320, false)]
    public void ARowsControlStandsBesideItsText_WhileTheTextKeepsRoom(double width, double text, double control, bool beside) =>
        Assert.Equal(beside, SettingsFit.IsRowBeside(width, text, control));

    [Theory]
    [InlineData(604, true)]
    [InlineData(603, false)]
    public void ARowWithABoxToTypeIn_KeepsTheBoxWhole(double width, bool beside) =>
        Assert.Equal(beside, SettingsFit.IsRowBeside(width, text: 400, control: 320, least: 260));
}
