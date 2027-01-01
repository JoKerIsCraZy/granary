using Granary.Core.ViewModels.Admin;

namespace Granary.Tests.Admin;

/// <summary>Which icon a state or a kind has on the admin pages, as Silo's web gives it, and that the app has its shape.</summary>
public sealed class AdminIconsTests
{
    private static readonly IReadOnlySet<string> Shapes = IconShapes.Drawn();

    [Theory]
    [InlineData(false, "PlayLine")]
    [InlineData(true, "PauseLine")]
    public void AStream_ShowsWhetherItPlays(bool isPaused, string icon) => AssertIcon(icon, AdminIcons.PlayState(isPaused));

    [Theory]
    [InlineData("video", "Film")]
    [InlineData("audio", "Volume")]
    [InlineData("subtitles", "Captions")]
    [InlineData("metadata", "Image")]
    [InlineData("version", "Layers")]
    [InlineData("other", "AlertCircle")]
    [InlineData("a kind of tomorrow", "AlertCircle")]
    [InlineData(null, "AlertCircle")]
    public void AnIssue_HasItsCategorysIcon(string? category, string icon) => AssertIcon(icon, AdminIcons.IssueCategory(category));

    [Theory]
    [InlineData("movies", "Film")]
    [InlineData("series", "Tv")]
    [InlineData("mixed", "Layers")]
    [InlineData("audiobooks", "BookHeadphones")]
    [InlineData("ebooks", "BookOpen")]
    [InlineData("manga", "BookMarked")]
    [InlineData("podcasts", "Podcast")]
    [InlineData("holograms", "FolderOpen")]
    [InlineData("", "FolderOpen")]
    public void ALibrary_HasItsTypesIcon(string type, string icon) => AssertIcon(icon, AdminIcons.LibraryType(type));

    [Fact]
    public void EveryLibraryTypeOfTheEditor_HasAnIconOfItsOwn() =>
        Assert.Equal(LibraryDraft.Kinds.Count, LibraryDraft.Kinds.Select(AdminIcons.LibraryType).Except(["FolderOpen"]).Distinct().Count());

    [Theory]
    [InlineData("general", "Settings2")]
    [InlineData("folders", "FolderOpen")]
    [InlineData("metadata", "Database")]
    [InlineData("advanced", "Sliders")]
    public void APartOfTheLibraryEditor_HasItsIcon(string section, string icon) => AssertIcon(icon, AdminIcons.EditorSection(section));

    [Theory]
    [InlineData(null, "HardDrive")]
    [InlineData(true, "CheckCircle")]
    [InlineData(false, "AlertTriangle")]
    public void TheMountCheck_KeepsItsLastAnswer(bool? healthy, string icon) => AssertIcon(icon, AdminIcons.MountCheck(healthy));

    [Theory]
    [InlineData("unmatched-items", "Search")]
    [InlineData("unlinked-episode-files", "FileQuestion")]
    [InlineData("metadata-match-queue", "Wrench")]
    [InlineData("roots", "FolderOpen")]
    [InlineData("skipped-roots", "AlertTriangle")]
    [InlineData("stale-ids", "Unlink")]
    public void AHealthTile_HasItsIcon(string area, string icon) => AssertIcon(icon, AdminIcons.HealthArea(area));

    [Fact]
    public void EverySavedViewOfTheDevices_HasAnIconOfItsOwn()
    {
        var icons = DeviceFleet.Views.Select(AdminIcons.DeviceView).ToList();

        Assert.Equal(["AlertTriangle", "Clock", "Sparkles", "Captions", "Activity"], icons);
        Assert.All(icons, icon => Assert.Contains(icon, Shapes));
    }

    [Theory]
    [InlineData("queued", "Clock")]
    [InlineData("retrying", "RotateCw")]
    [InlineData("paused", "PauseLine")]
    [InlineData("failed", "AlertTriangle")]
    public void APreparationThatWaits_ShowsWhy(string state, string icon) => AssertIcon(icon, AdminIcons.Preparation(state));

    [Fact]
    public void ARunningPreparation_HasItsBarInstead() => Assert.Empty(AdminIcons.Preparation("running"));

    [Theory]
    [InlineData("edit", "AlertTriangle")]
    [InlineData("cleanup", "Info")]
    public void AStorageNotice_WarnsWhereTheLocationNeedsAChange(string action, string icon) =>
        AssertIcon(icon, AdminIcons.StorageWarning(new StorageWarning("Title", "Body", action)));

    [Fact]
    public void AProblemCardWithAnExplanation_SaysSo()
    {
        AssertIcon("Info", new ProblemCard("Errors", "3", "of 12", null, Hint: "Why").SubtitleIcon);
        Assert.Empty(new ProblemCard("Errors", "3", "of 12", null).SubtitleIcon);
    }

    // The view models name these themselves, so nothing else notices a shape that is gone.
    [Theory]
    [InlineData("PlayLine")]
    [InlineData("Filter")]
    [InlineData("History")]
    public void AnEmptyListsIcon_IsDrawn(string icon) => Assert.Contains(icon, Shapes);

    private static void AssertIcon(string expected, string icon)
    {
        Assert.Equal(expected, icon);
        Assert.Contains(icon, Shapes);
    }
}
