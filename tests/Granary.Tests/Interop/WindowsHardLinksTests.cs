using Granary.App.Services;

namespace Granary.Tests.Interop;

/// <summary>Windows' hard links on the test's own drive: a link is the same file under a second name, and takes no space.</summary>
public sealed class WindowsHardLinksTests : IDisposable
{
    private const int ErrorAlreadyExists = 183;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "granary-tests", Guid.NewGuid().ToString("N"));
    private readonly WindowsHardLinks _links = new();

    public WindowsHardLinksTests() => Directory.CreateDirectory(_directory);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task ALink_IsTheSameFile_UnderASecondName()
    {
        string media = Path.Combine(_directory, "media.mkv");
        string link = Path.Combine(_directory, "Heat (1995).mkv");
        await File.WriteAllTextAsync(media, "bytes", Token);

        Assert.True(_links.TryCreate(link, media, out int error), $"error {error}");

        Assert.Equal("bytes", await File.ReadAllTextAsync(link, Token));
        Assert.NotNull(_links.IdentityOf(media));
        Assert.Equal(_links.IdentityOf(media), _links.IdentityOf(link));
        // Deleting the link leaves the file under its own name.
        File.Delete(link);
        Assert.Equal("bytes", await File.ReadAllTextAsync(media, Token));
    }

    [Fact]
    public async Task AnotherFile_HasAnotherIdentity()
    {
        string first = Path.Combine(_directory, "a.mkv");
        string second = Path.Combine(_directory, "b.mkv");
        await File.WriteAllTextAsync(first, "same", Token);
        await File.WriteAllTextAsync(second, "same", Token);

        Assert.NotEqual(_links.IdentityOf(first), _links.IdentityOf(second));
        Assert.Null(_links.IdentityOf(Path.Combine(_directory, "missing.mkv")));
    }

    [Fact]
    public async Task ANameThatIsTaken_IsNeverOverwritten()
    {
        string media = Path.Combine(_directory, "media.mkv");
        string taken = Path.Combine(_directory, "taken.mkv");
        await File.WriteAllTextAsync(media, "bytes", Token);
        await File.WriteAllTextAsync(taken, "someone's own", Token);

        Assert.False(_links.TryCreate(taken, media, out int error));

        Assert.Equal(ErrorAlreadyExists, error);
        Assert.Equal("someone's own", await File.ReadAllTextAsync(taken, Token));
    }

    [Fact]
    public async Task ALongPath_IsLinked()
    {
        string deep = Path.Combine(_directory, new string('d', 120), new string('e', 120));
        Directory.CreateDirectory(deep);
        string media = Path.Combine(deep, "media.mkv");
        string link = Path.Combine(deep, new string('f', 60) + ".mkv");
        await File.WriteAllTextAsync(media, "bytes", Token);

        Assert.True(_links.TryCreate(link, media, out int error), $"error {error}");

        Assert.Equal(_links.IdentityOf(media), _links.IdentityOf(link));
    }
}
