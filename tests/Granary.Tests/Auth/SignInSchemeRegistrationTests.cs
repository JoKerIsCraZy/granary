using Granary.Core.Auth.External;

namespace Granary.Tests.Auth;

/// <summary>When Granary writes the registration of Silo's sign-in redirect, and when it leaves it alone.</summary>
public sealed class SignInSchemeRegistrationTests
{
    private const string Installed = @"C:\Users\someone\AppData\Local\Granary\current\Granary.exe";
    private const string OldInstall = @"C:\Programs\old\Granary.exe";

    // A PC where C: is ready, D: is not, C:\Programs\* and C:\Gone exist and can be read, C:\Locked cannot, and only the files
    // listed exist. %LOCALAPPDATA% expands; %UNSET% does not.
    private static readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        Installed, OldInstall, @"C:\Programs\Other\Other.exe", @"C:\Programs\other\Granary.exe",
    };

    private static readonly ProgramProbe Probe = new(
        path => path.Replace("%LOCALAPPDATA%", @"C:\Users\someone\AppData\Local", StringComparison.OrdinalIgnoreCase),
        root => root.StartsWith("C:", StringComparison.OrdinalIgnoreCase),
        directory => directory.StartsWith(@"C:\Programs", StringComparison.OrdinalIgnoreCase)
            || directory.Equals(@"C:\Gone", StringComparison.OrdinalIgnoreCase)
            || directory.StartsWith(@"C:\Users\someone\AppData\Local", StringComparison.OrdinalIgnoreCase),
        Files.Contains);

    private static string Command(string program) => $"\"{program}\" \"%1\"";

    private static SignInSchemeAction Decide(string? command, string? mark = null) =>
        SignInSchemeRegistration.Decide(command, mark, Installed, Probe);

    [Fact]
    public void NoRegistration_IsWritten()
    {
        Assert.Equal(SignInSchemeAction.Write, Decide(null));
        Assert.Equal(SignInSchemeAction.Write, Decide("  "));
    }

    [Fact]
    public void ThisGranarysRegistration_IsKept()
    {
        Assert.Equal(SignInSchemeAction.Keep, Decide(Command(Installed), Installed));
    }

    [Fact]
    public void ThisGranarysCommand_WithoutItsMark_IsWrittenAgainWithIt()
    {
        Assert.Equal(SignInSchemeAction.Write, Decide(Command(Installed)));
        Assert.Equal(SignInSchemeAction.Write, Decide(Command(Installed), OldInstall));
    }

    [Fact]
    public void AnotherInstallsRegistration_MarkedForTheProgramItStarts_IsTakenOver()
    {
        Assert.Equal(SignInSchemeAction.Write, Decide(Command(OldInstall), OldInstall));
    }

    [Fact]
    public void ACommandAnotherProgramRewroteUnderAStaleMark_IsLeftAlone()
    {
        // Granary's mark still names its exe, but the command now starts another program.
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Command(@"C:\Programs\Other\Other.exe"), OldInstall));
    }

    [Fact]
    public void AnotherProgramNamedGranary_IsLeftAlone()
    {
        // The file name proves nothing; only a mark that names the very program does.
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Command(@"C:\Programs\other\Granary.exe")));
    }

    [Fact]
    public void AnotherProgramsRegistration_IsLeftAlone()
    {
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Command(@"C:\Programs\Other\Other.exe")));
    }

    [Fact]
    public void AProgramCertainlyGone_IsTakenOver()
    {
        Assert.Equal(SignInSchemeAction.Write, Decide(Command(@"C:\Gone\Other.exe")));
        Assert.Equal(SignInSchemeAction.Write, Decide(@"C:\Gone\Other.exe"));
        Assert.Equal(SignInSchemeAction.Write, Decide(Command(@"%LOCALAPPDATA%\Gone\Other.exe")));
    }

    [Theory]
    [InlineData("\"firefox.exe\" -url \"%1\"")]                       // found through App Paths or PATH
    [InlineData("firefox.exe")]
    [InlineData("\"%UNSET%\\Other\\Other.exe\" \"%1\"")]              // a variable that does not expand
    [InlineData("\"\\\\server\\share\\Other.exe\" \"%1\"")]          // a network share
    [InlineData("\"//server/share/Other.exe\" \"%1\"")]
    [InlineData("\"D:\\Apps\\Other.exe\" \"%1\"")]                   // a drive that is not ready
    [InlineData("\"C:\\Locked\\Other.exe\" \"%1\"")]                 // a directory that cannot be read
    [InlineData("\"C:\\Missing\\Folder\\Other.exe\" \"%1\"")]        // a directory that is not there
    [InlineData("\"Apps\\Other.exe\" \"%1\"")]                       // a relative path
    [InlineData("C:\\Program Files\\Other\\Other.exe \"%1\"")]       // unquoted with spaces: Windows tries longer parts
    public void AProgramNotCertainlyGone_IsLeftAlone(string command)
    {
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(command));
    }

    [Fact]
    public void Uninstalling_RemovesOnlyThisInstallsRegistration()
    {
        Assert.True(SignInSchemeRegistration.IsFor(Command(Installed), Installed));
        Assert.False(SignInSchemeRegistration.IsFor(Command(OldInstall), Installed));
        Assert.False(SignInSchemeRegistration.IsFor(null, Installed));
    }

    [Fact]
    public void TheRealProbe_SeesAFileMissingFromAReadableFolder()
    {
        string folder = Directory.CreateTempSubdirectory("granary-scheme-").FullName;
        try
        {
            Assert.True(SignInSchemeRegistration.IsCertainlyGone(Path.Combine(folder, "Other.exe"), ProgramProbe.System));
            File.WriteAllText(Path.Combine(folder, "Here.exe"), "");
            Assert.False(SignInSchemeRegistration.IsCertainlyGone(Path.Combine(folder, "Here.exe"), ProgramProbe.System));
            Assert.False(SignInSchemeRegistration.IsCertainlyGone(Path.Combine(folder, "nope", "Other.exe"), ProgramProbe.System));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
