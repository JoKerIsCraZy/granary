using Granary.App.Services;
using Granary.Core.Downloads;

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

    [Fact]
    public async Task TheSameFile_IsRemoved_AndItsOtherNameStays()
    {
        string media = Path.Combine(_directory, "media.mkv");
        string link = Path.Combine(_directory, "Heat (1995).mkv");
        await File.WriteAllTextAsync(media, "bytes", Token);
        Assert.True(_links.TryCreate(link, media, out int error), $"error {error}");
        string identity = _links.IdentityOf(media)!;

        Assert.Equal(LinkRemoval.Removed, _links.TryRemove(link, identity, evenTheLastName: true));

        Assert.False(File.Exists(link));
        Assert.Equal("bytes", await File.ReadAllTextAsync(media, Token));
    }

    [Fact]
    public async Task AnotherFileAtTheName_Stays()
    {
        string media = Path.Combine(_directory, "media.mkv");
        string theirs = Path.Combine(_directory, "Heat (1995).mkv");
        await File.WriteAllTextAsync(media, "bytes", Token);
        await File.WriteAllTextAsync(theirs, "someone's own", Token);

        Assert.Equal(LinkRemoval.Left, _links.TryRemove(theirs, _links.IdentityOf(media)!, evenTheLastName: true));

        Assert.Equal("someone's own", await File.ReadAllTextAsync(theirs, Token));
    }

    [Fact]
    public async Task AFolderAtTheName_Stays_AndNothingThere_IsLeft()
    {
        string media = Path.Combine(_directory, "media.mkv");
        string folder = Path.Combine(_directory, "Heat (1995).mkv");
        await File.WriteAllTextAsync(media, "bytes", Token);
        Directory.CreateDirectory(folder);
        string identity = _links.IdentityOf(media)!;

        Assert.Equal(LinkRemoval.Left, _links.TryRemove(folder, identity, evenTheLastName: true));
        Assert.Equal(LinkRemoval.Left, _links.TryRemove(Path.Combine(_directory, "missing.mkv"), identity, evenTheLastName: true));
        // A folder's own identity never removes it either.
        Assert.Equal(LinkRemoval.Left, _links.TryRemove(folder, _links.IdentityOf(folder)!, evenTheLastName: true));

        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public async Task AJunctionAtTheName_IsNotFollowed_AndStays()
    {
        string media = Path.Combine(_directory, "media.mkv");
        string elsewhere = Path.Combine(_directory, "elsewhere");
        string junction = Path.Combine(_directory, "Heat (1995).mkv");
        await File.WriteAllTextAsync(media, "bytes", Token);
        Directory.CreateDirectory(elsewhere);
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", junction, elsewhere])
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        })!)
        {
            await mklink.WaitForExitAsync(Token);
            Assert.Equal(0, mklink.ExitCode);
        }

        Assert.Equal(LinkRemoval.Left, _links.TryRemove(junction, _links.IdentityOf(media)!, evenTheLastName: true));
        Assert.Equal(LinkRemoval.Left, _links.TryRemove(junction, _links.IdentityOf(elsewhere)!, evenTheLastName: true));

        Assert.True(Directory.Exists(junction));
        Assert.True(Directory.Exists(elsewhere));
        // The junction itself, before the folder it points at goes.
        Directory.Delete(junction);
    }

    [Fact]
    public async Task ALinkHeldWithoutLettingItBeDeleted_IsNotRemovedNow()
    {
        string media = Path.Combine(_directory, "media.mkv");
        string link = Path.Combine(_directory, "Heat (1995).mkv");
        await File.WriteAllTextAsync(media, "bytes", Token);
        Assert.True(_links.TryCreate(link, media, out int error), $"error {error}");
        string identity = _links.IdentityOf(media)!;

        using (new FileStream(link, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(LinkRemoval.NotNow, _links.TryRemove(link, identity, evenTheLastName: true));
            Assert.True(File.Exists(link));
        }

        Assert.Equal(LinkRemoval.Removed, _links.TryRemove(link, identity, evenTheLastName: true));
        Assert.False(File.Exists(link));
    }

    [Fact]
    public async Task ALinkAPlayerReads_GoesAtOnce_AndThePlayerReadsOn()
    {
        string media = Path.Combine(_directory, "media.mkv");
        string link = Path.Combine(_directory, "Heat (1995).mkv");
        await File.WriteAllTextAsync(media, "bytes", Token);
        Assert.True(_links.TryCreate(link, media, out int error), $"error {error}");

        using var player = new FileStream(link, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Assert.Equal(LinkRemoval.Removed, _links.TryRemove(link, _links.IdentityOf(media)!, evenTheLastName: true));

        // The name is gone now, not only once the player closes; what it reads is still there.
        Assert.False(File.Exists(link));
        using var reader = new StreamReader(player);
        Assert.Equal("bytes", await reader.ReadToEndAsync(Token));
        Assert.Equal("bytes", await File.ReadAllTextAsync(media, Token));
    }

    [Fact]
    public async Task TheLastNameOfAFile_StaysUnlessItIsToGoToo()
    {
        string media = Path.Combine(_directory, "media.mkv");
        string link = Path.Combine(_directory, "Heat (1995).mkv");
        await File.WriteAllTextAsync(media, "bytes", Token);
        Assert.True(_links.TryCreate(link, media, out int error), $"error {error}");
        string identity = _links.IdentityOf(media)!;
        // The download's own name went by hand: the link is the only one the file has left.
        File.Delete(media);

        Assert.Equal(LinkRemoval.Left, _links.TryRemove(link, identity, evenTheLastName: false));
        Assert.Equal("bytes", await File.ReadAllTextAsync(link, Token));

        Assert.Equal(LinkRemoval.Removed, _links.TryRemove(link, identity, evenTheLastName: true));
        Assert.False(File.Exists(link));
    }

    [Fact]
    public async Task ASecondName_GoesAlsoWhenTheLastOneIsToStay()
    {
        string media = Path.Combine(_directory, "media.mkv");
        string link = Path.Combine(_directory, "Heat (1995).mkv");
        await File.WriteAllTextAsync(media, "bytes", Token);
        Assert.True(_links.TryCreate(link, media, out int error), $"error {error}");

        Assert.Equal(LinkRemoval.Removed, _links.TryRemove(link, _links.IdentityOf(media)!, evenTheLastName: false));

        Assert.False(File.Exists(link));
        Assert.Equal("bytes", await File.ReadAllTextAsync(media, Token));
    }
}
